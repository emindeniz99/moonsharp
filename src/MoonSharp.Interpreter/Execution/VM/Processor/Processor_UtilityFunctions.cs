namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// Returns -1 when there is no such metamethod. Other negative values are results of the call
		// (YIELD_SPECIAL_TRAP).
		private int Internal_InvokeUnaryMetaMethod(LuaValue op1, string eventName, int bit, int instructionPtr)
		{
			LuaValue m = default(LuaValue);
			bool found = false;

			if (op1.Type == DataType.UserData)
			{
				DynValue d = UserDataMetamethod((UserData)op1.Object, eventName, bit);

				if (d != null)
				{
					m = d.ToLuaValue();
					found = true;
				}
			}

			if (!found)
			{
				var op1_MetaTable = GetMetatable(op1);

				if (op1_MetaTable != null)
					found = RawGetMetamethod(op1_MetaTable, eventName, bit, out m);
			}

			if (found)
			{
				m_ValueStack.Push(m);
				m_ValueStack.Push(op1);
				m_ValueStack.Push(op1); // Lua passes the operand of a unary operator twice
				return Internal_ExecCall(2, instructionPtr, metamethod: true);
			}
			else
			{
				return -1;
			}
		}

		private int Internal_InvokeBinaryMetaMethod(LuaValue l, LuaValue r, string eventName, int bit, int instructionPtr)
		{
			LuaValue m;

			if (GetBinaryMetamethod(l, r, eventName, bit, out m))
			{
				m_ValueStack.Push(m);
				m_ValueStack.Push(l);
				m_ValueStack.Push(r);
				return Internal_ExecCall(2, instructionPtr, metamethod: true);
			}
			else
			{
				return -1;
			}
		}

	}
}
