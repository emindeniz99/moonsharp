using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;

/// <summary>
/// Runs each program as usual, and in a coroutine that yields after every k instructions, k from 1 to 13. While it waits its memory
/// is measured now and then, which drops what the engine takes for dead. All have to print the same.
/// </summary>
static class Yields
{
	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");
	static int s_Yields, s_Measured, s_Getters;

	/// <summary>A property whose getter calls Lua: UD.v in the programs. The value stack can move in the middle of a GetField.</summary>
	class WithGetter
	{
		internal DynValue Function;
		public DynValue v { get { s_Getters++; return Function.Function.Call(5); } }
	}

	static DynValue Getter(Script script)
	{
		UserData.RegisterType<WithGetter>(InteropAccessMode.Reflection);
		return UserData.Create(new WithGetter() { Function = script.DoString("local function deep(n, ...) if n == 0 then return ... end return deep(n - 1, ...) end return function(n) return (deep(n, n + 1, {})) end") });
	}

	static Func<string, int, string> Host(string harness, LuaVersion version, Random random)
	{
		var script = new Script(CoreModules.Preset_Complete, version);
		script.Options.UseLuaErrorLocations = true;
		script.Globals["HOST"] = (Action)(() => { });
		script.Globals["UD"] = Getter(script);
		DynValue run = script.DoString(harness, null, "harness.lua");

		if (run.Type == DataType.Table)
			run = run.Table.Get("run");

		long end = 0;
		var known = new HashSet<DynValue>(script.Globals.Keys);
		script.Options.InterruptHandler = n => Environment.TickCount64 >= end;

		return (source, k) =>
		{
			end = Environment.TickCount64 + 10000;

			// load without an environment runs in this one, and a program can leave something there.
			foreach (DynValue key in script.Globals.Keys.ToList())
				if (!known.Contains(key))
					script.Globals[key] = DynValue.Nil;

			try
			{
				if (k == 0)
					return script.Call(run, source).String;

				DynValue waiting = script.CreateCoroutine(run);
				Coroutine co = waiting.Coroutine;
				co.AutoYieldCounter = k;
				script.Globals["waiting"] = waiting; // a measurement counts what the script can reach
				DynValue result = co.Resume(source);

				while (co.State == CoroutineState.ForceSuspended)
				{
					s_Yields++;

					if (random.Next(8) == 0)
					{
						s_Measured++;
						script.MeasureMemory();
					}

					result = co.Resume();
				}

				return result.String;
			}
			catch (Exception e)
			{
				return "HOST " + e + "\n";
			}
		};
	}

	static int Main(string[] args)
	{
		if (args.Length != 3)
		{
			Console.Error.WriteLine("usage: yields 5.2|5.5 harness.lua programs.txt");
			return 64;
		}

		LuaVersion version = args[0] == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		string harness = File.ReadAllText(args[1], Bytes).Replace("\"xpcall\"} do", "\"xpcall\",\"UD\"} do"); // that of 5.2 has a list of the names
		string[] programs = File.ReadAllText(args[2], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@" }, StringSplitOptions.RemoveEmptyEntries);
		var random = new Random(1);
		Func<string, int, string> usual = Host(harness, version, random), yields = Host(harness, version, random);
		int differences = 0, failed = 0;

		for (int n = 0; n < programs.Length; n++)
		{
			string expected = usual(programs[n], 0);

			if (expected.StartsWith("SYNTAX"))
				failed++;

			// Two of the thirteen: all have had their turn after seven programs.
			foreach (int k in new[] { 1 + 2 * n % 13, 1 + (2 * n + 1) % 13 })
			{
				string other = yields(programs[n], k);

				if (other != expected && ++differences <= 3)
					Console.WriteLine("--- #{0}, a yield every {1} instructions\n{2}\n  as usual:\n{3}\n  with yields:\n{4}", n + 1, k, programs[n], expected, other);
			}
		}

		Console.WriteLine("{0} programs as Lua {1}, {2} do not compile, {3} yields, {4} measurements, {5} getters in C#, {6} differences", programs.Length, args[0], failed, s_Yields, s_Measured, s_Getters, differences);
		return differences == 0 ? 0 : 1;
	}
}
