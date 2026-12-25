using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Diagnostics;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter.Execution.VM
{
	// What ScriptProfiler asks of the VM. It looks only where nothing is half done: between two instructions, where the
	// interrupt handler is called too, and after a C# function has returned and before its frame goes.
	sealed partial class Processor
	{
		internal ScriptProfiler Profiler { get { return m_Debug.Profiler; } }

		internal void SetProfiler(ScriptProfiler profiler)
		{
			m_Debug.Profiler = profiler;

			// From a function that the script called: the running loop asks at its next instruction.
			if (profiler != null && m_Debug.EntryDepth > 0)
			{
				m_Debug.Rearm(0);
				profiler.Due += m_Debug.Executed;
			}
		}

		// The instructions of this call count for the next one: the calls of a game's frames are short.
		private void LeaveProfiler()
		{
			m_Debug.Profiler.Leave();

			if (m_Debug.EntryDepth == 1)
				m_Debug.Profiler.Due = Math.Max(1, m_Debug.Profiler.Due - (m_Debug.Executed + m_Debug.Armed - m_Debug.Countdown));
		}

		// A call of a C# function that the profiler wants the time of: Profiler != null && --callback.ProfilerSkip < 0. The other
		// calls go the way they go without a profiler.
		private DynValue InvokeTimed(CallbackFunction callback, ScriptExecutionContext ctx, DynValue[] args, CallbackArguments.StackArguments inPlace, int first, int count, bool isMethodCall)
		{
			callback.ProfilerSkip = 0; // was -1
			ScriptProfiler profiler = m_Debug.Profiler;
			UserData self = isMethodCall && count > 0 ? m_ValueStack[first].Object as UserData : null;
			ScriptProfiler.ClrCall call = profiler.BeginClr(m_Debug.EntryDepth);

			DynValue result = null;

			try
			{
				result = args == null
					? callback.InvokeOnStack(ctx, inPlace, m_ValueStack, first, count, isMethodCall)
					: callback.InvokeFromProcessor(ctx, args, isMethodCall);
			}
			finally
			{
				if (result == null && m_Debug.Profiler == profiler)
					profiler.AbandonClr(ref call);
			}

			// the function can have turned it off
			if (result != null && m_Debug.Profiler == profiler)
				profiler.EndClr(this, ref call, callback, self != null ? self.Descriptor : null);

			return result;
		}

		/// <summary>
		/// Gives a sample the functions that run: on this stack, and on those of the coroutines and the main code below it.
		/// <paramref name="callback"/> is the C# function at work, if one is, on an object of <paramref name="type"/>.
		/// </summary>
		internal void Profile(ScriptProfiler profiler, long ticks, CallbackFunction callback, IUserDataDescriptor type)
		{
			profiler.BeginSample();
			bool atWork = true;
			int first = 0;

			if (callback != null)
			{
				profiler.Add(callback.Name ?? "?", 0, type, ticks, true);
				atWork = false;

				// the frame of pcall(f) is that of pcall
				if (m_ExecutionStack.Peek().ClrFunction == callback)
					first = 1;
			}

			ProfileStack(profiler, ticks, first, ref atWork);

			Processor main = m_Parent ?? this;
			GrowingArray<Processor> coroutines = main.m_CoroutinesStack;

			for (int i = coroutines.Count - 1; i >= 0; i--)
			{
				if (coroutines[i] != this)
					coroutines[i].ProfileStack(profiler, ticks, 0, ref atWork);
			}

			if (main != this)
				main.ProfileStack(profiler, ticks, 0, ref atWork);
		}

		private void ProfileStack(ScriptProfiler profiler, long ticks, int first, ref bool atWork)
		{
			for (int i = first; i < m_ExecutionStack.Count; i++)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(i);

				if (frame.ClrFunction != null)
					profiler.Add(frame.ClrFunction.Name ?? "?", 0, null, ticks, atWork);
				else if (frame.Function != null)
					profiler.Add(frame.Function.Chunk, frame.Function.EntryPointByteCodeLocation, null, ticks, atWork);
				else
					continue;

				atWork = false;
			}
		}
	}
}
