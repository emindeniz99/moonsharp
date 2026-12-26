// What the load of a Lua text costs, for unity-il2cpp.sh. app FILE first: microseconds of the first load of the process. FILE later N: the median
// of N loads. FILE count N, FILE dump N and FILE verified N: N loads of the text, of its bytecode, and of that without the check, for callgrind: the
// difference of two counts, with GC_DONT_GC=1 so that no collection falls into it. FILE.json: json.parse in place of a load.
// BALLAST=64: with so many MB of other objects in the heap, as a game has them.
using System;
using System.Diagnostics;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Serialization.Json;

static class Program
{
	sealed class Node { public Node A, B; public long X, Y; }
	static Node[] s_Ballast;

	static void Main(string[] a)
	{
		string mb = Environment.GetEnvironmentVariable("BALLAST"), text = File.ReadAllText(a[0]);
		s_Ballast = new Node[string.IsNullOrEmpty(mb) ? 0 : int.Parse(mb) * 1024 * 1024 / 56];

		for (int k = 0; k < s_Ballast.Length; k++)
			s_Ballast[k] = new Node { A = s_Ballast[k / 2], B = s_Ballast[k * 7L % (k + 1)] };

		GC.Collect();
		var script = new Script(CoreModules.Preset_Default);
		var dump = new MemoryStream();
		Action load = () => script.LoadString(text, null, "game");

		if (a[0].EndsWith(".json"))
			load = () => JsonTableConverter.ParseString(text, script);

		if (a[1] == "dump" || a[1] == "verified")
		{
			script.Dump(script.LoadString(text, null, "game"), dump);
			script.Options.BinaryChunks = BinaryChunks.Allowed;
			load = () => { if (a[1] == "dump") script.LoadStream(new MemoryStream(dump.ToArray()), null, "game"); else script.LoadVerifiedDump(new MemoryStream(dump.ToArray()), null, "game"); };
		}

		var times = new double[a[1] == "first" ? 1 : int.Parse(a[2])];

		for (int k = 0; k < times.Length; k++)
		{
			long start = Stopwatch.GetTimestamp();
			load();
			times[k] = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
		}

		Array.Sort(times);
		Console.WriteLine(times.Length > 0 ? times[times.Length / 2].ToString("0.0") : "none");
	}
}
