using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using JsEngine;

// The package `typescript` in this engine: Tests/typescript-compiler.
static class CheckTypes
{
	// PACKAGE TSCONFIG LIST check.js: the messages of each test case that the file LIST names.
	// PACKAGE TSCONFIG FOLDER check.js: the messages of the folder, and those after a change in its first file. Times and memory go to the error output.
	public static int Run(Runtime runtime, string[] args)
	{
		string lib = Path.Combine(args[1], "lib"), folder = args[3];
		bool isList = File.Exists(folder);
		var names = new List<string>();
		var added = new Dictionary<string, string>();
		long began = Stopwatch.GetTimestamp();

		foreach (string path in isList ? new string[0] : Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
			if (path.EndsWith("ts", StringComparison.Ordinal))
				names.Add(path.Substring(folder.TrimEnd('/').Length + 1).Replace('\\', '/'));

		names.Sort(string.CompareOrdinal);

		runtime.Define("readFile", (r, at, n, to) =>
		{
			string name = r.TextOf(r.Stack[at + 1]), more, path = name.StartsWith("/lib/", StringComparison.Ordinal) ? lib + name.Substring(4) : folder + name;
			path = isList && path != folder && File.Exists(name) ? name : path;
			r.Stack[to] = File.Exists(path) ? Value.Of(File.ReadAllText(path) + (added.TryGetValue(name, out more) ? more : "")) : Value.Undefined;
			return true;
		});

		try
		{
			runtime.Evaluate(File.ReadAllText(Path.Combine(lib, "typescript.js")), false, "typescript.js");
			Since("load", ref began);
			runtime.Define("config", (r, at, n, to) => { r.Stack[to] = Value.Of(File.ReadAllText(args[2])); return true; });
			runtime.Evaluate("var makeCheck = " + File.ReadAllText(args[4]).Substring(File.ReadAllText(args[4]).IndexOf("(function", StringComparison.Ordinal)), false, "check.js");

			if (isList) // of test cases, each checked alone: cases.js
			{
				var one = (JsFunction)runtime.Evaluate(File.ReadAllText(Path.Combine(Path.GetDirectoryName(args[4]), "../Tests/typescript-compiler/cases.js")), false, "cases.js").Object;

				foreach (string path in File.ReadAllLines(folder))
					Console.WriteLine(runtime.TextOf(runtime.CallFunction(one, Value.Undefined, Value.Of(path))));

				return 0;
			}

			var check = (JsFunction)runtime.Evaluate("makeCheck(ts, readFile, config())").Object;
			Console.WriteLine(runtime.TextOf(runtime.CallFunction(check, Value.Undefined, Value.Of(string.Join("\n", names)))));
			Since("first check", ref began);
			added["/" + names[0]] = "\nexport const added: number = \"text\";\n";
			Console.WriteLine("--- after a change\n" + runtime.TextOf(runtime.CallFunction(check, Value.Undefined, Value.Of(names[0]))));
			Since("second check", ref began);
			added.Clear();

			foreach (string name in names)
				added["/" + name] = "\ndeclare global { var added_" + added.Count + ": number; }\n";

			Console.WriteLine("--- after a change in all\n" + runtime.TextOf(runtime.CallFunction(check, Value.Undefined, Value.Of(string.Join("\n", names)))));
			Since("third check, all files", ref began);

			if (File.Exists("/proc/self/status"))
				foreach (string line in File.ReadAllLines("/proc/self/status"))
					if (line.StartsWith("VmHWM", StringComparison.Ordinal))
						Console.Error.WriteLine("the process at most: " + (long.Parse(line.Substring(6).Replace("kB", "").Trim()) >> 10) + " MB");

			return 0;
		}
		catch (JsError e)
		{
			Console.WriteLine(e.Message + "\n" + e.ScriptStack);
			return 1;
		}
	}

	static void Since(string name, ref long from)
	{
		double ms = (Stopwatch.GetTimestamp() - from) * 1e3 / Stopwatch.Frequency;
		Console.Error.WriteLine(name + ": " + ms.ToString("F0") + " ms, " + (GC.GetTotalMemory(true) >> 20) + " MB in use");
		from = Stopwatch.GetTimestamp();
	}
}
