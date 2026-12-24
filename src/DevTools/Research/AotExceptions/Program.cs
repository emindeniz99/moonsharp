using System;
using System.Runtime.CompilerServices;

// Does a method keep its locals when something that it calls throws and catches an exception?
// Prints each wrong value and a line per kind of throw; the exit code is the number of wrong values (on Linux modulo 256).
// C# 9 and nothing but the base library, so that Unity can compile it too.
static class Program
{
	const int Rounds = 5, Calls = 4;
	static int s_Wrong;
	static int s_Finally;
	static object s_Garbage;

	[MethodImpl(MethodImplOptions.NoInlining)] static double Number(int i) { return i + 0.5; }
	[MethodImpl(MethodImplOptions.NoInlining)] static long Integer(int i) { return i * 1000003L; }
	[MethodImpl(MethodImplOptions.NoInlining)] static string Text(int i) { return "text " + i; }

	// Every frame between the throw and the catch has values of its own in the registers that a callee must keep.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static double Throw(int k, int depth)
	{
		double a = Number(100 + k), b = Number(200 + k), c = Number(300 + k), d = Number(400 + k);
		long x = Integer(5 + k), y = Integer(6 + k), z = Integer(7 + k);

		if (depth == 0)
			throw new InvalidOperationException();

		Throw(k, depth - 1);
		return a + b + c + d + Number(k) + x + y + z;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Nothing(int k, int depth) { Number(k); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Catch(int k, int depth)
	{
		try { Throw(k, depth); }
		catch (InvalidOperationException) { }
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Finally(int k, int depth)
	{
		try
		{
			try { Throw(k, depth); }
			finally { s_Finally++; }
		}
		catch (InvalidOperationException) { }
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void ThrowAnother(int k, int depth)
	{
		try
		{
			try { Throw(k, depth); }
			catch (InvalidOperationException e) { throw new ArgumentException("another", e); }
		}
		catch (ArgumentException) { }
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void Collect(int k, int depth)
	{
		try
		{
			try { Throw(k, depth); }
			finally { s_Garbage = new byte[1000]; GC.Collect(); }
		}
		catch (InvalidOperationException) { s_Garbage = new byte[1000]; GC.Collect(); }
	}

	// The expected value is made in here, where no register of the caller can spoil it.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Check(int i, double value) { return Check(Number(i), value); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Check(int i, long value) { return Check(Integer(i), value); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Check(int i, string value) { return Check(Text(i), value); }

	static int Check(object expected, object value)
	{
		if (expected.Equals(value))
			return 0;

		Console.WriteLine("  {0} instead of {1}", value, expected);
		s_Wrong++;
		return 1;
	}

	// The loop makes the compiler keep the locals in registers: a value that is used once goes to the stack, which is safe.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Doubles(Action<int, int> call, int k, int depth)
	{
		double a = Number(k), b = Number(k + 1);
		int wrong = 0;

		for (int i = 0; i < Calls; i++)
		{
			call(k, depth);
			wrong += Check(k, a) + Check(k + 1, b);
		}

		return wrong;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int Integers(Action<int, int> call, int k, int depth)
	{
		long a = Integer(k), b = Integer(k + 1);
		int wrong = 0;

		for (int i = 0; i < Calls; i++)
		{
			call(k, depth);
			wrong += Check(k, a) + Check(k + 1, b);
		}

		return wrong;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int References(Action<int, int> call, int k, int depth)
	{
		string a = Text(k), b = Text(k + 1);
		int wrong = 0;

		for (int i = 0; i < Calls; i++)
		{
			call(k, depth);
			wrong += Check(k, a) + Check(k + 1, b);
		}

		return wrong;
	}

	static void Test(string name, Action<int, int> call, int depth)
	{
		int doubles = 0, integers = 0, references = 0;

		for (int k = 0; k < Rounds; k++)
		{
			doubles += Doubles(call, k, depth);
			integers += Integers(call, k, depth);
			references += References(call, k, depth);
		}

		Console.WriteLine("{0} {1}, {2} frames: wrong of {3}: doubles {4}, integers {5}, references {6}",
			Environment.Version, name, depth + 1, 2 * Calls * Rounds, doubles, integers, references);
	}

	static int Main()
	{
		foreach (int depth in new[] { 0, 19 })
		{
			Test("no exception", Nothing, depth);
			Test("catch", Catch, depth);
			Test("finally and catch", Finally, depth);
			Test("another exception", ThrowAnother, depth);
			Test("collections", Collect, depth);
		}

		return s_Wrong;
	}
}
