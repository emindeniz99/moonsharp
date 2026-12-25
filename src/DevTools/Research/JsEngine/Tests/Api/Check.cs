using System;

static class Check
{
	public static int Good, Bad;

	public static void Run(string name, Action test)
	{
		try
		{
			test();
			Good++;
		}
		catch (Exception e)
		{
			Bad++;
			Console.WriteLine("FAILED " + name + ": " + e);
		}
	}

	public static void Same(object expected, object got)
	{
		if (!Equals(expected, got))
			throw new Exception("expected " + expected + ", got " + got);
	}

	public static void That(bool holds, string what)
	{
		if (!holds)
			throw new Exception(what);
	}

	public static T Throws<T>(Action action) where T : Exception
	{
		try { action(); }
		catch (T e) { return e; }

		throw new Exception("no " + typeof(T).Name);
	}
}
