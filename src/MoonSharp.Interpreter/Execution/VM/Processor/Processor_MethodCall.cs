using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// The call is done and its result is in its register.
		const int METHOD_DONE = -102;

		// RegisterReadMember has done nothing. Not NOT_FUSED, which is the same number as NO_ADDRESS.
		const int NOT_READ = -103;

		/// <summary>
		/// object:Method(...) of register code: <see cref="Internal_ExecCall"/> for the callback that serves every object
		/// (OverloadedMethodMemberDescriptor.MethodCallback), whose frame has no handlers. One result goes from the C#
		/// function to its register, where the way for every call copies it three times. Everything else ends in
		/// <see cref="ClrCallReturned"/>, as every call. The function is at <paramref name="at"/>, the object after it.
		/// </summary>
		private int RegisterMethodCall(CallbackFunction callback, int at, int argsCount, int instructionPtr, int call, ref RInstr ins, int bp, int frameTop)
		{
			UserData self = (UserData)m_ValueStack.Items[at + 1].Object;
			Debugging.SourceRef sref = GetCurrentSourceRef(call);
			int depth = m_ExecutionStack.Count;
			int cCalls = m_ExecutionStack.Peek().CCalls;

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.ClrFunction = callback;
			frame.ReturnAddress = instructionPtr;
			frame.CallingSourceRef = sref;
			frame.BasePointer = -1;
			frame.ArgCount = argsCount;
			frame.Flags = CallStackItemFlags.MethodCall;
			frame.CCalls = cCalls;

			ScriptExecutionContext context = CallContext(depth, callback, sref);
			CallbackArguments.StackArguments args = CallArguments(depth);
			int top = m_ValueStack.Count;

			// As CallbackFunction.InvokeOnStack: the first argument is a userdata here.
			args.ColonCall = true;
			args.Reuse(m_ValueStack, at + 1, argsCount, m_Script.Options.ColonOperatorClrCallbackBehaviour != ColonOperatorBehaviour.TreatAsColon);

			DynValue ret = callback.Method.PerformOverloadedCall(m_Script, self.Object, context, args) ?? DynValue.Nil;

			bool none = ReferenceEquals(ret, DynValue.Void);

			if (!(none || ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) && IsOneResult(CallResult.Type)) || m_ValueStack.Count != top || m_Script.MemoryLimit != 0)
				return ClrCallReturned(callback, context, ret, top, argsCount, instructionPtr, call, null);

			if (none)
				CallResult.SetNil();
			else if (CallResult.Type == DataType.String)
				StringWork(ref CallResult);

			m_ExecutionStack.RemoveLast();

			// The arguments lie in registers of the frame, as those of a call of a Lua function do.
			if (ins.C != 0)
				m_ValueStack.Items[bp + ins.B].Set(ref CallResult);

			CallResult.SetNil();
			m_ValueStack.Count = frameTop;
			return METHOD_DONE;
		}

		/// <summary>
		/// object.Name of a C# object, into a register: ExecIndex for a field or property, without the value stack. NOT_READ,
		/// with nothing done, for anything else.
		/// </summary>
		private int RegisterReadMember(RegisterProto p, int pc, int register, UserData ud, int resume)
		{
			int site = p.Code[pc - 1].C;
			FieldCache cache = p.Caches[site] ?? RegisterCache(p, pc, site);
			Interop.BasicDescriptors.IValueMemberDescriptor member = cache.ValueOf(ud);

			if (member == null)
			{
				var descriptor = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
				member = descriptor != null ? cache.LookupValue(descriptor, false) : null;
			}

			LuaValue value;

			if (member == null || !member.TryGetLuaValue(m_Script, ud.Object, out value))
				return NOT_READ;

			if (m_Script.MemoryLimit != 0)
				m_Script.ChargeValue(ref value);

			if (!value.IsSingle)
			{
				m_ValueStack.Push(value);
				return resume;
			}

			// Read now: a getter can call Lua, which can need a larger stack.
			m_ValueStack.Items[register].Set(ref value);
			return NO_ADDRESS;
		}

		/// <summary>
		/// object.Name = value of a C# object, as <see cref="RegisterReadMember"/>. False when nothing is done.
		/// </summary>
		private bool RegisterWriteMember(RegisterProto p, int pc, UserData ud, ref LuaValue value)
		{
			int site = p.Code[pc - 1].B;
			FieldCache cache = p.Caches[site] ?? RegisterCache(p, pc, site);
			Interop.BasicDescriptors.IValueMemberDescriptor member = cache.ValueOf(ud);

			if (member == null)
			{
				var descriptor = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
				member = descriptor != null ? cache.LookupValue(descriptor, true) : null;
			}

			return member != null && value.IsSingle && member.TrySetLuaValue(m_Script, ud.Object, value);
		}

		private static bool IsOneResult(DataType type)
		{
			return type != DataType.Tuple && type != DataType.Void && type != DataType.TailCallRequest && type != DataType.YieldRequest;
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
