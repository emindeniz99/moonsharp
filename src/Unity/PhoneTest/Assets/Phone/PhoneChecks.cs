using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;
using UnityEngine;

namespace MoonSharp.PhoneTest
{
	public sealed class PhoneCheck
	{
		public readonly string Name;
		public readonly Func<string> Run; // returns a detail for the report, or null
		public PhoneCheck(string name, Func<string> run) { Name = name; Run = run; }
	}

	/// <summary>
	/// What can differ on a phone, where IL2CPP compiles C# ahead of time, Unity strips unused code and stacks
	/// are small. Each check is independent and throws when it fails.
	/// </summary>
	public static class PhoneChecks
	{
		static readonly string[] Suites =
		{
			"logic", "numbers", "strings", "patterns", "tables", "errors", "json", "int64", "lua55", "luau", "healing", "limits", "time-limit", "load-time-limit", "memory-limit", "hostile", "host", "bytecode", "no-bytecode",
		};

		public static List<PhoneCheck> All()
		{
			var checks = new List<PhoneCheck>
			{
				new PhoneCheck("Scripts run", Start),
				new PhoneCheck("Collector", Collector),
				new PhoneCheck("print", Print),
				new PhoneCheck("Scripts from Resources", Loader),
				new PhoneCheck("Generated bindings", Generated),
				new PhoneCheck("Reflection bindings", Reflected),
				new PhoneCheck("Structs", Structs),
				new PhoneCheck("Lua functions as delegates", Delegates),
				new PhoneCheck("C# errors in Lua", CSharpErrors),
				new PhoneCheck("Lua errors in C#", LuaErrors),
				new PhoneCheck("Deep recursion", DeepRecursion),
				new PhoneCheck("Coroutines", Coroutines),
				new PhoneCheck("Two scripts", TwoScripts),
				new PhoneCheck("Threads: a planted fault", PhoneThreads.Planted),
				new PhoneCheck("Threads: plain stores", PhoneThreads.PlainStores),
				new PhoneCheck("Threads: first calls, 1", PhoneThreads.FirstCalls), // twice, so that the screen moves in between
				new PhoneCheck("Threads: first calls, 2", PhoneThreads.FirstCalls),
				new PhoneCheck("Memory limit", MemoryLimit),
				new PhoneCheck("Bytecode", Bytecode),
			};
			foreach (PhoneEngine engine in PhoneEngine.All)
			{
				PhoneEngine e = engine;
				checks.Add(new PhoneCheck("Game programs, " + e.Name, () => GamePrograms(e)));
			}
			foreach (string suite in Suites)
			{
				string file = suite + ".suite.json";
				checks.Add(new PhoneCheck("Corpus: " + suite, () => PhoneCorpus.Run(file, Read)));
			}
			return checks;
		}

		static bool s_Registered;

		/// <summary>A script with the test's types, as a game registers them once at start.</summary>
		public static Script NewScript() { return NewScript(PhoneEngine.All[0]); }

		public static Script NewScript(PhoneEngine engine)
		{
			if (!s_Registered)
			{
				MoonSharp.Generated.GeneratedUserData.RegisterAll();
				UserData.RegisterType<PhoneReflected>(InteropAccessMode.Reflection); // what IL2CPP gets for every mode
				UserData.RegisterType<PhoneMode>();
				UserData.RegisterType<EventArgs>();
				s_Registered = true;
			}
			Script script = engine.New();
			script.Globals["Api"] = typeof(PhoneApi);
			script.Globals["Vec"] = typeof(PhoneVec);
			script.Globals["Reflected"] = typeof(PhoneReflected);
			script.Globals["Mode"] = typeof(PhoneMode);
			return script;
		}

		/// <summary>A file of src/Hosting/fixtures or ops.lua, which phone.py copied to Resources/phone.</summary>
		public static string Read(string file)
		{
			var asset = Resources.Load<TextAsset>("phone/" + file);
			if (asset == null)
				throw new FileNotFoundException("Resources/phone/" + file + ".txt is missing");
			return asset.text;
		}

		static void Is(object expected, object actual, string what)
		{
			string e = Convert.ToString(expected, CultureInfo.InvariantCulture), a = Convert.ToString(actual, CultureInfo.InvariantCulture);
			if (e != a)
				throw new Exception(what + ": expected <" + e + ">, got <" + a + ">");
		}

		static void True(bool ok, string what)
		{
			if (!ok)
				throw new Exception(what);
		}

		static T Throws<T>(Action action, string what) where T : Exception
		{
			try { action(); }
			catch (T e) { return e; }
			catch (Exception e) { throw new Exception(what + ": expected " + typeof(T).Name + ", got " + e.GetType().Name + ": " + e.Message); }
			throw new Exception(what + ": expected " + typeof(T).Name + ", got no error");
		}

		static string Lua(Script script, string expression)
		{
			return script.DoString("return tostring(" + expression + ")", null, "phone").String;
		}

		static string Start()
		{
			var script = new Script();
			Is("42", Lua(script, "6 * 7"), "6 * 7");
			Is("abab", Lua(script, "string.rep('ab', 2)"), "the string library");
			string platform = Script.GlobalOptions.Platform.GetPlatformName();
#if ENABLE_IL2CPP
			True(platform.EndsWith(".aot", StringComparison.Ordinal), "IL2CPP must be seen as ahead-of-time compiled: " + platform);
#endif
			return platform;
		}

		// The build must have the collector that phone.py asked for, or the comparison is one of equal things.
		static string Collector()
		{
			if (PhoneBuildInfo.Incremental != "")
				Is("incremental GC " + PhoneBuildInfo.Incremental, PhoneBuildInfo.Collector, "the collector of this build");
			return PhoneBuildInfo.Collector;
		}

		static string Print()
		{
			var script = new Script();
			var lines = new List<string>();
			script.Options.DebugPrint = lines.Add;
			script.DoString("print('a', 1, 1.5, nil, true) print('g\u00fcn \u4e16\u754c')");
			Is("a\t1\t1.5\tnil\ttrue|g\u00fcn \u4e16\u754c", string.Join("|", lines.ToArray()), "print");
			return null;
		}

		static string Loader()
		{
			var script = new Script();
			script.Options.ScriptLoader = new UnityAssetsScriptLoader { ModulePaths = new[] { "?.lua" } };
			Is("main module", script.DoFile("phone-main.lua").String, "DoFile and require of .lua files");

			bool bytecode = Resources.Load<TextAsset>("MoonSharp/Scripts/phone-main").text.StartsWith("MoonSharp_dump_b64::", StringComparison.Ordinal);
			if (PhoneBuildInfo.Compiled)
				True(bytecode, "MoonSharp > Compile Scripts at Build was on, and the app has the source of its scripts: what CompiledScripts.cs changes when a build starts did not reach this build");
			return bytecode ? "they are bytecode" : "they are source";
		}

		static string Generated()
		{
			Script s = NewScript();
			string descriptor = UserData.GetDescriptorForType<PhoneApi>(false).GetType().FullName;
			True(descriptor.StartsWith("MoonSharp.Generated.", StringComparison.Ordinal), "the descriptor is not generated: " + descriptor);
			Is("5", Lua(s, "Api.Add(2, 3)"), "static method");
			Is("8", Lua(s, "Api.__new():Plus(7)"), "instance method");
			Is("ann", Lua(s, "Api.__new('ann').Name"), "constructor and property");
			Is("13", Lua(s, "(function() local o = Api.__new() o.Prop = 9 o.Field = 4 Api.Counter = 3 return o.Prop + o.Field end)()"), "property and field");
			Is(3, PhoneApi.Counter, "static field");
			Is("int string PhoneApi", Lua(s, "Api.Which(1) .. ' ' .. Api.Which('a') .. ' ' .. Api.Which(Api.__new())"), "overloads");
			Is("10", Lua(s, "Api.Sum(1, 2, 3, 4)"), "params");
			Is("true 4 6", Lua(s, "(function() local ok, q, n = Api.Divide(12, 3, 5) return tostring(ok) .. ' ' .. q .. ' ' .. n end)()"), "out and ref");
			Is("nil 6", Lua(s, "tostring(Api.Maybe(nil)) .. ' ' .. tostring(Api.Maybe(5))"), "int?");
			Is("6", Lua(s, "(function() local n = 0 for _, v in ipairs(Api.Numbers()) do n = n + v end return n end)()"), "List<int>");
			Is("1", Lua(s, "(function() local n = 0 local o = Api.__new() local function h() n = n + 1 end"
				+ " o.Changed.add(h) o.Raise() o.Changed.remove(h) o.Raise() return n end)()"), "event");
			return null;
		}

		static string Reflected()
		{
			Script s = NewScript();
			Is("12", Lua(s, "Reflected.__new(5):Plus(7)"), "constructor and method");
			Is("t2", Lua(s, "(function() local r = Reflected.__new() r.Text = 't' r.Value = 2 return r.Text .. r.Value end)()"), "property and field");
			Is("int string", Lua(s, "Reflected.Kind(1) .. ' ' .. Reflected.Kind('a')"), "overloads");
			Is("true", Lua(s, "Mode.On ~= Mode.Off"), "enum");
			string e = Lua(s, "select(2, pcall(Reflected.Fail, 4))");
			True(e.Contains("reflected-fail-4"), "a script error of C# through reflection: " + e);
			var crash = Throws<InvalidOperationException>(() => s.DoString("return pcall(Reflected.Crash, 4)"), "another exception through reflection");
			Is("reflected-crash-4", crash.Message, "its message");
			return null;
		}

		static string Structs()
		{
			Script s = NewScript();
			Is("2 4 6", Lua(s, "(function() local v = Vec.__new() v.X = 1 v.Y = 2 v.Z = 3 v = Api.Scale(v, 2) return string.format('%g %g %g', v.X, v.Y, v.Z) end)()"), "fields, argument and result");
			Is("6", Lua(s, "(function() local v = Vec.__new() v.X = 3 v:Double() return string.format('%g', v.X) end)()"), "a method that changes the struct");
			return null;
		}

		static string Delegates()
		{
			Script s = NewScript();
			Is("11", Lua(s, "Api.Apply(function(x) return x + 1 end, 10)"), "Lua function as an argument");
			Is(42, s.DoString("return function(x) return x * 2 end").Function.ToDelegate<Func<int, int>>()(21), "Func<int, int>");
			Is("a!", s.DoString("return function(x) return x .. '!' end").Function.ToDelegate<Func<string, string>>()("a"), "Func<string, string>");
			Is(7.5, s.DoString("return function(a, b) return a + b end").Function.Call<double, double, double>(3, 4.5), "typed call");
			s.Globals["up"] = (Func<string, string>)(x => x.ToUpperInvariant());
			Is("HI", Lua(s, "up('hi')"), "C# delegate in Lua");

			foreach (string type in new[] { "Api", "Reflected" })
				Is("7 7", Lua(s, "(function() local o, n = " + type + ".__new(), 0 local function f(x) n = n + x end"
					+ " o.Scored.add(f) o:Score(7) o.Scored.remove(f) o:Score(7) return n .. ' ' .. n end)()"), "event with an int of " + type);
			Is("true true far true", Lua(s, "(function() local o, r = Api.__new() o.Moved.add(function(m, v, name, fast)"
				+ " r = tostring(m == Mode.On) .. ' ' .. tostring(v.X == 3) .. ' ' .. name .. ' ' .. tostring(fast) end) o:Score(3) return r end)()"), "event with an enum and a struct");

			// No factory: IL2CPP may have no code for this one. Then add says so.
			string other = Lua(s, "(function() local o, n = Reflected.__new(), 0 local ok, e = pcall(function() o.Unlisted.add(function(m, x) n = x end) end)"
				+ " o:Score(3) return ok and 'raised ' .. tostring(n == 3) or e end)()");
			True(other == "raised true" || other.Contains("PhoneReflected.Unlisted: ") && other.Contains("MoonSharpUserDataTypes"), "an event without a factory: " + other);
			other = Lua(s, "select(2, pcall(function() Reflected.__new().Impossible.add(function() end) end))");
			True(other.Contains("PhoneReflected.Impossible: "), "an event with a reference: " + other);
			return null;
		}

		static string CSharpErrors()
		{
			Script s = NewScript();
			string e = Lua(s, "select(2, pcall(Api.Fail, 5))");
			True(e.Contains("phone-fail-5"), "a script error of C# in pcall: " + e);
			Is("1000", Lua(s, "(function() local n = 0 for i = 1, 1000 do if not pcall(Api.Fail, i) then n = n + 1 end end return n end)()"), "1000 errors");
			e = Lua(s, "select(2, pcall(Api.CallBack, function(x) return Api.Fail(x) end, 9))");
			True(e.Contains("phone-fail-9"), "through Lua, C#, Lua and C#: " + e);
			var crash = Throws<InvalidOperationException>(() => s.DoString("return pcall(Api.Crash, 6)"), "another exception goes to the host");
			Is("phone-crash-6", crash.Message, "its message");
			Is("2", Lua(s, "1 + 1"), "the script after the exception");
			return null;
		}

		static string LuaErrors()
		{
			var s = new Script();
			var e = Throws<ScriptRuntimeException>(() => s.DoString("local t = nil\nreturn t.x", null, "where"), "an error in Lua");
			True(e.DecoratedMessage != null && e.DecoratedMessage.StartsWith("where:(2,", StringComparison.Ordinal), "its place: " + e.DecoratedMessage);
			Throws<SyntaxErrorException>(() => s.DoString("return +"), "a syntax error");
			Is("2", Lua(s, "1 + 1"), "the script after the errors");
			return null;
		}

		// IL2CPP cannot catch a stack overflow, so MoonSharp's own limits must come before the end of the
		// main thread's stack, 1 MB on an iPhone (docs/research/2026-12-23-il2cpp-without-unity.md).
		static string DeepRecursion()
		{
			Script s = NewScript();
			string e = Lua(s, "select(2, pcall(function() local function f() return 1 + f() end return f() end))");
			True(e.Contains("stack overflow"), "endless recursion in Lua: " + e);
			string depth = null;
			foreach (string through in new[]
			{
				"Api.CallBack(f, x)", "Api.Apply(function(y) f(y) return 1 end, x)", "table.sort({ 1, 2, 3 }, function(a, b) f(1) return a < b end)",
				"string.gsub('a', 'a', function() f(1) end)", "coroutine.wrap(f)(x)",
			})
			{
				string r = Lua(s, "(function() local n = 0 local function f(x) n = n + 1 " + through + " end local ok, e = pcall(f, 1) return n .. ' ' .. tostring(ok) end)()");
				True(r.EndsWith(" false", StringComparison.Ordinal), "endless recursion through " + through + ": " + r);
				depth = depth ?? r.Split(' ')[0];
			}
			Is("2", Lua(s, "1 + 1"), "the script after the recursion");
			return "Lua to C# to Lua " + depth + " deep";
		}

		static string Coroutines()
		{
			Script s = NewScript();
			Is("1 2 3 dead", Lua(s, "(function() local co = coroutine.create(function() for i = 1, 3 do coroutine.yield(Api.Add(i, 0)) end end) local t = {}"
				+ " while true do local ok, v = coroutine.resume(co) if not v then break end t[#t + 1] = v end return table.concat(t, ' ') .. ' ' .. coroutine.status(co) end)()"), "yield between C# calls");
			int n = 0;
			foreach (DynValue v in s.CreateCoroutine(s.DoString("return function() for i = 1, 4 do coroutine.yield(i) end end")).Coroutine.AsTypedEnumerable())
				if (v.Type == DataType.Number) n += (int)v.Number;
			Is(10, n, "a coroutine that C# resumes");
			Is("2000", Lua(s, "(function() local c, n = {}, 0 for i = 1, 2000 do c[i] = coroutine.wrap(function() coroutine.yield() n = n + 1 end) c[i]() end"
				+ " for i = 1, 2000 do c[i]() end return n end)()"), "2000 coroutines");
			return null;
		}

		static string TwoScripts()
		{
			Script a = NewScript(), b = NewScript();
			a.DoString("x = 1");
			b.DoString("x = 2");
			Is("1 2", Lua(a, "x") + " " + Lua(b, "x"), "globals");
			for (int i = 0; i < 50; i++)
				Is("3", Lua(NewScript(), "Api.Add(1, 2)"), "script number " + i);
			return null;
		}

		static string MemoryLimit()
		{
			var s = new Script { MemoryLimit = 8 << 20 };
			var e = Throws<ScriptRuntimeException>(() => s.DoString("local t = {} for i = 1, 1e7 do t[i] = ('x'):rep(64) .. i end"), "a memory limit");
			True(e.Message.Contains("not enough memory"), "its message: " + e.Message);
			Is("false", Lua(s, "(pcall(string.rep, 'x', 1e9))"), "one string over the limit");
			Is("2", Lua(s, "1 + 1"), "the script after the limit");
			return null;
		}

		static string Bytecode()
		{
			var s = new Script();
			using (var stream = new MemoryStream())
			{
				s.Dump(s.LoadString("local n = 0 for i = 1, 10 do n = n + i end return 'sum ' .. n"), stream);
				stream.Position = 0;
				Is("sum 55", new Script().DoStream(stream).String, "a compiled chunk");
				return stream.Length + " bytes";
			}
		}

		// The programs game_* of src/DevTools/Research/VmLoops/ops.lua, and what PUC Lua 5.2 returns for
		// a tenth of their rounds.
		static readonly string[,] Expected =
		{
			{ "game_entities", "40", "79" },
			{ "game_vectors", "500", "3.52" },
			{ "game_particles", "30", "80" },
			{ "game_path", "2", "nil" },
			{ "game_events", "300", "1170" },
			{ "game_inventory", "30", "8430" },
			{ "game_results", "500", "7516.7142857143" },
			{ "game_behaviour", "200", "132" },
			{ "game_parse", "100", "300" },
		};

		static string GamePrograms(PhoneEngine engine)
		{
			List<KeyValuePair<string, Func<double, DynValue>>> programs = Games(engine);
			for (int i = 0; i < Expected.GetLength(0); i++)
			{
				int at = programs.FindIndex(p => p.Key == Expected[i, 0]);
				True(at >= 0, "no program " + Expected[i, 0]);
				DynValue result = programs[at].Value(double.Parse(Expected[i, 1], CultureInfo.InvariantCulture));
				Is(Expected[i, 2], result.Type == DataType.Number ? result.Number.ToString("G14", CultureInfo.InvariantCulture) : result.ToPrintString(), Expected[i, 0]);
			}
			Is(Expected.GetLength(0), programs.Count, "programs");
			return programs.Count + " programs";
		}

		/// <summary>The programs, each called with its number of rounds.</summary>
		public static List<KeyValuePair<string, Func<double, DynValue>>> Games(PhoneEngine engine)
		{
			var programs = new List<KeyValuePair<string, Func<double, DynValue>>>();
			Script script = engine.New();
			script.Globals["arg"] = DynValue.NewTable(script, DynValue.NewString("^game_"));
			script.Globals["CASE"] = DynValue.NewCallback((context, args) =>
			{
				Closure f = args[1].Function;
				programs.Add(new KeyValuePair<string, Func<double, DynValue>>(args[0].String, n => f.Call(n)));
				return DynValue.Void;
			});
			script.DoString(Read("ops.lua"), null, "ops.lua");
			return programs;
		}
	}
}
