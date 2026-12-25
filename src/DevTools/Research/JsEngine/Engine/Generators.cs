using System;
using System.Collections.Generic;

namespace JsEngine
{
	enum GeneratorState : byte { Start, Suspended, Running, Done }

	// How a function that waits goes on: with a value, with an error, or (generators) as if a return stood there.
	enum ResumeMode { Next, Throw, Return }

	// The frame of a generator or an async function while it waits: a copy of its registers and the place in its code.
	sealed class Generator : Waiting, IHeld
	{
		public JsFunction Function;
		public Value[] Registers;
		public int Count; // of them that are in use
		public int Pc;
		public int Target; // the register that gets what it goes on with; after a yield the next one gets the ResumeMode
		public bool Awaits; // it waits for a promise and not for next()
		public GeneratorState State;
		public bool IsResult; // what it gave is the result object of the iterator of a yield*
		public JsObject Promise; // of an async function
		public Rows<GeneratorRequest> Requests; // of an async generator

		public void Visit(MemoryMeter meter)
		{
			meter.Count(80);
			meter.Add(Function);
			meter.Add(Promise);

			if (Registers != null)
				meter.Add(Registers, Registers.Length);

			if (Requests != null)
				for (int k = Requests.First; k < Requests.Count; k++)
				{
					meter.Count(48);
					meter.Add(Requests.Items[k].Value.Object);
					meter.Add(Requests.Items[k].Promise);
				}
		}
	}

	struct GeneratorRequest
	{
		public ResumeMode Mode;
		public Value Value;
		public JsObject Promise;
	}

	sealed partial class Runtime
	{
		Generator GeneratorIn(FunctionCode code, int bp) { return (Generator)Stack[bp + code.Generator].Object; }

		// The instructions that leave a function which may go on later. What the caller gets is in m_Result.
		bool Suspend(ref Instr i, FunctionCode code, int bp)
		{
			if (i.Op == Op.StartGenerator)
			{
				JsFunction f = m_Frames[m_FrameCount - 1].Function;
				var made = new Generator { Function = f.ForLater(), Requests = code.IsAsync && i.A == 0 ? new Rows<GeneratorRequest>() : null };

				// A module, whose functions are there now.
				if (i.A != 0)
				{
					Charge(100);
					Stack[bp + code.Generator].SetObject(Tag.Literal, made);
					m_Result.SetObject(Tag.Literal, made);
					return Save(made, bp, 0, i.C);
				}

				PropertiesOf(f);
				JsObject proto = ObjectOf(ref f.Slot(f.Shape.Find(NamePrototype)));
				Charge(PlainObject.Bytes + 100);

				if (proto == null)
					proto = code.IsAsync ? AsyncGeneratorProto : GeneratorProto;

				// A function makes all its generators with one shape.
				Shape shape = f.Instance != null && f.Instance.Proto == proto ? f.Instance : f.Instance = NewRoot(proto);
				Stack[bp + code.Generator].SetObject(Tag.Literal, made);
				m_Result = Value.Of(new PlainObject(shape) { Data = made });
				return Save(made, bp, 0, i.C);
			}

			Generator g = GeneratorIn(code, bp);

			switch (i.Op)
			{
				case Op.Yield:
					m_Result = Stack[bp + i.B];
					g.IsResult = i.N != 0 && Stack[bp + i.B + 2].IsUndefined;
					g.Awaits = false;
					break;
				case Op.Await:
					if (!Await(g, Stack[bp + i.B]))
						return false;

					g.Awaits = true;

					m_Result = g.Promise != null ? Value.Of(g.Promise) : Value.Undefined;
					break;
				case Op.GeneratorReturn:
					m_Result = i.A >= 0 ? Stack[bp + i.A] : code.K[~i.A];
					g.State = GeneratorState.Done;
					LetGoOf(g);
					return true;
				default: // AsyncReturn, AsyncFail
					{
						Value v = i.A >= 0 ? Stack[bp + i.A] : code.K[~i.A];
						g.State = GeneratorState.Done;

						if (i.Op == Op.AsyncFail)
							RejectPromise(g.Promise, v);
						else if (!ResolvePromise(g.Promise, v))
							return false;

						m_Result = Value.Of(g.Promise);
						return true;
					}
			}

			return Save(g, bp, i.A, i.C);
		}

		// Array.Copy is five calls and marks all of it for the collector; most registers of a generator have the object that they had at the last yield.
		static void CopyRegisters(Value[] from, int at, Value[] to, int place, int count)
		{
			if (count > 24)
			{
				Array.Copy(from, at, to, place, count);
				return;
			}

			Span<Value> source = from.AsSpan(at, count), target = to.AsSpan(place, count);

			for (int k = 0; k < target.Length; k++)
				target[k].Set(ref source[k]);
		}

		struct SpareRegisters { public Value[] Registers; }
		const int MostSpares = 8, LongestSpare = 32;
		readonly SpareRegisters[] m_Spares = new SpareRegisters[MostSpares]; // of generators and async functions that have ended, for the next ones
		int m_SpareCount;

		Value[] RegistersFor(int count)
		{
			if (count > LongestSpare)
				return new Value[count];

			for (int k = m_SpareCount - 1; k >= 0; k--)
				if (m_Spares[k].Registers.Length >= count)
				{
					Value[] registers = m_Spares[k].Registers;
					m_Spares[k].Registers = m_Spares[--m_SpareCount].Registers;
					m_Spares[m_SpareCount].Registers = null;
					return registers;
				}

			return new Value[count + 3 & ~3];
		}

		// It has ended.
		void LetGoOf(Generator g)
		{
			Value[] registers = g.Registers;
			g.Registers = null;

			if (registers == null || registers.Length > LongestSpare + 3 || m_SpareCount == MostSpares)
				return;

			for (int k = 0; k < registers.Length; k++)
				registers[k].SetEmpty(Tag.Undefined);

			m_Spares[m_SpareCount++].Registers = registers;
		}

		bool Save(Generator g, int bp, int target, int count)
		{
			if (g.Registers == null || g.Registers.Length < count)
			{
				if (!Room(24 + 16L * count))
					return false;

				g.Registers = RegistersFor(count);
			}

			CopyRegisters(Stack, bp, g.Registers, 0, count);

			for (int k = count; k < g.Count; k++)
				g.Registers[k].SetEmpty(Tag.Undefined);

			g.Count = count;
			g.Pc = m_Frames[m_FrameCount - 1].Pc;
			g.Target = target;

			if (g.State == GeneratorState.Running)
				g.State = GeneratorState.Suspended;

			return true;
		}

		// As Enter, for a function whose registers are given: nothing is prepared for it.
		bool EnterAgain(JsFunction f, int at, int pc)
		{
			int end = at + f.Code.FrameSize;

			if (end + 1 > Stack.Length && !Grow(end + 1))
				return false;

			if (end > m_Used)
				m_Used = end;

			if (m_FrameCount == m_Frames.Length)
			{
				if (m_FrameCount >= MaxFrames)
					return Fail("RangeError", "Maximum call stack size exceeded");

				Array.Resize(ref m_Frames, 2 * m_FrameCount);
			}

			if (m_FrameCount > 0)
				m_Frames[m_FrameCount - 1].Pc = m_Pc;

			ref Frame frame = ref m_Frames[m_FrameCount++];

			if (!ReferenceEquals(frame.Function, f))
				frame.Function = f;

			frame.Pc = pc;
			frame.Base = at;
			frame.Result = 0;
			frame.FromHost = true;
			frame.Constructs = false;
			frame.Steps = false;
			return true;
		}

		// ---- a generator in a for-of ----
		//
		// Its frame goes above that of the loop, in the same Runtime.Run: a call of C# for each value would cost more than what most generators do.

		int m_StepsTo = -1; // where the generator goes on that StepsInside put there

		// Whether the iterator in Stack[at] is a generator whose next value the frame above now makes for R(to). pc: behind the ForOf.
		bool StepsInside(int at, int to, int pc)
		{
			if (!Stack[at].IsObject || !Stack[at + 1].IsFunction || !ReferenceEquals(((JsFunction)Stack[at + 1].Object).Native, s_GeneratorNext))
				return false;

			var g = ((PlainObject)Stack[at].Object).Data as Generator;

			if (g == null || g.Requests != null || g.State != GeneratorState.Suspended && g.State != GeneratorState.Start || m_FrameCount >= MaxFrames || --m_Countdown <= 0)
				return false;

			int first = Top();

			if (!EnterAgain(g.Function, first, g.Pc))
				return false;

			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			frame.FromHost = false;
			frame.Steps = true;
			frame.Result = to;
			CopyRegisters(g.Registers, 0, Stack, first, g.Count);

			if (g.State != GeneratorState.Start)
			{
				Stack[first + g.Target].SetEmpty(Tag.Undefined);
				Stack[first + g.Target + 1].SetNumber((int)ResumeMode.Next);
			}

			g.State = GeneratorState.Running;
			m_StepsTo = g.Pc;
			return true;
		}

		// What it gave last goes to the loop, whose frame is the top one again. False: an error.
		bool HasStepped(Generator g, int register)
		{
			ref Frame loop = ref m_Frames[m_FrameCount - 1];
			int pc = loop.Pc, bp = loop.Base, to = bp + register;

			if (g.State == GeneratorState.Done)
			{
				EndSteps(bp, loop.Function.Code, pc);
				loop.Pc = loop.Function.Code.Code[pc - 1].Target; // the variable of the loop keeps its value
				return true;
			}

			if (!g.IsResult)
			{
				Stack[to].Set(ref m_Result);
				return true;
			}

			// From the iterator of a yield*: that gave an object with the value. To read it can run a script.
			FunctionCode code = loop.Function.Code;
			Value last = Stack[to];
			bool done;
			m_Pc = pc;
			Stack[to] = m_Result;

			if (!ReadResult(to, out done, false))
			{
				EndSteps(bp, code, pc);
				m_FailedPc = pc;
				return false;
			}

			if (done)
			{
				Stack[to] = last;
				EndSteps(bp, code, pc);
				m_Frames[m_FrameCount - 1].Pc = code.Code[pc - 1].Target;
			}

			return true;
		}

		int m_FailedPc = -1; // of the loop, when the instruction that ran was one of the generator

		// Nothing has to be closed any more.
		void EndSteps(int bp, FunctionCode code, int pc) { ForgetIterator(bp + code.Code[pc - 1].A); }

		// An error left the generator of a frame that StepsInside made.
		void FailSteps(Generator g)
		{
			ref Frame loop = ref m_Frames[m_FrameCount - 1];
			g.State = GeneratorState.Done;
			LetGoOf(g);
			EndSteps(loop.Base, loop.Function.Code, loop.Pc);
		}

		// Lets g run until it waits again or ends (done). Its value goes to Stack[to].
		bool Resume(Generator g, ResumeMode mode, Value v, int to, out bool done)
		{
			done = false;

			if (g.State == GeneratorState.Running)
				return FailType("Generator is already running");

			if (g.State == GeneratorState.Done || g.State == GeneratorState.Start && mode != ResumeMode.Next)
			{
				g.State = GeneratorState.Done;
				LetGoOf(g);
				done = true;

				if (mode != ResumeMode.Throw)
					return Return(to, mode == ResumeMode.Return ? v : Value.Undefined);

				Error = v;
				return false;
			}

			if (IsTooDeep)
				return Fail("RangeError", "Maximum call stack size exceeded");

			int at = Top(), top = m_NativeTop;

			if (!EnterAgain(g.Function, at, g.Pc))
				return false;

			CopyRegisters(g.Registers, 0, Stack, at, g.Count);

			if (g.State != GeneratorState.Start && mode != ResumeMode.Throw)
			{
				Stack[at + g.Target].Set(ref v);

				if (!g.Awaits)
					Stack[at + g.Target + 1].SetNumber((int)mode);
			}

			g.State = GeneratorState.Running;
			m_NativeDepth++;
			m_NativeTop = 0;
			bool ok;

			if (mode == ResumeMode.Throw)
			{
				Error = v;
				ok = Unwind() && RunInside();
			}
			else
				ok = RunInside();

			m_NativeDepth--;
			m_NativeTop = top;

			if (!ok || g.State == GeneratorState.Running || g.State == GeneratorState.Done)
			{
				g.State = GeneratorState.Done;
				LetGoOf(g);
				done = true;
			}

			return ok && Return(to, m_Result);
		}

		// { value: Stack[to], done } into Stack[to].
		bool IteratorResult(int to, bool done)
		{
			Charge(PlainObject.Bytes);
			var o = new PlainObject(ResultShape);
			o.Make(2);
			o.At(0).Set(ref Stack[to]);
			o.At(1).SetBoolean(done);
			Stack[to].SetObject(Tag.Object, o);
			return true;
		}

		static readonly Native s_GeneratorNext = (r, at, n, to) => r.GeneratorStep(at, n, to, ResumeMode.Next);

		bool GeneratorStep(int at, int count, int to, ResumeMode mode)
		{
			Generator g;
			bool done;

			if (!ThisData(at, "a method of a generator", out g))
				return false;

			if (g.Requests != null)
				return FailType("a method of a generator was called on an async one");

			return Resume(g, mode, Argument(at, count, 0), to, out done) && (!done && g.IsResult || IteratorResult(to, done));
		}

		// ---- async generators ----

		bool AsyncGeneratorStep(int at, int count, int to, ResumeMode mode)
		{
			JsObject promise = NewPromise();
			Generator g = Stack[at].IsObject ? ((PlainObject)Stack[at].Object).Data as Generator : null;
			Value v = Argument(at, count, 0);

			if (g == null || g.Requests == null)
			{
				FailType("a method of an async generator was called on something else");
				RejectPromise(promise, Error);
				return Return(to, promise);
			}

			Charge(48);
			g.Requests.Add(new GeneratorRequest { Mode = mode, Value = v, Promise = promise });
			return (g.State == GeneratorState.Running || g.Awaits || Drain(g)) && Return(to, promise);
		}

		// Answers requests until there is none, or the generator awaits something.
		bool Drain(Generator g)
		{
			while (g.Requests.Count > 0)
			{
				GeneratorRequest one = g.Requests.Items[g.Requests.First];

				if (one.Mode == ResumeMode.Return && (g.State == GeneratorState.Done || g.State == GeneratorState.Start))
				{
					// What return() gets is awaited first.
					g.State = GeneratorState.Done;

					g.Awaits = true; // it can ask for `then`, and that can ask this generator for more

					if (Await(g, one.Value))
						return true;

					g.Awaits = false;

					if (m_Stopped || !Answer(g, false, true, Error))
						return false;

					continue;
				}

				if (!Go(g, one.Mode, one.Value))
					return false;

				if (g.Awaits)
					return true;
			}

			return true;
		}

		// One step of an async generator, and the answer to its request if it did not stop at an await.
		bool Go(Generator g, ResumeMode mode, Value v)
		{
			bool done, held;
			int to, before;
			held = Hold(1, out to, out before);

			if (!held)
				return false;

			bool ok = Resume(g, mode, v, to, out done); // it asks g.Awaits what the instruction waits for
			Value result = ok ? Stack[to] : Error;
			m_NativeTop = before;

			if (!ok && m_Stopped)
				return false;

			if (g.Awaits && !done)
				return true;

			return Answer(g, ok, done, result);
		}

		// False: a limit. Object.prototype can have a getter `then` that asks for more: that waits until this request has its answer.
		bool Answer(Generator g, bool ok, bool done, Value v)
		{
			JsObject promise = g.Requests.Take().Promise;
			g.Awaits = true;

			if (!ok)
				RejectPromise(promise, v);
			else if (!ResolvePromise(promise, Value.Of(ResultOf(v, done))))
				return false;

			g.Awaits = false;
			return true;
		}

		PlainObject ResultOf(Value v, bool done)
		{
			Charge(PlainObject.Bytes);
			var o = new PlainObject(ResultShape);
			o.Make(2);
			o.At(0).Set(ref v);
			o.At(1).SetBoolean(done);
			return o;
		}

		// What a function awaited is there.
		bool GoOn(Generator g, bool ok, Value v)
		{
			if (g.Requests == null)
			{
				// An async function answers its promise itself; false can only be a limit.
				bool done;
				int to, before;

				if (!Hold(1, out to, out before))
					return false;

				bool went = Resume(g, ok ? ResumeMode.Next : ResumeMode.Throw, v, to, out done);
				m_NativeTop = before;
				return went;
			}

			if (g.State == GeneratorState.Done)
			{
				return Answer(g, ok, true, v) && Drain(g);
			}

			return Go(g, ok ? ResumeMode.Next : ResumeMode.Throw, v) && (g.Awaits || Drain(g));
		}

		// ---- yield* ----

		// One step of yield* over the iterator at `state`: the value and mode that came in are at `value` and after it. After it the value is what to yield,
		// or with true at value + 2 the end.
		bool Delegate(int state, int value)
		{
			var mode = (ResumeMode)(int)Stack[value + 1].Number;
			Value received = Stack[value], self = Stack[state];
			Stack[value + 2].SetBoolean(false);

			var inner = self.IsObject ? ((PlainObject)self.Object).Data as Generator : null;

			// A generator in a generator hands on the object that a yield* in it hands on.
			if (inner != null && inner.Requests == null && mode == ResumeMode.Next && Stack[state + 1].IsFunction && ReferenceEquals(((JsFunction)Stack[state + 1].Object).Native, s_GeneratorNext))
			{
				bool done;

				if (!Resume(inner, mode, received, value, out done))
					return false;

				if (done)
					Stack[value + 2].SetBoolean(true);
				else if (inner.IsResult)
					Stack[value + 2].SetEmpty(Tag.Undefined);

				return true;
			}

			if (mode == ResumeMode.Next && received.IsUndefined && Stack[state + 1].IsFunction && ((JsFunction)Stack[state + 1].Object).Native != null || Stack[state + 1].IsNumber && mode == ResumeMode.Next)
			{
				int step = StepIterator(state, value, true);

				if (step == 0)
				{
					// The value of the end is what yield* gives; StepIterator leaves it there.
					Stack[value + 2].SetBoolean(true);
				}

				return step >= 0;
			}

			if (mode != ResumeMode.Next)
			{
				int own, before;

				if (!Hold(1, out own, out before))
					return false;

				bool ok = Stack[state + 1].IsNumber || Get(ref self, mode == ResumeMode.Throw ? NameThrow : NameReturn, own);
				Value method = Stack[state + 1].IsNumber ? Value.Undefined : Stack[own];
				m_NativeTop = before;

				if (!ok)
					return false;

				if (method.IsNullish)
				{
					if (mode == ResumeMode.Return)
					{
						Stack[value + 2].SetBoolean(true);
						return true;
					}

					return CloseIterator(state, false) && FailType("The iterator does not provide a 'throw' method");
				}

				if (!method.IsFunction)
					return FailType(TextOf(method) + " is not a function");

				if (!CallWith((JsFunction)method.Object, self, 1, received, value))
					return false;
			}
			else if (!Stack[state + 1].IsFunction)
				return FailType("The next of the iterator is not a function");
			else if (!CallWith((JsFunction)Stack[state + 1].Object, self, 1, received, value))
				return false;

			if (!Stack[value].HasProperties)
				return FailType("Iterator result " + TextOf(Stack[value]) + " is not an object");

			Value result = Stack[value];

			if (!Get(ref result, NameDone, value + 2))
				return false;

			// Nobody asks for the value of a step that is not the last: the object goes out as it is.
			if (Stack[value + 2].Truthy)
				Stack[value + 2].SetBoolean(true);
			else
				Stack[value + 2].SetEmpty(Tag.Undefined);

			// The end of throw() is the end of yield*, that of return() is a return of this function too.
			if (mode == ResumeMode.Throw)
				Stack[value + 1].SetNumber((int)ResumeMode.Next);

			return Stack[value + 2].IsUndefined || Get(ref result, NameValue, value);
		}

		// The same in an async generator, in two halves, with an await of Stack[value] between them. The iterator is one of OpenAsync.
		// Stack[state + 3] = the end, also when a return() finds no method; then nothing has to be asked any more.
		bool DelegateAsync(int state, int value)
		{
			bool ok = DelegateOnce(state, value);

			if (ok || !Stack[state + 2].IsTrue)
				return ok;

			ForgetIterator(state);
			return AwaitTwice(false, value);
		}

		bool DelegateOnce(int state, int value)
		{
			var mode = (ResumeMode)(int)Stack[value + 1].Number;
			Value received = Stack[value], self = Stack[state], next = Stack[state + 1];
			Stack[state + 3].SetBoolean(false);

			if (mode == ResumeMode.Next && next.IsNumber)
			{
				int step = StepIterator(state, value, true);
				Stack[state + 3].SetBoolean(step == 0);
				return m_AwaitsTwice = step >= 0;
			}

			Value method = next;

			if (mode != ResumeMode.Next)
			{
				int own, before;

				if (!Hold(1, out own, out before))
					return false;

				bool ok = next.IsNumber || Get(ref self, mode == ResumeMode.Throw ? NameThrow : NameReturn, own);
				method = Stack[own];
				m_NativeTop = before;

				if (!ok)
					return false;

				if (method.IsNullish)
				{
					Stack[state + 3].SetBoolean(true);

					if (mode == ResumeMode.Return)
						return true;

					return (Stack[state + 2].IsTrue ? CloseIterator(state, false) : CallReturn(self)) && FailType("The iterator does not provide a 'throw' method");
				}
			}

			if (!method.IsFunction)
				return FailType(TextOf(method) + " is not a function");

			if (!CallWith((JsFunction)method.Object, self, 1, received, value))
				return false;

			if (!Stack[state + 2].IsTrue)
				return true;

			// An iterator that is not async: its value is awaited, and whether it has ended is known now.
			bool done;

			if (!ReadResult(value, out done))
				return false;

			Stack[state + 3].SetBoolean(done);

			if (mode == ResumeMode.Throw)
				Stack[value + 1].SetNumber((int)ResumeMode.Next);

			m_AwaitsTwice = true;
			return true;
		}

		bool DelegatedAsync(int state, int value)
		{
			bool done;

			if (Stack[state + 2].IsTrue || Stack[state + 3].IsTrue)
				return true;

			if (!ReadResult(value, out done))
				return false;

			Stack[state + 3].SetBoolean(done);

			if ((ResumeMode)(int)Stack[value + 1].Number == ResumeMode.Throw)
				Stack[value + 1].SetNumber((int)ResumeMode.Next);

			return true;
		}
	}
}
