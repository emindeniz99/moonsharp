#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
using System;
using System.Threading;

namespace JsEngine
{
	// In the editor and in development builds a thread takes the engine before it changes anything in it, and one that meets another gets an error. Without the symbols above
	// neither these methods nor the calls of them are in the program: `Used` looks then, which is enough for a mistake that happens often, and is no lock.
	public sealed partial class Engine
	{
		int m_Holder, m_Holds; // the thread that is in the engine, 0: none; and how many of its calls are open, each in the one before

		partial void Hold()
		{
			if (m_Runtime == null)
				return; // `Used` says so

			int me = Environment.CurrentManagedThreadId, holder = Interlocked.CompareExchange(ref m_Holder, me, 0);

			if (holder != 0 && holder != me)
				throw new InvalidOperationException("Thread " + me + " calls a JavaScript engine while thread " + holder + " is in it. Only one at a time may: run scripts, call their functions and "
					+ "raise the events they listen to on one thread, in Unity the main thread. A Task may end on any thread");

			m_Holds++;
		}

		partial void LetGo()
		{
			if (m_Holds > 0 && --m_Holds == 0)
				Volatile.Write(ref m_Holder, 0);
		}

		internal void HoldForCall() { Hold(); }
		internal void LetGoOfCall() { LetGo(); }
	}
}
#endif
