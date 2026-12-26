using System;
using System.Collections.Generic;

namespace JsEngine
{
	enum PromiseState : byte { Pending, Fulfilled, Rejected }

	// A promise, and what makes one of another class resolve: functions of a script then.
	struct Capability
	{
		public JsObject Promise;
		public JsFunction Resolve, Reject; // null: a promise of the engine
	}

	// What waits for a promise: a Reaction, or the Generator of a function that awaits it. That one waits for nothing else then, so it stands in the list itself.
	abstract class Waiting
	{
		public Waiting Next;
		public bool Twice; // it goes on one job later: another promise would stand between
	}

	sealed class Reaction : Waiting
	{
		public JsFunction OnFulfilled, OnRejected; // null: pass it on
		public Capability Target;
	}

	sealed class PromiseData : IHeld
	{
		public PromiseState State;
		public Value Value;
		public bool Handled, Resolved; // Resolved: it follows something, although it can still be pending
		public Waiting First, Last;

		public void Visit(MemoryMeter meter)
		{
			meter.Count(64);
			meter.Add(Value.Object);

			for (Waiting one = First; one != null; one = one.Next)
				Visit(meter, one);
		}

		public static void Visit(MemoryMeter meter, Waiting one)
		{
			var r = one as Reaction;

			if (r == null)
			{
				meter.Add(one);
				return;
			}

			meter.Count(80);
			meter.Add(r.OnFulfilled);
			meter.Add(r.OnRejected);
			meter.Add(r.Target.Promise);
		}
	}

	sealed partial class Runtime
	{
		internal struct Job
		{
			public Waiting Reaction;  // with Ok and Value
			public JsFunction Function; // or: Function.call(This, Value), or with Promise: its then with the functions that resolve Promise
			public JsObject Promise;
			public Value This, Value;
#pragma warning disable 0649 // only a FinalizationRegistry sets it
			public bool Ok, HasValue; // a Function without a Promise that gets Value
#pragma warning restore 0649
		}

		public JsObject PromiseProto;
		JsFunction m_Promise, m_PromiseThen, m_RunJobs;
		Shape PromiseShape;
		Accessor m_PromiseSpecies;
		JsFunction m_SpeciesGetter;
		Name NameThen;
		readonly Rows<Job> m_Jobs = new Rows<Job>();
		int m_JobTurn;
		Waiting m_Reaction; // whose job runs now, for the stack of an error and for a debugger
		readonly List<JsObject> m_Unhandled = new List<JsObject>();

		// ---- for C# outside ----

		public bool HasJobs { get { return m_Jobs.Count > 0; } }

		// Gets the reason of each promise that was rejected and that nobody asks, when RunJobs has done everything.
		public Action<Value> UnhandledRejection = null;

		// Runs what promises have waiting, until nothing is left. The host calls it, after a script and after it settled a promise.
		public void RunJobs()
		{
			CallFunction(m_RunJobs, Value.Undefined);

			if (UnhandledRejection == null)
				return;

			JsObject[] unhandled = m_Unhandled.ToArray();
			m_Unhandled.Clear();

			foreach (JsObject p in unhandled)
				if (!((PromiseData)p.Data).Handled)
					UnhandledRejection(((PromiseData)p.Data).Value);
		}

		bool RunAll()
		{
			while (m_Jobs.Count > 0 || AddCleanups())
			{
				Job job = m_Jobs.Take();
				m_Kept?.Clear();

				if (m_Outgrown != null && m_NativeDepth == 1)
					EmptyOutgrown(0, 0);

				if ((++m_JobTurn & 63) == 0)
					LetGo(m_NativeTop);

				m_Reaction = job.Reaction;

				if (!Work(16) || !RunJob(ref job))
				{
					m_Reaction = null;
					return false;
				}
			}

			m_Reaction = null;
			return true;
		}

		void VisitJobs(MemoryMeter meter)
		{
			for (int k = m_Jobs.First; k < m_Jobs.Count; k++)
			{
				Job job = m_Jobs.Items[k];
				meter.Count(80);
				meter.Add(job.Value.Object);
				meter.Add(job.This.Object);
				meter.Add(job.Function);
				meter.Add(job.Promise);

				PromiseData.Visit(meter, job.Reaction);
			}

			foreach (JsObject p in m_Unhandled)
				meter.Add(p);
		}

		internal void AddJob(Job job)
		{
			Charge(80);
			m_Jobs.Add(job);
		}

		// False: a limit.
		bool RunJob(ref Job job)
		{
			int to, before;

			if (job.Promise != null)
			{
				// The then of the engine would make a promise that nobody sees and call one of two functions, which settles this one.
				if (job.Function == m_PromiseThen && IsUsualPromise(ref job.This))
				{
					React((PromiseData)((JsObject)job.This.Object).Data, new Reaction { Target = new Capability { Promise = job.Promise } });
					return true;
				}

				var target = new Capability { Promise = job.Promise };
				MakeFunctions(ref target);

				if (!Hold(3, out to, out before))
					return false;

				Stack[to].Set(ref job.This);
				Stack[to + 1].SetObject(Tag.Function, target.Resolve);
				Stack[to + 2].SetObject(Tag.Function, target.Reject);
				bool went = Call(job.Function, to, 2, to);
				m_NativeTop = before;

				if (went)
					return true;

				if (m_Stopped)
					return false;

				Value error = Error;
				return CallWith(target.Reject, Value.Undefined, 1, error, Top());
			}

			if (job.Reaction == null)
			{
				if (CallWith(job.Function, job.This, job.HasValue ? 1 : 0, job.Value, Top()) || m_Stopped)
					return !m_Stopped;

				RejectPromise(NewPromise(), Error); // an error in queueMicrotask, which nobody can catch
				return true;
			}

			if (job.Reaction.Twice)
			{
				job.Reaction.Twice = false;
				m_Jobs.Add(job);
				return true;
			}

			if (job.Reaction is Generator awaiter)
				return GoOn(awaiter, job.Ok, job.Value);

			var reaction = (Reaction)job.Reaction;
			JsFunction handler = job.Ok ? reaction.OnFulfilled : reaction.OnRejected;

			if (handler == null)
				return Settle(ref reaction.Target, job.Ok, job.Value);

			if (!Hold(1, out to, out before))
				return false;

			bool ok = CallWith(handler, Value.Undefined, 1, job.Value, to);
			Value result = ok ? Stack[to] : Error;
			m_NativeTop = before;
			return (ok || !m_Stopped) && Settle(ref reaction.Target, ok, result);
		}

		bool Settle(ref Capability target, bool ok, Value v)
		{
			if (target.Promise == null)
				return true;

			if (target.Resolve != null)
				return CallWith(ok ? target.Resolve : target.Reject, Value.Undefined, 1, v, Top());

			if (ok)
				return ResolvePromise(target.Promise, v);

			RejectPromise(target.Promise, v);
			return true;
		}

		// ---- promises ----

		public JsObject NewPromise()
		{
			Charge(PlainObject.Bytes + 64);
			return new PlainObject(PromiseShape) { Data = new PromiseData() };
		}

		static PromiseData PromiseOf(Value v) { return v.IsObject ? ((PlainObject)v.Object).Data as PromiseData : null; }

		void FulfillPromise(JsObject p, Value v) { SettlePromise((PromiseData)p.Data, PromiseState.Fulfilled, v); }

		public void RejectPromise(JsObject p, Value reason)
		{
			var data = (PromiseData)p.Data;

			if (data.State != PromiseState.Pending)
				return;

			if (!data.Handled && m_Unhandled.Count < 1000)
				m_Unhandled.Add(p);

			SettlePromise(data, PromiseState.Rejected, reason);
		}

		void SettlePromise(PromiseData data, PromiseState state, Value v)
		{
			if (data.State != PromiseState.Pending)
				return;

			data.State = state;
			data.Resolved = true;
			data.Value = v;
			Waiting one = data.First;
			data.First = data.Last = null;

			for (Waiting next; one != null; one = next)
			{
				next = one.Next;
				one.Next = null;
				AddJob(new Job { Reaction = one, Ok = state == PromiseState.Fulfilled, Value = v });
			}
		}

		// p becomes v, or follows it if it has a then. False: a limit.
		public bool ResolvePromise(JsObject p, Value v)
		{
			if (!v.HasProperties)
			{
				FulfillPromise(p, v);
				return true;
			}

			if (v.Object == p)
			{
				FailType("Chaining cycle detected for promise #<Promise>");
				RejectPromise(p, Error);
				return true;
			}

			int to, before;

			if (!Hold(1, out to, out before))
				return false;

			bool ok = Get(ref v, NameThen, to);
			Value then = Stack[to];
			m_NativeTop = before;

			if (!ok)
			{
				if (m_Stopped)
					return false;

				RejectPromise(p, Error);
			}
			else if (then.IsFunction)
				AddJob(new Job { Promise = p, Function = (JsFunction)then.Object, This = v });
			else
				FulfillPromise(p, v);

			return true;
		}

		// Behind the two functions that a script gets for a promise; only the first call of either does something.
		sealed class Settling
		{
			public JsObject Promise;
			bool m_WasCalled;

			public bool Settle(Runtime r, bool ok, Value v)
			{
				if (m_WasCalled)
					return true;

				m_WasCalled = true;

				if (ok)
					return r.ResolvePromise(Promise, v);

				r.RejectPromise(Promise, v);
				return true;
			}

			public bool Resolve(Runtime r, int at, int n, int to) { return Settle(r, true, r.Argument(at, n, 0)) && r.Return(to, Value.Undefined); }
			public bool Reject(Runtime r, int at, int n, int to) { return Settle(r, false, r.Argument(at, n, 0)) && r.Return(to, Value.Undefined); }
		}

		void MakeFunctions(ref Capability of)
		{
			var settling = new Settling { Promise = of.Promise };
			of.Resolve = Function(settling, false);
			of.Reject = Function(settling, true);
		}

		JsFunction Function(Settling s, bool rejects)
		{
			Charge(JsFunction.Bytes + 75);
			return new JsFunction { Name = "", Length = 1, Data = s.Promise, Native = rejects ? (Native)s.Reject : s.Resolve };
		}

		void React(PromiseData data, Waiting r)
		{
			Charge(80);
			data.Handled = true;

			if (data.State == PromiseState.Pending)
			{
				if (data.First == null)
					data.First = r;
				else
					data.Last.Next = r;

				data.Last = r;
			}
			else
				AddJob(new Job { Reaction = r, Ok = data.State == PromiseState.Fulfilled, Value = data.Value });
		}

		bool HasUsualConstructor(JsObject promise) { return promise.Shape == PromiseShape && PromiseProto.Slot(PromiseProto.Shape.Find(NameConstructor)).Object == m_Promise; }

		// A promise for which then makes one of the engine, without asking a script.
		bool IsUsualPromise(ref Value v)
		{
			return PromiseOf(v) != null && HasUsualConstructor((JsObject)v.Object) && m_Promise.Slot(m_Promise.Shape.Find(SymbolSpecies)).Object == m_PromiseSpecies && m_PromiseSpecies.Getter == m_SpeciesGetter;
		}

		// v as a promise of the engine: itself if it is one.
		bool AsPromise(Value v, out JsObject promise)
		{
			promise = PromiseOf(v) != null ? (JsObject)v.Object : null;

			if (promise != null)
			{
				int to, before;

				if (HasUsualConstructor(promise))
					return true;

				if (!Hold(1, out to, out before))
					return false;

				bool ok = Get(ref v, NameConstructor, to), same = ok && Stack[to].Object == m_Promise;
				m_NativeTop = before;

				if (!ok || same)
					return ok;
			}

			promise = NewPromise();
			return ResolvePromise(promise, v);
		}

		bool m_AwaitsTwice; // for the next Await: the value comes from an iterator that is not async

		bool Await(Generator g, Value v)
		{
			JsObject promise;
			bool twice = m_AwaitsTwice;
			m_AwaitsTwice = false;

			if (!AsPromise(v, out promise))
			{
				if (!twice || m_Stopped)
					return false;

				// The promise that such an iterator is in is rejected, and that is waited for.
				twice = false;
				promise = NewPromise();
				((PromiseData)promise.Data).Handled = true;
				RejectPromise(promise, Error);
			}

			g.Twice = twice;
			React((PromiseData)promise.Data, g);
			return true;
		}

		// What `new C(executor)` gives with its two functions; for the Promise of the engine without a call.
		bool NewCapability(Value c, out Capability made)
		{
			made = default(Capability);

			if (c.Object == m_Promise)
			{
				made.Promise = NewPromise();
				return true;
			}

			if (!c.IsFunction || !((JsFunction)c.Object).IsConstructor)
				return FailType(TextOf(c) + " is not a constructor");

			Value resolve = Value.Undefined, reject = Value.Undefined;
			var executor = new JsFunction
			{
				Name = "", Length = 2, Native = (r, at, n, to) =>
				{
					if (!resolve.IsUndefined || !reject.IsUndefined)
						return r.FailType("Promise executor has already been invoked with non-undefined arguments");

					resolve = r.Argument(at, n, 0);
					reject = r.Argument(at, n, 1);
					return r.Return(to, Value.Undefined);
				}
			};
			int own, before;

			if (!Hold(2, out own, out before))
				return false;

			Stack[own + 1].SetObject(Tag.Function, executor);
			bool ok = Construct((JsFunction)c.Object, own, 1, own);
			Value promise = Stack[own];
			m_NativeTop = before;

			if (!ok)
				return false;

			if (!resolve.IsFunction || !reject.IsFunction)
				return FailType("Promise resolve or reject function is not callable");

			made.Promise = ObjectOf(ref promise);
			made.Resolve = (JsFunction)resolve.Object;
			made.Reject = (JsFunction)reject.Object;
			return true;
		}

		// this.constructor[Symbol.species], or the class of the library itself.
		internal bool SpeciesOf(Value self, JsFunction library, out Value c)
		{
			int own, before;
			c = Value.Of(library);

			if (!Hold(1, out own, out before))
				return false;

			bool ok = Get(ref self, NameConstructor, own);
			Value found = Stack[own];

			if (ok && !found.IsUndefined)
			{
				ok = found.HasProperties ? Get(ref found, SymbolSpecies, own) : FailType("the constructor of an object is not an object");

				if (ok && !Stack[own].IsNullish)
					c = Stack[own];
			}

			m_NativeTop = before;
			return ok && (c.IsFunction && ((JsFunction)c.Object).IsConstructor || FailType("Symbol.species is not a constructor"));
		}

		internal bool Then(int at, int count, int to)
		{
			PromiseData data = PromiseOf(Stack[at]);
			Value c, ok = Argument(at, count, 0), failed = Argument(at, count, 1);
			Capability target;

			if (data == null)
				return FailType("Method Promise.prototype.then called on incompatible receiver " + TextOf(Stack[at]));

			if (IsUsualPromise(ref Stack[at]))
				target = new Capability { Promise = NewPromise() };
			else if (!SpeciesOf(Stack[at], m_Promise, out c) || !NewCapability(c, out target))
				return false;

			React(data, new Reaction { OnFulfilled = ok.IsFunction ? (JsFunction)ok.Object : null, OnRejected = failed.IsFunction ? (JsFunction)failed.Object : null, Target = target });
			return Return(to, ValueOf(target.Promise));
		}

		// promise.then(ok, failed) as a script would call it.
		bool InvokeThen(Value promise, Value ok, Value failed, int to, int count = 2)
		{
			int own, before;

			if (!Hold(3, out own, out before))
				return false;

			bool went = Get(ref promise, NameThen, own);
			Value then = Stack[own];

			if (went)
			{
				Stack[own].Set(ref promise);
				Stack[own + 1] = ok;
				Stack[own + 2] = failed;
				went = then.IsFunction ? Call((JsFunction)then.Object, own, count, to) : FailType(TextOf(then) + " is not a function");
			}

			m_NativeTop = before;
			return went;
		}

		bool PromiseResolve(Value c, Value v, int to)
		{
			Capability made;

			if (PromiseOf(v) != null)
			{
				if (!Get(ref v, NameConstructor, to))
					return false;

				if (Stack[to].Object == c.Object)
					return Return(to, v);
			}

			return NewCapability(c, out made) && Settle(ref made, true, v) && Return(to, ValueOf(made.Promise));
		}

		enum Combination { All, AllSettled, Any, Race }

		// The state of one Promise.all and its like.
		sealed class Combined : IHeld
		{
			public JsArray Values;
			public int Left = 1;
			public Combination Kind;
			public Capability Target;

			public void Visit(MemoryMeter meter)
			{
				meter.Count(56);
				meter.Add(Values);
				meter.Add(Target.Promise);
			}
		}

		bool Combine(int at, int count, int to, Combination kind)
		{
			Value c = Stack[at];
			Capability target;

			if (!NewCapability(c, out target))
				return false;

			var state = new Combined { Kind = kind, Target = target, Values = MakeArray(JsObject.None, 0) };
			bool ok = CombineAll(c, Argument(at, count, 0), state, kind);

			if (!ok && (m_Stopped || !Settle(ref target, false, Error)))
				return false;

			return Return(to, ValueOf(target.Promise));
		}

		bool CombineAll(Value c, Value from, Combined state, Combination kind)
		{
			int own;

			// The iterator, the value, C.resolve, a function that holds the state.
			if (!Reserve(5, out own))
				return false;

			Stack[own + 4].SetObject(Tag.Function, new JsFunction { Name = "", Data = state, Native = (r, a, n, t) => true });

			if (!Get(ref c, NameResolve, own + 3))
				return false;

			if (!Stack[own + 3].IsFunction)
				return FailType("Promise resolve or reject function is not callable");

			Stack[own].Set(ref from);

			if (!OpenIterator(own))
				return false;

			for (int k = 0; ; k++)
			{
				int step = StepIterator(own, own + 2);

				if (step < 0)
					return false;

				if (step == 0)
					break;

				if (!CombineOne(c, state, kind, own, k))
					return CloseIterator(own, true);
			}

			return --state.Left > 0 || kind == Combination.Race || Complete(state, kind);
		}

		bool CombineOne(Value c, Combined state, Combination kind, int own, int k)
		{
			Value none = Value.Undefined;

			if (!Work(16) || !CallWith((JsFunction)Stack[own + 3].Object, c, 1, Stack[own + 2], own + 2))
				return false;

			if (state.Target.Resolve == null)
				MakeFunctions(ref state.Target);

			JsFunction ok = state.Target.Resolve, failed = state.Target.Reject;

			if (kind != Combination.Race)
			{
				state.Left++;

				if (!SetItem(state.Values, k, ref none))
					return false;

				bool called = false;
				Func<string, JsFunction> collect = status => new JsFunction
				{
					// InstanceSlots is free here: new never calls it. The stack of an error says the place.
					Name = "", Length = 1, Data = state, InstanceSlots = k, Native = (r, at, n, to) =>
					{
						if (called)
							return r.Return(to, Value.Undefined);

						called = true;
						Value v = r.Argument(at, n, 0);

						if (status != null)
						{
							var o = new PlainObject(r.ObjectShape);
							r.Charge(PlainObject.Bytes);
							r.AddProperty(o, r.NameOf("status", true), Flags.All, Value.Of(status));
							r.AddProperty(o, r.NameOf(status == "fulfilled" ? "value" : "reason", true), Flags.All, v);
							v = Value.Of(o);
						}

						return r.SetItem(state.Values, k, ref v) && (--state.Left > 0 || r.Complete(state, kind)) && r.Return(to, Value.Undefined);
					}
				};
				Charge(3 * JsFunction.Bytes);

				if (kind == Combination.Any)
					failed = collect(null);
				else
					ok = collect(kind == Combination.All ? null : "fulfilled");

				if (kind == Combination.AllSettled)
					failed = collect("rejected");
			}

			return InvokeThen(Stack[own + 2], ok != null ? Value.Of(ok) : Value.Undefined, failed != null ? Value.Of(failed) : Value.Undefined, own + 2);
		}

		bool Complete(Combined state, Combination kind)
		{
			if (kind != Combination.Any)
				return Settle(ref state.Target, true, Value.Of(state.Values));

			JsObject error = MakeError(m_ErrorProtos["AggregateError"], "All promises were rejected");
			Define(error, NameOf("errors", true), Flags.Writable | Flags.Configurable, Value.Of(state.Values));
			return Settle(ref state.Target, false, Value.Of(error));
		}

		Name NameResolve;

		void SetupPromise()
		{
			PromiseProto = NewProto();
			PromiseShape = new Shape(PromiseProto);
			NameThen = NameOf("then", true);
			NameResolve = NameOf("resolve", true);
			m_RunJobs = new JsFunction { Name = "", Native = (r, at, n, to) => r.RunAll() && r.Return(to, Value.Undefined) };

			m_Promise = Constructor("Promise", 1, PromiseProto, (r, at, n, to) =>
			{
				int own;

				if (r.NewTarget == null)
					return r.FailType("Promise constructor cannot be invoked without 'new'");

				if (n < 1 || !r.Stack[at + 1].IsFunction)
					return r.FailType("Promise resolver " + r.TextOf(r.Argument(at, n, 0)) + " is not a function");

				if (!r.ReadPrototype(r.PromiseProto))
					return false;

				var executor = (JsFunction)r.Stack[at + 1].Object;
				var settling = new Settling { Promise = r.NewPromise() };
				FunctionCode code = executor.Code;
				// resolve => ... cannot see that it gets no second argument.
				bool wantsBoth = code == null || code.PlainCount < 0 || code.PlainCount > 1 || code.Sites.Length > 0; // -1 also before its first call

				if (!r.Reserve(3, out own))
					return false;

				r.Stack[own + 1].SetObject(Tag.Function, r.Function(settling, false));

				if (wantsBoth)
					r.Stack[own + 2].SetObject(Tag.Function, r.Function(settling, true));

				return (r.Call(executor, own, wantsBoth ? 2 : 1, own) || !r.m_Stopped && settling.Settle(r, false, r.Error)) && r.Return(to, settling.Promise);
			});
			Getter(m_Promise, SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at]));
			m_PromiseSpecies = (Accessor)m_Promise.Slot(m_Promise.Shape.Find(SymbolSpecies)).Object;
			m_SpeciesGetter = m_PromiseSpecies.Getter;
			Define(PromiseProto, SymbolToStringTag, Flags.Configurable, Value.Of("Promise"));
			m_PromiseThen = Method(PromiseProto, "then", 2, (r, at, n, to) => r.Then(at, n, to));
			Method(PromiseProto, "catch", 1, (r, at, n, to) =>
			{
				return r.InvokeThen(r.Stack[at], Value.Undefined, r.Argument(at, n, 0), to);
			});
			Method(PromiseProto, "finally", 1, (r, at, n, to) =>
			{
				Value f = r.Argument(at, n, 0), self = r.Stack[at], c;

				if (!self.HasProperties)
					return r.FailType("Promise.prototype.finally called on a non-object");

				if (!r.SpeciesOf(self, r.m_Promise, out c))
					return false;

				if (!f.IsFunction)
					return r.InvokeThen(self, f, f, to);

				return r.InvokeThen(self, Value.Of(Finally((JsFunction)f.Object, c, true)), Value.Of(Finally((JsFunction)f.Object, c, false)), to);
			});
			Method(m_Promise, "resolve", 1, (r, at, n, to) => r.Stack[at].HasProperties ? r.PromiseResolve(r.Stack[at], r.Argument(at, n, 0), to) : r.FailType("PromiseResolve called on non-object"));
			Method(m_Promise, "reject", 1, (r, at, n, to) =>
			{
				Capability made;
				return r.NewCapability(r.Stack[at], out made) && r.Settle(ref made, false, r.Argument(at, n, 0)) && r.Return(to, ValueOf(made.Promise));
			});
			Method(m_Promise, "try", 1, (r, at, n, to) =>
			{
				Capability made;
				Value f = r.Argument(at, n, 0);
				int c;

				if (!r.Stack[at].HasProperties)
					return r.FailType("Promise.try called on non-object");

				if (!r.Reserve(Math.Max(1, n), out c))
					return false;

				r.Stack[c].SetEmpty(Tag.Undefined);

				for (int k = 1; k < n; k++)
					r.Stack[c + k].Set(ref r.Stack[at + 1 + k]);

				bool ok = f.IsFunction ? r.Call((JsFunction)f.Object, c, Math.Max(0, n - 1), c) : r.FailType(r.TextOf(f) + " is not a function");

				if (ok)
					return r.PromiseResolve(r.Stack[at], r.Stack[c], to);

				Value error = r.Error;
				return !r.m_Stopped && r.NewCapability(r.Stack[at], out made) && r.Settle(ref made, false, error) && r.Return(to, ValueOf(made.Promise));
			});
			Method(m_Promise, "withResolvers", 0, (r, at, n, to) =>
			{
				Capability made;

				if (!r.NewCapability(r.Stack[at], out made))
					return false;

				if (made.Resolve == null)
					r.MakeFunctions(ref made);

				var o = new PlainObject(r.ObjectShape);
				r.Charge(PlainObject.Bytes);
				r.AddProperty(o, r.NameOf("promise", true), Flags.All, ValueOf(made.Promise));
				r.AddProperty(o, r.NameResolve, Flags.All, Value.Of(made.Resolve));
				r.AddProperty(o, r.NameOf("reject", true), Flags.All, Value.Of(made.Reject));
				return r.Return(to, o);
			});
			Method(m_Promise, "all", 1, (r, at, n, to) => r.Combine(at, n, to, Combination.All));
			Method(m_Promise, "allSettled", 1, (r, at, n, to) => r.Combine(at, n, to, Combination.AllSettled));
			Method(m_Promise, "any", 1, (r, at, n, to) => r.Combine(at, n, to, Combination.Any));
			Method(m_Promise, "race", 1, (r, at, n, to) => r.Combine(at, n, to, Combination.Race));
			Method(Global, "queueMicrotask", 1, (r, at, n, to) =>
			{
				JsFunction f;

				if ((f = r.FunctionArgument(at, n, 0)) == null)
					return false;

				r.AddJob(new Job { Function = f, This = Value.Undefined });
				return r.Return(to, Value.Undefined);
			});
		}

		// A handler of finally: f(), then what came before, after what f gave is settled.
		static JsFunction Finally(JsFunction f, Value c, bool ok)
		{
			return new JsFunction
			{
				Name = "", Length = 1, Data = f, Native = (r, at, n, to) =>
				{
					Value v = r.Argument(at, n, 0);
					int own;

					if (!r.Reserve(1, out own) || !r.CallWith(f, Value.Undefined, 0, default(Value), own) || !r.PromiseResolve(c, r.Stack[own], own))
						return false;

					var pass = new JsFunction
					{
						Name = "", Native = (x, a, m, t) =>
						{
							if (ok)
								return x.Return(t, v);

							x.Error = v;
							return false;
						}
					};
					return r.InvokeThen(r.Stack[own], Value.Of(pass), Value.Undefined, to, 1);
				}
			};
		}
	}
}
