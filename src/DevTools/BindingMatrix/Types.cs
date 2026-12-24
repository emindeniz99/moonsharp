// The C# side of the binding matrix: one member for every shape a number can take between a script and C#.
// Program.cs calls each of them with the same Lua values through reflection, through the descriptors of
// MoonSharp.SourceGenerator and through Hardwire's, and run.sh compares the three.
using System; using System.Collections.Generic; using System.Globalization; using MoonSharp.Interpreter;
#if GENERATED
[assembly: MoonSharpUserDataTypes(typeof(C), typeof(Pt), typeof(Shade), typeof(Bits), typeof(Big))]
#endif
public enum Shade { Dark, Light = 7 }
[Flags] public enum Bits : byte { None = 0, A = 1, B = 2 }
public enum Big : long { Small = 1, Huge = 9007199254740993L }
public partial struct Pt { public double X; public int I; public long L; public Pt(double x, int i) { X = x; I = i; L = 0; } public void Bump(int by) { I += by; X += by; } public string Show() { return C.F(X) + "/" + I + "/" + L; } }
public class C
{
	public static string F(object x) { if (x == null) return "null"; if (x is Array) { var a = (Array)x; var p = new List<string>(); foreach (var e in a) p.Add(F(e)); return x.GetType().Name + "[" + string.Join(",", p) + "]"; } var d = x as System.Collections.IDictionary; if (d != null) { var p = new List<string>(); foreach (System.Collections.DictionaryEntry e in d) p.Add(F(e.Key) + "=" + F(e.Value)); p.Sort(StringComparer.Ordinal); return "Dict{" + string.Join(",", p) + "}"; } var l = x as System.Collections.IList; if (l != null) { var p = new List<string>(); foreach (var e in l) p.Add(F(e)); return "List[" + string.Join(",", p) + "]"; } if (x is double) return "Double:" + ((double)x).ToString("R", CultureInfo.InvariantCulture); if (x is float) return "Single:" + ((float)x).ToString("R", CultureInfo.InvariantCulture); if (x is DynValue) return "DynValue:" + ((DynValue)x).Type + ":" + ((DynValue)x).ToPrintString(); if (x is Table) return "Table#" + ((Table)x).Length; if (x is Closure) return "Closure"; return x.GetType().Name + ":" + Convert.ToString(x, CultureInfo.InvariantCulture); }
	public string TSByte(sbyte x) { return F(x); } public string TByte(byte x) { return F(x); } public string TShort(short x) { return F(x); } public string TUShort(ushort x) { return F(x); }
	public string TInt(int x) { return F(x); } public string TUInt(uint x) { return F(x); } public string TLong(long x) { return F(x); } public string TULong(ulong x) { return F(x); }
	public string TFloat(float x) { return F(x); } public string TDouble(double x) { return F(x); } public string TDecimal(decimal x) { return F(x); } public string TChar(char x) { return F(x); }
	public string TBool(bool x) { return F(x); } public string TString(string x) { return F(x); } public string TObject(object x) { return F(x); } public string TDyn(DynValue x) { return F(x); }
	public string TShade(Shade x) { return F(x); } public string TBits(Bits x) { return F(x); } public string TBig(Big x) { return F(x); }
	public string TNInt(int? x) { return F(x); } public string TNLong(long? x) { return F(x); } public string TNDouble(double? x) { return F(x); } public string TNShade(Shade? x) { return F(x); } public string TNByte(byte? x) { return F(x); } public string TNBool(bool? x) { return F(x); }
	public string TIntArr(int[] x) { return F(x); } public string TLongArr(long[] x) { return F(x); } public string TDoubleArr(double[] x) { return F(x); } public string TObjArr(object[] x) { return F(x); } public string TByteArr(byte[] x) { return F(x); }
	public string TIntList(List<int> x) { return F(x); } public string TObjList(List<object> x) { return F(x); } public string TDict(Dictionary<string, int> x) { return F(x); } public string TDictObj(Dictionary<object, object> x) { return F(x); } public string TDictLong(Dictionary<long, double> x) { return F(x); }
	public string TPt(Pt x) { return x.Show(); }
	public string Ov(int x) { return "Ov(int " + x + ")"; } public string Ov(double x) { return "Ov(double " + F(x) + ")"; } public string Ov(string x) { return "Ov(string " + x + ")"; }
	public string Ov2(long x) { return "Ov2(long " + x + ")"; } public string Ov2(float x) { return "Ov2(float " + F(x) + ")"; }
	public string Ov3(int a, int b) { return "Ov3(int,int)"; } public string Ov3(double a, double b) { return "Ov3(double,double)"; } public string Ov3(int a, double b) { return "Ov3(int,double)"; }
	public string Ov4(byte x) { return "Ov4(byte)"; } public string Ov4(int x) { return "Ov4(int)"; } public string Ov4(long x) { return "Ov4(long)"; } public string Ov4(double x) { return "Ov4(double)"; }
	public string Ov5(object x) { return "Ov5(object " + F(x) + ")"; } public string Ov5(int x) { return "Ov5(int)"; }
	public string Ov6(int? x) { return "Ov6(int? " + F(x) + ")"; } public string Ov6(string x) { return "Ov6(string)"; }
	public string Ov7(Shade x) { return "Ov7(Shade " + x + ")"; } public string Ov7(int x) { return "Ov7(int)"; }
	public string Ov8(float x) { return "Ov8(float)"; } public string Ov8(decimal x) { return "Ov8(decimal)"; }
	public string Ov9(uint x) { return "Ov9(uint)"; } public string Ov9(long x) { return "Ov9(long)"; } public string Ov9(ulong x) { return "Ov9(ulong)"; }
	public string Ov10(int x) { return "Ov10(int)"; } public string Ov10(int x, int y) { return "Ov10(int,int)"; } public string Ov10(params int[] x) { return "Ov10(params " + x.Length + ")"; }
	public string Ov11(bool x) { return "Ov11(bool)"; } public string Ov11(double x) { return "Ov11(double)"; } public string Ov11(object x) { return "Ov11(object)"; }
	public string Def(int a = 5, double b = 2.5, long c = 9007199254740993L, string s = "d") { return F(a) + " " + F(b) + " " + F(c) + " " + s; }
	public string ParI(params int[] x) { return F(x); } public string ParO(params object[] x) { return F(x); } public string ParD(string s, params double[] x) { return s + F(x); }
	public string Out(int a, out int b, ref double c) { b = a * 2; c = c + 0.5; return "ret"; }
	public sbyte GSByte() { return -128; } public byte GByte() { return 255; } public short GShort() { return -32768; } public ushort GUShort() { return 65535; } public int GInt() { return int.MinValue; } public uint GUInt() { return uint.MaxValue; }
	public long GLong() { return 9007199254740993L; } public long GLongMax() { return long.MaxValue; } public ulong GULong() { return 9007199254740993UL; } public ulong GULongMax() { return ulong.MaxValue; }
	public float GFloat() { return 2.5f; } public float GFloatInt() { return 3f; } public double GDouble() { return 3.0; } public double GDoubleFrac() { return 0.1; } public decimal GDecimal() { return 3m; } public decimal GDecimalFrac() { return 0.1m; } public char GChar() { return 'c'; }
	public Shade GShade() { return Shade.Light; } public Bits GBits() { return Bits.A | Bits.B; } public Big GBig() { return Big.Huge; }
	public int? GNInt() { return 5; } public int? GNIntNull() { return null; } public long? GNLong() { return 9007199254740993L; } public double? GNDouble() { return 5.0; } public Shade? GNShade() { return Shade.Light; }
	public object GObjInt() { return 5; } public object GObjLong() { return 5L; } public object GObjDouble() { return 5.0; } public object GObjFloat() { return 5f; } public object GObjDecimal() { return 5m; } public object GObjByte() { return (byte)5; } public object GObjULong() { return ulong.MaxValue; } public object GObjEnum() { return Shade.Light; } public object GObjChar() { return 'c'; }
	public DynValue GDynInt() { return DynValue.NewNumber(5); } public DynValue GDynDouble() { return DynValue.NewNumber(5.5); }
	public int[] GIntArr() { return new[] { 1, 2 }; } public long[] GLongArr() { return new[] { 9007199254740993L }; } public double[] GDoubleArr() { return new[] { 1.0, 2.5 }; } public object[] GObjArr() { return new object[] { 1, 2L, 3.0, 4f, "s" }; }
	public List<int> GIntList() { return new List<int> { 1, 2 }; } public Dictionary<string, long> GDict() { return new Dictionary<string, long> { { "k", 9007199254740993L } }; } public Dictionary<int, double> GDictInt() { return new Dictionary<int, double> { { 1, 1.0 }, { 2, 2.5 } }; }
	public Pt GPt() { return new Pt(1.0, 2); } public Tuple<int, double> GTuple() { return Tuple.Create(1, 2.0); } public IEnumerable<int> GEnum() { yield return 1; yield return 2; } public IEnumerable<double> GEnumD() { yield return 1.0; yield return 2.5; }
	public sbyte PSByte { get; set; } public byte PByte { get; set; } public short PShort { get; set; } public ushort PUShort { get; set; } public int PInt { get; set; } public uint PUInt { get; set; } public long PLong { get; set; } public ulong PULong { get; set; }
	public float PFloat { get; set; } public double PDouble { get; set; } public decimal PDecimal { get; set; } public char PChar { get; set; } public object PObject { get; set; } public Shade PShade { get; set; } public Bits PBits { get; set; } public int? PNInt { get; set; } public double? PNDouble { get; set; } public string PString { get; set; }
	public int FInt; public long FLong; public double FDouble; public float FFloat; public byte FByte; public object FObject; public Shade FShade; public int? FNInt; public Pt FPt; public decimal FDecimal;
	public static int SInt; public static double SDouble; public static string STake(long x) { return "S" + F(x); } public static string STakeD(double x) { return "S" + F(x); } public const int KInt = 42; public const double KDouble = 4.5; public const long KLong = 9007199254740993L; public static readonly float RFloat = 1.5f;
	public string this[int i] { get { return "idx(int " + i + ")"; } set { PString = "set(int " + i + ")=" + value; } }
	public string this[string s] { get { return "idx(string " + s + ")"; } set { PString = "set(string " + s + ")=" + value; } }
	public string this[int i, int j] { get { return "idx(int,int)"; } set { PString = "set(int,int)=" + value; } }
	public int V; public C() { } public C(int v) { V = v; PString = "ctor(int)"; } public C(double v) { V = (int)v; PString = "ctor(double)"; } public C(string v) { PString = "ctor(string)"; }
	public static C operator +(C a, int b) { return new C { V = a.V + b, PString = "op+(C,int)" }; } public static C operator +(C a, double b) { return new C { V = a.V, PString = "op+(C,double)" }; } public static C operator +(int a, C b) { return new C { V = a + b.V, PString = "op+(int,C)" }; }
	public static C operator *(C a, long b) { return new C { V = a.V, PString = "op*(C,long)" }; } public static C operator -(C a) { return new C { V = -a.V, PString = "neg" }; }
	public static bool operator <(C a, C b) { return a.V < b.V; } public static bool operator >(C a, C b) { return a.V > b.V; }
	public static implicit operator C(int v) { return new C { V = v, PString = "implicit(int)" }; } public static explicit operator double(C c) { return c.V + 0.5; }
	public string TC(C c) { return c == null ? "null" : "C(" + c.V + "," + c.PString + ")"; }
	public string Fn(Func<int, int> f) { return F(f(20)); } public string FnD(Func<double, double> f) { return F(f(2.5)); } public string FnO(Func<object, object> f) { return F(f(7)); } public string Act(Action<long> a) { a(9007199254740993L); return "acted"; } public string FnL(Func<long> f) { return F(f()); } public string FnB(Func<byte> f) { return F(f()); }
}
