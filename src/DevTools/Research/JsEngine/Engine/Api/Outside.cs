using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace JsEngine
{
	// Where the runtime stood when C# came in.
	struct Entry
	{
		public int At, Frames, Depth, Top;
		public bool IsOutermost;
	}

	sealed class TimerData
	{
		public int Id, Turn;
		public double Due, Period; // in ms; Period below 0: once
		public JsFunction Function;
		public Value[] Arguments;
	}

	// What the public types need of the runtime.
	sealed partial class Runtime
	{
		Exception m_HostError; // the last exception of a function of C#, and the error that a script got for it
		object m_HostErrorObject;

		public JsFunction JobRunner { get { return m_RunJobs; } }

		// Something for the job runner: a job, or an object that is gone and that a FinalizationRegistry waits for.
		public bool HasWork { get { return HasJobs || m_Registries != null && m_Registries.Count > 0; } }

		public bool IsRunning { get { return m_NativeDepth > 0 || m_FrameCount > 0; } }

		public bool IsStopped { get { return m_Stopped; } }

		public Entry Open()
		{
			var entry = new Entry { At = Top(), Frames = m_FrameCount, Depth = m_NativeDepth, Top = m_NativeTop, IsOutermost = m_NativeDepth == 0 };

			if (entry.IsOutermost)
			{
				m_HeldBytes = 0;
				m_Kept?.Clear();
				StartClock();

				if (m_Watcher != null)
					m_Watcher.Look(true);
			}

			return entry;
		}

		// For registers below end, which are in use then.
		public bool HasRoom(int end)
		{
			if (end > Stack.Length && !Grow(end))
				return false;

			m_Used = Math.Max(m_Used, end);
			return true;
		}

		public void Close(ref Entry entry)
		{
			m_NativeTop = entry.Top;

			if (!entry.IsOutermost)
				return;

			if (m_Watcher != null)
				m_Watcher.Left();

			Array.Clear(Stack, 0, Math.Min(m_Used + 1, Stack.Length));
			m_Used = 0;

			if (m_Outgrown != null)
				EmptyOutgrown();

			m_Result.SetEmpty(Tag.Undefined);
			Error.SetEmpty(Tag.Undefined);
		}

		// A .NET exception went through the runtime.
		public void Abandon(ref Entry entry)
		{
			m_FrameCount = entry.Frames;
			m_NativeDepth = entry.Depth;
			m_NativeTop = entry.Top;

			if (entry.IsOutermost)
				m_Joining.Clear();

			Close(ref entry);
		}

		// f(..) with the arguments behind Stack[at]; the result goes there.
		public bool CallValue(Value f, int at, int count)
		{
			Stack[at].SetEmpty(Tag.Undefined);
			return f.IsFunction ? Call((JsFunction)f.Object, at, count, at) : FailType("the value is not a function");
		}

		public bool CallMethod(Value o, Value name, int at, int count)
		{
			// The arguments are already behind `at`, and a getter would write over them.
			int before = m_NativeTop;
			m_NativeTop = at + count + 1;
			bool ok = ReadElement(ref o, ref name, at);
			m_NativeTop = before;

			if (!ok)
				return false;

			Value f = Stack[at];
			Stack[at].Set(ref o);
			return f.IsFunction ? Call((JsFunction)f.Object, at, count, at) : FailType(name.Object + " is not a function");
		}

		public JsException ExceptionFor(Engine engine, Value error, bool isLimit)
		{
			Exception inner = error.Object != null && error.Object == m_HostErrorObject ? m_HostError : null;
			return new JsException(ErrorFor(error), new JsValue(engine, error), isLimit, inner);
		}

		// An exception of a function of C# becomes an error of the script.
		public bool FailFor(Exception e)
		{
			Fail("Error", e.Message);
			m_HostError = e;
			m_HostErrorObject = Error.Object;
			return false;
		}

		// The same without a call that fails.
		public Value ErrorOf(Exception e)
		{
			Value error = NewError(e.Message);
			m_HostError = e;
			m_HostErrorObject = error.Object;
			return error;
		}

		// An error of a script that went through a function of C#.
		public bool Rethrow(Value error, bool isLimit)
		{
			Error = error;
			m_IsNew = true;
			m_Stopped |= isLimit;
			return false;
		}

		public string Show(Value v) { return new Inspector(this, 1).Show(v); }

		public Value NewError(string message) { return Value.Of(MakeError(ErrorProto("Error"), message)); }

		public Value MakeFunction(string name, Native native)
		{
			Charge(JsFunction.Bytes + 100);
			return Value.Of(new JsFunction { Name = name, Native = native });
		}

		public Value EmptyObject()
		{
			Charge(PlainObject.Bytes);
			return Value.Of(new PlainObject(ObjectShape));
		}

		public Value EmptyArray()
		{
			Charge(JsArray.Bytes);
			return Value.Of(MakeArray(Array.Empty<Value>(), 0));
		}

		// ---- promises ----

		// The state of v, if it is a promise, and what it was settled with. Who asks hears of its error, so that it is not unhandled.
		public PromiseState Ask(Value v, out Value given)
		{
			PromiseData data = PromiseOf(v);
			given = v;

			if (data == null)
				return PromiseState.Fulfilled;

			data.Handled = true;
			given = data.Value;
			return data.State;
		}

		public void SetHandled(Value promise, bool handled) { PromiseOf(promise).Handled = handled; }

		// The next promise that was rejected and that nobody asked.
		public bool TakeUnhandled(out Value reason)
		{
			reason = default(Value);

			while (m_Unhandled.Count > 0)
			{
				var data = (PromiseData)m_Unhandled[0].Data;
				m_Unhandled.RemoveAt(0);

				if (data.Handled)
					continue;

				reason = data.Value;
				return true;
			}

			return false;
		}

		// ---- setTimeout and setInterval ----

		// By Due, and by Id among those that are due together. Before m_FirstTimer they are gone.
		readonly List<TimerData> m_Waiting = new List<TimerData>();
		int m_FirstTimer;
		double m_Clock; // ms
		int m_LastTimer, m_Turn;

		public void SetupTimers()
		{
			Method(Global, "setTimeout", 2, (r, at, n, to) => r.SetTimer(at, n, to, false));
			Method(Global, "setInterval", 2, (r, at, n, to) => r.SetTimer(at, n, to, true));
			Method(Global, "clearTimeout", 1, (r, at, n, to) => r.ClearTimer(at, n, to));
			Method(Global, "clearInterval", 1, (r, at, n, to) => r.ClearTimer(at, n, to));
		}

		bool SetTimer(int at, int count, int to, bool repeats)
		{
			JsFunction f;
			double delay = 0;

			if ((f = FunctionArgument(at, count, 0)) == null || count > 1 && !ToNumber(ref Stack[at + 2], out delay))
				return false;

			var timer = new TimerData { Id = ++m_LastTimer, Function = f, Arguments = new Value[Math.Max(0, count - 2)] };
			Array.Copy(Stack, at + 3, timer.Arguments, 0, timer.Arguments.Length);
			delay = delay > 0 ? Math.Min(delay, int.MaxValue) : 0; // NaN is 0 too
			timer.Period = repeats ? delay : -1;
			timer.Due = m_Clock + delay;
			Charge(120 + 16 * timer.Arguments.Length);
			AddTimer(timer);
			Stack[to].SetNumber(timer.Id);
			return Work(m_Waiting.Count >> 5);
		}

		void AddTimer(TimerData timer)
		{
			timer.Turn = m_Turn;
			int low = m_FirstTimer, high = m_Waiting.Count;

			while (low < high)
			{
				int middle = (low + high) / 2;

				if (m_Waiting[middle].Due <= timer.Due)
					low = middle + 1;
				else
					high = middle;
			}

			m_Waiting.Insert(low, timer);
		}

		bool ClearTimer(int at, int count, int to)
		{
			double id;

			if (!NumberArgument(at, count, 0, out id))
				return false;

			for (int k = m_FirstTimer; k < m_Waiting.Count; k++)
				if (m_Waiting[k].Id == id)
				{
					m_Waiting.RemoveAt(k);
					break;
				}

			return Work(m_Waiting.Count >> 2) && Return(to, Value.Undefined);
		}

		public void Advance(double seconds)
		{
			m_Turn++;

			if (seconds > 0 && !double.IsInfinity(seconds))
				m_Clock += 1000 * seconds;
		}

		// The next one whose time has come. One that was set since Advance waits for the next turn, so that a turn ends; an interval comes once in a turn.
		public TimerData NextTimer(long deadline)
		{
			TimerData timer = m_FirstTimer < m_Waiting.Count ? m_Waiting[m_FirstTimer] : null;

			// What has no time any more waits for the next turn. It is among the first then, so that nothing waits for ever.
			if (timer == null || timer.Due > m_Clock || timer.Turn == m_Turn || deadline != long.MaxValue && Stopwatch.GetTimestamp() > deadline)
				return null;

			m_Waiting[m_FirstTimer++] = null;

			if (m_FirstTimer > 16 && 2 * m_FirstTimer > m_Waiting.Count)
			{
				m_Waiting.RemoveRange(0, m_FirstTimer);
				m_FirstTimer = 0;
			}

			if (timer.Period >= 0)
			{
				timer.Due = Math.Max(timer.Due + timer.Period, m_Clock);
				AddTimer(timer);
			}

			return timer;
		}

		void VisitTimers(MemoryMeter meter)
		{
			for (int k = m_FirstTimer; k < m_Waiting.Count; k++)
			{
				TimerData timer = m_Waiting[k];
				meter.Count(100);
				meter.Add(timer.Function);
				meter.Add(timer.Arguments, timer.Arguments.Length);
			}
		}
	}
}
