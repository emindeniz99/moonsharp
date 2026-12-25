using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Text; using MoonSharp.Interpreter; using MoonSharp.Interpreter.IO;

// A dump as its parts, so that one field can be changed and the rest stays well formed.
class Model
{
	public int Version; public byte Flags; public byte[] Release; public bool HasUpvalues; public Block Block;
	public static Model Parse(byte[] dump)
	{
		var m = new Model(); var ms = new MemoryStream(dump); var br = new BinDumpBinaryReader(ms, Encoding.UTF8);
		br.ReadUInt64(); m.Version = br.ReadInt32(); m.Flags = br.ReadByte(); var rel = new List<byte>(); for (byte c = br.ReadByte(); c != 0; c = br.ReadByte()) rel.Add(c); m.Release = rel.ToArray(); m.HasUpvalues = br.ReadBoolean();
		m.Block = Block.Parse(br, (m.Flags & 1) != 0); return m;
	}
	public byte[] Write()
	{
		var ms = new MemoryStream(); var bw = new BinDumpBinaryWriter(ms, Encoding.UTF8);
		bw.Write(0x1A0D234E4F4F4D1DUL); bw.Write(Version); bw.Write(Flags); bw.Write(Release); bw.Write((byte)0); bw.Write(HasUpvalues);
		Block.Write(bw); bw.Flush(); return ms.ToArray();
	}
	public Model Clone() { return new Model { Version = Version, Flags = Flags, Release = Release, HasUpvalues = HasUpvalues, Block = Block.Clone() }; }
}
