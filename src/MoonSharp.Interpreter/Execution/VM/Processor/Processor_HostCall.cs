using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// The calling location of every typed call's frame. Call creates one per call (48 bytes); nothing
		// changes a CLR location (the debugger only shows it), so one instance serves all.
		static readonly SourceRef s_HostCallLocation = SourceRef.GetClrLocation();

		/// <summary>
		/// Calls a Lua function from C# with up to four arguments already converted to VM values, and returns
		/// its result as a VM value: what <see cref="Call"/> does with a <see cref="DynValue"/> array, without
		/// the array and without a <see cref="DynValue"/> per argument or for the result. Used by the typed
		/// calls of <see cref="Closure"/>.
		/// </summary>
		/// <remarks>
		/// The arguments come by reference: a copy of four structs of 24 bytes for every caller on the way costs more
		/// than pushing them. References past <paramref name="argCount"/> are not read.
		/// </remarks>
		internal LuaValue CallFromHost(Closure function, int argCount, ref LuaValue a1, ref LuaValue a2, ref LuaValue a3, ref LuaValue a4)
		{
			GrowingArray<Processor> coroutinesStack = m_Parent != null ? m_Parent.m_CoroutinesStack : this.m_CoroutinesStack;

			if (coroutinesStack.Count > 0 && coroutinesStack[coroutinesStack.Count - 1] != this)
				return coroutinesStack[coroutinesStack.Count - 1].CallFromHost(function, argCount, ref a1, ref a2, ref a3, ref a4);

			if (function.OwnerScript != m_Script)
				throw FunctionOfAnotherScript();

			NativeThread thread = EnterProcessor();
			int registers = m_RegisterTop;

			int valueStackBase = m_ValueStack.Count;
			int executionStackBase = m_ExecutionStack.Count;

			// A callback that made its result with ScriptExecutionContext.Return and calls Lua before it returns:
			// the functions of that call leave their results in the same place.
			LuaValue pending = CallResult;

			try
			{
				var stopwatch = this.m_Script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Execution);

				bool canYield = m_CanYield;
				m_CanYield = false;
				bool completed = false;
				ByteCode running = m_RunningChunk;

				try
				{
					m_ValueStack.PushObject(DataType.Function, function);

					// As Internal_AdjustTuple: a tuple (only a DynValue argument can be one) gives its first
					// value, or all of them when it is the last argument.
					int pushed = 0;
					if (argCount >= 1) pushed += PushHostArgument(ref a1, argCount == 1);
					if (argCount >= 2) pushed += PushHostArgument(ref a2, argCount == 2);
					if (argCount >= 3) pushed += PushHostArgument(ref a3, argCount == 3);
					if (argCount >= 4) pushed += PushHostArgument(ref a4, argCount == 4);

					ref CallStackItem frame = ref m_ExecutionStack.Push();
					frame.BasePointer = m_ValueStack.Count;
					frame.ArgCount = pushed;
					frame.Debug_EntryPoint = function.EntryPointByteCodeLocation;
					frame.ReturnAddress = -1;
					frame.SetFunction(function);
					frame.CallingSourceRef = s_HostCallLocation;
					frame.Flags = CallStackItemFlags.CallEntryPoint;

					LuaValue result = Processing_LoopValue(function.EntryPointByteCodeLocation);
					completed = true;
					return result;
				}
				catch (System.Exception ex) when (NoteLeaving(ex))
				{
					throw; // not reached, as in Call
				}
				finally
				{
					// As in Call: drop what a failed call left on the stacks.
					if (!completed)
					{
						DropFailedCall(valueStackBase, executionStackBase);
					}

					m_CanYield = canYield;

					if (executionStackBase > 0 && m_RunningChunk != running)
						m_RunningChunk = running;

					if (stopwatch != null)
						stopwatch.Dispose();
				}
			}
			finally
			{
				CallResult.Set(pending);
				LeaveProcessor(thread);

				if (m_RegisterTop == 0)
					m_RegisterTop = registers;
			}
		}

		internal LuaValue CallFromHost(Closure function)
		{
			LuaValue none = default(LuaValue);
			return CallFromHost(function, 0, ref none, ref none, ref none, ref none);
		}

		private int PushHostArgument(ref LuaValue value, bool last)
		{
			if (value.Type != DataType.Tuple)
			{
				m_ValueStack.PushSlot().Set(ref value);
				return 1;
			}

			if (!last)
			{
				m_ValueStack.Push(value.TupleValue.ToScalar().ToLuaValue(m_Script));
				return 1;
			}

			return PushHostArguments(value.TupleValue.Tuple);
		}

		/// <summary>
		/// Pushes the arguments of a call from C# and returns how many values it pushed: what
		/// <see cref="Internal_AdjustTuple"/> gives, without its array. A tuple gives its first value, or all of
		/// them when it is the last argument.
		/// </summary>
		private int PushHostArguments(DynValue[] args)
		{
			int pushed = 0;

			while (args != null && args.Length > 0)
			{
				int last = args.Length - 1;

				for (int i = 0; i < last; i++)
					m_ValueStack.Push(args[i].ToScalar().ToLuaValue(m_Script));

				pushed += last;

				if (args[last].Type != DataType.Tuple)
				{
					m_ValueStack.Push(args[last].ToLuaValue(m_Script));
					return pushed + 1;
				}

				args = args[last].Tuple;
			}

			return pushed;
		}
	}
}
