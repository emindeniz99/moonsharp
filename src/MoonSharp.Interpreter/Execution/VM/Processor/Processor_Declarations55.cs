using MoonSharp.Interpreter.CoreLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	// Two declarations of Lua 5.5 that need the VM: the table of a named vararg parameter ('function f(...t)')
	// and the check of 'global name = value'.
	sealed partial class Processor
	{
		private static void CheckNewGlobal(ref LuaValue value, object name)
		{
			if (value.ToScalar().Type != DataType.Nil)
				throw new ScriptRuntimeException("global '{0}' already defined", name);
		}

		/// <summary>
		/// The table of '...', which is on the value stack, takes its place, or with <paramref name="pack"/> false the values of
		/// that table the place of the table.
		/// </summary>
		private void ExecVarArgTable(bool pack)
		{
			if (pack)
			{
				// The extra arguments as a table with their count in n (ltm.c, createvarargtab).
				LuaValue extra = m_ValueStack.Pop();
				int start = ValueStack.VarArgsStart(extra.Number);
				int count = ValueStack.VarArgsCount(extra.Number);
				Table table = new Table(m_Script);

				for (int k = 0; k < count; k++)
					table.Set(k + 1, m_ValueStack.Items[start + k].ToDynValue());

				table.Set("n", DynValue.NewInteger(count));
				m_ValueStack.Push(DynValue.NewTable(table));
			}
			else
			{
				// '...': what the table holds now (ltm.c, getnumargs).
				// A dump can take the values of any local this way, so what is no table has no 'n' either.
				Table table = m_ValueStack.Pop().ToDynValue().Table;
				DynValue n = table != null ? table.RawGet("n") : null;

				if (n == null || !n.IsInteger || n.Integer < 0 || n.Integer > TableModule.MaxUnpackResults)
					throw new ScriptRuntimeException("vararg table has no proper 'n'");

				// The script chooses n: a million values from an empty table are work too.
				LibraryWork((int)n.Integer >> 2);
				DynValue[] values = new DynValue[(int)n.Integer];

				for (int k = 0; k < values.Length; k++)
					values[k] = table.RawGet(k + 1) ?? DynValue.Nil;

				m_ValueStack.Push(DynValue.NewTuple(values));
			}
		}
	}
}
