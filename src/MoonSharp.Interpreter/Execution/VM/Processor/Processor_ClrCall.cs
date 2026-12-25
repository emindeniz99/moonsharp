using System;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// The call is done and its results are in their registers.
		const int CALL_DONE = -102;

		// Nothing is done: the call is one for Internal_ExecCall.
		const int NOT_DIRECT = -103;

		/// <summary>
		/// The call of the C# function in register <paramref name="at"/>, whose arguments follow it on top of the value stack:
		/// <see cref="Internal_ExecCall"/> without the copies. The results of a method, or of a function that reads its arguments where they are, go
		/// straight to their registers, and then this is CALL_DONE. NOT_DIRECT, or else where the code goes on.
		/// Not a part of RegisterLoop, where it would cost the calls of Lua functions.
		/// </summary>
		private int RegisterClrFunction(RegisterProto p, int pc, int bp, int at, int arguments, int resume)
		{
			ref RInstr ins = ref p.Code[pc - 1];
			int frameTop = bp + p.FrameSize;
			CallbackFunction callback = (CallbackFunction)m_ValueStack.Items[at].Object;
			int id = callback.BuiltinId;
			bool toRegisters = ins.Op == ROp.Call && ins.C >= 0;

			// setmetatable(t, mt) of a table without a metatable, which is how a class makes an object. TryFastCall has the others.
			if (id == BuiltinSetMetatable && arguments == 2)
			{
				ref LuaValue table = ref m_ValueStack.Items[at + 1];

				if (table.Type == DataType.Table && m_ValueStack.Items[at + 2].Type == DataType.Table && ((Table)table.Object).MetaTable == null
					&& !((Table)table.Object).ReadOnly && (!toRegisters || ins.C == 1))
				{
					((Table)table.Object).MetaTable = (Table)m_ValueStack.Items[at + 2].Object;
					m_ValueStack.Items[toRegisters ? bp + ins.B : at].Set(ref table);
					int left = toRegisters ? frameTop : at + 1;
					m_ValueStack.CropAtCount(left);
					m_ValueStack.Count = left;
					return toRegisters ? CALL_DONE : ins.Op == ROp.CallT ? resume + 2 : resume;
				}
			}

			bool starts = id == BuiltinPairs || id == BuiltinIndexPairs;

			if (starts && toRegisters && RegisterLoopStart(id, at + 1, arguments, bp + ins.B, ins.C))
			{
				// The argument can lie above the registers of this function, and those behind it still have the values that { a, b }
				// was made of: nothing else would let go of them while the loop runs.
				m_ValueStack.CropAtCount(frameTop);
				m_ValueStack.Count = frameTop;

				for (int k = Math.Max(at + 2, bp + ins.B + ins.C); k < frameTop; k++)
					if (m_ValueStack.Items[k].Object != null)
						m_ValueStack.Items[k].SetNil();

				return CALL_DONE;
			}

			// The loop has tried RegisterLibrary for those that it has.
			if (id != 0 && id < BuiltinNext && !(id >= BuiltinLen && toRegisters && ins.N >= 0)
				&& (m_Lua55 && id < BuiltinType ? TryFastCall55(id, arguments) : TryFastCall(id, arguments)))
			{
				ref LuaValue result = ref m_ValueStack.Items[at];

				// It left its result, one value or none, in the place of the function.
				if (!toRegisters || ins.C > 1 || m_ValueStack.Count != at + 1 || !(result.IsSingle || result.Type == DataType.Void))
					return ins.Op == ROp.CallT ? resume + 2 : resume;

				if (ins.C != 0)
				{
					if (result.Type == DataType.Void)
						result.SetNil();

					m_ValueStack.Items[bp + ins.B].Set(ref result);
				}

				m_ValueStack.Count = frameTop;
				return CALL_DONE;
			}

			// A function that is a method of C#. Asked after the library: its functions are none, and text programs call little else.
			bool method = callback.Method != null && (callback.ServesEveryObject
				? arguments > 0 && m_ValueStack.Items[at + 1].Type == DataType.UserData : callback.Method.Script == m_Script);

			if (!toRegisters || !(method || callback.ReadsArgumentsInPlace) || (id >= BuiltinNext && !starts) || arguments >= 64 || m_Debug.Profiler != null)
				return NOT_DIRECT;

			int call = p.Stack[pc - 1];

			ArgumentWork(arguments);

			ByteCode chunk = m_RunningChunk;
			Debugging.SourceRef sref = chunk.SourceOf(call);
			int depth = m_ExecutionStack.Count;
			int cCalls = m_ExecutionStack.Peek().CCalls;
			bool thisCall = chunk.Code[call].OpCode == OpCode.ThisCall;

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.ClrFunction = callback;
			frame.ReturnAddress = resume;
			frame.CallingSourceRef = sref;
			frame.BasePointer = -1;
			frame.ArgCount = arguments;
			frame.Flags = thisCall ? CallStackItemFlags.MethodCall : CallStackItemFlags.None;
			frame.CCalls = cCalls;

			ScriptExecutionContext context = CallContext(depth, callback, sref);
			int top = m_ValueStack.Count;
			CallbackArguments.StackArguments args = CallArguments(depth);
			DynValue ret;

			if (method)
			{
				object self = callback.ServesEveryObject ? ((UserData)m_ValueStack.Items[at + 1].Object).Object : callback.Method.Object;
				callback.SetArguments(context, args, m_ValueStack, at + 1, arguments, thisCall);
				ret = callback.Method.Overloads.PerformOverloadedCall(m_Script, self, context, args) ?? DynValue.Nil;
			}
			else
				ret = callback.InvokeOnStack(context, args, m_ValueStack, at + 1, arguments, thisCall);

			if (--m_Debug.CallsUntilClock <= 0)
				LookAtClock();

			int count = m_ValueStack.Count - top;

			if (count == 0 && ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) && IsOneResult(CallResult.Type))
			{
				if (m_Script.MemoryLimit != 0)
					ChargeResult(callback, CallResult, arguments);

				// An interrupt handler that calls Lua leaves CallResult as it is (Processor.Call).
				if (CallResult.Type == DataType.String)
					StringWork(((string)CallResult.Object).Length);

				if (ins.C != 0)
					m_ValueStack.Items[bp + ins.B].Set(ref CallResult);

				CallResult.SetNil();
				count = 1;
			}
			else if (count > 0 && ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) && CallResult.Object == m_ValueStack
				&& ValueStack.VarArgsStart(CallResult.Number) == top)
			{
				if (m_Script.MemoryLimit != 0)
					ChargeResult(callback, CallResult, arguments);

				CallResult.SetNil();

				for (int k = top; k < top + count; k++)
					StringWork(ref m_ValueStack.Items[k]);

				if (count >= 64)
					RegisterWork(count >> 2);

				RegisterResults(top, bp + ins.B, Math.Min(count, ins.C));
			}
			else if (count != 0 || !ReferenceEquals(ret, DynValue.Void))
				return ClrCallReturned(callback, context, ret, top, arguments, resume, call, null);

			m_ExecutionStack.RemoveLast();

			for (; count < ins.C; count++)
				m_ValueStack.Items[bp + ins.B + count].SetNil();

			// The arguments lie in registers, as those of a call of a Lua function do.
			m_ValueStack.CropAtCount(frameTop);
			m_ValueStack.Count = frameTop;
			return CALL_DONE;
		}

		/// <summary>
		/// pairs or ipairs of the table in register <paramref name="from"/>, for the <paramref name="wanted"/> registers from
		/// <paramref name="to"/> on. False with nothing changed for what has a metatable or is no table.
		/// </summary>
		private bool RegisterLoopStart(int id, int from, int count, int to, int wanted)
		{
			LuaValue[] items = m_ValueStack.Items;

			if (count != 1 || wanted < 3 || items[from].Type != DataType.Table || ((Table)items[from].Object).MetaTable != null)
				return false;

			// The table first: the results can lie over the function and its argument.
			items[to + 1].Set(ref items[from]);

			if (id == BuiltinPairs)
			{
				items[to].Set(CoreLib.TableIteratorsModule.Next.ToLuaValue());
				items[to + 2].SetNil();
			}
			else
			{
				items[to].Set(CoreLib.TableIteratorsModule.NextIndex.ToLuaValue());
				SetWhole(ref items[to + 2], 0);
			}

			for (int k = 3; k < wanted; k++)
				items[to + k].SetNil();

			return true;
		}

		/// <summary>
		/// What follows the return of a C# function whose frame is on top: <paramref name="ret"/> is what it returned,
		/// <paramref name="top"/> the height of the value stack before the call, for the rest see Internal_ExecCall.
		/// </summary>
		private int ClrCallReturned(CallbackFunction callback, ScriptExecutionContext ctx, DynValue ret, int top, int argsCount, int instructionPtr,
			int call, CallStackItemHandlers handlers)
		{
			if (ReferenceEquals(ret, ScriptExecutionContext.ErrorInContext))
			{
				// Only the loop's own call instruction can go on with the address of no instruction.
				if (call != NO_CALL)
					return ERROR_TRAP;

				throw TakeRaisedError();
			}

			bool inContext = ReferenceEquals(ret, ScriptExecutionContext.ResultInContext);
			LuaValue result = inContext ? ctx.TakeResult() : LuaValue.Nil;

			// Several results begin where the arguments end. Anything else above the arguments is what a callback
			// reserved with Return(x, y) and then did not return.
			if (m_ValueStack.Count > top && !(inContext && result.Object == m_ValueStack && ValueStack.VarArgsStart(result.Number) == top))
				result = DropAbandonedResults(top, inContext, result);

			if (m_Script.MemoryLimit != 0)
				ChargeResult(callback, inContext ? result : ret.ToLuaValue(), argsCount);

			if (!inContext && ret.NeedsEntering)
				EnterResult(ref ret, ref result, ref inContext);

			// Several results, above the arguments (ReserveResults).
			if (inContext && result.Object == m_ValueStack)
			{
				int first = ValueStack.VarArgsStart(result.Number);

				for (int k = first; k < m_ValueStack.Count; k++)
					StringWork(ref m_ValueStack[k]);

				if (call != NO_CALL && handlers == null && instructionPtr >= 0)
				{
					m_ExecutionStack.RemoveLast();
					m_FirstResult = first;
					m_ResultsFunction = first - argsCount - 1;
					m_ResultsAddress = instructionPtr;
					return RESULTS_TRAP;
				}

				result = TakeResultList(first);
			}

			m_ValueStack.RemoveLast(argsCount + 1);

			if (inContext)
				m_ValueStack.Push(result);
			else
				m_ValueStack.Push(ret);

			StringWork(ref m_ValueStack.Peek());

			if (handlers != null)
				return ClrCallWithHandlersReturned(instructionPtr);

			m_ExecutionStack.RemoveLast();

			return Internal_CheckForTailRequests(instructionPtr);
		}
	}
}
