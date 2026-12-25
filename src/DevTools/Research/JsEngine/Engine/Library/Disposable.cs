#if !JSENGINE_NO_WEAKREF || JSENGINE_WEB // a tick of a Unity game: LeftOut.cs
#if !JSENGINE_NO_USING // a tick of a Unity game: LeftOut.cs
using System.Collections.Generic;

namespace JsEngine
{
	enum DisposalKind : byte { Sync, Async, AsyncFromSync, Nothing }

	sealed class Disposal
	{
		public Value Value;
		public JsFunction Method; // null for null and undefined
		public DisposalKind Kind;
		public bool TakesValue; // from adopt: Method(Value) and not Value.Method()
	}

	// What `using` has collected in a block, and a DisposableStack: the last one is disposed of first.
	sealed class Disposer : IHeld
	{
		public List<Disposal> Items = new List<Disposal>();
		public bool IsAsync; // an AsyncDisposableStack
		public bool Ended, Awaited, HasToAwait, Failed;
		public Value Error;

		public void Visit(MemoryMeter meter)
		{
			meter.Count(100 + 56L * Items.Count);
			meter.Add(Error.Object);

			foreach (Disposal d in Items)
			{
				meter.Add(d.Value.Object);
				meter.Add(d.Method);
			}
		}
	}

	sealed partial class Runtime
	{
		public static bool HasUsing { get { return true; } }
		Shape m_DisposerShape;

		// Remembers how to dispose of v; undefined and null need nothing.
		bool AddDisposal(Disposer d, Value v, bool isAsync)
		{
			var one = new Disposal { Value = v, Kind = v.IsNullish ? DisposalKind.Nothing : isAsync ? DisposalKind.Async : DisposalKind.Sync };
			int own, before;

			if (v.IsNullish && !isAsync)
				return true;

			if (!v.IsNullish)
			{
				if (!v.HasProperties)
					return FailType(TextOf(v) + " is not an object");

				if (!Hold(1, out own, out before))
					return false;

				bool ok = !isAsync || Get(ref v, SymbolAsyncDispose, own);

				if (ok && (!isAsync || Stack[own].IsNullish))
				{
					one.Kind = isAsync ? DisposalKind.AsyncFromSync : DisposalKind.Sync;
					ok = Get(ref v, SymbolDispose, own);
				}

				Value method = Stack[own];
				m_NativeTop = before;

				if (!ok)
					return false;

				if (!method.IsFunction)
					return FailType(method.IsNullish ? "The value has no [Symbol." + (isAsync ? "asyncDispose" : "dispose") + "] method" : TextOf(method) + " is not a function");

				one.Method = (JsFunction)method.Object;
			}

			Charge(56);
			d.Items.Add(one);
			return true;
		}

		void AddError(Disposer d, Value error)
		{
			if (d.Failed)
			{
				Value old = d.Error;
				JsObject both = MakeError(m_ErrorProtos["SuppressedError"], null);
				Define(both, NameOf("error", true), Flags.Writable | Flags.Configurable, error);
				Define(both, NameOf("suppressed", true), Flags.Writable | Flags.Configurable, old);
				error = Value.Of(both);
			}

			d.Failed = true;
			d.Error = error;
		}

		// Disposes until there is something to await, which is in Stack[to] then, or until the end. False: a limit.
		bool Dispose(Disposer d, int to, out bool waits)
		{
			waits = false;

			while (d.Items.Count > 0)
			{
				Disposal one = d.Items[d.Items.Count - 1];

				if (!Work(16))
					return false;

				if (one.Kind == DisposalKind.Sync && d.HasToAwait && !d.Awaited)
				{
					d.HasToAwait = false;
					Stack[to].SetEmpty(Tag.Undefined);
					return waits = true;
				}

				d.Items.RemoveAt(d.Items.Count - 1);

				if (one.Method == null)
				{
					d.HasToAwait |= one.Kind != DisposalKind.Sync;
					continue;
				}

				int own, before;

				if (!Hold(2, out own, out before))
					return false;

				if (one.TakesValue)
					Stack[own + 1].Set(ref one.Value);
				else
					Stack[own].Set(ref one.Value);

				bool ok = Call(one.Method, own, one.TakesValue ? 1 : 0, own);
				Value result = Stack[own];
				m_NativeTop = before;

				if (!ok && m_Stopped)
					return false;

				if (!ok && one.Kind != DisposalKind.AsyncFromSync)
				{
					AddError(d, Error);
					continue;
				}

				if (one.Kind == DisposalKind.Sync)
					continue;

				d.Awaited = true;

				if (!ok)
				{
					JsObject failed = NewPromise();
					RejectPromise(failed, Error);
					result = Value.Of(failed);
				}

				Stack[to] = one.Kind == DisposalKind.AsyncFromSync && ok ? Value.Undefined : result;
				return waits = true;
			}

			if (!d.HasToAwait || d.Awaited)
				return true;

			d.Awaited = true;
			Stack[to].SetEmpty(Tag.Undefined);
			return waits = true;
		}

		// The end of a block with `using`. R(a) is its Disposer, R(a + 1) whether R(waits) is to be awaited; R(kind) and R(kind + 1) are those of a finally.
		bool EndUsing(int a, int kind, int waits)
		{
			var d = (Disposer)((PlainObject)Stack[a].Object).Data;
			bool more;

			if (!d.Ended)
			{
				d.Ended = true;

				if (Stack[kind].Number == Compiler.EnteredByError)
					AddError(d, Stack[kind + 1]);
			}

			if (!Dispose(d, waits, out more))
				return false;

			Stack[a + 1].SetBoolean(more);

			if (more || !d.Failed)
				return true;

			Error = d.Error;
			m_IsNew = false;
			return false;
		}

		void DisposeAsync(Disposer d, JsObject promise)
		{
			JsObject waits = null;

			// One whose promise is none that can be awaited is an error, and the next one comes.
			while (waits == null)
			{
				int own, before;
				bool more = false, ok = Hold(1, out own, out before) && Dispose(d, own, out more);

				if (!ok)
					return;

				Value v = Stack[own];
				m_NativeTop = before;

				if (!more)
				{
					if (d.Failed)
						RejectPromise(promise, d.Error);
					else
						FulfillPromise(promise, Value.Undefined);

					return;
				}

				if (!AsPromise(v, out waits))
				{
					if (m_Stopped)
						return;

					AddError(d, Error);
					waits = null;
				}
			}

			React((PromiseData)waits.Data, new Reaction
			{
				OnFulfilled = new JsFunction { Name = "", Data = promise, Native = (r, at, n, to) => { r.DisposeAsync(d, promise); return !r.m_Stopped && r.Return(to, Value.Undefined); } },
				OnRejected = new JsFunction { Name = "", Data = promise, Native = (r, at, n, to) => { r.AddError(d, r.Argument(at, n, 0)); r.DisposeAsync(d, promise); return !r.m_Stopped && r.Return(to, Value.Undefined); } },
			});
		}

		void SetupDisposable()
		{
			m_DisposerShape = new Shape(ObjectProto);
			JsObject error = new PlainObject(NewRoot(m_ErrorProtos["Error"])) { IsProto = true };
			m_ErrorProtos["SuppressedError"] = error;
			JsFunction constructor = Constructor("SuppressedError", 3, error, (r, at, n, to) =>
			{
				string message = null;

				if (n > 2 && !r.Stack[at + 3].IsUndefined && (message = r.ToText(ref r.Stack[at + 3])) == null)
					return false;

				JsObject made = r.MakeError(r.m_ErrorProtos["SuppressedError"], message);
				r.Define(made, r.NameOf("error", true), Flags.Writable | Flags.Configurable, r.Argument(at, n, 0));
				r.Define(made, r.NameOf("suppressed", true), Flags.Writable | Flags.Configurable, r.Argument(at, n, 1));
				return r.Return(to, made);
			});
			SetPrototype(constructor, (JsFunction)Global.Slot(Global.Shape.Find(NameOf("Error", true))).Object);
			Define(error, NameName, Flags.Writable | Flags.Configurable, Value.Of("SuppressedError"));
			Define(error, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));

			SetupStack("DisposableStack", false);
			SetupStack("AsyncDisposableStack", true);
			JsObject iterators = ArrayIteratorProto.Shape.Proto;
			Method(iterators, SymbolDispose, "[Symbol.dispose]", 0, (r, at, n, to) =>
			{
				int c;

				if (!r.Reserve(1, out c) || !r.Get(ref r.Stack[at], r.NameReturn, c))
					return false;

				Value method = r.Stack[c];

				if (method.IsNullish)
					return r.Return(to, Value.Undefined);

				if (!method.IsFunction)
					return r.FailType(r.TextOf(method) + " is not a function");

				r.Stack[c].Set(ref r.Stack[at]);
				return r.Call((JsFunction)method.Object, c, 0, c) && r.Return(to, Value.Undefined);
			}, Flags.Writable | Flags.Configurable);
			Method(AsyncIteratorProto, SymbolAsyncDispose, "[Symbol.asyncDispose]", 0, (r, at, n, to) =>
			{
				int c;
				JsObject promise = r.NewPromise(), waits = null;
				bool ok = r.Reserve(1, out c) && r.Get(ref r.Stack[at], r.NameReturn, c);
				Value method = ok ? r.Stack[c] : Value.Undefined;

				if (ok && !method.IsNullish)
				{
					ok = method.IsFunction || r.FailType(r.TextOf(method) + " is not a function");
					r.Stack[c].Set(ref r.Stack[at]);
					ok = ok && r.Call((JsFunction)method.Object, c, 0, c) && r.AsPromise(r.Stack[c], out waits);
				}

				if (r.m_Stopped)
					return false;

				if (!ok)
					r.RejectPromise(promise, r.Error);
				else if (waits == null)
					r.FulfillPromise(promise, Value.Undefined);
				else
					r.React((PromiseData)waits.Data, new Reaction
					{
						OnFulfilled = new JsFunction { Name = "", Native = (r2, at2, n2, to2) => r2.Return(to2, Value.Undefined) },
						Target = new Capability { Promise = promise },
					});

				return r.Return(to, promise);
			}, Flags.Writable | Flags.Configurable);
		}

		void SetupStack(string name, bool isAsync)
		{
			JsObject proto = NewProto();
			var shape = new Shape(proto);
			Constructor(name, 0, proto, (r, at, n, to) =>
			{
				if (r.NewTarget == null)
					return r.FailType("Constructor " + name + " requires 'new'");

				r.Charge(PlainObject.Bytes + 100);
				return r.Return(to, new PlainObject(shape) { Data = new Disposer { IsAsync = isAsync } });
			});
			string end = isAsync ? "disposeAsync" : "dispose";

			Method(proto, "use", 1, (r, at, n, to) =>
			{
				Disposer d;
				return r.OpenDisposer(at, isAsync, out d) && r.AddDisposal(d, r.Argument(at, n, 0), isAsync) && r.Return(to, r.Argument(at, n, 0));
			});
			Method(proto, "adopt", 2, (r, at, n, to) => r.AddCall(at, n, isAsync, true) && r.Return(to, r.Argument(at, n, 0)));
			Method(proto, "defer", 1, (r, at, n, to) => r.AddCall(at, n, isAsync, false) && r.Return(to, Value.Undefined));
			Method(proto, "move", 0, (r, at, n, to) =>
			{
				Disposer d;

				if (!r.OpenDisposer(at, isAsync, out d))
					return false;

				r.Charge(PlainObject.Bytes + 100);
				var moved = new Disposer { IsAsync = isAsync, Items = d.Items };
				d.Items = new List<Disposal>();
				d.Ended = true;
				return r.Return(to, new PlainObject(shape) { Data = moved });
			});
			JsFunction dispose = Method(proto, end, 0, (r, at, n, to) =>
			{
				Disposer d = r.Stack[at].IsObject ? ((PlainObject)r.Stack[at].Object).Data as Disposer : null;
				bool wrong = d == null || d.IsAsync != isAsync;

				if (wrong)
					r.FailType(name + ".prototype." + end + " was called on something else");

				if (isAsync)
				{
					JsObject promise = r.NewPromise();

					if (wrong)
						r.RejectPromise(promise, r.Error);
					else if (d.Ended)
						r.FulfillPromise(promise, Value.Undefined);
					else
					{
						d.Ended = true;
						r.DisposeAsync(d, promise);
					}

					return !r.m_Stopped && r.Return(to, promise);
				}

				if (wrong)
					return false;

				bool more;
				int own;
				d.Ended = true;

				if (!r.Reserve(1, out own) || !r.Dispose(d, own, out more))
					return false;

				if (!d.Failed)
					return r.Return(to, Value.Undefined);

				r.Error = d.Error;
				d.Failed = false;
				r.m_IsNew = false;
				return false;
			});
			Define(proto, isAsync ? SymbolAsyncDispose : SymbolDispose, Flags.Writable | Flags.Configurable, Value.Of(dispose));
			Getter(proto, "disposed", (r, at, n, to) =>
			{
				Disposer d;

				if (!r.ThisData(at, name + ".prototype.disposed", out d) || d.IsAsync != isAsync && !r.FailType(name + ".prototype.disposed was called on something else"))
					return false;

				r.Stack[to].SetBoolean(d.Ended);
				return true;
			});
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(name));
		}

		bool OpenDisposer(int at, bool isAsync, out Disposer d)
		{
			if (!ThisData(at, "a method of DisposableStack", out d))
				return false;

			if (d.IsAsync != isAsync)
				return FailType("a method of DisposableStack was called on something else");

			return !d.Ended || Fail("ReferenceError", "The stack is already disposed");
		}

		// adopt(value, f) and defer(f).
		bool AddCall(int at, int n, bool isAsync, bool withValue)
		{
			Disposer d;
			JsFunction f;

			if (!OpenDisposer(at, isAsync, out d) || (f = FunctionArgument(at, n, withValue ? 1 : 0)) == null)
				return false;

			Charge(56);
			d.Items.Add(new Disposal { Value = withValue ? Argument(at, n, 0) : Value.Undefined, Method = f, Kind = isAsync ? DisposalKind.Async : DisposalKind.Sync, TakesValue = withValue });
			return true;
		}
	}
}
#endif
#else // left out
namespace JsEngine
{
	sealed class Disposer { }

	sealed partial class Runtime
	{
		public static bool HasUsing { get { return false; } }
		readonly Shape m_DisposerShape = null;
		bool AddDisposal(Disposer d, Value v, bool isAsync) { throw LeftOut.InFile("using", LeftOut.WeakRef); }
		void AddError(Disposer d, Value error) { throw LeftOut.InFile("using", LeftOut.WeakRef); }
		bool EndUsing(int a, int kind, int waits) { throw LeftOut.InFile("using", LeftOut.WeakRef); }
		void SetupDisposable() { }
	}
}
#endif
