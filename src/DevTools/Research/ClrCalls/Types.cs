using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(Kind), typeof(List<double>), typeof(Dictionary<string, double>), typeof(Action<float>), typeof(Action<Table, float>), typeof(TwoInts), typeof(Action<int, float, string>), typeof(OnHit), typeof(OneObject), typeof(Func<string, string>))]

public delegate int TwoInts(int a, int b);
public delegate int OnHit(int damage, float distance, string weapon);
public delegate int OneObject(Obj o);

public enum Kind { A, B, C }

[MoonSharpUserData]
public partial struct Vec
{
	public float x, y, z;
	public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	public float Dot(Vec o) { return x * o.x + y * o.y + z * o.z; }
	public float Sum { get { return x + y + z; } }
	public static Vec operator +(Vec a, Vec b) { return new Vec(a.x + b.x, a.y + b.y, a.z + b.z); }
}

[MoonSharpUserData]
public class Item { public int Id = 7; }

[MoonSharpUserData]
public class Obj
{
	readonly Item m_Item = new Item();
	readonly Table m_Table;
	double m_Sum;
	readonly double[] m_Array = new double[16];

	public int IntField = 3;
	public string StringField = "field";
	public Item ItemField;
	public Vec VecField = new Vec(1, 2, 3);
	public int Int { get; set; }
	public double Double { get; set; }
	public string Text { get; set; } = "text";
	public Item Thing { get { return m_Item; } }
	public Vec Position { get; set; }
	public Kind Kind { get; set; }
	public static int Shared { get; set; }
	public double this[int i] { get { return m_Array[i & 15]; } set { m_Array[i & 15] = value; } }

	public Obj() { ItemField = m_Item; }

	public static int Static0() { return 1; }
	public static int Static2(int a, int b) { return a + b; }
	public void Void0() { }
	public int Get0() { return 1; }
	public int Int1(int a) { return a; }
	public int Int2(int a, int b) { return a + b; }
	public int Int3(int a, int b, int c) { return a + b + c; }
	public int Int4(int a, int b, int c, int d) { return a + b + c + d; }
	public double Double2(double a, double b) { return a + b; }
	public float Float3(float a, float b, float c) { return a + b + c; }
	public bool Bool1(bool a) { return !a; }
	public string Text1(string s) { return s; }
	public int TextLength(string s) { return s.Length; }
	public Kind Kind1(Kind k) { return k; }
	public void Kind0(Kind k) { }
	public int ItemId(Item i) { return i.Id; }
	public Item GetItem() { return m_Item; }
	public void SetPosition(Vec v) { Position = v; }
	public Vec GetPosition() { return Position; }
	public void TakeTable(Table t) { }
	public void TakeClosure(Closure f) { }
	public DynValue Value1(DynValue v) { return v; }
	public object Object1(object o) { return o; }
	public int Optional(int a, int b = 2, string c = null) { return a + b; }
	public int Params(params int[] a) { return a.Length; }
	public void Ref1(ref int a) { a++; }

	public int Pick(int a) { return 1; }
	public int Pick(string a) { return 2; }
	public int Pick(Item a) { return 3; }
	public int Pick(int a, int b) { return 4; }

	public event Action<string> Fired;
	public void Fire(int n) { for (int i = 0; i < n; i++) Fired("x"); }
}

public static class ObjExtensions
{
	public static int Extended(this Obj o, int a) { return a; }
}

/// <summary>Calls from C# into Lua, n of them.</summary>
[MoonSharpUserData]
public class Host
{
	public Item Item = new Item();
	public void Call0(int n, Closure f) { for (int i = 0; i < n; i++) f.Call(); }
	public void CallObjects2(int n, Closure f) { for (int i = 0; i < n; i++) f.Call(1, "a"); }
	public void CallItem(int n, Closure f) { for (int i = 0; i < n; i++) f.Call(Item); }
	public void Typed1(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<int, int>(i); }
	public void Typed2(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<double, double, double>(i, 2); }
	public void TypedText(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<string, string>("a"); }
	public void TypedItem(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<Item, int>(Item); }
	public void TypedVec(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<Vec, float>(new Vec(1, 2, 3)); }
	public void TypedKind(int n, Closure f) { for (int i = 0; i < n; i++) f.Call<Kind, int>(Kind.B); }
	public void Delegate2(int n, Func<double, double, double> f) { for (int i = 0; i < n; i++) f(i, 2); }
	public void ScriptCall(int n, Closure f) { Script s = f.OwnerScript; for (int i = 0; i < n; i++) s.Call(f, 1.0); }
}
