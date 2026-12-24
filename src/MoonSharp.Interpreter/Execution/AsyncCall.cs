using System;
using System.Threading;
using System.Threading.Tasks;

namespace MoonSharp.Interpreter.Execution
{
	/// <summary>
	/// Drives a coroutine for <c>CallAsync</c>, <c>DoStringAsync</c> and <c>ResumeAsync</c>: each time the coroutine
	/// waits for C# work (<see cref="Coroutine.Awaited"/>), it asks to be called when the work is done and resumes
	/// the coroutine then, on the thread of the caller's <see cref="SynchronizationContext"/> when there is one.
	/// One object for a call that waits; a call that never waits makes none.
	/// </summary>
	internal sealed class AsyncCall
	{
		// Running: the script runs, or is about to. Registering: OnCompleted is being called. Waiting: the work
		// will call back. Signaled: it called back before Registering ended. Done: the task has its result.
		const int Running = 0, Registering = 1, Waiting = 2, Signaled = 3, Done = 4;

		static readonly SendOrPostCallback s_Resume = state => ((AsyncCall)state).Resume();
		static readonly SendOrPostCallback s_Cancel = state => ((AsyncCall)state).Cancel();
		static readonly Action<object> s_Cancelled = state => ((AsyncCall)state).Cancelled();

		readonly Coroutine m_Coroutine;
		// For ResumeAsync a yield of the coroutine is a result; for a call it has nobody to go to.
		readonly bool m_YieldIsResult;
		readonly TaskCompletionSource<DynValue> m_Task = new TaskCompletionSource<DynValue>();
		readonly SynchronizationContext m_Context = SynchronizationContext.Current;
		readonly CancellationToken m_Token;
		readonly Action m_Continuation;
		CancellationTokenRegistration m_Registration;
		int m_State;
		// The work that a cancelled call waited for, until its result is taken.
		ScriptAwaitable m_Late;

		private AsyncCall(Coroutine coroutine, bool yieldIsResult, CancellationToken token)
		{
			m_Coroutine = coroutine;
			m_YieldIsResult = yieldIsResult;
			m_Token = token;
			m_Continuation = Completed;
		}

		/// <summary>
		/// Resumes <paramref name="coroutine"/> with <paramref name="args"/> on this thread and returns a task
		/// for what it returns (or yields, with <paramref name="yieldIsResult"/>). Errors are the task's.
		/// </summary>
		public static Task<DynValue> Start(Coroutine coroutine, DynValue[] args, bool yieldIsResult, CancellationToken token)
		{
			DynValue result;

			try
			{
				token.ThrowIfCancellationRequested();
				result = coroutine.Resume(args);

				if (result.Type != DataType.YieldRequest)
					result = Result(coroutine, result, yieldIsResult);
			}
			catch (Exception ex)
			{
				var failed = new TaskCompletionSource<DynValue>();

				if (ex is OperationCanceledException)
					failed.SetCanceled();
				else
					failed.SetException(ex);

				return failed.Task;
			}

			if (result.Type != DataType.YieldRequest)
				return Task.FromResult(result);

			AsyncCall call = new AsyncCall(coroutine, yieldIsResult, token);

			if (token.CanBeCanceled)
				call.m_Registration = token.Register(s_Cancelled, call);

			call.Drive(result);
			return call.m_Task.Task;
		}

		private static DynValue Result(Coroutine coroutine, DynValue result, bool yieldIsResult)
		{
			if (yieldIsResult || coroutine.State != CoroutineState.Suspended)
				return result;

			// coroutine.yield where the main coroutine of a plain call would be
			coroutine.Abandon();
			throw new ScriptRuntimeException("attempt to yield from outside a coroutine (a function that CallAsync runs has nobody to yield to: use coroutine.wrap, or ResumeAsync)");
		}

		// On the script's thread, in the state Running, with what the last resume returned, or null to resume first.
		private void Drive(DynValue result)
		{
			try
			{
				while (true)
				{
					if (result == null)
						result = m_Coroutine.Resume();

					if (result.Type != DataType.YieldRequest)
					{
						result = Result(m_Coroutine, result, m_YieldIsResult);
						break;
					}

					ScriptAwaitable awaited = m_Coroutine.Awaited;

					if (awaited != null && !awaited.IsCompleted)
					{
						Volatile.Write(ref m_State, Registering);
						awaited.OnCompleted(m_Continuation);

						if (Interlocked.CompareExchange(ref m_State, Waiting, Registering) == Registering)
						{
							// a cancellation that came while the state was not Waiting found nothing to stop
							if (m_Token.IsCancellationRequested)
								Cancel();

							return;
						}

						// The work was done before OnCompleted returned: go on here.
						Volatile.Write(ref m_State, Running);
					}

					if (m_Token.IsCancellationRequested)
					{
						Volatile.Write(ref m_State, Waiting);
						Cancel();
						return;
					}

					result = null;
				}
			}
			catch (Exception ex)
			{
				Volatile.Write(ref m_State, Done);
				m_Registration.Dispose();
				m_Task.TrySetException(ex);
				return;
			}

			Volatile.Write(ref m_State, Done);
			m_Registration.Dispose();
			m_Task.TrySetResult(result);
		}

		// The work is done: on whichever thread completed it.
		private void Completed()
		{
			if (Interlocked.CompareExchange(ref m_State, Signaled, Registering) == Registering)
				return;

			// A task that completes on a pool thread must not touch the Script there.
			if (m_Context != null && SynchronizationContext.Current != m_Context)
				m_Context.Post(s_Resume, this);
			else
				Resume();
		}

		private void Resume()
		{
			if (Interlocked.CompareExchange(ref m_State, Running, Waiting) == Waiting)
				Drive(null);
			else
				TakeLate(); // Done: the call was cancelled meanwhile
		}

		/// <summary>
		/// Takes the result of work whose call was cancelled, once, and drops it: a task's exception is observed
		/// (nobody else will ask for it), and a pooled source gets the one GetResult that gives it back.
		/// </summary>
		private void TakeLate()
		{
			ScriptAwaitable late = Volatile.Read(ref m_Late);

			if (late == null || !late.IsCompleted || Interlocked.CompareExchange(ref m_Late, null, late) != late)
				return;

			try
			{
				late.GetResult(m_Coroutine.OwnerScript);
			}
			catch (Exception)
			{
				// the call it belonged to has ended as cancelled
			}
		}

		// The token was cancelled: on whichever thread did it.
		private void Cancelled()
		{
			if (m_Context != null && SynchronizationContext.Current != m_Context)
				m_Context.Post(s_Cancel, this);
			else
				Cancel();
		}

		/// <summary>
		/// Ends a call that waits: the coroutine is dead and runs no code any more. A script that runs is stopped
		/// before its next resume, or by the interrupt handler.
		/// </summary>
		private void Cancel()
		{
			if (Interlocked.CompareExchange(ref m_State, Done, Waiting) != Waiting)
				return;

			ScriptAwaitable late = m_Coroutine.Awaited;
			m_Coroutine.Abandon();
			m_Registration.Dispose();
			m_Task.TrySetCanceled();

			// The work goes on, and its continuation comes here when it is done.
			Volatile.Write(ref m_Late, late);
			TakeLate();
		}
	}
}
