using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using MoonSharp.Interpreter;

// The block of register code at the end of a dump as its parts (Processor_RegisterDump.cs), so that one field of
// it can be changed and the rest stays well formed. Addresses of stack code count from the Meta of the function.
class RIns { public byte Op; public int Addr, A, N, B, C; public RIns Clone() { return (RIns)MemberwiseClone(); } }
class RStat { public int Pc, Addr, Temps; public RStat Clone() { return (RStat)MemberwiseClone(); } }
class RScp { public int Local, From, To, Written; public RScp Clone() { return (RScp)MemberwiseClone(); } }
class RConst { public byte Kind; public object Value; }
class RNam { public int Positional; public List<string> Keys = new List<string>(); }
class RFn
{
	public int Meta, Parameters, Locals, FrameSize, VarArgs = -1, Caches; public bool IsChunk;
	public List<RIns> Code = new List<RIns>(); public List<RStat> Stats = new List<RStat>(); public List<RScp> Scopes = new List<RScp>();
	public List<RConst> K = new List<RConst>(); public List<RNam> Names = new List<RNam>();
	public RFn Clone()
	{
		var f = (RFn)MemberwiseClone(); f.Code = Code.Select(x => x.Clone()).ToList(); f.Stats = Stats.Select(x => x.Clone()).ToList(); f.Scopes = Scopes.Select(x => x.Clone()).ToList();
		f.K = K.Select(x => new RConst { Kind = x.Kind, Value = x.Value }).ToList(); f.Names = Names.Select(x => new RNam { Positional = x.Positional, Keys = x.Keys.ToList() }).ToList(); return f;
	}
}
class Block
{
	public byte Version; public List<RFn> Fns = new List<RFn>();
	public static readonly int[] Operands = new int[256]; public static readonly int OpCount; public static readonly string[] OpNames = new string[256];
	const int A = 1, B = 2, C = 4, N = 8;
	static Block()
	{
		Assembly asm = typeof(Script).Assembly; Type rop = asm.GetType("MoonSharp.Interpreter.Execution.VM.ROp");
		MethodInfo of = asm.GetType("MoonSharp.Interpreter.Execution.VM.Processor").GetMethod("OperandsOf", BindingFlags.Static | BindingFlags.NonPublic);
		for (int k = 0; k < 256; k++) { Operands[k] = (int)of.Invoke(null, new[] { Enum.ToObject(rop, (byte)k) }); if (Enum.IsDefined(rop, (byte)k)) { OpCount = k + 1; OpNames[k] = Enum.GetName(rop, (byte)k); } else OpNames[k] = "?" + k; }
	}
	public Block Clone() { return new Block { Version = Version, Fns = Fns.Select(f => f.Clone()).ToList() }; }
	public static Block Parse(BinaryReader br)
	{
		var b = new Block(); br.ReadInt32(); b.Version = br.ReadByte();
		for (int left = br.ReadInt32(); left > 0; left--)
		{
			var f = new RFn { Meta = br.ReadInt32() }; br.ReadInt32(); int has = br.ReadByte();
			f.Parameters = br.ReadInt32(); f.Locals = br.ReadInt32(); f.FrameSize = br.ReadInt32(); int code = br.ReadInt32(), stats = br.ReadInt32(), scopes = br.ReadInt32();
			if ((has & 1) != 0) f.VarArgs = br.ReadInt32(); f.IsChunk = (has & 2) != 0; if ((has & 4) != 0) f.Caches = br.ReadInt32();
			int ks = (has & 8) != 0 ? br.ReadInt32() : 0, names = (has & 16) != 0 ? br.ReadInt32() : 0;
			for (int i = 0; i < ks; i++)
			{
				var k = new RConst { Kind = br.ReadByte() };
				switch (k.Kind) { case 3: case 5: k.Value = br.ReadInt32(); break; case 4: k.Value = br.ReadDouble(); break; case 6: k.Value = br.ReadInt64(); break; case 7: k.Value = br.ReadString(); break; }
				f.K.Add(k);
			}
			int address = 0;
			for (int i = 0; i < code; i++)
			{
				var x = new RIns { Op = br.ReadByte() }; int packed = br.ReadByte(), step = packed & 15, a = packed >> 4, o = Operands[x.Op];
				address += step == 15 ? br.ReadInt32() : step - 4; x.Addr = address; x.A = a == 15 ? br.ReadInt32() : a;
				if ((o & N) != 0) x.N = br.ReadSByte(); if ((o & B) != 0) x.B = br.ReadInt32(); if ((o & C) != 0) x.C = br.ReadInt32();
				f.Code.Add(x);
			}
			var s = new RStat();
			for (int i = 0; i < stats; i++)
			{
				int packed = br.ReadByte(), pc = packed & 7, step = packed >> 3 & 15;
				s.Pc += pc == 7 ? br.ReadInt32() : pc; s.Addr += pc == 7 ? br.ReadInt32() : step; if ((packed & 0x80) != 0) s.Temps = br.ReadInt32();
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
	// A length that is written before what it counts, in the five-byte form of an int: filled in afterwards.
	static long Later(BinaryWriter bw) { bw.Write((byte)0x7E); bw.Flush(); long at = bw.BaseStream.Position; bw.Write(new byte[4]); return at; }
	static void Fill(BinaryWriter bw, long at) { bw.Flush(); Stream s = bw.BaseStream; long end = s.Position; s.Position = at; s.Write(BitConverter.GetBytes((int)(end - at - 4)), 0, 4); s.Position = end; }
	// Every step in its long form, which a load reads as well.
	public void Write(BinaryWriter bw)
	{
		long block = Later(bw); bw.Write(Version); bw.Write(Fns.Count);
		foreach (RFn f in Fns)
		{
			bw.Write(f.Meta); long fn = Later(bw);
			bw.Write((byte)((f.VarArgs >= 0 ? 1 : 0) | (f.IsChunk ? 2 : 0) | (f.Caches != 0 ? 4 : 0) | (f.K.Count != 0 ? 8 : 0) | (f.Names.Count != 0 ? 16 : 0)));
			bw.Write(f.Parameters); bw.Write(f.Locals); bw.Write(f.FrameSize); bw.Write(f.Code.Count); bw.Write(f.Stats.Count); bw.Write(f.Scopes.Count);
			if (f.VarArgs >= 0) bw.Write(f.VarArgs); if (f.Caches != 0) bw.Write(f.Caches); if (f.K.Count != 0) bw.Write(f.K.Count); if (f.Names.Count != 0) bw.Write(f.Names.Count);
			foreach (RConst k in f.K)
			{
				bw.Write(k.Kind);
				switch (k.Kind) { case 3: case 5: bw.Write(k.Value is int ? (int)k.Value : 0); break; case 4: bw.Write(k.Value is double ? (double)k.Value : 0.5); break; case 6: bw.Write(k.Value is long ? (long)k.Value : 1L << 40); break; case 7: bw.Write(k.Value as string ?? "s"); break; }
			}
			int address = 0;
			foreach (RIns x in f.Code)
			{
				int o = Operands[x.Op]; bw.Write(x.Op); bw.Write((byte)0xFF); bw.Write(x.Addr - address); bw.Write(x.A); address = x.Addr;
				if ((o & N) != 0) bw.Write((sbyte)x.N); if ((o & B) != 0) bw.Write(x.B); if ((o & C) != 0) bw.Write(x.C);
			}
			var p = new RStat();
			foreach (RStat s in f.Stats) { bw.Write((byte)0xFF); bw.Write(s.Pc - p.Pc); bw.Write(s.Addr - p.Addr); bw.Write(s.Temps); p = s; }
			int from = 0;
			foreach (RScp s in f.Scopes) { bw.Write((byte)0x7F); bw.Write(s.From - from); bw.Write(s.Local); bw.Write(s.To - s.From); bw.Write(s.Written - s.From); from = s.From; }
			foreach (RNam n in f.Names) { bw.Write(n.Positional); bw.Write(n.Keys.Count); foreach (string k in n.Keys) bw.Write(k); }
			Fill(bw, fn);
		}
		Fill(bw, block);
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
	static int Addr(Random r, int old, Model m) { switch (r.Next(6)) { case 0: return old + 1; case 1: return old - 1; case 2: case 3: return r.Next(m.Code.Count + 1); case 4: return -1 - r.Next(3); default: return old + r.Next(-6, 7); } }

	public static string One(Random r, Model m)
	{
		Block b = m.Block; if (b.Fns.Count == 0) return "none";
		int fi = r.Next(b.Fns.Count); RFn f = b.Fns[fi]; string at = "f" + fi;
		int what = r.Next(40);
		if (what < 16 && f.Code.Count > 0)
		{
			int pc = r.Next(f.Code.Count); RIns x = f.Code[pc]; at += "@" + pc + " " + Block.OpNames[x.Op];
			switch (what)
			{
				case 0: case 1: case 2: x.A = Reg(r, x.A, f); return at + " A=" + x.A;
				case 3: case 4: case 5: x.B = Reg(r, x.B, f); return at + " B=" + x.B;
				case 6: case 7: case 8: x.C = r.Next(3) == 0 ? Pc(r, x.C, f) : Reg(r, x.C, f); return at + " C=" + x.C;
				case 9: x.N = r.Next(3) == 0 ? r.Next(-128, 128) : r.Next(2) == 0 ? x.N + r.Next(-2, 3) : r.Next(-3, 4); return at + " N=" + x.N;
				case 10: case 11: case 12: x.Op = (byte)(r.Next(16) == 0 ? r.Next(256) : r.Next(Block.OpCount)); return at + " op=" + Block.OpNames[x.Op];
				case 13: x.Addr = Addr(r, x.Addr, m); return at + " addr=" + x.Addr;
				case 14: { int o = r.Next(f.Code.Count); RIns t = f.Code[o]; if (r.Next(2) == 0) { f.Code[o] = x; f.Code[pc] = t; return at + " swap " + o; } f.Code[pc] = t.Clone(); if (r.Next(2) == 0) f.Code[pc].Addr = x.Addr; return at + " copy of " + o; }
				default:
					if (r.Next(2) == 0) { f.Code.RemoveAt(pc); if (r.Next(2) == 0) Shift(f, pc, -1); return at + " removed"; }
					{ RFn g = b.Fns[r.Next(b.Fns.Count)]; RIns y = (g.Code.Count == 0 ? x : g.Code[r.Next(g.Code.Count)]).Clone(); if (r.Next(2) == 0) y.Addr = x.Addr; f.Code.Insert(pc, y); if (r.Next(2) == 0) Shift(f, pc, 1); return at + " inserted " + Block.OpNames[y.Op]; }
			}
		}
		switch (what)
		{
			case 16: f.Parameters = Reg(r, f.Parameters, f); return at + " parameters=" + f.Parameters;
			case 17: f.Locals = Reg(r, f.Locals, f); return at + " locals=" + f.Locals;
			case 18: case 19: f.FrameSize = r.Next(2) == 0 ? f.FrameSize - 1 - r.Next(3) : Reg(r, f.FrameSize, f); return at + " frame=" + f.FrameSize;
			case 20: f.VarArgs = r.Next(3) == 0 ? -1 : Reg(r, f.VarArgs, f); return at + " varargs=" + f.VarArgs;
			case 21: f.IsChunk = !f.IsChunk; return at + " chunk=" + f.IsChunk;
			case 22: f.Caches = Math.Max(0, r.Next(2) == 0 ? f.Caches - 1 : r.Next(f.Caches + 2)); return at + " caches=" + f.Caches;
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
				if (f.Stats.Count == 0 || r.Next(8) == 0) { f.Stats.Insert(r.Next(f.Stats.Count + 1), new RStat { Pc = r.Next(f.Code.Count + 1), Addr = r.Next(m.Code.Count), Temps = r.Next(3) }); return at + " statement added"; }
				int k = r.Next(f.Stats.Count); RStat s = f.Stats[k]; at += " statement " + k;
				switch (r.Next(5)) { case 0: s.Pc = Pc(r, s.Pc, f); return at + " pc=" + s.Pc; case 1: case 2: s.Addr = Addr(r, s.Addr, m); return at + " addr=" + s.Addr; case 3: s.Temps = r.Next(2) == 0 ? s.Temps + r.Next(-2, 3) : Reg(r, s.Temps, f); return at + " temporaries=" + s.Temps; default: f.Stats.RemoveAt(k); return at + " removed"; }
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
			case 34: case 35: { RFn g = b.Fns[r.Next(b.Fns.Count)]; if (r.Next(2) == 0) { int t = f.Meta; f.Meta = g.Meta; g.Meta = t; return at + " meta swapped with another"; } f.Meta = r.Next(3) == 0 ? r.Next(m.Code.Count) : g.Meta; return at + " meta=" + f.Meta; }
			case 36: { RFn g = b.Fns[r.Next(b.Fns.Count)]; if (r.Next(2) == 0) { f.Code = g.Code.Select(x => x.Clone()).ToList(); return at + " code of another"; } b.Fns.Insert(fi, g.Clone()); return at + " function twice"; }
			case 37: if (r.Next(2) == 0) { b.Fns.RemoveAt(fi); return at + " function removed"; } f.Stats.Clear(); return at + " no statements";
			case 38: if (r.Next(4) == 0) { b.Version = (byte)r.Next(256); return "block version=" + b.Version; } f.Scopes.Clear(); return at + " no scopes";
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
