using System;
using System.Collections.Generic;
using JsEngine;

[assembly: JsExport(typeof(Foreign.Vector3), typeof(Foreign.Loose), typeof(Action))]

namespace Foreign
{
	// Stand for types of somebody else: no attribute, not partial.
	public struct Vector3
	{
		public float x, y, z;
		public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
		public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
		public static Vector3 up { get { return new Vector3(0, 1, 0); } }
		public void Set(float a, float b, float c) { x = a; y = b; z = c; }
		public static float Dot(Vector3 a, Vector3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
		public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
		public static Vector3 operator *(Vector3 a, float f) { return new Vector3(a.x * f, a.y * f, a.z * f); }
	}

	public class Loose { public int N { get; set; } }
}

namespace Game
{
	using Foreign;

	[JsExport] public enum Mood { Calm, Angry = 5 }
	[JsExport] public delegate int Adder(int a, int b);
	[JsExport] public delegate Vector3 Mover(Vector3 v);
	[JsExport] public delegate int OfEnemy(Enemy e);
	[JsExport] public delegate Enemy Chooser(Enemy a, Enemy b);
	[JsExport] public delegate string Speaker(string s);
	[JsExport] public delegate bool Judge(bool b);
	[JsExport] public delegate void Runner(int n);

	[JsExport]
	public partial class Unit
	{
		public int Hp { get; set; } = 100;
		public string Name { get; set; } = "unit";
		public virtual string Speak() { return "unit speaks"; }
	}

	[JsExport]
	public partial class Enemy : Unit
	{
		public const int Limit = 9;
		public static int Made;
		public Enemy() { Made++; }
		public Enemy(string name) : this() { Name = name; }
		public Mood Mood { get; set; }
		public Vector3 Position { get; set; }
		public Enemy Target { get; set; }
		public Loose Loose { get; } = new Loose();
		public float Speed;
		public int ReadOnly { get { return 3; } }
		public int Broken { get { throw new InvalidOperationException("broken getter"); } }
		[JsHidden] public int Secret() { return 42; }
		internal int Inside() { return 1; }
		[JsName("strike")] public int Hit(int damage) { Hp -= damage; if (Hp <= 0) Died?.Invoke(damage); return Hp; }
		public int Zero() { return 0; }
		public int Add(int a, int b) { return a + b; }
		public double Sum4(double a, double b, double c, double d) { return a + b + c + d; }
		public string Which(int a) { return "int"; }
		public string Which(double a) { return "double"; }
		public string Which(string a) { return "string"; }
		public string Which(bool a) { return "bool"; }
		public string Which(Unit a) { return "Unit"; }
		public string Which(Enemy a) { return "Enemy"; }
		public string Which(Vector3 a) { return "Vector3"; }
		public string Which(int a, int b) { return "int,int"; }
		public string Say(string text, int times = 2, bool loud = false) { return text + times + (loud ? "!" : ""); }
		public Vector3 Move(Vector3 by) { return Position = Position + by; }
		public byte Small(byte b) { return b; }
		public uint Unsigned(uint b) { return b; }
		public long Big(bool tooBig) { return tooBig ? long.MaxValue : 1L << 40; }
		public void Throw(string message) { throw new InvalidOperationException(message); }
		public int Each(int count, Action<int> f) { for (int i = 0; i < count; i++) f(i); return count; }
		public int Ask(Func<int, int> f, int x) { return f(x); }
		public override string Speak() { return "enemy speaks"; }
		public event Action<int> Died;
		public static Enemy Boss { get; set; }
		public static int Twice(int n) { return 2 * n; }
	}

	[JsExport]
	public class Bag
	{
		public List<int> Numbers { get; set; } = new List<int> { 1, 2, 3 };
		public string[] Names { get; set; } = { "a", null };
		public List<Enemy> Enemies { get; } = new List<Enemy>();
		public IReadOnlyList<Mood> Moods { get; } = new[] { Mood.Angry, Mood.Calm };
		public int[][] Grid { get; set; } = { new[] { 1, 2 }, new int[0] };
		public List<Vector3> Path { get; set; } = new List<Vector3> { new Vector3(1, 2, 3) };
		public List<int> Nothing { get; set; }
		public int? Maybe { get; set; }
		public Mood? MaybeMood { get; set; }
		public Vector3? MaybePlace { get; set; }
		public int Sum(int[] all) { int sum = 0; foreach (int n in all) sum += n; return sum; }
		public int CountOf(IEnumerable<Enemy> all) { int n = 0; foreach (Enemy e in all) n += e == null ? 100 : 1; return n; }
		public List<int> Fresh(int count) { var l = new List<int>(); for (int k = 0; k < count; k++) l.Add(k); return l; }
		public IEnumerable<string> Words(string text) { foreach (string s in text.Split(' ')) yield return s; }
		public double?[] Holes() { return new double?[] { 1.5, null }; }
		public long[] Longs(bool tooBig) { return new[] { 1L, tooBig ? long.MaxValue : 2L }; }
		public string Kind(int[] a) { return "ints"; }
		public string Kind(int a) { return "int"; }
		public string Kind(int? a, int b) { return "int?,int"; }
		public int Or(int? a = null, int b = 1) { return (a ?? 40) + b; }
		public float Length(Vector3[] path) { float sum = 0; foreach (Vector3 v in path) sum += v.magnitude; return sum; }
		public int Total(Func<List<int>, List<int>> f) { List<int> l = f(Numbers); int sum = 0; foreach (int n in l) sum += n; return sum; }
		public string Ask(Func<int?, int?> f, int? x) { int? y = f(x); return y == null ? "null" : y.ToString(); }
	}

	[JsExport] public delegate Vector3[] Paths(Vector3[] path, int? count);

	public class NotExported { }
	public sealed class Hidden : Enemy { public int Extra { get { return 1; } } }
}
