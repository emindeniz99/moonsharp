using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

/// <summary>
/// Damages programs: tokens of the source removed, doubled, swapped or replaced, and single characters added. Loading it, and running what loads,
/// may end in a script error only. Any other exception is a finding. With an output file it also writes the
/// damaged programs and whether each loads, for load.lua on Lua 5.2.
/// </summary>
static class Damage
{
	static readonly Regex s_Token = new Regex(@"\s+|[A-Za-z_]\w*|\d[\w.]*|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|\.\.\.|\.\.|[=~<>]=|::|.", RegexOptions.Singleline);

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		MoonSharp.Interpreter.Script.DefaultOptions.RegisterVm = System.Environment.GetEnvironmentVariable("REGISTER_VM") != "0";

		// These programs are compared with the real Lua 5.2.4.
		Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
		if (args.Length < 3)
		{
			Console.Error.WriteLine("usage: damage programs.txt seed rounds [damaged.txt loads.txt]");
			return 64;
		}

		string[] programs = File.ReadAllText(args[0], Encoding.Latin1).Split("\n--@@@\n");
		var random = new Random(int.Parse(args[1]));
		int rounds = int.Parse(args[2]), loaded = 0, total = 0, dumps = 0;
		var findings = new Dictionary<string, string>();
		var damaged = new StringBuilder();
		var loads = new StringBuilder();
		string[][] tokens = programs.Select(p => s_Token.Matches(p).Select(m => m.Value).ToArray()).ToArray();
		Script script = null;

		for (int round = 0; round < rounds; round++)
		{
			foreach (string[] program in tokens)
			{
				if (total++ % 200 == 0)
					script = NewScript();

				var t = program.ToList();

				for (int k = random.Next(1, 3); k > 0 && t.Count > 1; k--)
				{
					int at = random.Next(t.Count), other = random.Next(t.Count);
					string[] from = random.Next(3) == 0 ? tokens[random.Next(tokens.Length)] : program;

					switch (random.Next(5))
					{
						case 0: t.RemoveAt(at); break;
						case 1: t.Insert(at, t[at]); break;
						case 2: string s = t[at]; t[at] = t[other]; t[other] = s; break;
						case 3: t[at] = from[random.Next(from.Length)]; break;
						case 4: t.Insert(at, from[random.Next(from.Length)]); break;
					}
				}

				string source = string.Concat(t);

				// Characters that start or end comments, strings and numerals, for the lexer.
				if (random.Next(3) == 0 && source.Length > 0)
				{
					const string special = "--[[]]==\"'\\\n\r\0 .0x1eEpP+zZu{};:~#";

					for (int k = random.Next(1, 4); k > 0; k--)
						source = source.Insert(random.Next(source.Length), new string(special[random.Next(special.Length)], random.Next(1, 3)));
				}

				bool loads1 = Try(findings, "source", source, () => { script.LoadString(source, null, "=c"); });

				if (loads1)
				{
					loaded++;
					Try(findings, "run", source, () => script.DoString(source, null, "=c"));
					dumps += LoadDamagedDump(findings, random, script, source);
				}

				if (args.Length > 4)
				{
					damaged.Append(source).Append("\n--@@@\n");
					loads.Append(loads1 ? "1\n" : "0\n");
				}
			}
		}

		if (args.Length > 4)
		{
			File.WriteAllText(args[3], damaged.ToString(), Encoding.Latin1);
			File.WriteAllText(args[4], loads.ToString());
		}

		Console.WriteLine("{0} damaged programs, {1} load, {2} damaged dumps load, {3} kinds of exceptions that are no script error", total, loaded, dumps, findings.Count);

		foreach (var f in findings)
			Console.WriteLine("--- {0}\n{1}", f.Key, f.Value);

		return findings.Count == 0 ? 0 : 1;
	}

	// load gives nil and a message for a damaged dump, soon. Running one that loads can end the process (docs/ROADMAP.md).
	static int LoadDamagedDump(Dictionary<string, string> findings, Random random, Script script, string source)
	{
		var dump = new MemoryStream();
		script.Dump(script.LoadString(source, null, "=c"), dump);
		byte[] bytes = dump.ToArray();
		Func<bool> load = () => script.Call(s_Load, "MoonSharp_dump_b64::" + Convert.ToBase64String(bytes), "=c", "b").Type == DataType.Function;

		if (!load())
			throw new InvalidOperationException("an undamaged dump does not load");

		if (random.Next(8) == 0)
			Array.Resize(ref bytes, random.Next(bytes.Length));

		for (int k = random.Next(1, 4); k > 0 && bytes.Length > 0; k--)
			bytes[random.Next(bytes.Length)] = random.Next(3) == 0 ? (byte)255 : (byte)random.Next(256);

		var watch = System.Diagnostics.Stopwatch.StartNew();
		bool loads = false;
		Try(findings, "dump", source, () => loads = load());

		if (watch.ElapsedMilliseconds > 1000)
			findings["dump: " + watch.ElapsedMilliseconds + " ms, " + Convert.ToBase64String(bytes)] = source;

		return loads ? 1 : 0;
	}

	static DynValue s_Load;

	static Script NewScript()
	{
		// No files and no processes: the programs are random.
		var script = new Script(CoreModules.Preset_HardSandbox | CoreModules.Metatables | CoreModules.ErrorHandling | CoreModules.Coroutine | CoreModules.LoadMethods);
		script.Globals["P"] = (Action<DynValue>)(v => { });
		script.Globals["B"] = (Action)(() => { });
		script.Options.InterruptHandler = n => n > 200000;
		s_Load = script.Globals.Get("load"); // a damaged program can replace the global
		return script;
	}

	static bool Try(Dictionary<string, string> findings, string where, string source, Action action)
	{
		try
		{
			action();
			return true;
		}
		catch (InterpreterException e) when (!(e is InternalErrorException))
		{
			return false;
		}
		catch (Exception e)
		{
			string at = e.StackTrace == null ? "" : string.Join(" < ", e.StackTrace.Split('\n').Take(3).Select(l => Regex.Replace(l.Trim(), @"\(.*", "")));
			string key = where + " " + e.GetType().Name + ": " + Regex.Replace(e.Message, @"\d+", "N") + " " + at, old;

			// Keep the shortest program for each.
			if (!findings.TryGetValue(key, out old) || old.Length > source.Length)
				findings[key] = source;

			return false;
		}
	}
}
