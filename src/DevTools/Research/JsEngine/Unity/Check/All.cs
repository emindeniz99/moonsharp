// The program of ../il2cpp.sh: the samples of the package as in a player, and the tests of the public types.
using System;

static class All
{
	static int Main(string[] args)
	{
		int bad = SampleCheck.Main(args);
		Samples.RunAll();
		Tests.RunAll();
		Console.WriteLine((Check.Bad == 0 ? "API_PASS: " : "API_FAIL: ") + Check.Good + " good, " + Check.Bad + " bad");
		return bad + Check.Bad;
	}
}
