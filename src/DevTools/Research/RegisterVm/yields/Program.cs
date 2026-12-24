using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;

/// <summary>
/// Runs each program on the stack engine, then on register code: as usual, and in a coroutine that yields after every k
/// instructions, k from 1 to 13. While it waits its memory is measured now and then, which drops what the engine takes for dead.
/// All have to print the same. With "held" both engines run it in a coroutine that yields at each line it prints: register code must not
/// hold more tables and functions in the value stack there than the stack engine, whose blocks clear their variables when they end.
/// (Not for programs that yield in a metamethod, or in a statement whose registers it has not written yet: there it can.)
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

	static Func<string, int, string> Host(string harness, LuaVersion version, bool register, Random random)
	{
		var script = new Script(CoreModules.Preset_Complete, version);
		script.Options.RegisterVm = register;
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

	const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

	// The tables and functions that the value stack of a coroutine that waits refers to.
	static int Held(Coroutine co)
	{
		object processor = typeof(Coroutine).GetField("m_Processor", Any).GetValue(co);
		object stack = processor.GetType().GetField("m_ValueStack", Any).GetValue(processor);
		var items = (Array)stack.GetType().GetField("Items", Any).GetValue(stack);
		FieldInfo field = items.GetType().GetElementType().GetField("Object", Any);
		var objects = new HashSet<object>();

		foreach (object item in items)
			if (field.GetValue(item) is object o && (o is Table || o is Closure))
				objects.Add(o);

		return objects.Count;
	}

	static List<int> HeldAtEachYield(string harness, LuaVersion version, bool register, string source)
	{
		var script = new Script(CoreModules.Preset_Complete, version);
		script.Options.RegisterVm = register;
		script.Globals["HOST"] = (Action)(() => { });
		script.Globals["UD"] = Getter(script);
		script.DoString("local pcall, yield = pcall, coroutine.yield function HOOK() pcall(yield) end");
		string changed = harness.Replace("  if #out", "  HOOK() if #out").Replace("local HOST=HOST", "local HOOK=HOOK local HOST=HOST");

		if (!changed.Contains("HOOK()"))
			throw new InvalidOperationException("the harness has another form: no place to yield");

		DynValue run = script.DoString(changed, null, "harness.lua");
		Coroutine co = script.CreateCoroutine(run.Type == DataType.Table ? run.Table.Get("run") : run).Coroutine;
		var held = new List<int>();

		for (co.Resume(source); co.State == CoroutineState.Suspended && held.Count < 1000; co.Resume())
			held.Add(Held(co));

		return held;
	}

	static int Main(string[] args)
	{
		bool held = args.Length == 4 && args[3] == "held";

		if (args.Length != 3 && !held)
		{
			Console.Error.WriteLine("usage: yields 5.2|5.5 harness.lua programs.txt [held]");
			return 64;
		}

		LuaVersion version = args[0] == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		string harness = File.ReadAllText(args[1], Bytes).Replace("\"xpcall\"} do", "\"xpcall\",\"UD\"} do"); // that of 5.2 has a list of the names
		string[] programs = File.ReadAllText(args[2], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@" }, StringSplitOptions.RemoveEmptyEntries);
		var random = new Random(1);
		Func<string, int, string> stack = Host(harness, version, false, random), register = Host(harness, version, true, random);
		int differences = 0, failed = 0, looked = 0, more = 0;

		for (int n = 0; n < programs.Length; n++)
		{
			string expected = stack(programs[n], 0);

			if (expected.StartsWith("SYNTAX"))
				failed++;

			// As usual, and two of the thirteen: all have had their turn after seven programs.
			foreach (int k in new[] { 0, 1 + 2 * n % 13, 1 + (2 * n + 1) % 13 })
			{
				string other = register(programs[n], k);

				if (other != expected && ++differences <= 3)
					Console.WriteLine("--- #{0}, a yield every {1} instructions\n{2}\n  stack engine:\n{3}\n  register code:\n{4}", n + 1, k, programs[n], expected, other);
			}
		}

		for (int n = 0; held && n < programs.Length; n += 4)
		{
			List<int> a = HeldAtEachYield(harness, version, false, programs[n]), b = HeldAtEachYield(harness, version, true, programs[n]);
			looked += b.Count;

			for (int k = 0; k < a.Count && k < b.Count; k++)
			{
				if (b[k] > a[k] && ++more <= 3)
				{
					Console.WriteLine("--- #{0}, the yield {1}: register code holds {3} tables and functions, the stack engine {2}\n{4}", n + 1, k + 1, a[k], b[k], programs[n]);
					break;
				}
			}

			if (a.Count != b.Count)
				differences++;
		}

		Console.WriteLine("{0} programs as Lua {1}, {2} do not compile, {3} yields, {4} measurements, {8} getters in C#, {5} differences; at {6} yields {7} times too much held", programs.Length, args[0], failed, s_Yields, s_Measured, differences, looked, more, s_Getters);
		return differences == 0 && more == 0 ? 0 : 1;
	}
}
