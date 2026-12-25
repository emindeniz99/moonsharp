using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using MoonSharp.Interpreter;

// A dump of register code as its parts, after the header (Processor_RegisterDump.cs), so that one field of it can be changed and the
// rest stays well formed.
class RPos { public byte Flags; public int Line, ToLine, From, To; }
class RIns { public byte Op; public bool Flagged; public int Pos, A, N, B, C; public RIns Clone() { return (RIns)MemberwiseClone(); } }
class RStat { public int Pc, Pos, Temps; public RStat Clone() { return (RStat)MemberwiseClone(); } }
class RScp { public int Local, From, To, Written; public RScp Clone() { return (RScp)MemberwiseClone(); } }
class RConst { public byte Kind; public object Value; }
class RNam { public int Positional; public List<string> Keys = new List<string>(); }
class RFn
{
	public int Parameters, FrameSize, VarArgs = -1, First, Last; public bool IsChunk; public string Name; public int Locals { get { return LocalNames.Count; } }
	public List<string> LocalNames = new List<string>(), Keys = new List<string>(); public List<List<int>> Inner = new List<List<int>>(); public List<RPos> Positions = new List<RPos>();
	public List<RIns> Code = new List<RIns>(); public List<RStat> Stats = new List<RStat>(); public List<RScp> Scopes = new List<RScp>();
	public List<RConst> K = new List<RConst>(); public List<RNam> Names = new List<RNam>();
	public RFn Clone()
	{
		var f = (RFn)MemberwiseClone(); f.Code = Code.Select(x => x.Clone()).ToList(); f.Stats = Stats.Select(x => x.Clone()).ToList(); f.Scopes = Scopes.Select(x => x.Clone()).ToList();
		f.K = K.Select(x => new RConst { Kind = x.Kind, Value = x.Value }).ToList(); f.Names = Names.Select(x => new RNam { Positional = x.Positional, Keys = x.Keys.ToList() }).ToList();
		f.LocalNames = LocalNames.ToList(); f.Keys = Keys.ToList(); f.Inner = Inner.Select(x => x.ToList()).ToList(); f.Positions = Positions.Select(x => new RPos { Flags = x.Flags, Line = x.Line, ToLine = x.ToLine, From = x.From, To = x.To }).ToList(); return f;
	}
}
class Block
{
	public bool Locations; public List<RFn> Fns = new List<RFn>();
	public static readonly int[] Operands = new int[256]; public static readonly int OpCount; public static readonly string[] OpNames = new string[256];
	const int A = 1, B = 2, C = 4, N = 8;
	static Block()
	{
		Assembly asm = typeof(Script).Assembly; Type rop = asm.GetType("MoonSharp.Interpreter.Execution.VM.ROp");
		MethodInfo of = asm.GetType("MoonSharp.Interpreter.Execution.VM.Processor").GetMethod("OperandsOf", BindingFlags.Static | BindingFlags.NonPublic);
		for (int k = 0; k < 256; k++) { Operands[k] = (int)of.Invoke(null, new[] { Enum.ToObject(rop, (byte)k) }); if (Enum.IsDefined(rop, (byte)k)) { OpCount = k + 1; OpNames[k] = Enum.GetName(rop, (byte)k); } else OpNames[k] = "?" + k; }
	}
	public Block Clone() { return new Block { Locations = Locations, Fns = Fns.Select(f => f.Clone()).ToList() }; }
	public static Block Parse(BinaryReader br, bool locations)
	{
		var b = new Block { Locations = locations };
		for (int left = br.ReadInt32(); left > 0; left--)
		{
			var f = new RFn(); int has = br.ReadByte();
			f.Parameters = br.ReadInt32(); int locals = br.ReadInt32(); f.FrameSize = br.ReadInt32(); int code = br.ReadInt32(), stats = br.ReadInt32(), scopes = br.ReadInt32();
			if ((has & 1) != 0) f.VarArgs = br.ReadInt32(); f.IsChunk = (has & 2) != 0; int caches = (has & 4) != 0 ? br.ReadInt32() : 0;
			int ks = (has & 8) != 0 ? br.ReadInt32() : 0, names = (has & 16) != 0 ? br.ReadInt32() : 0, inner = (has & 32) != 0 ? br.ReadInt32() : 0;
			if ((has & 64) != 0) f.Name = br.ReadString();
			for (int i = 0; i < locals; i++) f.LocalNames.Add(br.ReadString());
			for (int i = 0; i < inner; i++) { var u = new List<int>(); for (int k = br.ReadInt32(); k > 0; k--) u.Add(br.ReadInt32()); f.Inner.Add(u); }
			if (locations)
			{
				int line = 0, n = br.ReadInt32(); f.First = br.ReadInt32(); f.Last = br.ReadInt32();
				for (int i = 0; i < n; i++)
				{
					var x = new RPos { Flags = br.ReadByte() }; f.Positions.Add(x); if ((x.Flags & 1) != 0) continue;
					x.Line = x.ToLine = line; if ((x.Flags & 8) == 0) { x.Line = line += br.ReadInt32(); x.ToLine = line + br.ReadInt32(); }
					x.From = br.ReadInt32(); x.To = x.From + br.ReadInt32();
				}
			}
			for (int i = 0; i < ks; i++)
			{
				var k = new RConst { Kind = br.ReadByte() };
				switch (k.Kind) { case 3: case 5: k.Value = br.ReadInt32(); break; case 4: k.Value = br.ReadDouble(); break; case 6: k.Value = br.ReadInt64(); break; case 7: k.Value = br.ReadString(); break; }
				f.K.Add(k);
			}
			for (int i = 0; i < caches; i++) f.Keys.Add(br.ReadString());
			int position = 0;
			for (int i = 0; i < code; i++)
			{
				int op = br.ReadByte(); var x = new RIns { Op = (byte)(op & 0x7F), Flagged = op > 0x7F }; int packed = br.ReadByte(), step = packed & 15, a = packed >> 4, o = Operands[x.Op];
				position += step == 15 ? br.ReadInt32() : step - 4; x.Pos = position; x.A = a == 15 ? br.ReadInt32() : a;
				if ((o & N) != 0) x.N = br.ReadSByte(); if ((o & B) != 0) x.B = br.ReadInt32(); if ((o & C) != 0) x.C = br.ReadInt32();
				f.Code.Add(x);
			}
			var s = new RStat();
			for (int i = 0; i < stats; i++)
			{
				int packed = br.ReadByte(), pc = packed & 7, step = packed >> 3 & 15;
				s.Pc += pc == 7 ? br.ReadInt32() : pc; s.Pos += pc == 7 ? br.ReadInt32() : step; if ((packed & 0x80) != 0) s.Temps = br.ReadInt32();
				f.Stats.Add(s.Clone());
			}
			int from = 0, to = code, local = -1;
			for (int i = 0; i < scopes; i++)
			{
				int packed = br.ReadByte(); from += (packed & 15) == 15 ? br.ReadInt32() : packed & 15; local = (packed & 0x10) != 0 ? br.ReadInt32() : local + 1;
				if ((packed & 0x20) != 0) to = from + br.ReadInt32();
				f.Scopes.Add(new RScp { Local = local, From = from, To = to, Written = (packed & 0x40) != 0 ? from + br.ReadInt32() : from });
			}
			for (int i = 0; i < names; i++) { var n = new RNam { Positional = br.ReadInt32() }; for (int k = br.ReadInt32(); k > 0; k--) n.Keys.Add(br.ReadString()); f.Names.Add(n); }
			b.Fns.Add(f);
		}
		return b;
	}
	// Every step in its long form, which a load reads as well.
	public void Write(BinaryWriter bw)
	{
		bw.Write(Fns.Count);
		foreach (RFn f in Fns)
		{
			bw.Write((byte)((f.VarArgs >= 0 ? 1 : 0) | (f.IsChunk ? 2 : 0) | (f.Keys.Count != 0 ? 4 : 0) | (f.K.Count != 0 ? 8 : 0) | (f.Names.Count != 0 ? 16 : 0) | (f.Inner.Count != 0 ? 32 : 0) | (f.Name != null ? 64 : 0)));
			bw.Write(f.Parameters); bw.Write(f.Locals); bw.Write(f.FrameSize); bw.Write(f.Code.Count); bw.Write(f.Stats.Count); bw.Write(f.Scopes.Count);
			if (f.VarArgs >= 0) bw.Write(f.VarArgs); if (f.Keys.Count != 0) bw.Write(f.Keys.Count); if (f.K.Count != 0) bw.Write(f.K.Count); if (f.Names.Count != 0) bw.Write(f.Names.Count); if (f.Inner.Count != 0) bw.Write(f.Inner.Count); if (f.Name != null) bw.Write(f.Name);
			foreach (string x in f.LocalNames) bw.Write(x);
			foreach (List<int> u in f.Inner) { bw.Write(u.Count); foreach (int k in u) bw.Write(k); }
			if (Locations)
			{
				bw.Write(f.Positions.Count); bw.Write(f.First); bw.Write(f.Last); int line = 0;
				foreach (RPos x in f.Positions)
				{
					bw.Write((byte)(x.Flags & ~8)); if ((x.Flags & 1) != 0) continue;
					bw.Write(x.Line - line); bw.Write(x.ToLine - x.Line); line = x.Line; bw.Write(x.From); bw.Write(x.To - x.From);
				}
			}
			foreach (RConst k in f.K)
			{
				bw.Write(k.Kind);
				switch (k.Kind) { case 3: case 5: bw.Write(k.Value is int ? (int)k.Value : 0); break; case 4: bw.Write(k.Value is double ? (double)k.Value : 0.5); break; case 6: bw.Write(k.Value is long ? (long)k.Value : 1L << 40); break; case 7: bw.Write(k.Value as string ?? "s"); break; }
			}
			foreach (string x in f.Keys) bw.Write(x);
			int position = 0;
			foreach (RIns x in f.Code)
			{
				int o = Operands[x.Op]; bw.Write((byte)(x.Op | (x.Flagged ? 0x80 : 0))); bw.Write((byte)0xFF); bw.Write(x.Pos - position); bw.Write(x.A); position = x.Pos;
				if ((o & N) != 0) bw.Write((sbyte)x.N); if ((o & B) != 0) bw.Write(x.B); if ((o & C) != 0) bw.Write(x.C);
			}
			var p = new RStat();
			foreach (RStat s in f.Stats) { bw.Write((byte)0xFF); bw.Write(s.Pc - p.Pc); bw.Write(s.Pos - p.Pos); bw.Write(s.Temps); p = s; }
			int from = 0;
			foreach (RScp s in f.Scopes) { bw.Write((byte)0x7F); bw.Write(s.From - from); bw.Write(s.Local); bw.Write(s.To - s.From); bw.Write(s.Written - s.From); from = s.From; }
			foreach (RNam n in f.Names) { bw.Write(n.Positional); bw.Write(n.Keys.Count); foreach (string k in n.Keys) bw.Write(k); }
		}
	}
}

static class MutateBlock
{
	static int Reg(Random r, int old, RFn f)
	{
		switch (r.Next(12))
		{
			case 0: return old + 1; case 1: return old - 1; case 2: return r.Next(Math.Abs(f.FrameSize % 70000) + 2); case 3: return r.Next(Math.Abs(f.Locals % 70000) + 1); case 4: return f.FrameSize - r.Next(2); case 5: return -1 - r.Next(4);
			case 6: return new[] { 255, 256, 257, 32767, -32768, 65536, 65537, 1 << 20, int.MaxValue, int.MinValue }[r.Next(10)]; case 7: return 256 + r.Next(f.K.Count + 2); case 8: return r.Next(f.K.Count + 2);
			case 9: return r.Next(f.Code.Count + 2); case 10: return old ^ 1 << r.Next(9); default: return r.Next(8);
		}
	}
	static int Pc(Random r, int old, RFn f) { switch (r.Next(6)) { case 0: return old + 1; case 1: return old - 1; case 2: return r.Next(f.Code.Count + 2); case 3: return -1; case 4: return int.MaxValue; default: return f.Code.Count; } }
	static int Pos(Random r, int old, RFn f) { switch (r.Next(6)) { case 0: return old + 1; case 1: return old - 1; case 2: case 3: return r.Next(f.Positions.Count + 1); case 4: return -1 - r.Next(3); default: return old + r.Next(-6, 7); } }

	public static string One(Random r, Model m)
	{
		Block b = m.Block; if (b.Fns.Count == 0) return "none";
		int fi = r.Next(b.Fns.Count); RFn f = b.Fns[fi]; string at = "f" + fi;
		int what = r.Next(44);
		if (what < 16 && f.Code.Count > 0)
		{
			int pc = r.Next(f.Code.Count); RIns x = f.Code[pc]; at += "@" + pc + " " + Block.OpNames[x.Op];
			switch (what)
			{
				case 0: case 1: case 2: x.A = Reg(r, x.A, f); return at + " A=" + x.A;
				case 3: case 4: case 5: x.B = Reg(r, x.B, f); return at + " B=" + x.B;
				case 6: case 7: case 8: x.C = r.Next(3) == 0 ? Pc(r, x.C, f) : Reg(r, x.C, f); return at + " C=" + x.C;
				case 9: x.N = r.Next(3) == 0 ? r.Next(-128, 128) : r.Next(2) == 0 ? x.N + r.Next(-2, 3) : r.Next(-3, 4); return at + " N=" + x.N;
				case 10: case 11: case 12: x.Op = (byte)(r.Next(16) == 0 ? r.Next(128) : r.Next(Block.OpCount)); return at + " op=" + Block.OpNames[x.Op];
				case 13: if (r.Next(2) == 0) { x.Flagged = !x.Flagged; return at + " flagged=" + x.Flagged; } x.Pos = Pos(r, x.Pos, f); return at + " position=" + x.Pos;
				case 14: { int o = r.Next(f.Code.Count); RIns t = f.Code[o]; if (r.Next(2) == 0) { f.Code[o] = x; f.Code[pc] = t; return at + " swap " + o; } f.Code[pc] = t.Clone(); if (r.Next(2) == 0) f.Code[pc].Pos = x.Pos; return at + " copy of " + o; }
				default:
					if (r.Next(2) == 0) { f.Code.RemoveAt(pc); if (r.Next(2) == 0) Shift(f, pc, -1); return at + " removed"; }
					{ RFn g = b.Fns[r.Next(b.Fns.Count)]; RIns y = (g.Code.Count == 0 ? x : g.Code[r.Next(g.Code.Count)]).Clone(); if (r.Next(2) == 0) y.Pos = x.Pos; f.Code.Insert(pc, y); if (r.Next(2) == 0) Shift(f, pc, 1); return at + " inserted " + Block.OpNames[y.Op]; }
			}
		}
		switch (what)
		{
			case 16: f.Parameters = Reg(r, f.Parameters, f); return at + " parameters=" + f.Parameters;
			case 17: if (r.Next(2) == 0 && f.Locals > 0) f.LocalNames.RemoveAt(r.Next(f.Locals)); else f.LocalNames.Insert(r.Next(f.Locals + 1), r.Next(2) == 0 ? "..." : "x"); return at + " locals=" + f.Locals;
			case 18: case 19: f.FrameSize = r.Next(2) == 0 ? f.FrameSize - 1 - r.Next(3) : Reg(r, f.FrameSize, f); return at + " frame=" + f.FrameSize;
			case 20: f.VarArgs = r.Next(3) == 0 ? -1 : Reg(r, f.VarArgs, f); return at + " varargs=" + f.VarArgs;
			case 21: f.IsChunk = !f.IsChunk; return at + " chunk=" + f.IsChunk;
			case 22: if (f.Keys.Count > 0 && r.Next(3) == 0) f.Keys.RemoveAt(r.Next(f.Keys.Count)); else if (f.Keys.Count > 0 && r.Next(2) == 0) f.Keys[r.Next(f.Keys.Count)] = new[] { "", "x", "__index", "n", "insert" }[r.Next(5)]; else f.Keys.Add("x"); return at + " caches=" + string.Join(",", f.Keys);
			case 23: case 24: case 25:
			{
				if (f.K.Count == 0 || r.Next(8) == 0) { f.K.Add(new RConst { Kind = (byte)r.Next(9) }); return at + " constant added"; }
				int k = r.Next(f.K.Count); if (r.Next(8) == 0) { f.K.RemoveAt(k); return at + " constant " + k + " removed"; }
				RConst c = f.K[k]; c.Kind = (byte)r.Next(8);
				switch (c.Kind) { case 3: case 5: c.Value = new[] { 0, 1, -1, int.MaxValue, int.MinValue }[r.Next(5)]; break; case 4: c.Value = new[] { 0.5, -0.0, double.NaN, double.PositiveInfinity, 1e300, 4294967296.0 }[r.Next(6)]; break; case 6: c.Value = new[] { long.MaxValue, long.MinValue, 1L << 40 }[r.Next(3)]; break; case 7: c.Value = new[] { "", "x", "__index", "n" }[r.Next(4)]; break; }
				return at + " constant " + k + " kind " + c.Kind;
			}
			case 26: case 27: case 28:
			{
				if (f.Stats.Count == 0 || r.Next(8) == 0) { f.Stats.Insert(r.Next(f.Stats.Count + 1), new RStat { Pc = r.Next(f.Code.Count + 1), Pos = r.Next(f.Positions.Count + 1), Temps = r.Next(3) }); return at + " statement added"; }
				int k = r.Next(f.Stats.Count); RStat s = f.Stats[k]; at += " statement " + k;
				switch (r.Next(5)) { case 0: s.Pc = Pc(r, s.Pc, f); return at + " pc=" + s.Pc; case 1: case 2: s.Pos = Pos(r, s.Pos, f); return at + " position=" + s.Pos; case 3: s.Temps = r.Next(2) == 0 ? s.Temps + r.Next(-2, 3) : Reg(r, s.Temps, f); return at + " temporaries=" + s.Temps; default: f.Stats.RemoveAt(k); return at + " removed"; }
			}
			case 29: case 30: case 31: case 32:
			{
				if (f.Scopes.Count == 0 || r.Next(8) == 0) { f.Scopes.Insert(r.Next(f.Scopes.Count + 1), new RScp { Local = r.Next(Math.Abs(f.Locals % 70000) + 1), From = r.Next(f.Code.Count + 1), To = r.Next(f.Code.Count + 1), Written = r.Next(f.Code.Count + 1) }); return at + " scope added"; }
				int k = r.Next(f.Scopes.Count); RScp s = f.Scopes[k]; at += " scope " + k;
				switch (r.Next(7)) { case 0: s.Local = Reg(r, s.Local, f); return at + " local=" + s.Local; case 1: s.From = Pc(r, s.From, f); return at + " from=" + s.From; case 2: s.To = Pc(r, s.To, f); return at + " to=" + s.To; case 3: case 4: s.Written = Pc(r, s.Written, f); return at + " written=" + s.Written;
					case 5: { int o = r.Next(f.Scopes.Count); f.Scopes[k] = f.Scopes[o]; f.Scopes[o] = s; return at + " swapped with " + o; } default: f.Scopes.RemoveAt(k); return at + " removed"; }
			}
			case 33:
			{
				if (f.Names.Count == 0) return "none"; RNam n = f.Names[r.Next(f.Names.Count)];
				switch (r.Next(4)) { case 0: n.Positional = Reg(r, n.Positional, f); return at + " names positional=" + n.Positional; case 1: n.Keys.Add(n.Keys.Count == 0 ? "x" : n.Keys[r.Next(n.Keys.Count)]); return at + " names: a key twice"; case 2: if (n.Keys.Count != 0) n.Keys.RemoveAt(r.Next(n.Keys.Count)); return at + " names: a key less"; default: f.Names.Remove(n); return at + " names removed"; }
			}
			case 34: case 35: { int g = r.Next(b.Fns.Count); b.Fns[fi] = b.Fns[g]; b.Fns[g] = f; return at + " swapped with " + g; }
			case 36: { RFn g = b.Fns[r.Next(b.Fns.Count)]; if (r.Next(2) == 0) { f.Code = g.Code.Select(x => x.Clone()).ToList(); return at + " code of another"; } b.Fns.Insert(fi, g.Clone()); return at + " function twice"; }
			case 37: if (r.Next(2) == 0) { b.Fns.RemoveAt(fi); return at + " function removed"; } f.Stats.Clear(); return at + " no statements";
			case 38: f.Scopes.Clear(); return at + " no scopes";
			case 39: case 40: case 41:
			{
				if (f.Inner.Count == 0 || r.Next(8) == 0) { f.Inner.Insert(r.Next(f.Inner.Count + 1), new List<int>()); return at + " a function more"; }
				int k = r.Next(f.Inner.Count); List<int> u = f.Inner[k]; at += " function " + k;
				if (r.Next(8) == 0) { f.Inner.RemoveAt(k); return at + " removed"; }
				if (u.Count == 0 || r.Next(4) == 0) { u.Insert(r.Next(u.Count + 1), r.Next(2 * f.Locals + 2)); return at + " an upvalue more"; }
				int n = r.Next(u.Count); if (r.Next(4) == 0) { u.RemoveAt(n); return at + " upvalue " + n + " removed"; }
				u[n] = r.Next(3) == 0 ? u[n] ^ 1 : r.Next(2) == 0 ? 2 * Reg(r, u[n] >> 1, f) + r.Next(2) : r.Next(-3, 2 * f.Locals + 4); return at + " upvalue " + n + "=" + u[n];
			}
			case 42:
			{
				if (f.Positions.Count == 0) return "none"; int k = r.Next(f.Positions.Count);
				switch (r.Next(5)) { case 0: f.Positions.RemoveAt(k); return at + " position " + k + " removed"; case 1: f.First = Pos(r, f.First, f); return at + " first=" + f.First; case 2: f.Last = Pos(r, f.Last, f); return at + " last=" + f.Last; case 3: f.Positions[k].Flags = (byte)r.Next(16); return at + " position " + k + " flags"; default: f.Positions[k].Line = r.Next(3) == 0 ? int.MinValue : r.Next(-2, 100); f.Positions[k].From = r.Next(3) == 0 ? int.MaxValue : r.Next(-2, 100); return at + " position " + k + " moved"; }
			}
			default: { if (f.Code.Count == 0) return "none"; int n = 1 << r.Next(3, 13), pc = r.Next(f.Code.Count); RIns x = f.Code[pc]; f.Code.InsertRange(pc, Enumerable.Range(0, n).Select(_ => x.Clone())); if (r.Next(2) == 0) Shift(f, pc, n); return at + "@" + pc + " " + n + " times"; }
		}
	}
	// What counts instructions of the register code, moved with them.
	static void Shift(RFn f, int at, int by)
	{
		foreach (RStat s in f.Stats) if (s.Pc > at) s.Pc += by;
		foreach (RScp s in f.Scopes) { if (s.From > at) s.From += by; if (s.To > at && s.To != int.MaxValue) s.To += by; if (s.Written > at) s.Written += by; }
	}
}
