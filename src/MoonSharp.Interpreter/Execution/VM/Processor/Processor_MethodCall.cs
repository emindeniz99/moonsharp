using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// RegisterReadMember has done nothing. Not NOT_FUSED, which is the same number as NO_ADDRESS.
		const int NOT_READ = -103;

		/// <summary>
		/// object.Name of a C# object, into a register: ExecIndex for a field or property, without the value stack. NOT_READ,
		/// with nothing done, for anything else.
		/// </summary>
		private int RegisterReadMember(RegisterProto p, int pc, int register, UserData ud, int resume)
		{
			int site = p.Code[pc - 1].C;
			FieldCache cache = p.Caches[site] ?? RegisterCache(p, pc, site);
			Interop.BasicDescriptors.IValueMemberDescriptor member = cache.ValueOf(ud);
			LuaValue value;

			if (member == null)
			{
				var descriptor = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;

				// object["Name"] is the indexer's, if there is one. A cache belongs to one instruction, so only here.
				if (descriptor == null || m_RunningChunk.Code[p.Stack[pc - 1]].OpCode != OpCode.IndexN)
					return NOT_READ;

				// Class.Function: the userdata keeps the function that the general path made.
				DynValue bound = descriptor.FindBoundMember(m_Script, ud, cache.Key);

				if (bound != null)
				{
					value = bound.ToLuaValue();
					goto found;
				}

				member = cache.LookupValue(descriptor, false);
			}

			if (member == null || !member.TryGetLuaValue(m_Script, ud.Object, out value))
				return NOT_READ;

			if (--m_Debug.CallsUntilClock <= 0)
				LookAtClock();

		found:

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
				member = descriptor != null && m_RunningChunk.Code[p.Stack[pc - 1]].OpCode == OpCode.IndexSetN ? cache.LookupValue(descriptor, true) : null;
			}

			if (member == null || !value.IsSingle || !member.TrySetLuaValue(m_Script, ud.Object, value))
				return false;

			if (--m_Debug.CallsUntilClock <= 0)
				LookAtClock();

			return true;
		}

		private static bool IsOneResult(DataType type)
		{
			return type != DataType.Tuple && type != DataType.Void && type != DataType.TailCallRequest && type != DataType.YieldRequest;
		}
	}
}
