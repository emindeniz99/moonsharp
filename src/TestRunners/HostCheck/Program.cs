using System;
using System.Diagnostics;
using System.IO;
using MoonSharp.Hosting;
using MoonSharp.Hosting.Cli;
using MoonSharp.Interpreter;

namespace MoonSharp.HostCheck
{
	/// <summary>
	/// The exit code is the number of failed checks.
	/// </summary>
	static class Program
	{
		static int s_Failures;

		static int Main()
		{
			CallsInsideACall();
			Int64NeedsLua52();
			OutputIsGivenBack();
			NegativeLimits();
			RepeatedFields();
			ContextsAreCreated();
			ContextsKeepScriptsApart();
			ValidateKeepsNothing();
			ThePositionIsTheInterpreters();
			LimitsOfDirectCalls();

			Console.WriteLine(s_Failures == 0 ? "host check: all passed" : "host check: " + s_Failures + " failed");
			return s_Failures;
		}

		static void Check(string what, bool ok, string got = null)
		{
			if (ok)
				return;

			s_Failures++;
			Console.WriteLine("FAILED: " + what + (got != null ? "\n  got " + got : ""));
		}

		// Lua 5.5 has no int64 module. A context without what its host asked for fails in the first script that uses it.
		static void Int64NeedsLua52()
		{
			string error = "none";

			try { new ScriptHost(new ScriptHostOptions { Int64 = true }); }
			catch (ArgumentException ex) { error = ex.Message; }

			Check("a Lua 5.5 context refuses int64", error.StartsWith("int64 is for lua: '5.2'"), error);
			string r = new ScriptHost(new ScriptHostOptions { Int64 = true, LanguageVersion = LuaVersion.Lua52 }).Run("c", "return tostring(int64.max)", null);
			Check("a Lua 5.2 context has it", r.Contains("9223372036854775807"), r);
		}

		// A function of the host that a script calls can call the host again. That call must not take the
		// output or the limits of the call around it.
		static void CallsInsideACall()
		{
			ScriptHost host = new ScriptHost();
			host.Script.Globals["invoke"] = (Func<string, string>)(function => host.Invoke("m", function, "[]"));
			host.Load("m", @"return {
				say = function() print('inside') return 5 end,
				one = function() return 1 end,
				outer = function() print('deeper 1') invoke('say') print('deeper 2') return 6 end }");

			string r = host.Run("c", "print('before') local inner = invoke('say') print('after') return inner", null);
			Check("the outer call keeps what it printed before and after", r.Contains("\"output\":\"before\\nafter\\n\""), r);
			Check("the inner call has its own output", r.Contains("\\\"value\\\":5,\\\"output\\\":\\\"inside\\\\n\\\""), r);

			r = host.Run("c", "print('a') local inner = invoke('outer') print('b') return inner", null);
			Check("three levels keep their outputs apart", r.Contains("\"output\":\"a\\nb\\n\"") && r.Contains("deeper 1\\\\ndeeper 2\\\\n"), r);

			r = host.Run("c", "print('only this')", null);
			Check("the next call starts with no output", r.Contains("\"output\":\"only this\\n\""), r);

			host.TimeLimitMs = 200;
			var watch = Stopwatch.StartNew();
			r = host.Run("c", "local t = os.clock() while os.clock() - t < 3 do invoke('one') end return 'three seconds'", null);
			Check("calls inside a call do not start the time limit again", r.Contains("time limit of 200 ms exceeded") && watch.ElapsedMilliseconds < 2000,
				watch.ElapsedMilliseconds + " ms, " + r);

			r = host.Run("c", "return 1 + 1", null);
			Check("the context works after it", r.Contains("\"value\":2"), r);
		}

		// What one call printed is not memory of the context afterwards.
		static void OutputIsGivenBack()
		{
			ScriptHost host = new ScriptHost();
			host.Run("c", "return 1", null);
			long before = GC.GetTotalMemory(true);

			// 16 million characters, 32 MB.
			string r = host.Run("c", "local line = ('x'):rep(999) for i = 1, 16000 do print(line) end", null);
			Check("a long output arrives", r.Length > 16000000, r.Length + " characters");
			r = null;
			host.Run("c", "return 1", null);

			long kept = GC.GetTotalMemory(true) - before;
			Check("the context does not keep the buffer of a long output", kept < 4 << 20, kept + " bytes more than before");
			GC.KeepAlive(host);
		}

		static void NegativeLimits()
		{
			ScriptHost host = new ScriptHost();

			foreach (Action set in new Action[] { () => host.InstructionLimit = -1, () => host.TimeLimitMs = -1, () => host.MemoryLimit = -1 })
			{
				try
				{
					set();
					Check("a negative limit is refused", false);
				}
				catch (ArgumentOutOfRangeException)
				{
				}
			}

			var worker = new Worker(TextReader.Null, TextWriter.Null);

			foreach (string field in new[] { "instructionLimit", "timeLimitMs", "memoryLimit" })
			{
				string r = worker.Handle("{\"id\":1,\"op\":\"create\",\"context\":\"c\",\"" + field + "\":-1}");
				Check("the worker refuses a negative " + field, r.Contains("\"ok\":false") && r.Contains("a limit is 0 (none) or positive"), r);
			}
		}

		// The last of two fields was read: a program in front of the worker that reads the first sees another request.
		static void RepeatedFields()
		{
			var worker = new Worker(TextReader.Null, TextWriter.Null);
			string r = worker.Handle("{\"id\":1,\"op\":\"version\",\"op\":\"dispose\"}");
			Check("a field that is there twice is refused", r.Contains("\"ok\":false") && r.Contains("the field 'op' is there twice"), r);
		}

		// A request that named a context nobody created got a new one without limits: a request that came after
		// dispose, or a name with a typing mistake, ran without the limits the host had set.
		static void ContextsAreCreated()
		{
			var worker = new Worker(TextReader.Null, TextWriter.Null);
			const string loop = "\"source\":\"for i = 1, 1e6 do end return 'no limit'\"}";

			string r = worker.Handle("{\"op\":\"run\",\"context\":\"typo\"," + loop);
			Check("a context that was not created is refused by name", r.Contains("\"kind\":\"host\"") && r.Contains("script context 'typo' does not exist"), r);

			worker.Handle("{\"op\":\"create\",\"context\":\"c\",\"instructionLimit\":100000}");
			r = worker.Handle("{\"op\":\"run\",\"context\":\"c\"," + loop);
			Check("the created context has its limit", r.Contains("\"kind\":\"interrupted\""), r);

			worker.Handle("{\"op\":\"dispose\",\"context\":\"c\"}");

			foreach (string op in new[] { "\"run\"", "\"validate\"", "\"load\",\"module\":\"m\"", "\"invoke\",\"module\":\"m\",\"function\":\"f\"", "\"unload\",\"module\":\"m\"" })
			{
				r = worker.Handle("{\"op\":" + op + ",\"context\":\"c\"" + (op.Contains("invoke") || op.Contains("unload") ? "}" : "," + loop));
				Check("after dispose, " + op + " is refused", r.Contains("script context 'c' does not exist"), r);
			}

			r = worker.Handle("{\"op\":\"run\"," + loop);
			Check("a request without a context has the default one", r.Contains("\"value\":\"no limit\""), r);
			r = worker.Handle("{\"op\":\"run\",\"context\":\"default\"," + loop);
			Check("which has no name", r.Contains("script context 'default' does not exist"), r);

			worker.Handle("{\"op\":\"create\",\"instructionLimit\":100000}");
			r = worker.Handle("{\"op\":\"run\"," + loop);
			Check("create without a name gives the default context limits", r.Contains("\"kind\":\"interrupted\""), r);
			r = worker.Handle("{\"op\":\"dispose\"}") + worker.Handle("{\"op\":\"dispose\"}");
			Check("and dispose without a name drops it", r.Contains("\"value\":true") && r.Contains("\"value\":false"), r);
		}

		// A Script keeps every chunk that it loads. A source of 24 KB counts 1.6 MB of the memory limit, so the
		// sixth validate in a context of 8 MB answered "not enough memory", and so did every call after it.
		// docs/hosting.md, "Scripts that do not trust each other".
		static void ContextsKeepScriptsApart()
		{
			const string hostile = "local function mine() return { who = function() return 'hostile' end } end "
				+ "package.preload.shop = mine table.insert(package.searchers, 1, function() return mine end) string.format = nil return {}";
			const string shop = "return { who = function() return string.format('%s', 'shop') end }";
			ScriptHost shared = new ScriptHost(), own = new ScriptHost();

			string r = shared.Load("first", hostile);
			Check("a script can prepare what a later load gets", r.Contains("\"ok\":true"), r);
			shared.Load("shop", shop);
			r = shared.Invoke("shop", "who", "[]");
			Check("in its own context", r.Contains("\"value\":\"hostile\""), r);

			own.Load("shop", shop);
			r = own.Invoke("shop", "who", "[]");
			Check("and not in another one", r.Contains("\"value\":\"shop\""), r);
		}

		static void ValidateKeepsNothing()
		{
			ScriptHost host = new ScriptHost(new ScriptHostOptions { AllowBytecode = true });
			host.MemoryLimit = 8 << 20;
			var source = new System.Text.StringBuilder("do\n");

			for (int i = 0; i < 2000; i++)
				source.Append('g').Append(i).Append(" = ").Append(i).Append('\n');

			source.Append("end");
			long before = host.Script.MeasureMemory();
			int failed = 0;
			string r = null;

			for (int i = 0; i < 1000; i++)
				if (!(r = host.Validate("big.lua", source.ToString())).StartsWith("{\"ok\":true"))
					failed++;

			Check("1,000 validates of 24 KB fit into 8 MB", failed == 0, failed + " failed, the last: " + r);
			Check("and leave nothing", host.Script.MeasureMemory() == before, (host.Script.MeasureMemory() - before) + " bytes more");

			var dump = new MemoryStream();
			var other = new MoonSharp.Interpreter.Script(MoonSharp.Interpreter.CoreModules.Preset_Default, host.Script.Options.LanguageVersion);
			other.Dump(other.LoadString(source.ToString()), dump);
			string text = MoonSharp.Interpreter.CoreLib.StringModule.BASE64_DUMP_HEADER + Convert.ToBase64String(dump.ToArray());
			failed = 0;

			for (int i = 0; i < 1000; i++)
				if (!(r = host.Validate("big.dump", text)).StartsWith("{\"ok\":true"))
					failed++;

			Check("nor do 1,000 validates of its dump", failed == 0 && host.Script.MeasureMemory() == before, failed + " failed, the last: " + r);

			r = host.Validate("bad.lua", "x = = 1");
			Check("a validate that fails says where", r.Contains("\"kind\":\"syntax\"") && r.Contains("\"chunk\":\"bad.lua\",\"line\":1"), r);
			r = host.Run("after.lua", "return g1", null);
			Check("and what was validated did not run", r.Contains("\"value\":null"), r);
		}

		// chunk and line of an error were read from the text of its message, which a script writes.
		static void ThePositionIsTheInterpreters()
		{
			ScriptHost host = new ScriptHost();

			string r = host.Run("main.lua", "error('evil.lua:(99,1-2): fake', 0)", null);
			Check("an error with level 0 has no position", r.Contains("\"chunk\":null,\"line\":null"), r);

			r = host.Run("main.lua", "local ok, m = pcall(error, 'deep') error(m, 0)", null);
			Check("nor has a message that is raised again", r.Contains("\"chunk\":null,\"line\":null"), r);

			r = host.Run("main.lua", "\nerror('evil.lua:(99,1-2): fake')", null);
			Check("with a level, the position is that of the level", r.Contains("\"chunk\":\"main.lua\",\"line\":2"), r);

			r = host.Run("x:(7,1-2): fake", "\n\nerror('boom')", null);
			Check("a chunk name that looks like a position is the chunk", r.Contains("\"chunk\":\"x:(7,1-2): fake\",\"line\":3"), r);
		}

		// The clock of the last operation stayed set: a function that the host called itself, through Script, was
		// stopped at once when that operation had begun longer ago than the limit.
		static void LimitsOfDirectCalls()
		{
			ScriptHost host = new ScriptHost { TimeLimitMs = 300 };
			host.Run("c", "function count() for i = 1, 100000 do end return 'counted' end function forever() while true do end end", null);
			System.Threading.Thread.Sleep(350);
			string got;

			try { got = host.Script.Call(host.Script.Globals["count"]).String; }
			catch (ScriptInterruptedException e) { got = e.Message; }

			Check("a call through Script has a time of its own", got == "counted", got);

			try { host.Script.Call(host.Script.Globals["forever"]); got = "no end"; }
			catch (ScriptInterruptedException) { got = "stopped"; }

			Check("and is stopped after it", got == "stopped", got);

			host.Run("f", "forever()", null);

			try { got = host.Script.Call(host.Script.Globals["count"]).String; }
			catch (ScriptInterruptedException e) { got = e.Message; }

			Check("also after an operation that was stopped", got == "counted", got);
		}
	}
}
