using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Text; using MoonSharp.Interpreter; using MoonSharp.Interpreter.IO;

// A dump as its parts, so that one field can be changed and the rest stays well formed.
class Sym { public byte Type; public int Index; public string Name; public int Env; }
class Ins { public byte Op; public int N1, N2, N3; public string Name = ""; public bool HasValue; public byte ValueType; public object Value; public int Sym = -1; public int[] Syms = new int[0];
	public Ins Clone() { var c = (Ins)MemberwiseClone(); c.Syms = (int[])Syms.Clone(); return c; } }
class Model
{
	public int Version; public byte Flags; public byte[] Release; // the release that wrote the dump, as text public bool HasUpvalues; public int Len; public List<Sym> Syms = new List<Sym>(); public List<Ins> Code = new List<Ins>(); public byte[] Tail; public Block Block;
	public static int[] Usage; public static int OpCount;
	const int SYMBOL = 1, SYMLIST = 2, NAME = 4, VALUE = 8, NUM = 0x10, NUM2 = 0x20, NUM3 = 0x40, ADDR = 0x8010;
	static Model()
	{
		Assembly asm = typeof(Script).Assembly; Type op = asm.GetType("MoonSharp.Interpreter.Execution.VM.OpCode"); MethodInfo usage = asm.GetType("MoonSharp.Interpreter.Execution.InstructionFieldUsage_Extensions").GetMethod("GetFieldUsage", BindingFlags.Static | BindingFlags.NonPublic);
		Usage = new int[256]; foreach (object v in Enum.GetValues(op)) { try { Usage[(byte)v] = (int)usage.Invoke(null, new[] { v }); if ((byte)v >= OpCount) OpCount = (byte)v + 1; } catch { Usage[(byte)v] = -1; } }
		for (int k = 0; k < 256; k++) if (!Enum.IsDefined(op, (byte)k)) Usage[k] = -1;
	}
	// blockAt: where the block of register code starts, the length of the same dump without it.
	public static Model Parse(byte[] dump, int blockAt = -1)
	{
		var m = new Model(); var ms = new MemoryStream(dump); var br = new BinDumpBinaryReader(ms, Encoding.UTF8);
		br.ReadUInt64(); m.Version = br.ReadInt32(); m.Flags = br.ReadByte(); var rel = new List<byte>(); for (byte c = br.ReadByte(); c != 0; c = br.ReadByte()) rel.Add(c); m.Release = rel.ToArray(); m.HasUpvalues = br.ReadBoolean(); m.Len = br.ReadInt32(); int n = br.ReadInt32();
		for (int i = 0; i < n; i++) m.Syms.Add(new Sym { Type = br.ReadByte(), Index = br.ReadInt32(), Name = br.ReadString() });
		for (int i = 0; i < n; i++) m.Syms[i].Env = br.ReadInt32();
		for (int i = 0; i <= m.Len; i++)
		{
			var x = new Ins { Op = br.ReadByte() }; int u = Usage[x.Op];
			if ((u & NUM) != 0) x.N1 = br.ReadInt32(); if ((u & NUM2) != 0) x.N2 = br.ReadInt32(); if ((u & NUM3) != 0) x.N3 = br.ReadInt32(); if ((u & NAME) != 0) x.Name = br.ReadString();
			if ((u & VALUE) != 0) { x.HasValue = br.ReadBoolean(); if (x.HasValue) { x.ValueType = br.ReadByte(); if (x.ValueType == 0xFF) x.Value = br.ReadInt64(); else switch ((DataType)x.ValueType) { case DataType.Boolean: x.Value = br.ReadBoolean(); break; case DataType.Number: x.Value = br.ReadDouble(); break; case DataType.String: x.Value = br.ReadString(); break; } } }
			if ((u & SYMBOL) != 0) x.Sym = br.ReadInt32(); if ((u & SYMLIST) != 0) { x.Syms = new int[br.ReadInt32()]; for (int k = 0; k < x.Syms.Length; k++) x.Syms[k] = br.ReadInt32(); }
			m.Code.Add(x);
		}
		m.Tail = br.ReadBytes((int)((blockAt >= 0 ? blockAt : ms.Length) - ms.Position)); if (blockAt >= 0) m.Block = Block.Parse(br); return m;
	}
	public byte[] Write()
	{
		var ms = new MemoryStream(); var bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
		bw.Write(0x1A0D234E4F4F4D1DUL); bw.Write(Version); bw.Write(Flags); bw.Write(Release); bw.Write((byte)0); bw.Write(HasUpvalues); bw.Write(Len); bw.Write(Syms.Count);
		foreach (Sym s in Syms) { bw.Write(s.Type); bw.Write(s.Index); bw.Write(s.Name ?? ""); }
		foreach (Sym s in Syms) bw.Write(s.Env);
		foreach (Ins x in Code)
		{
			bw.Write(x.Op); int u = Usage[x.Op]; if (u < 0) u = 0;
			if ((u & NUM) != 0) bw.Write(x.N1); if ((u & NUM2) != 0) bw.Write(x.N2); if ((u & NUM3) != 0) bw.Write(x.N3); if ((u & NAME) != 0) bw.Write(x.Name ?? "");
			if ((u & VALUE) != 0) { bw.Write(x.HasValue); if (x.HasValue) { bw.Write(x.ValueType); if (x.ValueType == 0xFF) bw.Write(x.Value is long ? (long)x.Value : 0L); else switch ((DataType)x.ValueType) { case DataType.Boolean: bw.Write(x.Value is bool && (bool)x.Value); break; case DataType.Number: bw.Write(x.Value is double ? (double)x.Value : 0.0); break; case DataType.String: bw.Write(x.Value as string ?? ""); break; } } }
			if ((u & SYMBOL) != 0) bw.Write(x.Sym); if ((u & SYMLIST) != 0) { bw.Write(x.Syms.Length); foreach (int k in x.Syms) bw.Write(k); }
		}
		bw.Write(Tail); if (Block != null) Block.Write(bw); bw.Flush(); return ms.ToArray();
	}
	public Model Clone() { var m = new Model { Version = Version, Flags = Flags, Release = Release, HasUpvalues = HasUpvalues, Len = Len, Tail = Tail, Block = Block == null ? null : Block.Clone() }; foreach (Sym s in Syms) m.Syms.Add(new Sym { Type = s.Type, Index = s.Index, Name = s.Name, Env = s.Env }); foreach (Ins x in Code) m.Code.Add(x.Clone()); return m; }
}

static class Mutate
{
	static readonly string[] Names = { "...", "_ENV", "for..in", "", "x", "(for state)", "n" };
	static readonly int[] Odd = { 0, 1, -1, 2, 3, 4, -2, 5, 7, 16, 127, 128, 255, 256, 4095, 65535, 65536, 1 << 20, int.MaxValue, int.MinValue, int.MaxValue - 1 };
	static int Num(Random r, int old, Model m) { switch (r.Next(8)) { case 0: return old + 1; case 1: return old - 1; case 2: return Odd[r.Next(Odd.Length)]; case 3: return r.Next(m.Code.Count + 2); case 4: return m.Code[r.Next(m.Code.Count)].N1; case 5: return -old; case 6: return old ^ (1 << r.Next(31)); default: return r.Next(-3, 12); } }
	static int SymRef(Random r, Model m) { switch (r.Next(6)) { case 0: return -1; case 1: return m.Syms.Count; case 2: return int.MaxValue; default: return m.Syms.Count == 0 ? 0 : r.Next(m.Syms.Count); } }
	static Ins RandomIns(Random r, Model m)
	{
		var x = m.Code.Count > 0 && r.Next(3) > 0 ? m.Code[r.Next(m.Code.Count)].Clone() : new Ins();
		if (r.Next(2) == 0) x.Op = (byte)r.Next(Model.OpCount);
		if (r.Next(2) == 0) x.N1 = Num(r, x.N1, m); if (r.Next(3) == 0) x.N2 = Num(r, x.N2, m); if (r.Next(3) == 0) x.N3 = Num(r, x.N3, m);
		if (x.Sym < 0 || r.Next(3) == 0) x.Sym = SymRef(r, m); if (r.Next(4) == 0) x.Syms = Enumerable.Range(0, r.Next(4)).Select(_ => SymRef(r, m)).ToArray();
		if (!x.HasValue && r.Next(2) == 0) { x.HasValue = true; x.ValueType = (byte)DataType.Number; x.Value = (double)r.Next(5); }
		return x;
	}
	// One change by a writer that knows the format. Returns what it did.
	public static string One(Random r, Model m)
	{
		int at = r.Next(m.Code.Count); Ins x = m.Code[at]; int u = Model.Usage[x.Op];
		switch (r.Next(23))
		{
			case 0: { byte op = (byte)(r.Next(8) == 0 ? r.Next(256) : r.Next(Model.OpCount)); x.Op = op; return "op@" + at + "=" + op; }
			case 1: case 2: x.N1 = Num(r, x.N1, m); return "n1@" + at + "=" + x.N1;
			case 3: x.N2 = Num(r, x.N2, m); return "n2@" + at + "=" + x.N2;
			case 4: x.N3 = Num(r, x.N3, m); return "n3@" + at + "=" + x.N3;
			case 5: x.Sym = SymRef(r, m); return "sym@" + at + "=" + x.Sym;
			case 6: { var l = x.Syms.ToList(); int k = r.Next(3); if (k == 0 || l.Count == 0) l.Insert(r.Next(l.Count + 1), SymRef(r, m)); else if (k == 1) l.RemoveAt(r.Next(l.Count)); else l[r.Next(l.Count)] = SymRef(r, m); x.Syms = l.ToArray(); return "syms@" + at; }
			case 7: x.Name = Names[r.Next(Names.Length)]; return "name@" + at + "=" + x.Name;
			case 8: { switch (r.Next(9)) { case 0: x.HasValue = false; break; case 1: x.HasValue = true; x.ValueType = (byte)DataType.Table; break; case 2: x.HasValue = true; x.ValueType = (byte)DataType.Nil; break; case 3: x.HasValue = true; x.ValueType = (byte)DataType.Void; break; case 4: x.HasValue = true; x.ValueType = (byte)DataType.Number; x.Value = r.Next(3) == 0 ? double.NaN : (double)Odd[r.Next(Odd.Length)]; break; case 5: x.HasValue = true; x.ValueType = (byte)DataType.String; x.Value = Names[r.Next(Names.Length)]; break; case 6: x.HasValue = true; x.ValueType = 0xFF; x.Value = (long)Odd[r.Next(Odd.Length)]; break; case 7: x.HasValue = true; x.ValueType = (byte)DataType.Boolean; x.Value = r.Next(2) == 0; break; default: x.HasValue = true; x.ValueType = (byte)r.Next(256); break; } return "value@" + at + ":" + x.ValueType; }
			case 9: { if (m.Syms.Count == 0) return "none"; Sym s = m.Syms[r.Next(m.Syms.Count)]; switch (r.Next(5)) { case 0: s.Type = (byte)(r.Next(3) == 0 ? s.Type ^ 0x80 : r.Next(5)); return "symtype=" + s.Type; case 1: s.Index = Num(r, s.Index, m); return "symindex=" + s.Index; case 2: s.Name = Names[r.Next(Names.Length)]; return "symname=" + s.Name; case 3: s.Env = SymRef(r, m); return "symenv=" + s.Env; default: m.Syms.Add(new Sym { Type = (byte)r.Next(5), Index = Num(r, 0, m), Name = Names[r.Next(Names.Length)], Env = -1 }); return "symadd"; } }
			case 10: m.HasUpvalues = !m.HasUpvalues; return "hasupvalues";
			case 11: m.Len = Num(r, m.Len, m); return "len=" + m.Len;
			case 12: m.Code.Insert(at, RandomIns(r, m)); m.Len++; if (r.Next(2) == 0) m.Code[0].N1++; return "insert@" + at;
			case 13: m.Code.Insert(at, RandomIns(r, m)); m.Len++; m.Code[0].N1++; Shift(m, at, 1); return "insert+fix@" + at;
			case 14: if (m.Code.Count < 4) return "none"; m.Code.RemoveAt(at); m.Len--; if (r.Next(2) == 0) m.Code[0].N1--; return "remove@" + at;
			case 15: if (m.Code.Count < 4 || at == 0) return "none"; m.Code.RemoveAt(at); m.Len--; m.Code[0].N1--; Shift(m, at, -1); return "remove+fix@" + at;
			case 16: { int b = r.Next(m.Code.Count); Ins t = m.Code[at]; m.Code[at] = m.Code[b]; m.Code[b] = t; return "swap@" + at + "," + b; }
			case 17: m.Code[at] = m.Code[r.Next(m.Code.Count)].Clone(); return "copy@" + at;
			case 18: m.Code[at] = RandomIns(r, m); return "replace@" + at;
			case 19: { if ((u & 0x8000) == 0) { foreach (Ins j in m.Code) if ((Model.Usage[j.Op] & 0x8000) != 0 && r.Next(3) == 0) { j.N1 = r.Next(m.Code.Count + 1); return "jump=" + j.N1; } return "none"; } x.N1 = r.Next(m.Code.Count + 1); return "jump@" + at + "=" + x.N1; }
			// A dump that is long in one place: what grows faster than the dump shows as time or memory.
			case 22: { int n = 1 << r.Next(4, 15); Ins y = r.Next(2) == 0 ? x : RandomIns(r, m); m.Code.InsertRange(at, Enumerable.Range(0, n).Select(_ => y.Clone())); m.Len += n; m.Code[0].N1 += n; Shift(m, at, n); return "many@" + at + "x" + n; }
			case 20: if (r.Next(8) == 0) { m.Version = 0x15E + r.Next(0x20); return "version=" + m.Version.ToString("X"); } m.Flags ^= (byte)(1 << r.Next(r.Next(4) == 0 ? 8 : 3)); return "flags=" + m.Flags.ToString("X");
			default: if (m.Tail.Length == 0) return "none"; m.Tail = (byte[])m.Tail.Clone(); m.Tail[r.Next(m.Tail.Length)] = (byte)r.Next(256); return "tail";
		}
	}
	// After an insert or removal at 'at': the jumps and lengths that span it follow, as a careful writer would do.
	static void Shift(Model m, int at, int by)
	{
		for (int k = 0; k < m.Code.Count; k++) { Ins j = m.Code[k]; int u = Model.Usage[j.Op]; if (u < 0) continue; if ((u & 0x8000) != 0 && j.N1 > at) j.N1 += by; else if (j.Op == 21 /* Meta */ && k != 0 && k < at && k + j.N1 >= at) j.N1 += by; }
	}
}
