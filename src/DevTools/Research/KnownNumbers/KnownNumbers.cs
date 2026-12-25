using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// count.sh compiles this file into a copy of the interpreter, whose loop then calls <see cref="Count"/> before each
	/// instruction. Report says how many of the counted instructions have operands whose kind of number is certain
	/// from the code of their function alone: what no compiler that looks at one function can exceed, unless it copies code.
	/// </summary>
	public static class KnownNumbers
	{
		// What a register holds, for certain. Number: an integer or a float, either.
		enum Kind : byte { Unreached, Integer, Float, Number, Unknown }

		sealed class Counts
		{
			public RegisterProto Proto;
			public SymbolRef[] Symbols;
			public long[] Runs;
			public long[] Seen; // four for each instruction: two integers, two floats, one of each, anything else
		}

		sealed class Row
		{
			public long Runs, Both, OneConstant, One, Integers, Floats, Mixed, Other;
		}

		static readonly Dictionary<RegisterProto, Counts> s_Counts = new Dictionary<RegisterProto, Counts>();
		static Counts s_Last;

		internal static void Count(RegisterProto p, SymbolRef[][] symbols, int pc, LuaValue[] items, int bp)
		{
			if (s_Last == null || s_Last.Proto != p)
			{
				if (!s_Counts.TryGetValue(p, out s_Last))
					s_Counts[p] = s_Last = new Counts() { Proto = p, Symbols = symbols[p.SymbolList], Runs = new long[p.Code.Length], Seen = new long[4 * p.Code.Length] };
			}

			s_Last.Runs[pc]++;
			CountKinds(p, ref p.Code[pc], items, bp);
			int l, r;

			if (Operands(ref p.Code[pc], out l, out r) == null)
				return;

			DataType a = l >= 0 ? items[bp + l].Type : p.K[~l].Type, b = r >= 0 ? items[bp + r].Type : p.K[~r].Type;
			bool ai = a == LuaValue.IntegerType, bi = b == LuaValue.IntegerType, af = a == DataType.Number, bf = b == DataType.Number;
			s_Last.Seen[4 * pc + (ai && bi ? 0 : af && bf ? 1 : (ai || af) && (bi || bf) ? 2 : 3)]++;
		}

		// For each opcode: how often it ran with two integers, two floats, one of each, and anything else.
		static readonly long[] s_Kinds = new long[4 * 256];
		static bool s_Exits;

		static void CountKinds(RegisterProto p, ref RInstr i, LuaValue[] items, int bp)
		{
			// Of any program: KNOWN_NUMBERS_OUT names a folder that gets a file for each process.
			if (!s_Exits)
			{
				s_Exits = true;
				string folder = Environment.GetEnvironmentVariable("KNOWN_NUMBERS_OUT");

				if (!string.IsNullOrEmpty(folder))
					AppDomain.CurrentDomain.ProcessExit += (o, e) => System.IO.File.WriteAllText(System.IO.Path.Combine(folder, Guid.NewGuid().ToString("N")), KindsText("program"));
			}

			int l, r, at = 4 * (int)i.Op + 3;
			string row = Operands(ref i, out l, out r);

			if (i.Op == ROp.SetTable || i.Op == ROp.SetTableI)
				l = r = i.B;
			else if (i.Op == ROp.ForLoopI)
				l = r = i.A + 2;

			// The start of a loop: integers with step 1, other steps, an integer start and step with a float limit, floats.
			if (i.Op == ROp.ForPrepI)
			{
				DataType start = items[bp + i.A].Type, limit = items[bp + i.A + 1].Type, step = items[bp + i.A + 2].Type;
				bool whole = start == LuaValue.IntegerType && step == LuaValue.IntegerType;
				at = 4 * (int)i.Op + (!whole ? 3 : limit != LuaValue.IntegerType ? 2 : items[bp + i.A + 2].Integer == 1 ? 0 : 1);
			}

			if (row != null && row != "Move" && (row != "store" || i.Op == ROp.SetTable || i.Op == ROp.SetTableI) || i.Op == ROp.ForLoopI)
			{
				DataType a = l >= 0 ? items[bp + l].Type : p.K[~l].Type, b = r >= 0 ? items[bp + r].Type : p.K[~r].Type;

				if (Processor.IsNumber(a) && Processor.IsNumber(b))
					at = 4 * (int)i.Op + (a != b ? 2 : a == DataType.Number ? 1 : 0);
			}

			s_Kinds[at]++;
		}

		/// <summary>
		/// Lines of name, opcode and the four counts.
		/// </summary>
		public static string KindsText(string name)
		{
			System.Text.StringBuilder text = new System.Text.StringBuilder();

			for (int op = 0; op < 256; op++)
				if (s_Kinds[4 * op] + s_Kinds[4 * op + 1] + s_Kinds[4 * op + 2] + s_Kinds[4 * op + 3] != 0)
					text.Append(name + "\t" + (ROp)op + "\t" + s_Kinds[4 * op] + "\t" + s_Kinds[4 * op + 1] + "\t" + s_Kinds[4 * op + 2] + "\t" + s_Kinds[4 * op + 3] + "\n");

			return text.ToString();
		}

		public static void Reset()
		{
			Array.Clear(s_Kinds, 0, s_Kinds.Length);
			s_Counts.Clear();
			s_Last = null;
		}

		/// <summary>
		/// The operands of an instruction that tests for numbers, constants as ~k, and the row it counts in. Null for any other.
		/// </summary>
		static string Operands(ref RInstr i, out int l, out int r)
		{
			l = i.B;
			r = i.C;

			if (i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivRR || i.Op >= ROp.AddI && i.Op <= ROp.FloorDivI || i.Op == ROp.PowI || i.Op == ROp.Bits)
				return "arithmetic";

			if (i.Op >= ROp.AddRK && i.Op <= ROp.FloorDivRK || i.Op >= ROp.AddIK && i.Op <= ROp.FloorDivIK)
			{
				r = ~i.C;
				return "arithmetic";
			}

			if (i.Op >= ROp.AddKR && i.Op <= ROp.FloorDivKR)
			{
				l = ~i.B;
				return "arithmetic";
			}

			if (i.Op == ROp.Unm || i.Op == ROp.BitNot)
			{
				r = l;
				return "arithmetic";
			}

			l = i.A;
			r = i.B;

			switch (i.Op)
			{
				case ROp.LtJf: case ROp.LtJt: case ROp.LeJf: case ROp.LeJt: case ROp.LtIJf: case ROp.LtIJt: case ROp.LeIJf: case ROp.LeIJt:
					return "< and <=";
				case ROp.EqJf: case ROp.EqJt: case ROp.EqIJf: case ROp.EqIJt:
					return "==";
			}

			// Stores: the value, twice.
			switch (i.Op)
			{
				case ROp.Move: l = r = i.B; return "Move";
				case ROp.SetUpval: l = r = i.A; return "store";
				case ROp.SetField: case ROp.SetTabUp: case ROp.SetTable: case ROp.SetTableI: case ROp.InitField: case ROp.InitName:
					l = r = i.C;
					return "store";
				case ROp.GetTable: case ROp.GetTableI: l = r = i.C; return "key read";
			}

			return null;
		}

		static Kind Join(Kind a, Kind b)
		{
			return a == b || b == Kind.Unreached ? a : a == Kind.Unreached ? b : a == Kind.Unknown || b == Kind.Unknown ? Kind.Unknown : Kind.Number;
		}

		static Kind OfConstant(ref LuaValue v)
		{
			return v.Type == LuaValue.IntegerType ? Kind.Integer : v.Type == DataType.Number ? Kind.Float : Kind.Unknown;
		}

		/// <summary>
		/// The kinds in the registers before each instruction. Captured locals are unknown, or with <paramref name="generous"/>
		/// as good as others, and a length is an integer.
		/// </summary>
		static Kind[][] Analyse(Counts c, bool generous)
		{
			RegisterProto p = c.Proto;
			Kind[][] before = new Kind[p.Code.Length + 3][];
			Kind[] entry = new Kind[p.FrameSize + 8];

			for (int k = 0; k < entry.Length; k++)
				entry[k] = Kind.Unknown;

			Stack<int> work = new Stack<int>();
			before[0] = entry;
			work.Push(0);

			while (work.Count > 0)
			{
				int pc = work.Pop();
				RInstr i = p.Code[pc];
				int to = pc + 1 + i.C; // of a jump
				Kind[] after = (Kind[])before[pc].Clone();
				Step(p, ref i, after, generous);

				for (int k = 0; k < c.Symbols.Length && !generous; k++)
					if (c.Symbols[k].i_Captured)
						after[k] = Kind.Unknown;

				switch (i.Op)
				{
					case ROp.Jmp:
						Flow(before, to, after, work);
						break;
					case ROp.JmpX:
						Flow(before, i.Wide, after, work);
						break;
					case ROp.TestSet:
						Flow(before, pc + 1, after, work);
						after = (Kind[])after.Clone();
						after[i.A] = after[i.B];
						Flow(before, to, after, work);
						break;
					case ROp.JmpIf: case ROp.JmpIfNot: case ROp.LtJf: case ROp.LtJt: case ROp.LeJf: case ROp.LeJt: case ROp.EqJf: case ROp.EqJt:
					case ROp.LtIJf: case ROp.LtIJt: case ROp.LeIJf: case ROp.LeIJt: case ROp.EqIJf: case ROp.EqIJt:
					case ROp.ForPrep: case ROp.ForLoop: case ROp.ForPrepI: case ROp.ForLoopI: case ROp.IterTest:
						Flow(before, pc + 1, after, work);
						Flow(before, to, after, work);
						break;
					case ROp.ForEach:
						Flow(before, pc + 1, after, work);
						Flow(before, pc + 3, after, work);
						Flow(before, to, after, work);
						break;
					case ROp.CallT: case ROp.Ret0: case ROp.Ret1: case ROp.RetN:
						break;
					default:
						Flow(before, pc + 1, after, work);
						break;
				}
			}

			return before;
		}

		static void Flow(Kind[][] before, int pc, Kind[] kinds, Stack<int> work)
		{
			if (before[pc] == null)
			{
				before[pc] = (Kind[])kinds.Clone();
				work.Push(pc);
				return;
			}

			bool changed = false;

			for (int k = 0; k < kinds.Length; k++)
			{
				Kind joined = Join(before[pc][k], kinds[k]);
				changed |= joined != before[pc][k];
				before[pc][k] = joined;
			}

			if (changed)
				work.Push(pc);
		}

		static void Step(RegisterProto p, ref RInstr i, Kind[] r, bool generous)
		{
			int a, b;

			if (Operands(ref i, out a, out b) == "arithmetic")
			{
				Kind l = a >= 0 ? r[a] : OfConstant(ref p.K[~a]), m = b >= 0 ? r[b] : OfConstant(ref p.K[~b]);
				bool divides = i.Op == ROp.DivI || i.Op == ROp.DivIK || i.Op == ROp.PowI || i.Op >= ROp.AddRR && i.Op <= ROp.FloorDivKR;
				bool bits = i.Op == ROp.Bits || i.Op == ROp.BitNot;
				r[i.A] = l == Kind.Unknown || m == Kind.Unknown ? Kind.Unknown
					: bits ? Kind.Integer
					: divides || l == Kind.Float || m == Kind.Float ? Kind.Float
					: l == Kind.Integer && m == Kind.Integer ? Kind.Integer : Kind.Number;
				return;
			}

			switch (i.Op)
			{
				case ROp.Move:
					r[i.A] = r[i.B];
					return;
				case ROp.LoadK:
				case ROp.LoadN:
					r[i.A] = OfConstant(ref p.K[i.B]);
					return;
				case ROp.LoadKX:
					r[i.A] = OfConstant(ref p.K[i.Wide]);
					return;
				case ROp.TestSet: // the jump writes it
				case ROp.IterTest:
					return;
				case ROp.Len:
				case ROp.LenI:
					r[i.A] = !generous ? Kind.Unknown : i.Op == ROp.LenI ? Kind.Integer : Kind.Float;
					return;
				case ROp.ForNum:
				case ROp.ForPrep:
				case ROp.ForLoop:
					r[i.Op == ROp.ForNum ? i.A : i.B] = Kind.Float;
					return;
				case ROp.ForPrepI: // start, limit and step, then limit, step and counter
					r[i.B] = r[i.A + 2] = r[i.A + 1] = r[i.A] == Kind.Integer && r[i.A + 2] == Kind.Integer ? Kind.Integer
						: r[i.A] == Kind.Float || r[i.A + 2] == Kind.Float ? Kind.Float : Kind.Number;
					r[i.A] = Kind.Unknown;
					return;
				case ROp.ForLoopI:
					r[i.B] = r[i.A + 2];
					return;
				case ROp.ForEach:
					for (int k = 0; k < i.N; k++)
						r[i.B + k] = Kind.Unknown;

					for (int k = 0; k < 6; k++)
						r[i.A + k] = Kind.Unknown;

					return;
			}

			if (i.Op == ROp.Call || i.Op == ROp.IterCall) // the frame of the callee is there
				for (int k = i.A; k < r.Length; k++)
					r[k] = Kind.Unknown;

			int end = Processor.ResultEnd(ref i, p.FrameSize); // 0 when it has no result

			for (int k = i.Op == ROp.Call || i.Op == ROp.IterCall ? i.B : i.A; end > 0 && k < end; k++)
				r[k] = Kind.Unknown;
		}

		/// <summary>
		/// One line per kind of instruction: how often it ran, the share with both operands of a certain kind, with a constant and
		/// an unknown one, with one certain register; and what the operands were in fact.
		/// </summary>
		public static void Report(string name, bool generous)
		{
			SortedDictionary<string, Row> rows = new SortedDictionary<string, Row>(StringComparer.Ordinal);
			long all = 0;

			foreach (Counts c in s_Counts.Values)
			{
				Kind[][] before = Analyse(c, generous);

				for (int pc = 0; pc < c.Runs.Length; pc++)
				{
					all += c.Runs[pc];
					int l, r;
					string kind = c.Runs[pc] == 0 ? null : Operands(ref c.Proto.Code[pc], out l, out r);

					if (kind == null)
						continue;

					Operands(ref c.Proto.Code[pc], out l, out r);
					Kind a = l >= 0 ? before[pc][l] : OfConstant(ref c.Proto.K[~l]), b = r >= 0 ? before[pc][r] : OfConstant(ref c.Proto.K[~r]);
					Row row;

					if (!rows.TryGetValue(kind, out row))
						rows[kind] = row = new Row();

					long n = c.Runs[pc];
					row.Runs += n;

					if (a < Kind.Number && b < Kind.Number)
						row.Both += n;
					else if (l < 0 && a < Kind.Number || r < 0 && b < Kind.Number)
						row.OneConstant += n;
					else if (a < Kind.Number || b < Kind.Number)
						row.One += n;

					row.Integers += c.Seen[4 * pc];
					row.Floats += c.Seen[4 * pc + 1];
					row.Mixed += c.Seen[4 * pc + 2];
					row.Other += c.Seen[4 * pc + 3];

					// A wrong rule would show here: what is certain has to be what was seen.
					if (a == Kind.Integer && b == Kind.Integer && c.Seen[4 * pc] != n || a == Kind.Float && b == Kind.Float && c.Seen[4 * pc + 1] != n)
						if (!generous)
							throw new InvalidOperationException("the analysis is wrong: " + name + " " + c.Proto.Code[pc].Op + " at " + pc);
				}
			}

			foreach (KeyValuePair<string, Row> x in rows)
			{
				Row w = x.Value;
				Console.WriteLine(string.Join("\t", new object[] { name, x.Key, all, w.Runs, w.Both, w.OneConstant, w.One, w.Integers, w.Floats, w.Mixed, w.Other }.Select(o => o.ToString()).ToArray()));
			}
		}
	}
}
