using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// count.sh compiles this into a copy of the interpreter, whose loop calls <see cref="Count"/> before each register instruction:
	/// which way t[k] and t[k] = v go.
	/// </summary>
	public static class ListAccess
	{
		static readonly string[] s_Names = {
			"instructions",
			"read: array", "read: list of numbers", "read: nil, no metatable", "read: hash part, integer key", "read: float key", "read: other key", "read: metatable asked", "read: no table",
			"write: array", "write: list of numbers", "write: append, room in the array", "write: append, room in the list", "write: append, first or grows", "write: append, other",
			"write: other new integer key", "write: hash part, integer key", "write: nil", "write: float key", "write: other key", "write: metatable asked", "write: no table",
			"write: t[#t + 1] of any kind", "length of a table", "length of a table, border open",
		};
		static readonly long[] s_Counts = new long[s_Names.Length];
		static bool s_Exits;

		static void Add(string name)
		{
			s_Counts[Array.IndexOf(s_Names, name)]++;
		}

		internal static void Count(RegisterProto p, int pc, LuaValue[] items, int bp)
		{
			// Of any program: LIST_ACCESS_OUT names a folder that gets a file for each process.
			if (!s_Exits)
			{
				s_Exits = true;
				string folder = Environment.GetEnvironmentVariable("LIST_ACCESS_OUT");

				if (!string.IsNullOrEmpty(folder))
					AppDomain.CurrentDomain.ProcessExit += (o, e) => System.IO.File.WriteAllText(System.IO.Path.Combine(folder, Guid.NewGuid().ToString("N")), Text("program"));
			}

			s_Counts[0]++;
			RInstr i = p.Code[pc];

			if (i.Op == ROp.LenI && items[bp + i.B].Type == DataType.Table)
			{
				Add("length of a table");

				if ((((Table)items[bp + i.B].Object).m_Flags & Table.LengthOpenFlag) != 0)
					Add("length of a table, border open");
			}

			bool read = i.Op == ROp.GetTableI;

			if (!read && i.Op != ROp.SetTableI)
				return;

			LuaValue target = items[bp + (read ? i.B : i.A)];
			int k = read ? i.C : i.B;
			LuaValue key = k >= 0 ? items[bp + k] : p.K[~k];
			LuaValue value = read ? default(LuaValue) : i.C >= 0 ? items[bp + i.C] : p.K[~i.C];

			if (target.Type != DataType.Table)
			{
				Add(read ? "read: no table" : "write: no table");
				return;
			}

			Table t = (Table)target.Object;

			if (!read && pc >= 2 && p.Code[pc - 1].Op == ROp.AddIK && p.Code[pc - 2].Op == ROp.LenI && p.Code[pc - 2].B == i.A && p.Code[pc - 1].A == i.B)
				Add("write: t[#t + 1] of any kind");

			// A computed value stands between: t[#t + 1] = f().
			else if (!read && i.B >= p.Locals)
			{
				for (int k2 = pc - 1; k2 > 0 && k2 > pc - 60; k2--)
				{
					if (p.Code[k2].Op == ROp.AddIK && p.Code[k2].A == i.B)
					{
						if (p.Code[k2 - 1].Op == ROp.LenI && p.Code[k2 - 1].B == i.A)
							Add("write: t[#t + 1] of any kind");

						break;
					}
				}
			}

			string kind = read ? "read: " : "write: ";

			if (key.Type != LuaValue.IntegerType)
			{
				Add(kind + (key.Type == DataType.Number ? "float key" : "other key"));
				return;
			}

			long n = key.Integer;
			LuaValue there = t.RawGetValue(ref key);

			if (read)
			{
				Add(there.Type == DataType.Nil ? (t.MetaTable != null ? "read: metatable asked" : "read: nil, no metatable")
					: t.m_List != null && n <= t.m_Prefix ? "read: list of numbers" : t.m_Array != null && n <= t.m_Array.Length ? "read: array" : "read: hash part, integer key");
				return;
			}

			if (there.Type == DataType.Nil && t.MetaTable != null)
				Add("write: metatable asked");
			else if (value.Type == DataType.Nil)
				Add("write: nil");
			else if (there.Type != DataType.Nil)
				Add(t.m_List != null && value.Type == t.ListType ? "write: list of numbers" : t.m_Array != null && n <= t.m_Array.Length ? "write: array" : t.m_List != null ? "write: array" : "write: hash part, integer key");
			else if (n != t.Length + 1)
				Add("write: other new integer key");
			else if (n != t.m_Prefix + 1 || t.m_Count != 0 || t.m_Pending != null && t.m_Pending.Count > 0)
				Add("write: append, other");
			else if (t.m_List != null && value.Type == t.ListType && n <= t.m_List.Length)
				Add("write: append, room in the list");
			else if (t.m_Array != null && n <= t.m_Array.Length)
				Add("write: append, room in the array");
			else
				Add("write: append, first or grows");
		}

		public static void Reset()
		{
			Array.Clear(s_Counts, 0, s_Counts.Length);
		}

		public static string Text(string name)
		{
			System.Text.StringBuilder text = new System.Text.StringBuilder();

			for (int k = 0; k < s_Names.Length; k++)
				text.Append(name + "\t" + s_Names[k] + "\t" + s_Counts[k] + "\n");

			return text.ToString();
		}
	}
}
