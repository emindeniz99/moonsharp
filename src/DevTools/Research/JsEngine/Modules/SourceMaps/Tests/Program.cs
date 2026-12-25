// run FILE..: imports each file as a module and prints what it prints; debug FILE: with a debugger, for debugger.py. host: Host.cs. broken SEED COUNT FILE..: Broken.cs.
using System;
using System.Collections.Generic;
using System.IO;
using JsEngine;

static class Program
{
	static int Main(string[] args)
	{
		if (args[0] == "host")
			return Host.Run();

		// The first line on the error output is the port of the debugger, and the script waits for an editor.
		bool isDebugged = args[0] == "debug";

		if (args[0] == "broken")
			return Broken.Run(int.Parse(args[1]), int.Parse(args[2]), args[3..]);

		foreach (string file in args[1..])
		{
			string folder = Path.GetDirectoryName(Path.GetFullPath(file));
			Console.WriteLine("== " + Path.GetFileName(Path.GetDirectoryName(folder)) + "/" + Path.GetFileName(folder) + "/" + Path.GetFileName(file));

			using var engine = new Engine(new EngineOptions
			{
				Libraries = { JsSourceMaps.Library }, TimeLimitMs = isDebugged ? 0 : 5000, Console = (level, text) => Console.WriteLine(text),
				ModuleLoader = (name, from) =>
				{
					string path = MapPath(from.Length > 0 ? Path.GetDirectoryName(from) : "", name);
					return File.Exists(Path.Combine(folder, path)) ? new JsSource(path, File.ReadAllText(Path.Combine(folder, path))) : null;
				}
			});

			if (isDebugged)
			{
				Console.Error.WriteLine(engine.StartDebugger());
				engine.WaitForDebugger(10000);
			}

			try { engine.Import(Path.GetFileName(file)); }
			catch (JsException e) { Console.WriteLine("UNCAUGHT " + e.ScriptStack); }
		}

		return 0;
	}

	static string MapPath(string folder, string name)
	{
		var parts = new List<string>();

		foreach (string part in (folder + "/" + name).Split('/'))
			if (part == "..") parts.RemoveAt(parts.Count - 1);
			else if (part != "." && part != "") parts.Add(part);

		return string.Join("/", parts);
	}
}
