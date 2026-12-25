// temporal-tests run FILE.js [ZONES.txt]: runs a script with Temporal and prints its last value, as the program in ../../../Host does without it. ZONES.txt: that of
// ../../Zones/Tool/zones.sh; the zones of TimeZoneInfo without it. temporal-tests host: Host.cs.
using System;
using System.IO;
using JsEngine;

static class TemporalTests
{
	static int Main(string[] args)
	{
		if (args.Length == 1 && args[0] == "host")
			return Host.Run();

		if (args.Length < 2 || args[0] != "run")
		{
			Console.WriteLine("usage: temporal-tests run FILE.js [ZONES.txt], or temporal-tests host");
			return 64;
		}

		JsLibrary temporal = JsTemporal.With(args.Length > 2 ? JsZones.Read(File.ReadAllText(args[2])) : JsZones.OfSystem);
		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, temporal }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = 120000 });

		try
		{
			JsValue v = engine.Run(File.ReadAllText(args[1]), Path.GetFileName(args[1]));
			Console.WriteLine(v.Type == JsType.Function ? v.Call().ToString() : v.ToString());
			return 0;
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message);
			return 1;
		}
	}
}
