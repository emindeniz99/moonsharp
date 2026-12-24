// What the phone test shows to Lua. No UnityEngine here.
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

// The delegate types this program converts Lua functions to itself; IL2CPP needs their code.
[assembly: MoonSharpUserDataTypes(typeof(Func<int, int>), typeof(Func<string, string>),
	typeof(MoonSharp.PhoneTest.GameTick), typeof(MoonSharp.PhoneTest.GameHit), typeof(EventHandler<MoonSharp.PhoneTest.GameHitArgs>))]

namespace MoonSharp.PhoneTest
{
	/// <summary>Has a descriptor of the source generator.</summary>
	[MoonSharpUserData]
	public class PhoneApi
	{
		public static int Counter;
		public int Field = 1;
		public int Prop { get; set; }
		public string Name { get; private set; }
		public event EventHandler<EventArgs> Changed;
		public event Action<int> Scored;
		public event PhoneMove Moved;

		public PhoneApi() : this("phone") { }
		public PhoneApi(string name) { Name = name; }

		public static int Add(int a, int b) { return a + b; }
		public int Plus(int a) { return Field + a; }
		public static string Which(int a) { return "int"; }
		public static string Which(string a) { return "string"; }
		public static string Which(PhoneApi a) { return "PhoneApi"; }
		public static int Sum(params int[] values) { int s = 0; foreach (int v in values) s += v; return s; }
		public static bool Divide(int a, int b, out int quotient, ref int calls) { quotient = a / b; calls++; return a % b == 0; }
		public static int? Maybe(int? v) { return v == null ? null : v + 1; }
		public static List<int> Numbers() { return new List<int> { 1, 2, 3 }; }
		public static int Apply(Func<int, int> f, int x) { return f(x); }
		public static DynValue CallBack(Closure f, DynValue arg) { return f.Call(arg); }
		public static PhoneVec Scale(PhoneVec v, float s) { return new PhoneVec { X = v.X * s, Y = v.Y * s, Z = v.Z * s }; }
		// A script catches a ScriptRuntimeException with pcall; any other exception goes through it to the host.
		public static int Fail(int x) { throw new ScriptRuntimeException("phone-fail-" + x); }
		public static int Crash(int x) { throw new InvalidOperationException("phone-crash-" + x); }
		public void Raise() { if (Changed != null) Changed(this, EventArgs.Empty); }
		public void Score(int n) { if (Scored != null) Scored(n); if (Moved != null) Moved(PhoneMode.On, new PhoneVec { X = n }, "far", true); }
	}

	public delegate void PhoneMove(PhoneMode mode, PhoneVec to, string name, bool fast);
	public delegate void PhoneRef(ref int value);

	[MoonSharpUserData]
	public partial struct PhoneVec
	{
		public float X, Y, Z;
		public void Double() { X *= 2; Y *= 2; Z *= 2; }
	}

	/// <summary>
	/// Registered without the generator: MoonSharp finds its members by reflection. Nothing in C# calls them,
	/// so they are here only when stripping keeps the members of a type that RegisterType&lt;T&gt;() names.
	/// </summary>
	public class PhoneReflected
	{
		public int Value = 5;
		public string Text { get; set; }
		public event Action<int> Scored;
		public event Action<PhoneMode, float> Unlisted;
		public event PhoneRef Impossible;
		public void Score(int n) { if (Scored != null) Scored(n); if (Unlisted != null) Unlisted(PhoneMode.On, n); if (Impossible != null) Impossible(ref n); }
		public PhoneReflected() { }
		public PhoneReflected(int v) { Value = v; }
		public int Plus(int x) { return Value + x; }
		public static string Kind(int x) { return "int"; }
		public static string Kind(string x) { return "string"; }
		public static int Fail(int x) { throw new ScriptRuntimeException("reflected-fail-" + x); }
		public static int Crash(int x) { throw new InvalidOperationException("reflected-crash-" + x); }
	}

	public enum PhoneMode { Off, On }
}
