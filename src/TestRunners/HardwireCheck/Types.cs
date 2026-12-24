using System;
using System.Runtime.InteropServices;

namespace MoonSharp.HardwireCheck
{
	public enum Level : byte { Low, High = 7 }

	public class Defaults
	{
		public string Middle(int a, string s = "text", Level level = Level.High) { return a + s + level; }
		public string Kinds(double d = 0.1, long l = long.MaxValue, char c = 'c', decimal m = 1.5m, Level? n = Level.High, float f = float.NaN, bool b = true)
		{
			return string.Join(" ", d == 0.1, l == long.MaxValue, c, m == 1.5m, n, float.IsNaN(f), b);
		}
		public string Empty([Optional] int a, string s = null, Money m = default(Money), object o = null) { return a + (s ?? "null") + m.Cents + (o == null); }
		// Without the last arguments these calls are ambiguous, are calls of another overload, or do not compile.
		public string Which(byte a, long? b = 3) { return "long"; }
		public string Which(byte a, float b = 1, short c = 2) { return "float"; }
		public string Same() { return "none"; }
		public string Same(string s = "x", int n = 1) { return s + n; }
		public int Out(out int o, int a = 4) { o = a; return a + 1; }
		public string Span(ReadOnlySpan<char> s) { return "span"; }
		public string Span(string s) { return s; }
		public enum Unit { Gram, Kilo = 1000 }
		public Unit Weigh(Unit u) { return u; }
		// A script waits for these; the ones that are done need no wait.
		public System.Threading.Tasks.Task<string> Later(string s) { return System.Threading.Tasks.Task.FromResult(s + "!"); }
		public System.Threading.Tasks.Task<int> Soon() { return System.Threading.Tasks.Task.FromResult(7); }
		public System.Threading.Tasks.Task Nothing() { return System.Threading.Tasks.Task.FromResult(0); }
		public System.Threading.Tasks.TaskCompletionSource<string> Pending = new System.Threading.Tasks.TaskCompletionSource<string>();
		public System.Threading.Tasks.Task<string> Wait() { return Pending.Task; }
	}

	public class Shape
	{
		public virtual string Size(int x) { return "Shape " + x; }
	}

	// For C#, ((Circle)c).Size(1) is Size(long): it leaves overrides out when another method of the class fits.
	public class Circle : Shape
	{
		public override string Size(int x) { return "int " + x; }
		public string Size(long x) { return "long " + x; }
	}

	// Its copy method is named <Clone>$, and C# sets its properties in an initializer only.
	public record Person(string Name) { public int Age { get; init; } = 3; }

	public readonly struct Point
	{
		public readonly int X;
		public Point(int x) { X = x; }
		public int Plus(in Point other) { return X + other.X; }
		public int PlusAll(in Point other, ref int more) { return X + other.X + more++; }
		public static Point operator +(in Point a, in Point b) { return new Point(a.X + b.X); }
		public static Point operator -(in Point a) { return new Point(-a.X); }
	}

	public struct Money
	{
		public int Cents;
		public Money(int cents) { Cents = cents; }
		public void Add(int cents) { Cents += cents; } // two that change it, and one that does not
		public void Clear() { Cents = 0; }
		public readonly int Twice() { return Cents * 2; }
		public static implicit operator int(Money m) { return m.Cents; }
		public static explicit operator string(Money m) { return m.Cents + "c"; }
		public static Money operator +(Money a, Money b) { return new Money(a.Cents + b.Cents); }
		public static Money operator -(Money a) { return new Money(-a.Cents); }
		public static Money operator ++(Money a) { return new Money(a.Cents + 1); }
		public static Money operator --(Money a) { return new Money(a.Cents - 1); }
		public static bool operator true(Money a) { return a.Cents != 0; }
		public static bool operator false(Money a) { return a.Cents == 0; }
	}
}
