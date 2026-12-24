using System;
using System.Runtime.CompilerServices;

// Does a method keep its locals when something that it calls throws and catches an exception?
// Prints a line per kind of throw; the exit code is 1 when a local was wrong.
static class Program
{
	const int Rounds = 50;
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
	static void Collect(int k, int depth)
	{
		try
		{
			try { Throw(k, depth); }
			finally { s_Garbage = new byte[1000]; GC.Collect(); }
		}
		catch (InvalidOperationException) { s_Garbage = new byte[1000]; GC.Collect(); }
	}

	static bool Test(string name, Action<int, int> call, int depth)
	{
		int doubles = 0, integers = 0, references = 0;

		for (int k = 0; k < Rounds; k++)
		{
			double a = Number(k), b = Number(k + 1), c = Number(k + 2), d = Number(k + 3);
			long x = Integer(k), y = Integer(k + 1), z = Integer(k + 2);
			string text = Text(k);
			double[] array = { 0.2, 0.5, 0.8 };
			call(k, depth);

			if (a != k + 0.5 || b != k + 1.5 || c != k + 2.5 || d != k + 3.5)
				doubles++;

			if (x != k * 1000003L || y != (k + 1) * 1000003L || z != (k + 2) * 1000003L)
				integers++;

			if (text != "text " + k || array[0] != 0.2 || array[1] != 0.5 || array[2] != 0.8)
				references++;
		}

		Console.WriteLine("{0} {1}, {2} frames: of {3} calls wrong: doubles {4}, integers {5}, references {6}",
			Environment.Version, name, depth + 1, Rounds, doubles, integers, references);
		return doubles + integers + references == 0;
	}

	static int Main()
	{
		bool right = true;

		foreach (int depth in new[] { 0, 19 })
		{
			right &= Test("no exception", Nothing, depth);
			right &= Test("catch", Catch, depth);
			right &= Test("finally and catch", Finally, depth);
			right &= Test("collections", Collect, depth);
		}

		return right ? 0 : 1;
	}
}
