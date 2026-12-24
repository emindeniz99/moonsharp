using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

/// <summary>
/// Stops a script in the middle of random work, again and again, and asks each time whether it still behaves like a new
/// one. See README.md.
/// </summary>
static class Program
{
	class HostError : Exception { }

	static readonly string s_Work = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "work.lua"));
	static Random s_Random;
	static bool s_CompareMemory;
	static string s_Harness;
	static string[] s_Programs;

	// The calls of the interrupt handler and of the C# functions in this round, and the ones that stop the script.
	static int s_Checks, s_StopAt = -1, s_Calls, s_ThrowAt = -1;
	static bool s_HandlerThrows;

	static int Main(string[] args)
	{
		if (args.Length != 3 && args.Length != 4)
		{
			Console.Error.WriteLine("usage: AfterStop <seed> <rounds> memory | <seed> <rounds> <harness.lua> <programs.txt>");
			return 2;
		}

		s_Random = new Random(int.Parse(args[0]));
		int rounds = int.Parse(args[1]), different = 0;
		s_CompareMemory = args.Length == 3;

		if (!s_CompareMemory)
		{
			s_Harness = File.ReadAllText(args[2]);
			s_Programs = File.ReadAllText(args[3]).Split("--@@@\n");
		}

		Script script = NewScript();
		string probe = Probe(script);
		long bytes = script.MeasureMemory(), room = Room(script);
		var outputs = new Dictionary<int, string>();
		var endings = new SortedDictionary<string, int>();
		Console.WriteLine(probe);

		for (int round = 0; round < rounds; round++)
		{
			string ending = Stop(script);
			endings[ending] = endings.GetValueOrDefault(ending) + 1;
			string problem = ending.StartsWith("UNEXPECTED") ? ending : null;

			try
			{
				script.Call(script.Globals.Get("forget"));
				string now = Probe(script);
				int program = s_CompareMemory ? 0 : s_Random.Next(s_Programs.Length);

				if (now != probe)
					problem = "the probe gives\n" + now;
				// The arrays for the calls of C# functions go after a deep call and come back as they are needed. One script
				// lives through all rounds, so what a stop leaves behind adds up to more.
				else if (s_CompareMemory && Math.Abs(script.MeasureMemory() - bytes) > 8192)
					problem = script.MeasureMemory() + " bytes instead of " + bytes;
				else if (s_CompareMemory && Math.Abs(Room(script) - room) > 100)
					problem = "not about " + room + " tables fit into a megabyte";
				else if (!s_CompareMemory)
				{
					if (!outputs.TryGetValue(program, out string expected))
						outputs[program] = expected = RunProgram(AddHarness(new Script(CoreModules.Preset_Complete)), program);

					string output = RunProgram(script, program);

					if (output != expected)
						problem = "program " + program + " gives\n" + output + "\non a new script\n" + expected;
				}
			}
			catch (Exception ex)
			{
				problem = Text(ex);
			}

			if (problem == null)
				continue;

			Console.WriteLine("--- round {0}, after: {1}\n{2}", round, ending, problem);
			script = NewScript();

			if (++different == 10)
				break;
		}

		Console.WriteLine("{0} rounds, {1} different", rounds, different);

		foreach (KeyValuePair<string, int> ending in endings)
			Console.WriteLine("{0,6} {1}", ending.Value, ending.Key);

		return different == 0 ? 0 : 1;
	}

	/// <summary>Runs random work until it ends or something stops it, and says which.</summary>
	static string Stop(Script script)
	{
		s_Checks = s_Calls = 0;
		s_StopAt = s_Random.Next(3) == 0 ? -1 : s_Random.Next(1, 8);
		s_HandlerThrows = s_Random.Next(4) == 0;
		s_ThrowAt = s_Random.Next(3) == 0 ? s_Random.Next(1, 6) : -1;
		script.MemoryLimit = s_Random.Next(3) == 0 ? s_Random.Next(50, 3000) * 1000L : 0;
		Coroutine coroutine = null;

		try
		{
			if (s_Random.Next(3) != 0)
			{
				script.Call(script.Globals.Get("go"));
				return "went to its end";
			}

			coroutine = script.CreateCoroutine(script.Globals.Get("go")).Coroutine;

			if (s_Random.Next(2) == 0)
				coroutine.AutoYieldCounter = s_Random.Next(1, 3000);

			for (int i = 0; i < 200 && coroutine.State != CoroutineState.Dead; i++)
				coroutine.Resume();

			return "coroutine left or at its end";
		}
		catch (Exception ex)
		{
			string kind = ex is HostError ? "exception of C# code"
				: ex is ScriptInterruptedException ? "interrupted"
				: ex is ScriptRuntimeException ? (ex.Message.Contains("not enough memory") ? "memory limit" : "Lua error")
				: null;

			if (kind == null)
				return "UNEXPECTED " + ex;

			return coroutine != null && coroutine.State != CoroutineState.Dead ? "UNEXPECTED " + kind + ", and its coroutine is " + coroutine.State : kind;
		}
		finally
		{
			s_StopAt = s_ThrowAt = -1;
			script.MemoryLimit = 0;
		}
	}

	static Script NewScript()
	{
		var script = new Script(CoreModules.Preset_Complete);
		script.Globals["rnd"] = (Func<int, int>)(n => s_Random.Next(n) + 1);
		script.Globals["boom"] = (Action)CountCall;
		script.Globals["host"] = DynValue.NewCallback((context, a) => context.GetScript().Call(a[0]));
		script.Options.DebugPrint = text => CountCall();
		script.Options.InterruptHandler = executed =>
		{
			if (++s_Checks != s_StopAt)
				return false;

			return s_HandlerThrows ? throw new HostError() : true;
		};

		// A script keeps the code of every chunk that it loads, so load has no place where the memory is compared.
		string load = "return load('local a = ... return a(' .. d .. ')')(any)";
		script.DoString(s_CompareMemory ? s_Work.Replace(load, "return any(d)") : s_Work, null, "work");

		if (!s_CompareMemory)
			AddHarness(script);

		// Whatever is made at the first use, such as the code of require.
		script.DoString("package.preload.m = function() return 1 end require('m') for i = 1, 60 do pcall(go) end forget()");
		return script;
	}

	static void CountCall()
	{
		if (++s_Calls == s_ThrowAt)
			throw new HostError();
	}

	static string Probe(Script script)
	{
		return Regex.Replace(script.Call(script.Globals.Get("probe")).String, "[0-9A-F]{8}", "ID");
	}

	static long Room(Script script)
	{
		script.MemoryLimit = script.MeasureMemory() + 1000000;

		try
		{
			return (long)script.Call(script.Globals.Get("room")).Number;
		}
		finally
		{
			script.MemoryLimit = 0;
		}
	}

	static Script AddHarness(Script script)
	{
		script.Globals["HOST"] = (Action)(() => { });
		script.Globals["run"] = script.DoString(s_Harness, null, "harness").Table.Get("run");
		script.Globals["HOST"] = null;
		return script;
	}

	static string RunProgram(Script script, int program)
	{
		return script.Call(script.Globals.Get("run"), s_Programs[program]).String;
	}

	static string Text(Exception ex)
	{
		return (ex as InterpreterException)?.DecoratedMessage ?? ex.ToString();
	}
}
