using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace JsEngine
{
	// One engine: its library, its stack, its limits. Nothing in it is static, so that several can live beside each other.
	//
	// An error of a script is a state: Error has the value, the method that found it returns false, and the loop goes on at the handler of the innermost try or
	// leaves. A .NET exception is thrown only to C# code outside (Evaluate, CallFunction).
	sealed partial class Runtime
	{
		struct Frame
		{
			public JsFunction Function;
			public JsFunction NewTarget; // if Constructs
			// Open: the end of the list that Spread left for the call after it. All that a function needs to go on is here and in its registers.
			// Extra: how many arguments are under the frame, if RestOnStack; with ArgumentsStay how many there are: under the frame if that is more than the parameters.
			public int Pc, Base, Result, Open, Extra;
			public bool FromHost, Constructs;
			public bool Steps; // a generator that a for-of of the frame below lets go on
		}

		const int MaxFrames = 20000, MaxStack = 4000000, MaxNativeDepth = 200;

		public Value[] Stack = new Value[1024];
		readonly Value[] m_NoItems = JsObject.None; // no check for the start of a class
		Frame[] m_Frames = new Frame[64];
		int m_FrameCount;
		int m_Pc; // behind the instruction of the top frame that called something here; one of another frame is in it
		int m_Used; // how far registers were used, to let go of objects
		internal int m_NativeTop; // while a library function runs: the end of its arguments
		int m_NativeDepth;
#pragma warning disable 0169, 0649 // a finished game has no debugger and no profiler
		DebugHook m_Debugger;
		Watcher m_Watcher; // the debugger, the profiler, or null
		public HeapRecorder HeapRecorder { get; set; } // or null
		long m_StoppedTime; // in the debugger: no time of a script
#pragma warning restore 0169, 0649
		Check m_Check;

		// Who looks after the limits: the loop at a jump back or before it calls a function of a script; the loop after a function of C#; or something else, and then m_Pc can be an old one.
		enum Check : byte { Elsewhere, InLoop, AfterCSharp }
		Value m_Result;

		// What was thrown, after something returned false.
		public Value Error;
		// The error is a limit of the host: no try catches it.
		bool m_Stopped;
		string m_StoppedBy = "Error", m_StoppedWith = "the time limit is over";
		bool m_IsNew; // nobody has noted yet where it happened

		// Raised when an object that is a prototype gets or loses a name, a name's flags change there, or an object becomes a prototype or gets another one
		// itself. Every method that does one of these is in Properties.cs and ends in Changed.
		public int Epoch;

		// new.target in a constructor of the library, else null.
		public JsFunction NewTarget;

		// ---- limits ----

		const int Turn = 1 << 14;
		// Counted down by each jump back, each call, and Work. Memory that runs out sets it to 0, so that one test serves all limits.
		int m_Countdown = Turn;
		long m_MemoryLeft = long.MaxValue;
		long m_MemoryLimit = long.MaxValue;
		long m_Deadline = long.MaxValue;

		// In bytes, as Bytes of the objects count them.
		public long MemoryLimit { get { return m_MemoryLimit; } set { m_MemoryLeft = m_MemoryLimit = value; m_Names.MostStrong = (int)Math.Max(256, Math.Min(16384, value >> 10)); } }

		// The time for one call from C#, 0 for none.
		public int TimeLimitMs;

		// Texts that only a library function holds, in an array of C#, while it calls scripts. It puts back what was here before when it ends.
		long m_HeldBytes;

		bool HoldText(string text)
		{
			m_HeldBytes += 24 + 2L * text.Length;
			return Room(0);
		}

		// An allocation of a few bytes. The check waits for the next jump back or call.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Charge(int bytes)
		{
			if ((m_MemoryLeft -= bytes) < 0)
				m_Countdown = 0;
		}

		// Before an allocation whose size the script chooses.
		public bool Room(long bytes)
		{
			// To fill it takes time, also for a host without a limit for memory. The next jump back or call asks.
			m_Countdown -= (int)Math.Min(bytes >> 6, 1 << 20);

			return (m_MemoryLeft -= bytes) >= 0 || NoRoom(bytes);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		bool NoRoom(long bytes)
		{
			if (m_Watcher != null)
			{
				m_Watcher.GiveBack();

				if (m_MemoryLeft >= 0)
					return true;
			}

			// What the walk finds is without the new one.
			return Interrupt() && ((m_MemoryLeft -= bytes) >= 0 || Stop("RangeError", "out of memory"));
		}

		// A library function or a regular expression has done as much work as so many instructions.
		public bool Work(int units)
		{
			return (m_Countdown -= units) > 0 || Interrupt();
		}

		// The same for what cannot stop itself: the next jump back or call asks.
		public void CountOnly(int units) { m_Countdown -= units; }

		// While Engine.Tick calls a timer and then what promises have waiting: when the time for both is over. Without a limit, and at other times, the largest number.
		public long TaskDeadline = long.MaxValue;

		// For another thread: the script that runs ends at its next check, as one whose time is over, and so does each after it.
		public void EndSoon()
		{
			Volatile.Write(ref TaskDeadline, 0);
			Volatile.Write(ref m_Deadline, 0);
		}

		public long NewDeadline { get { return TimeLimitMs > 0 ? Stopwatch.GetTimestamp() + TimeLimitMs * Stopwatch.Frequency / 1000 : long.MaxValue; } }

		// The next one of the prototypes. There can be a million, so each is a step.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal JsObject Above(JsObject o)
		{
			m_Countdown--;
			return o.Shape.Proto;
		}

		// The time for what C# asks for begins now, if it does not ask from inside a script.
		public void StartClock()
		{
			if (m_NativeDepth > 0)
				return;

			m_Stopped = false;
			m_Deadline = Math.Min(NewDeadline, TaskDeadline);
		}

		// For the loop, which knows the place better than m_Pc.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool Interrupt(int pc, Check check = Check.InLoop)
		{
			m_Pc = pc;
			m_Check = check;
			bool ok = Interrupt();
			m_Check = Check.Elsewhere;
			return ok;
		}

		// Without arguments, for Run, which has noted the place in m_Pc: one more there takes a register from the whole loop, 5% of the time of the smallest ones as IL2CPP code.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool InterruptInLoop() { return Interrupt(m_Pc); }

		[MethodImpl(MethodImplOptions.NoInlining)]
		bool InterruptAfterCSharp() { return Interrupt(m_Pc, Check.AfterCSharp); }

		// True: go on.
		bool Interrupt()
		{
			m_Countdown = Turn;

			if (m_Check == Check.InLoop)
			{
				ref Frame frame = ref m_Frames[m_FrameCount - 1];
				LetGo(Math.Max(frame.Base + frame.Function.Code.FrameSize + 1, frame.Open));

				m_Result.SetEmpty(Tag.Undefined);

				if (m_Outgrown != null)
					EmptyOutgrown();
			}

			// A function of C# caught the error of a limit. The script ends all the same.
			if (m_Stopped)
				return Stop(m_StoppedBy, m_StoppedWith);

			if (m_Watcher != null)
				m_Watcher.Look(false);

			if (m_MemoryLeft < 0)
			{
				long held;
				ForgetFrames();

				if (!new MemoryMeter().Measure(this, m_Deadline, out held))
					return Stop("Error", "the time limit is over");

				m_MemoryLeft = m_MemoryLimit - held;

				// Much of it can be for names that are gone: only the collector says which.
				if (m_MemoryLeft < m_MemoryLimit / 16 && m_Names.OldBytes > m_MemoryLimit / 8)
				{
					GC.Collect();
					m_Names.Shrink();

					if (!new MemoryMeter().Measure(this, m_Deadline, out held))
						return Stop("Error", "the time limit is over");

					m_MemoryLeft = m_MemoryLimit - held;
				}

				if (m_MemoryLeft < m_MemoryLimit / 16)
					return Stop("RangeError", "out of memory");
			}

			if (m_Deadline != long.MaxValue && Stopwatch.GetTimestamp() > m_Deadline)
				return Stop("Error", "the time limit is over");

			return true;
		}

		// The places above the last frame still have the functions that ran there. The memory limit does not count them, and the collector cannot take them.
		void ForgetFrames() { Array.Clear(m_Frames, m_FrameCount, m_Frames.Length - m_FrameCount); }

		bool Stop(string kind, string message)
		{
			Fail(kind, message);
			m_Stopped = true;
			m_StoppedBy = kind;
			m_StoppedWith = message;
			m_Countdown = 0; // whoever goes on in spite of it is asked at once
			return false;
		}

		// ---- errors ----

		// Error = new kind(message). Returns false, for `return Fail(..)`.
		public bool Fail(string kind, string message)
		{
			CountOnly(message.Length >> 4); // it can have a text of the script in it, of any length
			JsObject error = MakeError(ErrorProto(kind), message);
			((Trace)error.Data).IsOpen = m_NativeTop == 0;
			Error = Value.Of(Tag.Object, error);
			m_IsNew = true;
			return false;
		}

		// What code that is not strict passes over in silence.
		bool Refuse(string message)
		{
			return m_NativeTop == 0 && m_FrameCount > 0 && !m_Frames[m_FrameCount - 1].Function.Code.IsStrictAt(m_Pc) || FailType(message);
		}

		public bool FailType(string message) { return Fail("TypeError", message); }

		// ---- calls ----

		bool Grow(int size)
		{
			if (size > MaxStack)
				return Fail("RangeError", "Maximum call stack size exceeded");

			int length = Math.Max(size, 2 * Stack.Length);

			if (!Room(16L * (length - Stack.Length)))
				return false;

			Outgrow(Stack);
			Array.Resize(ref Stack, length);
			return true;
		}

		// Arrays that were Stack or m_Frames until they were too small. A function of C# below can still have a reference into one, and read what it had then. But IL2CPP's
		// collector takes any old word in the frame of a function for a reference: it kept all that such an array had, which can be a whole level, as long as the outermost
		// function runs. So they are emptied where nobody can read them any more. Weakly, since most are gone long before.
		List<WeakReference> m_Outgrown;
		int m_EmptyFrom; // the registers from here on are emptied in all of them

		void Outgrow(Array array)
		{
			(m_Outgrown = m_Outgrown ?? new List<WeakReference>()).Add(new WeakReference(array));
			m_EmptyFrom = int.MaxValue;
		}

		// The registers from top on and the frames of calls that are over still have their objects.
		void LetGo(int top)
		{
			if (top <= m_Used)
				Array.Clear(Stack, top, Math.Min(m_Used + 1, Stack.Length) - top);

			m_Used = Math.Min(m_Used, top);

			for (int k = m_FrameCount; k < m_Frames.Length && m_Frames[k].Function != null; k++)
				m_Frames[k] = default(Frame);
		}

		// Between two instructions of the loop, whose calls of C# are over: from its lowest frame on. Those of C# below can only have references to registers before it.
		void EmptyOutgrown()
		{
			int k = m_FrameCount - 1;

			while (k > 0 && !m_Frames[k].FromHost)
				k--;

			if (m_NativeDepth == 1)
				EmptyOutgrown(0, 0);
			else if (m_Frames[k].Base < m_EmptyFrom)
				EmptyOutgrown(m_Frames[k].Base, k);
		}

		// 0, 0: only when no function of C# is below but the outermost.
		void EmptyOutgrown(int register, int frame)
		{
			foreach (WeakReference one in m_Outgrown)
			{
				var array = (Array)one.Target;
				int from = array is Frame[] ? frame : register;

				if (array != null && from < array.Length)
					Array.Clear(array, from, array.Length - from);
			}

			m_EmptyFrom = register;

			if (register == 0)
				m_Outgrown = null;
		}

		// The first register that nobody uses, for a call that the engine or a library function makes.
		int Top()
		{
			if (m_NativeTop > 0 || m_FrameCount == 0)
				return m_NativeTop;

			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			return frame.Base + frame.Function.Code.FrameSize + 1;
		}

		// 200 calls from C# into a script take 0.3 to 0.5 MB of optimized code, but more than 1 MB of what .NET runs first and of a debug build: so .NET is asked
		// whether 128 KB are left. IL2CPP and Mono always say yes; IL2CPP has optimized code.
		bool IsTooDeep { get { return m_NativeDepth >= MaxNativeDepth || m_NativeDepth >= 16 && !RuntimeHelpers.TryEnsureSufficientExecutionStack(); } }

		// Calls f from C#: this and count arguments are at Stack[at], the result goes to Stack[to].
		// Of so many arguments that the library has for a function, those that it can see: (item, index, array) => .. is rare, item => .. is not.
		static int Seen(JsFunction f, int count)
		{
			return f.Code == null || f.Code.PlainCount < 0 || f.Code.PlainCount > count ? count : f.Code.PlainCount;
		}

		public bool Call(JsFunction f, int at, int count, int to)
		{
			if (IsTooDeep)
				return Fail("RangeError", "Maximum call stack size exceeded");

			int top = m_NativeTop;
			bool ok;
			FunctionCode code = f.Code;
			m_NativeDepth++;

			// The function for each item of an array, for one: Enter and RunInside without what it does not need.
			if (code != null && code.PlainCount >= 0 && !f.IsClass && m_FrameCount > 0 && m_FrameCount < m_Frames.Length)
			{
				int end = at + code.FrameSize;

				if (end < Stack.Length)
				{
					if (end > m_Used)
						m_Used = end;

					for (int k = count; k < code.PlainCount; k++)
						Stack[at + 1 + k].SetEmpty(Tag.Undefined);

					m_Frames[m_FrameCount - 1].Pc = m_Pc;
					ref Frame frame = ref m_Frames[m_FrameCount++];

					if (!ReferenceEquals(frame.Function, f))
						frame.Function = f;

					frame.Pc = 0;
					frame.Base = at;
					frame.Result = 0;
					frame.FromHost = true;
					frame.Constructs = false;
					frame.Steps = false;
					m_NativeTop = 0;
					ok = Run();
					m_Pc = m_Frames[m_FrameCount - 1].Pc;

					if (ok)
						Stack[to].Set(ref m_Result);

					m_NativeDepth--;
					m_NativeTop = top;
					return ok;
				}
			}

			if (at + 1 + count > m_Used)
				m_Used = at + 1 + count;

			if (f.Native != null)
			{
				m_NativeTop = at + 1 + count;
				NewTarget = null;
				ok = f.Native(this, at, count, to);
			}
			else
			{
				m_NativeTop = 0;
				ok = f.IsClass ? FailClass(f) : Enter(f, at, count, 0, true, false) && RunInside();

				if (ok)
					Stack[to].Set(ref m_Result);
			}

			m_NativeDepth--;
			m_NativeTop = top;
			return ok;
		}

		// For a getter, a setter, valueOf: up to one argument.
		internal bool CallWith(JsFunction f, Value self, int count, Value argument, int to)
		{
			int at = Top();

			if (at + 3 > Stack.Length && !Grow(at + 3))
				return false;

			Stack[at].Set(ref self);

			if (count > 0)
				Stack[at + 1].Set(ref argument);

			return Call(f, at, count, to);
		}

		// new f(..) from a library function: count arguments from Stack[at + 1] on.
		public bool Construct(JsFunction f, int at, int count, int to)
		{
			return f.IsConstructor ? Construct(f, at, count, f, to) : FailType(f.Name + " is not a constructor");
		}

		// For C# code outside: an error that no try caught is a JsError.
		public Value CallFunction(JsFunction f, Value self, params Value[] arguments)
		{
			Entry entry = Open();
			int at = entry.At;
			bool ok = HasRoom(at + arguments.Length + 2);

			if (ok)
			{
				Stack[at].Set(ref self);

				for (int k = 0; k < arguments.Length; k++)
					Stack[at + 1 + k].Set(ref arguments[k]);

				ok = Call(f, at, arguments.Length, at);
			}

			Value result = ok ? Stack[at] : Error;
			Close(ref entry);

			if (!ok)
				throw ErrorFor(result);

			return result;
		}

		// A frame for f, whose this is at `at` and whose arguments follow.
		bool Enter(JsFunction f, int at, int count, int result, bool fromHost, bool constructs)
		{
			FunctionCode code = f.Code;
			int end = at + (code.FrameSize > count + 1 ? code.FrameSize : count + 1);

			if (end + 1 > Stack.Length)
			{
				// Its first call. Until then it says that it needs more registers than there can be, so the calls of the others ask nothing.
				if (code.Late != null)
					return CompileLate(code) && Enter(f, at, count, result, fromHost, constructs);

				if (!Grow(end + 1))
					return false;
			}

			if (end > m_Used)
				m_Used = end;

			if (m_FrameCount == m_Frames.Length)
			{
				if (m_FrameCount >= MaxFrames)
					return Fail("RangeError", "Maximum call stack size exceeded");

				Outgrow(m_Frames);
				Array.Resize(ref m_Frames, 2 * m_FrameCount);
			}

			for (int k = count; k < code.Parameters; k++)
				Stack[at + 1 + k].SetEmpty(Tag.Undefined);

			if (!code.IsPlain && !Prepare(f, ref at, count))
				return false;

			if (fromHost && m_FrameCount > 0)
				m_Frames[m_FrameCount - 1].Pc = m_Pc;

			ref Frame frame = ref m_Frames[m_FrameCount++];

			if (!ReferenceEquals(frame.Function, f))
				frame.Function = f;

			frame.Pc = 0;
			frame.Base = at;
			frame.Result = result;
			frame.FromHost = fromHost;
			frame.Constructs = constructs;
			frame.Steps = false;
			return true;
		}

		// Most calls: all parameters, no more, and nothing to prepare.
		bool EnterPlain(JsFunction f, FunctionCode code, int at, int count, int result)
		{
			int end = at + code.FrameSize, k = m_FrameCount;
			Frame[] frames = m_Frames;

			if (count != code.PlainCount || k >= frames.Length || end >= Stack.Length)
				return Enter(f, at, count, result, false, false);

			if (end > m_Used)
				m_Used = end;

			m_FrameCount = k + 1;
			ref Frame frame = ref frames[k];

			if (!ReferenceEquals(frame.Function, f))
				frame.Function = f;

			frame.Pc = 0;
			frame.Base = at;
			frame.Result = result;
			frame.FromHost = false;
			frame.Constructs = false;
			frame.Steps = false;
			return true;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		bool FailClass(JsFunction f) { return FailType("Class constructor " + f.Name + " cannot be invoked without 'new'"); }

		// Not in the loop: every local variable and call there is paid by all instructions.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool CallLibrary(JsFunction f, JsFunction target, int at, int count, int to)
		{
			m_NativeTop = at + 1 + count;

			if (!ReferenceEquals(NewTarget, target))
				NewTarget = target;

			bool ok = f.Native(this, at, count, to);
			m_NativeTop = 0;
			return ok;
		}

		// Where the arguments of the top frame are, with ArgumentsStay.
		int ArgumentsAt(out int first)
		{
			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			first = frame.Extra > frame.Function.Code.Parameters ? frame.Base - frame.Extra : frame.Base + 1;
			return frame.Extra;
		}

		// f.call(x, ..) and f.apply(x, list), with f.call in R(a): whether the call can be one of f. That is in the next register, x as its this behind it, and the list goes there.
		int CallDirectly(ref Instr i, int a)
		{
			ref Value method = ref Stack[a], f = ref Stack[a + 1];

			if (!f.IsFunction || !ReferenceEquals(method.Object, i.N == 2 ? m_Call : m_Apply))
				return 0;

			if (i.N == 2)
				return 2;

			JsArray list = null;
			int from = 0, count = 0;

			if (i.N == 3)
				count = ArgumentsAt(out from);
			else if (Stack[a + 3].IsArray)
			{
				list = (JsArray)Stack[a + 3].Object;
				count = list.Length;

				if (list.Odd != null || m_HasOdd)
					return 0;
			}
			else if (!Stack[a + 3].IsNullish)
				return 0;

			int end = a + 3 + count;

			if (count > 256 || end + 1 > Stack.Length)
				return 0;

			for (int k = 0; list != null && k < count; k++)
				if (list.Items[k].IsHole)
					return 0;

			for (int k = 0; k < count; k++)
				Stack[a + 3 + k].Set(ref (list != null ? ref list.Items[k] : ref Stack[from + k]));

			if (end > m_Used)
				m_Used = end;

			m_Frames[m_FrameCount - 1].Open = end;
			return i.N == 3 ? 3 : 2;
		}

		// CallRegister and its like.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool CallKnown(ref Instr i, FunctionCode function, int bp, int pc)
		{
			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			int a = bp + i.A, count = i.N >= 0 ? i.N : frame.Open - a - 2;
			ref Value callee = ref (i.Op == Op.CallUp ? ref frame.Function.Cells[i.C].Value : ref i.Op == Op.CallValue ? ref frame.Function.Values[i.C]
				: ref i.Op == Op.CallCell ? ref ((Cell)Stack[bp + i.C].Object).Value : ref Stack[bp + i.C]);
			m_Pc = pc;
			frame.Pc = pc;
			Stack[a + 1].SetEmpty(Tag.Undefined);

			if (callee.IsFunction)
			{
				var f = (JsFunction)callee.Object;

				if (f.Code != null && !f.IsClass)
					return (--m_Countdown > 0 || Interrupt(pc)) && EnterPlain(f, f.Code, a + 1, count, i.B);

				if (f.IsClass)
					return FailClass(f);

				Stack[a].Set(ref callee); // where the place of an error looks for it
				return CallLibrary(f, null, a + 1, count, bp + i.B) && (--m_Countdown > 0 || Interrupt(pc, Check.AfterCSharp));
			}

			return NotAFunction(function, pc - 1, ref callee, "a function");
		}

		// What a function with `arguments` or a rest parameter needs before it runs.
		bool Prepare(JsFunction f, ref int at, int count)
		{
			FunctionCode code = f.Code;

			// Of a file with compiled code (BytecodeFile.cs): the first call.
			if (code.IsUnread && !code.From.Read(code, true))
				return false;

			if (code.IsPlain)
				return true;

			int rest = Math.Max(0, count - code.Parameters);

			if (code.RestOnStack)
			{
				ref Frame frame = ref m_Frames[m_FrameCount];
				frame.Extra = rest;

				return rest == 0 || Above(code, ref at, count);
			}

			if (code.ArgumentsStay)
			{
				m_Frames[m_FrameCount].Extra = count;
				return rest == 0 || Above(code, ref at, count);
			}

			JsObject arguments = code.Arguments >= 0 ? ArgumentsOf(f, at + 1, count) : null;

			if (code.HasRest)
				Stack[at + 1 + code.Parameters].SetObject(Tag.Array, ArrayOf(at + 1 + code.Parameters, rest));

			if (arguments != null)
				Stack[at + code.Arguments].SetObject(Tag.Object, arguments);

			return true;
		}

		// The frame goes above all arguments: this and the parameters move there, and the others are under it.
		bool Above(FunctionCode code, ref int at, int count)
		{
			int from = at, end = at + count + 1 + code.FrameSize;

			if (end + 1 > Stack.Length && !Grow(end + 1))
				return false;

			at += count + 1;

			for (int k = 0; k <= code.Parameters; k++)
				Stack[at + k].Set(ref Stack[from + k]);

			if (end > m_Used)
				m_Used = end;

			return true;
		}

		JsObject ArgumentsOf(JsFunction f, int first, int count)
		{
			Charge(PlainObject.Bytes);
			bool isPlain = f.Code.HasPlainArguments;
			var o = new PlainObject(isPlain ? m_PlainArgumentsShape : m_ArgumentsShape);
			JsArray items = ArrayOf(first, count);
			items.IsArguments = true;
			o.Data = items;
			o.Slot(0).SetNumber(count);
			o.Slot(1).Set(ref m_ArgumentsIterator);

			if (isPlain)
				o.Slot(2).Set(ref m_ArgumentsThrower);
			else
				o.Slot(2).SetObject(Tag.Function, f);

			return o;
		}

		JsArray ArrayOf(int first, int count)
		{
			Charge(JsArray.Bytes + 16 * count);
			Value[] items = count == 0 ? JsObject.None : new Value[count];

			for (int k = 0; k < count; k++)
				items[k].Set(ref Stack[first + k]);

			return new JsArray(ArrayShape, items, count);
		}

		// What the caller of the top frame does with its result, if it only takes it apart.
		PatternCode Wanted()
		{
			ref Frame frame = ref m_Frames[m_FrameCount - 1];

			if (frame.FromHost || frame.Constructs)
				return null;

			ref Frame caller = ref m_Frames[m_FrameCount - 2];
			FunctionCode code = caller.Function.Code;
			ref Instr next = ref code.Code[caller.Pc];
			return next.Op == Op.Unpack && next.C == 0 ? code.Patterns[next.B] : null;
		}

		// A jump back when it is time to look at the limits, or one beyond instruction 32,767, which only code that another program wrote has. Not Instr.Target in the loop: a target that is read without a sign takes
		// a register more there, and all games 5% more time as IL2CPP code.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int JumpBack(int target, int pc)
		{
			target &= 0xffff;
			return m_Countdown <= 0 && !Interrupt(pc) || target != (short)target && target < pc && --m_Countdown <= 0 && !Interrupt(pc) ? -1 : target;
		}

		int FailedAt(int pc)
		{
			m_Pc = pc; // what was called has had its own
			return -1;
		}

		// Op.ForOf, for all but an array's item that is there. Where it goes on, or -1.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int NextOf(ref Instr i, int bp, int pc)
		{
			FunctionCode function = m_Frames[m_FrameCount - 1].Function.Code;
			ref Instr next = ref function.Code[pc];
			m_Pc = pc;

			if (next.Op == Op.Unpack && next.C == 1 && next.A == i.B)
			{
				int pair = StepPair(ref i, function.Patterns[next.B], bp);

				if (pair != NoPair)
					return pair < 0 || --m_Countdown <= 0 && !Interrupt(pc) ? FailedAt(pc) : pair == 0 ? i.Target : function.Patterns[next.B].After;
			}

			if (StepsInside(bp + i.A, i.B, pc))
				return -1;

			Value last = Stack[bp + i.B];
			int step = StepIterator(bp + i.A, bp + i.B);

			if (step < 0 || --m_Countdown <= 0 && !Interrupt(pc))
				return FailedAt(pc);

			if (step > 0)
				return pc;

			Stack[bp + i.B].Set(ref last); // the variable of the loop keeps its value
			return i.Target;
		}

		JsFunction m_Push, m_CharCodeAt, m_Call, m_Apply; // for Op.KnownCall

		int ReadArgument(ref Instr i, int bp)
		{
			int first, count = ArgumentsAt(out first);

			if (i.N == 5)
			{
				Stack[bp + i.A].SetNumber(count);
				return 0;
			}

			int at = i.B;

			if (i.N == 6)
			{
				ref Value key = ref Stack[bp + i.B];
				at = key.IsNumber ? (int)key.Number : -1;

				if (at < 0 || at != key.Number)
					return 0;
			}

			if (at >= count)
				return 0; // a prototype can have it

			Stack[bp + i.A].Set(ref Stack[first + at]);
			return 2;
		}

		// Out of the loop, as everything that not every script does all the time.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int KnownCall(ref Instr i, int bp)
		{
			if (i.N == 8)
				return Stack[bp].HasProperties ? 1 : 0;

			if (i.N >= 5)
				return ReadArgument(ref i, bp);

			if (i.N >= 2)
				return CallDirectly(ref i, bp + i.A);

			ref Value method = ref Stack[bp + i.A], self = ref Stack[bp + i.A + 1], argument = ref Stack[bp + i.A + 2];

			if (i.N == 0)
			{
				if (!self.IsArray || !ReferenceEquals(method.Object, m_Push))
					return 0;

				var o = (JsArray)self.Object;

				if (o.Length >= o.Items.Length || o.IsClosed || o.Odd != null || m_HasOdd)
					return 0;

				o.Items[o.Length++].Set(ref argument);
				Stack[bp + i.B].SetNumber(o.Length);
				return 1;
			}

			if (!self.IsString || !argument.IsNumber || !ReferenceEquals(method.Object, m_CharCodeAt))
				return 0;

			var text = (string)self.Object;
			int at = (int)argument.Number;

			if (at != argument.Number || (uint)at >= (uint)text.Length)
				return 0;

			Stack[bp + i.B].SetNumber(text[at]);
			return 1;
		}

		// Op.Through: how many of the reads from pc on are done with, all or none. They look at the usual cases only.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int Through(Instr[] code, FunctionCode function, int bp, int pc, int count)
		{
			ref Value v = ref Stack[bp + code[pc].B];

			for (int k = 1; ; k++, pc++)
			{
				ref Instr get = ref code[pc];

				if (v.IsObject && get.Op != Op.GetElem)
				{
					ref PropertyCache c = ref function.Caches[get.C];
					PlainObject o = (PlainObject)v.Object;

					if (!ReferenceEquals(o.Shape, c.Shape) || c.Holder != null || c.Slot < 0)
						return 0;

					v = ref o.At(c.Slot);
				}
				else if (v.IsArray && get.Op == Op.GetElem)
				{
					ref Value key = ref (get.C >= 0 ? ref Stack[bp + get.C] : ref function.K[~get.C]);
					var o = (JsArray)v.Object;
					Value[] items = o.Items;
					int at = (int)key.Number;

					if (!key.IsNumber || at != key.Number || (uint)at >= (uint)o.Length || (uint)at >= (uint)items.Length || items[at].IsHole)
						return 0;

					v = ref items[at];
				}
				else if (v.IsArray && get.Op == Op.GetLength && k == count)
				{
					Stack[bp + get.A].SetNumber(((JsArray)v.Object).Length);
					return count;
				}
				else
					return 0;

				if (k == count)
				{
					Stack[bp + get.A].Set(ref v);
					return count;
				}
			}
		}

		// const [a, b] = an array that is iterated as arrays are. False: its iterator has to say what it has.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool TakeItems(PatternCode pattern, JsArray o, int bp)
		{
			int[] registers = pattern.Registers;

			if (pattern.Keys != null || o.Data != null || !IteratesPlainly(o) || HasReturn()) // Data: of a sparse array there is more
				return false;

			Value[] items = o.Items;
			int count = Math.Min(o.Length, registers.Length);

			for (int k = 0; k < count; k++)
				if (items[k].IsHole)
					return false;

			for (int k = 0; k < registers.Length; k++)
			{
				if (registers[k] < 0)
					continue;

				if (k < count)
					Stack[bp + registers[k]].Set(ref items[k]);
				else
					Stack[bp + registers[k]].SetEmpty(Tag.Undefined);
			}

			return true;
		}

		// The same for [..] and [a, b], as long as nobody has changed how arrays are iterated.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool HandOverItems(int first, int count)
		{
			PatternCode pattern = Wanted();

			if (pattern == null || pattern.Keys != null || !ArraysIteratePlainly() || HasReturn())
				return false;

			int to = m_Frames[m_FrameCount - 2].Base;
			int[] registers = pattern.Registers;

			for (int k = 0; k < registers.Length; k++)
			{
				if (registers[k] < 0)
					continue;

				if (k < count && !Stack[first + k].IsHole)
					Stack[to + registers[k]].Set(ref Stack[first + k]);
				else
					Stack[to + registers[k]].SetEmpty(Tag.Undefined);
			}

			m_Frames[m_FrameCount - 2].Pc = pattern.After;
			m_FrameCount--;
			return true;
		}

		// Instead of returning the literal whose values are in the registers from `first` on: they go to the variables that the caller takes them apart into, and
		// the frame ends. False: the caller wants the object.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool HandOver(ObjectLiteral literal, int first)
		{
			PatternCode pattern = Wanted();

			if (pattern == null || pattern.Keys == null)
				return false;

			ObjectLiteral[] known = pattern.Literals;
			int[] places = ReferenceEquals(known[0], literal) ? pattern.Places[0] : ReferenceEquals(known[1], literal) ? pattern.Places[1] : ReferenceEquals(known[2], literal) ? pattern.Places[2]
				: ReferenceEquals(known[3], literal) ? pattern.Places[3] : Match(pattern, literal);

			if (places == null)
				return false;

			int to = m_Frames[m_FrameCount - 2].Base;

			for (int k = 0; k < places.Length; k++)
				Stack[to + pattern.Registers[k]].Set(ref Stack[first + places[k]]);

			m_Frames[m_FrameCount - 2].Pc = pattern.After;
			m_FrameCount--;
			return true;
		}

		static int[] Match(PatternCode pattern, ObjectLiteral literal)
		{
			var places = new int[pattern.Keys.Length];

			for (int k = 0; k < places.Length; k++)
			{
				int at = literal.Keys.Length - 1;

				while (at >= 0 && !ReferenceEquals(literal.Keys[at], pattern.Keys[k]))
					at--;

				places[k] = at;

				// It is not there, but the prototype can have it.
				if (at < 0)
				{
					places = null;
					break;
				}
			}

			pattern.Places[pattern.Next] = places;
			pattern.Literals[pattern.Next] = literal;
			pattern.Next = (pattern.Next + 1) % pattern.Literals.Length;
			return places;
		}

		// The arguments under the frame into the registers from a on; their end, or -1.
		[MethodImpl(MethodImplOptions.NoInlining)]
		int SpreadRest(int a)
		{
			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			int count = frame.Extra, from = frame.Base - count, end = a + count;

			// The constructor that a class has without one passes on what it got, whatever became of the iterators of arrays.
			if (!ArraysIteratePlainly() && frame.Function.Code.Code[m_Pc - 1].C == 0)
			{
				var items = new Value[count];
				Charge(JsArray.Bytes + 16 * count);
				Array.Copy(Stack, from, items, 0, count);
				Stack[a].SetObject(Tag.Array, MakeArray(items, count));
				return SpreadItems(a);
			}

			if (count > 256 && !Work(count >> 2))
				return -1;

			if (end + 1 > Stack.Length && !Grow(end + 1))
				return -1;

			for (int k = 0; k < count; k++)
				Stack[a + k].Set(ref Stack[from + k]);

			if (end > m_Used)
				m_Used = end;

			return end;
		}

		// Error is set: finds the handler of the innermost try and makes its frame the top one. False: there is none before the frame that C# called.
		bool Unwind()
		{
			// No error: NextOf has put the frame of a generator above this one, and the loop comes here without a question of its own.
			if (m_StepsTo >= 0)
			{
				m_Frames[m_FrameCount - 1].Pc = m_StepsTo;
				m_StepsTo = -1;
				return true;
			}

			if (m_FailedPc >= 0)
			{
				m_Frames[m_FrameCount - 1].Pc = m_FailedPc;
				m_FailedPc = -1;
			}

			if (m_IsNew)
			{
				ref Frame top = ref m_Frames[m_FrameCount - 1];
				m_ThrownIn = top.Function;
				m_ThrownPc = top.Pc - 1;
				m_IsNew = false;

				if (Error.Object is PlainObject error && error.Data is Trace trace && trace.IsOpen)
				{
					trace.IsOpen = false;

					if (trace.Frames.Length > 0)
						trace.Frames[0].Pc = m_ThrownPc;
				}

				if (m_Debugger != null)
					m_Debugger.Thrown();
			}

			while (true)
			{
				ref Frame frame = ref m_Frames[m_FrameCount - 1];

				if (!m_Stopped && !m_Leaves)
				{
					foreach (Handler h in frame.Function.Code.Handlers)
					{
						if (frame.Pc > h.From && frame.Pc <= h.To)
						{
							Stack[frame.Base + h.Register].Set(ref Error);
							frame.Pc = h.Target;
							return true;
						}
					}
				}

				m_Leaves = false;
				m_FrameCount--;

				if (frame.FromHost)
					return false;

				if (frame.Steps)
					FailSteps(GeneratorIn(frame.Function.Code, frame.Base));
			}
		}

		bool m_Leaves; // the error is one of what a constructor gave back: no try in it catches that

		// Run for a call that came from C#: the frame under it goes on afterwards.
		bool RunInside()
		{
			bool ok = Run();

			if (m_FrameCount > 0)
				m_Pc = m_Frames[m_FrameCount - 1].Pc;

			return ok;
		}

		bool Run()
		{
			Value[] stack;
			Value[] K;
			Instr[] code;
			PropertyCache[] caches;
			Cell[] cells;
			FunctionCode function;
			int bp, pc;

			enter:
			{
				ref Frame frame = ref m_Frames[m_FrameCount - 1];
				JsFunction f = frame.Function;
				function = f.Code;
				cells = f.Cells;
				code = function.Code;
				caches = function.Caches ?? function.MakeCaches();
				K = function.K;
				bp = frame.Base;
				pc = frame.Pc;
				stack = Stack;
			}

			while (true)
			{
				ref Instr i = ref code[pc++];

				switch (i.Op)
				{
					case Op.Move:
						stack[bp + i.A].Set(ref stack[bp + i.B]);
						continue;
					case Op.LoadK:
						stack[bp + i.A].Set(ref K[i.B]);
						continue;
					case Op.GetGlobal:
						{
							ref PropertyCache c = ref caches[i.C];

							if (Global.Shape == c.Shape && c.Slot >= 0)
								stack[bp + i.A].Set(ref Global.At(c.Slot));
							else
							{
								m_Pc = pc;

								if (!ReadGlobal(ref c, function.Names[i.C], bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.SetGlobal:
						{
							ref PropertyCache c = ref caches[i.B];
							ref Value value = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							if (Global.Shape == c.Shape && c.Slot >= 0)
								Global.At(c.Slot).Set(ref value);
							else
							{
								m_Pc = pc;

								if (!WriteGlobal(ref c, function.Names[i.B], value, function.Strict))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.ToKey:
						if (stack[bp + i.A].HasProperties)
						{
							Value key;

							// a[k] += 1: a comes before the text of k.
							if (i.N != 0 && stack[bp + i.B].IsNullish)
							{
								FailType("Cannot read properties of " + TextOf(stack[bp + i.B]));
								goto raise;
							}

							m_Pc = pc;

							if (!ToPrimitive(ref stack[bp + i.A], true, out key))
								goto raise;

							stack = Stack;
							stack[bp + i.A].Set(ref key);
						}
						continue;
					case Op.GetValue:
						stack[bp + i.A].Set(ref m_Frames[m_FrameCount - 1].Function.Values[i.B]);
						continue;
					case Op.GetUp:
						{
							ref Value v = ref cells[i.B].Value;

							if (v.IsHole)
								goto not_yet;

							stack[bp + i.A].Set(ref v);
						}
						continue;
					case Op.SetUp:
						{
							ref Value v = ref cells[i.A].Value;

							if (v.IsHole && i.N == 0)
								goto not_yet;

							v.Set(ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]));
						}
						continue;
					case Op.GetCell:
						{
							ref Value v = ref ((Cell)stack[bp + i.B].Object).Value;

							if (v.IsHole)
								goto not_yet;

							stack[bp + i.A].Set(ref v);
						}
						continue;
					case Op.SetCell:
						{
							ref Value v = ref ((Cell)stack[bp + i.A].Object).Value;

							if (i.N != 0 && v.IsHole)
								goto not_yet;

							v.Set(ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]));
						}
						continue;
					case Op.NewCell:
						{
							Charge(40);
							var cell = new Cell();

							cell.Value.SetEmpty(i.N != 0 ? Tag.Hole : Tag.Undefined);

							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;
					case Op.CellFrom:
						{
							Charge(40);
							var cell = new Cell();
							cell.Value.Set(ref stack[bp + i.A]);
							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;
					case Op.NextCell:
						{
							Charge(40);
							var cell = new Cell();
							cell.Value.Set(ref ((Cell)stack[bp + i.A].Object).Value);
							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;

					case Op.Through:
						pc += Through(code, function, bp, pc, i.N);
						continue;
					case Op.GetLength:
						{
							ref Value v = ref stack[bp + i.B];

							if (v.IsArray)
							{
								stack[bp + i.A].SetNumber((uint)((JsArray)v.Object).Length);
								continue;
							}

							if (v.IsText)
							{
								stack[bp + i.A].SetNumber(Rope.LengthOf(v.Object));
								continue;
							}
						}
						goto case Op.GetField;
					case Op.GetField:
						{
							ref Value v = ref stack[bp + i.B];
							ref PropertyCache c = ref caches[i.C];

							if (v.IsObject)
							{
								PlainObject o = (PlainObject)v.Object;

								if (o.Shape == c.Shape)
								{
									if (c.Holder == null && c.Slot >= 0)
									{
										stack[bp + i.A].Set(ref o.At(c.Slot));
										continue;
									}

									if (c.Epoch == Epoch)
									{
										if (c.Slot >= 0)
											stack[bp + i.A].Set(ref c.Holder.At(c.Slot));
										else
											stack[bp + i.A].SetEmpty(Tag.Undefined);

										continue;
									}
								}
							}

							m_Pc = pc;

							if (!ReadField(ref v, ref c, function.Names[i.C], bp + i.A))
								goto raise;

							stack = Stack; // a getter can have made it grow
						}
						continue;
					case Op.Self:
						{
							ref Value v = ref stack[bp + i.B];
							ref PropertyCache c = ref caches[i.C];

							if (v.IsObject)
							{
								PlainObject o = (PlainObject)v.Object;

								if (o.Shape == c.Shape)
								{
									// Math.floor is the object's own, a method is of the prototype.
									PlainObject holder = c.Holder == null ? c.Slot >= 0 ? o : null : c.Epoch == Epoch ? c.Holder : null;

									if (holder != null)
									{
										if (i.B != i.A + 1)
											stack[bp + i.A + 1].Set(ref v);

										stack[bp + i.A].Set(ref holder.At(c.Slot));
										continue;
									}
								}
							}

							else if (v.IsArray)
							{
								JsArray o = (JsArray)v.Object;

								if (o.Shape == c.Shape && c.Holder != null && c.Epoch == Epoch)
								{
									if (i.B != i.A + 1)
										stack[bp + i.A + 1].Set(ref v);

									stack[bp + i.A].Set(ref c.Holder.At(c.Slot));
									continue;
								}
							}

							if (i.B != i.A + 1)
								stack[bp + i.A + 1].Set(ref v);

							m_Pc = pc;

							if (!ReadField(ref stack[bp + i.A + 1], ref c, function.Names[i.C], bp + i.A))
								goto raise;

							stack = Stack;
						}
						continue;
					case Op.SetField:
						{
							ref Value v = ref stack[bp + i.A];
							ref Value value = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							ref PropertyCache c = ref caches[i.B];

							if (v.IsObject)
							{
								PlainObject o = (PlainObject)v.Object;

								if (o.Shape == c.Shape)
								{
									if (c.Next == null)
									{
										o.At(c.Slot).Set(ref value);
										continue;
									}

									// Objects of one shape can have room for different numbers of values: a constructor makes them as large as its last ones became.
									if (c.Epoch == Epoch && c.Slot < o.Room && o.IsUsual)
									{
										o.At(c.Slot).Set(ref value);
										o.Shape = c.Next;
										continue;
									}
								}
							}

							m_Pc = pc;

							if (!WriteField(ref v, ref c, function.Names[i.B], ref value, i.N != 0))
								goto raise;

							stack = Stack;
						}
						continue;
					case Op.GetElem:
						{
							ref Value v = ref stack[bp + i.B];
							ref Value key = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							// An object keeps its elements in an array of its own.
							var o = key.IsNumber ? v.IsArray ? (JsArray)v.Object : v.IsObject ? ((PlainObject)v.Object).UsualData as JsArray : null : null;

							if (o != null)
							{
								int at = (int)key.Number;
								Value[] items = o.Items;

								// A key past the length is a hole or an empty slot, never a value.
								if (at == key.Number && (uint)at < (uint)o.Length && (uint)at < (uint)items.Length)
								{
									ref Value item = ref items[at];

									if (!item.IsHole)
									{
										stack[bp + i.A].Set(ref item);
										continue;
									}
								}
							}

							if (key.IsNumber && v.IsObject && ReadView((PlainObject)v.Object, key.Number, bp + i.A))
								continue;

							if (key.IsNumber && v.IsString)
							{
								var text = (string)v.Object;
								int at = (int)key.Number;

								if (at == key.Number && (uint)at < (uint)text.Length)
								{
									stack[bp + i.A].SetObject(Tag.String, Character(text[at]));
									continue;
								}
							}

							m_Pc = pc;

							if (!ReadElement(ref v, ref key, bp + i.A))
								goto raise;

							stack = Stack;
						}
						continue;
					case Op.SetElem:
						{
							ref Value v = ref stack[bp + i.A];
							ref Value key = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value value = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							// An object keeps its elements in an array of its own.
							var o = key.IsNumber ? v.IsArray ? (JsArray)v.Object : v.IsObject ? ((PlainObject)v.Object).UsualData as JsArray : null : null;

							if (o != null)
							{
								int at = (int)key.Number;

								if (at == key.Number && (uint)at < (uint)o.Length && o.Odd == null)
								{
									o.Items[at].Set(ref value);
									continue;
								}
							}
							else if (key.IsNumber && value.IsNumber && v.IsObject && ((PlainObject)v.Object).UsualData is ElementView)
							{
								int at = (int)key.Number;

								if (((ElementView)((PlainObject)v.Object).UsualData).TrySet(at == key.Number ? at : -1, value.Number))
									continue;
							}

							m_Pc = pc;

							if (!WriteElement(ref v, ref key, ref value))
								goto raise;

							stack = Stack;
						}
						continue;
					case Op.Delete:
						m_Pc = pc;

						if (!DeleteElement(ref stack[bp + i.B], ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]), bp + i.A))
							goto raise;

						stack = Stack;
						continue;
					case Op.TypeOf:
						stack[bp + i.A].SetObject(Tag.String, TypeOf(ref stack[bp + i.B]));
						continue;
					case Op.InstanceOf:
						m_Pc = pc;

						if (!InstanceOf(ref stack[bp + i.B], ref stack[bp + i.C], bp + i.A))
							goto raise;

						stack = Stack;
						continue;
					case Op.In:
						m_Pc = pc;

						if (!HasElement(ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]), ref stack[bp + i.C], bp + i.A))
							goto raise;

						stack = Stack;
						continue;

					case Op.AddRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.IsNumber && r.IsNumber)
								stack[bp + i.A].SetNumber(l.Number + r.Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(0, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.SubRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.IsNumber && r.IsNumber)
								stack[bp + i.A].SetNumber(l.Number - r.Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(1, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.MulRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.IsNumber && r.IsNumber)
								stack[bp + i.A].SetNumber(l.Number * r.Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(2, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.DivRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.IsNumber && r.IsNumber)
								stack[bp + i.A].SetNumber(l.Number / r.Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(3, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.ModRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.IsNumber && r.IsNumber)
								stack[bp + i.A].SetNumber(Remainder(l.Number, r.Number));
							else
							{
								m_Pc = pc;

								if (!Arithmetic(4, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.AddRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (l.IsNumber)
								stack[bp + i.A].SetNumber(l.Number + K[i.C].Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(0, ref l, ref K[i.C], bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.SubRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (l.IsNumber)
								stack[bp + i.A].SetNumber(l.Number - K[i.C].Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(1, ref l, ref K[i.C], bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.MulRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (l.IsNumber)
								stack[bp + i.A].SetNumber(l.Number * K[i.C].Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(2, ref l, ref K[i.C], bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.DivRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (l.IsNumber)
								stack[bp + i.A].SetNumber(l.Number / K[i.C].Number);
							else
							{
								m_Pc = pc;

								if (!Arithmetic(3, ref l, ref K[i.C], bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.ModRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (!l.IsNumber)
							{
								m_Pc = pc;

								if (!Arithmetic(4, ref l, ref K[i.C], bp + i.A))
									goto raise;

								stack = Stack;
								continue;
							}

							double x = l.Number, y = K[i.C].Number;
							int a = (int)x, b = (int)y;
							stack[bp + i.A].SetNumber(a == x && b == y && a > 0 && b > 0 ? a % b : Remainder(x, y));
						}
						continue;
					case Op.Bits:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							if (!l.IsNumber || !r.IsNumber)
							{
								m_Pc = pc;

								if (!Arithmetic(5 + i.N, ref l, ref r, bp + i.A))
									goto raise;

								stack = Stack;
								continue;
							}

							double x = l.Number, y = r.Number;
							int a = (int)x, b = (int)y;

							// Whole numbers of 32 bits are the common case; the others wrap around.
							if (a != x) a = ToInt32(x);
							if (b != y) b = ToInt32(y);

							stack[bp + i.A].SetNumber(i.N == 0 ? a & b : i.N == 1 ? a | b : i.N == 2 ? a ^ b : i.N == 3 ? a << b : i.N == 4 ? a >> b : (uint)a >> b);
						}
						continue;
					case Op.BitsK:
						{
							ref Value l = ref stack[bp + i.B];

							if (!l.IsNumber)
							{
								m_Pc = pc;

								if (!BitsSlowly(ref i, bp))
									goto raise;

								stack = Stack;
								continue;
							}

							double x = l.Number;
							int a = (int)x, c = i.C;

							if (a != x)
								a = ToInt32(x);

							switch (i.N)
							{
								case 0: a &= (ushort)i.C; break;
								case 1: a |= c; break;
								case 2: a ^= c; break;
								case 3: a <<= c; break;
								case 4: a >>= c; break;
								default:
									stack[bp + i.A].SetNumber((uint)a >> c);
									continue;
							}

							stack[bp + i.A].SetNumber(a);
						}
						continue;
					case Op.KnownCall:
						pc += KnownCall(ref i, bp);
						continue;
					case Op.MathStart:
						pc = StartMath(ref i, bp, pc);
						continue;
					case Op.MathEnd:
						pc = EndMath(ref i, bp, pc);
						continue;
					case Op.Concat:
						m_Pc = pc;

						if (!Concat(bp + i.B, i.C, bp + i.A, i.N != 0))
							goto raise;

						stack = Stack;
						continue;
					case Op.Neg:
					case Op.ToNumber:
						{
							ref Value v = ref stack[bp + i.B];

							if (v.IsNumber)
								stack[bp + i.A].SetNumber(i.Op == Op.Neg ? -v.Number : v.Number);
							else
							{
								m_Pc = pc;

								if (!Unary(i.Op, i.N, ref v, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.Not:
						stack[bp + i.A].SetBoolean(!stack[bp + i.B].Truthy);
						continue;
					case Op.Inc:
						{
							ref Value v = ref stack[bp + i.A];

							if (v.IsNumber)
								v.Number += i.N;
							else
							{
								m_Pc = pc;

								if (!Step(ref v, i.N, bp + i.A))
									goto raise;

								stack = Stack;
							}
						}
						continue;
					case Op.CmpLt:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							if (!l.IsNumber || !r.IsNumber)
								m_Pc = pc;

							int less = l.IsNumber && r.IsNumber ? l.Number < r.Number ? 1 : 0 : Compare(ref l, ref r, false, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;
							stack[bp + i.A].SetBoolean((less != 0) != ((i.N & 1) != 0));
						}
						continue;
					case Op.CmpLe:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							if (!l.IsNumber || !r.IsNumber)
								m_Pc = pc;

							int less = l.IsNumber && r.IsNumber ? l.Number <= r.Number ? 1 : 0 : Compare(ref l, ref r, true, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;
							stack[bp + i.A].SetBoolean((less != 0) != ((i.N & 1) != 0));
						}
						continue;
					case Op.CmpEq:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							stack[bp + i.A].SetBoolean((l.IsNumber && r.IsNumber ? l.Number == r.Number : ReferenceEquals(l.Object, r.Object) ? Value.SameBits(ref l, ref r) : AreSame(ref l, ref r)) != (i.N != 0));
						}
						continue;

					case Op.Jmp:
						goto jump;
					case Op.JmpT:
						{
							ref Value v = ref stack[bp + i.A];

							if (!v.IsJustFalse && (v.IsJustTrue || v.Truthy))
								goto jump;
						}
						continue;
					case Op.JmpF:
						{
							ref Value v = ref stack[bp + i.A];

							if (v.IsJustFalse || !v.IsJustTrue && !v.Truthy)
								goto jump;
						}
						continue;
					case Op.JmpNullish:
						if (stack[bp + i.A].IsNullish)
							goto jump;

						continue;
					case Op.OrJmp:
						if (i.N < 2 ? stack[bp + i.B].Truthy == (i.N != 0) : !stack[bp + i.B].IsNullish)
						{
							stack[bp + i.A].Set(ref stack[bp + i.B]);
							goto jump;
						}
						continue;
					case Op.LtJf:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.IsNumber && r.IsNumber)
							{
								if (!(l.Number < r.Number))
									goto jump;

								continue;
							}

							m_Pc = pc;
							int less = Compare(ref l, ref r, false, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;

							if (less == 0)
								goto jump;
						}
						continue;
					case Op.LtJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.IsNumber && r.IsNumber)
							{
								if (l.Number < r.Number)
									goto jump;

								continue;
							}

							m_Pc = pc;
							int less = Compare(ref l, ref r, false, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;

							if (less != 0)
								goto jump;
						}
						continue;
					case Op.LeJf:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.IsNumber && r.IsNumber)
							{
								if (!(l.Number <= r.Number))
									goto jump;

								continue;
							}

							m_Pc = pc;
							int less = Compare(ref l, ref r, true, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;

							if (less == 0)
								goto jump;
						}
						continue;
					case Op.LeJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.IsNumber && r.IsNumber)
							{
								if (l.Number <= r.Number)
									goto jump;

								continue;
							}

							m_Pc = pc;
							int less = Compare(ref l, ref r, true, (i.N & 2) != 0);

							if (less < 0)
								goto raise;

							stack = Stack;

							if (less != 0)
								goto jump;
						}
						continue;
					case Op.EqJf:
					case Op.EqJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							bool equal = l.IsNumber && r.IsNumber ? l.Number == r.Number : ReferenceEquals(l.Object, r.Object) ? Value.SameBits(ref l, ref r) : AreSame(ref l, ref r); // null, true .. have no object

							if (equal == (i.Op == Op.EqJt))
								goto jump;
						}
						continue;
					case Op.LooseJf:
					case Op.LooseJt:
						{
							m_Pc = pc;
							int equal = LooseEquals(ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]), ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]));

							if (equal < 0)
								goto raise;

							stack = Stack;

							if ((equal != 0) == (i.Op == Op.LooseJt))
								goto jump;
						}
						continue;
					case Op.LoopLt:
						{
							ref Value l = ref stack[bp + i.A];
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.IsNumber && r.IsNumber)
							{
								l.Number += 1;

								if (l.Number < r.Number)
									goto jump;

								continue;
							}

							m_Pc = pc;

							if (!Step(ref l, 1, bp + i.A))
								goto raise;

							stack = Stack;
							int less = Compare(ref stack[bp + i.A], ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]), false, false);

							if (less < 0)
								goto raise;

							stack = Stack;

							if (less != 0)
								goto jump;
						}
						continue;

					case Op.Call:
						{
							int a = bp + i.A;
							int count = i.N >= 0 ? i.N : m_Frames[m_FrameCount - 1].Open - a - 2;
							ref Value callee = ref stack[a];

							if (!callee.IsFunction)
							{
								NotAFunction(function, pc - 1, ref callee, "a function");
								goto raise;
							}

							JsFunction f = (JsFunction)callee.Object;

							if (i.C != 0)
								stack[a + 1].SetEmpty(Tag.Undefined);

							if (f.Code != null)
							{
								if (f.IsClass)
								{
									FailClass(f);
									goto raise;
								}

								m_Pc = pc;

								if (--m_Countdown <= 0 && !InterruptInLoop())
									goto raise;

								m_Frames[m_FrameCount - 1].Pc = pc;

								if (!EnterPlain(f, f.Code, a + 1, count, i.B))
									goto raise;

								goto enter;
							}

							m_Pc = pc;

							if (!CallLibrary(f, null, a + 1, count, bp + i.B) || --m_Countdown <= 0 && !InterruptAfterCSharp())
								goto raise;

							stack = Stack;
						}
						continue;
					case Op.CallRegister:
					case Op.CallCell:
					case Op.CallUp:
					case Op.CallValue:
						if (!CallKnown(ref i, function, bp, pc))
							goto raise;

						goto enter;
					case Op.New:
						{
							int a = bp + i.A;
							int count = i.N >= 0 ? i.N : m_Frames[m_FrameCount - 1].Open - a - 2;
							ref Value callee = ref stack[a];

							if (!callee.IsFunction || !((JsFunction)callee.Object).IsConstructor)
							{
								NotAFunction(function, pc - 1, ref callee, "a constructor");
								goto raise;
							}

							JsFunction f = (JsFunction)callee.Object, target = i.C == 0 ? f : i.C < 0 ? m_Frames[m_FrameCount - 1].NewTarget : (JsFunction)stack[bp + i.C].Object;
							m_Pc = pc;

							if (f.Code == null)
							{
								if (!CallLibrary(f, target, a + 1, count, bp + i.B) || target != f && !Adopt(bp + i.B, target))
									goto raise;

								stack = Stack;
								continue;
							}

							if (--m_Countdown <= 0 && !InterruptInLoop())
								goto raise;

							if (f.Code.Kind == Parsing.FunctionKind.DerivedConstructor)
							{
								stack[a + 1].SetEmpty(Tag.Hole); // its super() makes the object
							}
							else
							{
								Shape shape = target.Instance ?? MakeInstance(target);

								if (shape == null)
									goto raise;

								var o = new PlainObject(shape);
								Charge(PlainObject.Bytes + 16 * target.InstanceSlots);
								o.Make(target.InstanceSlots);
								stack = Stack;
								stack[a + 1].SetObject(Tag.Object, o);
							}

							m_Frames[m_FrameCount - 1].Pc = pc;

							if (!EnterPlain(f, f.Code, a + 1, count, i.B))
								goto raise;

							ref Frame made = ref m_Frames[m_FrameCount - 1];
							made.Constructs = true;

							if (!ReferenceEquals(made.NewTarget, target))
								made.NewTarget = target;
						}
						goto enter;
					case Op.Spread:
						{
							int end;
							m_Pc = pc;

							if (i.N != 0 && function.RestOnStack)
								end = SpreadRest(bp + i.A);
							else
							{
								if (i.N != 0)
									stack[bp + i.A].Set(ref stack[bp + i.B]);

								end = SpreadItems(bp + i.A);
							}

							if (end < 0)
								goto raise;

							m_Frames[m_FrameCount - 1].Open = end;
							stack = Stack;
						}
						continue;
					case Op.Ret:
						{
							ref Value v = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Frame frame = ref m_Frames[m_FrameCount - 1];

							if (frame.Constructs)
							{
								ref Value self = ref stack[bp];
								JsFunction target = frame.NewTarget;

								if (self.IsObject && ((PlainObject)self.Object).Shape.Count > target.InstanceSlots && !((PlainObject)self.Object).Shape.IsOwn)
									target.InstanceSlots = ((PlainObject)self.Object).Shape.Count;

								if (!v.HasProperties)
								{
									if (self.IsHole)
									{
										m_Leaves = true;
										Fail("ReferenceError", "Must call super constructor in derived class before accessing 'this' or returning from derived constructor");
										goto raise;
									}

									v = ref self;
								}
							}

							m_FrameCount--;

							if (frame.FromHost)
							{
								m_Result.Set(ref v);
								return true;
							}

							ref Frame caller = ref m_Frames[m_FrameCount - 1];
							stack[caller.Base + frame.Result].Set(ref v);
							JsFunction back = caller.Function;
							function = back.Code;
							cells = back.Cells;
							code = function.Code;
							caches = function.Caches ?? function.MakeCaches();
							K = function.K;
							bp = caller.Base;
							pc = caller.Pc;
						}
						continue;

					case Op.Throw:
						Error.Set(ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]));
						m_IsNew = i.N == 0; // 1: the end of a finally, which goes on with an old error
						goto raise;
					case Op.Fail:
						Fail(i.N == 0 ? "TypeError" : "ReferenceError", (string)K[i.A].Object);
						goto raise;

					case Op.Closure:
						stack[bp + i.A].SetObject(Tag.Function, MakeClosure(function.Functions[i.B], bp, cells, m_Frames[m_FrameCount - 1].Function));
						continue;
					case Op.Class:
						m_Pc = pc;

						if (!MakeClass(function, function.Classes[i.B], bp, cells, i.C, bp + i.A, i.N != 0))
							goto raise;

						stack = Stack;
						continue;
					case Op.MathCall:
						pc += MathCall(ref i, code, K, bp, pc);
						continue;
					case Op.Unpack:
						if (stack[bp + i.A].IsArray && TakeItems(function.Patterns[i.B], (JsArray)stack[bp + i.A].Object, bp))
							pc = function.Patterns[i.B].After;

						continue;
					case Op.NewObject:
						{
							ObjectLiteral literal = function.Objects[i.C];

							if (i.N != 0 && HandOver(literal, bp + i.B))
								goto enter;

							var o = new PlainObject(literal.Shape ?? MakeLiteral(literal));
							int count = literal.Keys.Length;

							Charge(PlainObject.Bytes + 16 * count);
							o.Make(count);

							for (int k = 0; k < count; k++)
								o.At(k).Set(ref stack[bp + i.B + k]);

							stack[bp + i.A].SetObject(Tag.Object, o);
						}
						continue;
					case Op.NewArray:
						{
							Charge(JsArray.Bytes + 16 * i.C);
							Value[] items = i.C == 0 ? m_NoItems : new Value[i.C];

							for (int k = 0; k < items.Length; k++)
								items[k].Set(ref stack[bp + i.B + k]);

							stack[bp + i.A].SetObject(Tag.Array, new JsArray(ArrayShape, items, items.Length));
						}
						continue;
					case Op.AddItems:
						{
							JsArray o = (JsArray)stack[bp + i.A].Object;

							m_Pc = pc;

							for (int k = 0; k < i.C; k++)
								if (!SetItem(o, o.Length, ref stack[bp + i.B + k]))
									goto raise;
						}
						continue;
					case Op.RegExp:
						stack[bp + i.A].SetObject(Tag.Object, MakeRegExp((Pattern)K[i.B].Object));
						continue;
					case Op.ForOfPrep:
						m_Pc = pc;

						if (!OpenIterator(bp + i.A))
							goto raise;

						stack = Stack;
						continue;
					case Op.ForOf:
						{
							ref Value at = ref stack[bp + i.A + 1];

							// (Written so, with two calls of NextOf, the loop reads arrays 6% faster as IL2CPP code than with one.)
							if (!at.IsNumber)
							{
								int to = NextOf(ref i, bp, pc);

								if (to < 0)
									goto raise;

								pc = to;
								stack = Stack;
								continue;
							}

							JsArray o = (JsArray)stack[bp + i.A].Object;
							int k = (int)at.Number;

							if ((uint)k >= (uint)o.Length)
								goto jump;

							Value[] items = o.Items;

							if ((uint)k >= (uint)items.Length || items[k].IsHole)
							{
								int to = NextOf(ref i, bp, pc);

								if (to < 0)
									goto raise;

								pc = to;
								stack = Stack;
								continue;
							}

							at.Number = k + 1;
							stack[bp + i.B].Set(ref items[k]);
							m_Pc = pc;

							if (--m_Countdown <= 0 && !InterruptInLoop())
								goto raise;
						}
						continue;

					default:
						switch (Outside(ref i, function, bp, pc))
						{
							case Went.On:
								stack = Stack;
								continue;
							case Went.Wrong:
								goto raise;
							case Went.Out:
								return true;
						}

						goto enter;

					not_yet:
						{
							var name = K[i.Op == Op.GetUp || i.Op == Op.GetCell ? i.C : i.B].Object as string;
							Fail("ReferenceError", name == "this" ? "Must call super constructor in derived class before accessing 'this' or returning from derived constructor"
								: "Cannot access '" + name + "' before initialization");
						}

						goto raise;
				}

				jump:
				if (i.C < pc && (i.C < 0 || --m_Countdown <= 0))
				{
					pc = JumpBack(i.C, pc);

					if (pc < 0)
						goto raise;

					continue;
				}

				pc = i.C;
				continue;

				raise:
				m_Frames[m_FrameCount - 1].Pc = pc < 0 ? m_Pc : pc; // JumpBack and NextOf say -1

				if (!Unwind())
					return false;

				goto enter;
			}
		}

		bool NotAFunction(FunctionCode function, int pc, ref Value callee, string what)
		{
			return FailType(SourceAt(function, pc) + " is not " + what);
		}
	}
}
