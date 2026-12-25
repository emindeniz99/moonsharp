using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A class representing a script coroutine
	/// </summary>
	public sealed class Coroutine : RefIdObject, IScriptPrivateResource
	{
		/// <summary>
		/// Possible types of coroutine
		/// </summary>
		public enum CoroutineType
		{
			/// <summary>
			/// A valid coroutine
			/// </summary>
			Coroutine,
			/// <summary>
			/// No longer produced: a coroutine whose body is a CLR callback is a <see cref="Coroutine"/> now.
			/// </summary>
			ClrCallback,
			/// <summary>
			/// No longer produced: a coroutine whose body is a CLR callback is a <see cref="Coroutine"/> now.
			/// </summary>
			ClrCallbackDead,
			/// <summary>
			/// A recycled coroutine
			/// </summary>
			[System.Obsolete("Only Script.RecycleCoroutine makes it. Both go in a later version.")]
			Recycled
		}

		/// <summary>
		/// Gets the type of coroutine
		/// </summary>
		public  CoroutineType Type { get; private set; }

		private Processor m_Processor;

		internal Processor Processor { get { return m_Processor; } }

		internal Coroutine(Processor proc)
		{
			Type = CoroutineType.Coroutine;
			m_Processor = proc;
			m_Processor.AssociatedCoroutine = this;
			OwnerScript = proc.GetScript();
		}

		internal DynValue Recycle(Processor mainProcessor, Closure closure)
		{
#pragma warning disable 618 // until RecycleCoroutine goes
			Type = CoroutineType.Recycled;
#pragma warning restore 618
			return m_Processor.Coroutine_Recycle(mainProcessor, closure);
		}

		/// <summary>
		/// Gets this coroutine as a typed enumerable which can be looped over for resuming.
		/// Returns its result as DynValue(s)
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public IEnumerable<DynValue> AsTypedEnumerable()
		{
			if (Type != CoroutineType.Coroutine)
				throw new InvalidOperationException("Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead");

			while (this.State == CoroutineState.NotStarted || this.State == CoroutineState.Suspended || this.State == CoroutineState.ForceSuspended)
				yield return Resume();
		}


		/// <summary>
		/// Gets this coroutine as a typed enumerable which can be looped over for resuming.
		/// Returns its result as System.Object. Only the first element of tuples is returned.
		/// Only non-CLR coroutines can be resumed with this method. Use an overload of the Resume method accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public IEnumerable<object> AsEnumerable()
		{
			foreach(DynValue v in AsTypedEnumerable())
			{
				yield return v.ToScalar().ToObject();
			}
		}

		/// <summary>
		/// Gets this coroutine as a typed enumerable which can be looped over for resuming.
		/// Returns its result as the specified type. Only the first element of tuples is returned.
		/// Only non-CLR coroutines can be resumed with this method. Use an overload of the Resume method accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public IEnumerable<T> AsEnumerable<T>()
		{
			foreach(DynValue v in AsTypedEnumerable())
			{
				yield return v.ToScalar().ToObject<T>();
			}
		}

		/// <summary>
		/// The purpose of this method is to convert a MoonSharp/Lua coroutine to a Unity3D coroutine.
		/// This loops over the coroutine, discarding returned values, and returning null for each invocation.
		/// This means however that the coroutine will be invoked each frame.
		/// Only non-CLR coroutines can be resumed with this method. Use an overload of the Resume method accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public System.Collections.IEnumerator AsUnityCoroutine()
		{
#pragma warning disable 0219
			foreach (DynValue v in AsTypedEnumerable())
			{
				yield return null;
			}
#pragma warning restore 0219
		}

		/// <summary>
		/// Resumes the coroutine.
		/// Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public DynValue Resume(params DynValue[] args)
		{
			return ResumeValue(args).ToDynValue();
		}

		/// <summary>
		/// <see cref="Resume(DynValue[])"/> with the result as a VM value (coroutine.wrap).
		/// </summary>
		/// <param name="args">The arguments, or null for the one value <paramref name="single"/>.</param>
		/// <param name="single">One argument, which needs no list.</param>
		internal Execution.VM.LuaValue ResumeValue(DynValue[] args, Execution.VM.LuaValue single = default(Execution.VM.LuaValue))
		{
			if (args != null)
				this.CheckScriptOwnership(args);
			else
				Interop.Converters.TypedConversions.CheckOwnership(OwnerScript, ref single);

			if (Type == CoroutineType.Coroutine)
				return m_Processor.Coroutine_ResumeValue(args, single);
			else 
				throw new InvalidOperationException("Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead");
		}


		/// <summary>
		/// The resume of coroutine.resume and coroutine.wrap. A yield forced by <see cref="AutoYieldCounter"/> is
		/// for the host that drives the coroutine. A script has no host to hand it to, so the coroutine goes on
		/// until it yields or ends, as without a counter. One that the host left in a forced yield is not inside
		/// a call of coroutine.yield: it goes on as it is, and the values are dropped.
		/// </summary>
		/// <param name="script">The script that resumes. A coroutine runs on the stacks of its own script: one
		/// that another script was handed is refused, as a function of another script is.</param>
		/// <param name="canWait">Whether the script that resumes can wait for C# work with this coroutine. When it
		/// cannot (it runs in a plain call of the host), a wait is an error in the coroutine, in the line that waits.</param>
		internal Execution.VM.LuaValue ResumeFromScript(Script script, bool canWait, DynValue[] args, Execution.VM.LuaValue single = default(Execution.VM.LuaValue))
		{
			if (script != OwnerScript)
				throw new ScriptRuntimeException("attempt to resume a coroutine owned by another script");

			m_Processor.ResumerCannotWait = !canWait;

			try
			{
				Execution.VM.LuaValue result = ResumeValue(State == CoroutineState.ForceSuspended ? DynValue.NoValues : args, single);

				// A coroutine that waits for C# work is no busy loop: the request goes to the caller, which waits too.
				while (result.Type == DataType.YieldRequest && Awaited == null)
					result = ResumeValue(DynValue.NoValues);

				return result;
			}
			finally
			{
				m_Processor.ResumerCannotWait = false; // the host can: it sees Awaited
			}
		}

		/// <summary>
		/// The work of C# code that this coroutine waits for (<see cref="ScriptExecutionContext.Await(ScriptAwaitable)"/>),
		/// or null. The state is <see cref="CoroutineState.ForceSuspended"/> meanwhile. <c>CallAsync</c> resumes the
		/// coroutine by itself; a host that drives it with its own loop calls <see cref="Resume()"/> when
		/// <see cref="ScriptAwaitable.IsCompleted"/> is true, or simply in every frame: a resume before that runs nothing.
		/// </summary>
		public ScriptAwaitable Awaited
		{
			get { return m_Processor.Awaited; }
		}

		/// <summary>
		/// Ends a coroutine that is suspended or has not started: it is dead from now on, and none of its code runs
		/// any more, no error handler either. Of the variables to be closed that it has waiting (Lua 5.5), those whose
		/// __close is a C# function are closed, on the thread of this call. Work that it waits for is not stopped.
		/// </summary>
		public void Abandon()
		{
			AbandonWork();
		}

		/// <summary>
		/// <see cref="Abandon"/>, also for the coroutines that this one resumed and that wait for the same work. Returns
		/// the work, or null when there is none.
		/// </summary>
		internal ScriptAwaitable AbandonWork()
		{
			// The coroutines that this one resumed first: their variables to be closed were declared last.
			ScriptAwaitable awaited = Awaited;
			ScriptAwaitable work = awaited == null ? null : awaited.Abandon();
			m_Processor.Coroutine_Abandon();
			return work;
		}

		/// <summary>
		/// Resumes the coroutine.
		/// </summary>
		/// <param name="context">The ScriptExecutionContext.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		public DynValue Resume(ScriptExecutionContext context, params DynValue[] args)
		{
			this.CheckScriptOwnership(context);
			this.CheckScriptOwnership(args);

			if (Type == CoroutineType.Coroutine)
				return m_Processor.Coroutine_Resume(args);
			else
				throw ScriptRuntimeException.CannotResumeNotSuspended(CoroutineState.Dead);
		}

		/// <summary>
		/// Resumes the coroutine.
		/// Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead</exception>
		public DynValue Resume()
		{
			return Resume(DynValue.NoValues);
		}


		/// <summary>
		/// Resumes the coroutine.
		/// </summary>
		/// <param name="context">The ScriptExecutionContext.</param>
		/// <returns></returns>
		public DynValue Resume(ScriptExecutionContext context)
		{
			return Resume(context, DynValue.NoValues);
		}

		/// <summary>
		/// Resumes the coroutine.
		/// Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead.
		/// </summary>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		/// <exception cref="System.InvalidOperationException">Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead.</exception>
		public DynValue Resume(params object[] args)
		{
			if (Type != CoroutineType.Coroutine)
				throw new InvalidOperationException("Only non-CLR coroutines can be resumed with this overload of the Resume method. Use the overload accepting a ScriptExecutionContext instead");

			DynValue[] dargs = new DynValue[args.Length];

			for (int i = 0; i < dargs.Length; i++)
				dargs[i] = DynValue.FromObject(this.OwnerScript, args[i]);

			return Resume(dargs);
		}


		/// <summary>
		/// Resumes the coroutine
		/// </summary>
		/// <param name="context">The ScriptExecutionContext.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		public DynValue Resume(ScriptExecutionContext context, params object[] args)
		{
			DynValue[] dargs = new DynValue[args.Length];

			for (int i = 0; i < dargs.Length; i++)
				dargs[i] = DynValue.FromObject(context.GetScript(), args[i]);

			return Resume(context, dargs);
		}




		/// <summary>
		/// Gets the coroutine state.
		/// </summary>
		public CoroutineState State
		{
			get
			{
				return m_Processor.State;
			}
		}

		/// <summary>
		/// Gets the coroutine stack trace for debug purposes
		/// </summary>
		/// <param name="skip">The skip.</param>
		/// <param name="entrySourceRef">The entry source reference.</param>
		/// <returns></returns>
		public WatchItem[] GetStackTrace(int skip, SourceRef entrySourceRef = null)
		{
			if (this.State != CoroutineState.Running && this.State != CoroutineState.Main)
			{
				entrySourceRef = m_Processor.GetCoroutineSuspendedLocation();
			}

			List<WatchItem> stack = m_Processor.Debugger_GetCallStack(entrySourceRef);
			skip = Math.Min(Math.Max(skip, 0), stack.Count);
			return stack.GetRange(skip, stack.Count - skip).ToArray();
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		/// <value>
		/// The script owning this resource.
		/// </value>
		/// <exception cref="System.NotImplementedException"></exception>
		public Script OwnerScript
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets or sets the automatic yield counter.
		/// </summary>
		/// <value>
		/// The automatic yield counter.
		/// </value>
		public long AutoYieldCounter
		{
			get { return m_Processor.AutoYieldCounter; }
			set { m_Processor.AutoYieldCounter = value; }
		}
	}
}
