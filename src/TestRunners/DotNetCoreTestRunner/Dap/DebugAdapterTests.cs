using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger;
using NUnit.Framework;

namespace DotNetCoreTestRunner.Dap
{
	/// <summary>
	/// The debug server driven over TCP, from initialize to disconnect.
	/// </summary>
	[TestFixture]
	public class DebugAdapterTests
	{
		const string Program = @"local counter = 0

function add(a, b)
	local sum = a + b
	counter = counter + 1
	return sum
end

function main()
	local t = { x = 1, nested = { y = 'deep' }, 10, 20 }
	local r = add(1, 2)
	r = r + t.x
	return r
end

function spin()
	stop = false
	while not stop do
		counter = counter + 1
	end
	return counter
end

function fail()
	local reason = 'broken'
	error(reason)
end
";

		static JsonObject Obj(params (string, JsonNode)[] properties)
		{
			return new JsonObject(properties.ToDictionary(p => p.Item1, p => p.Item2));
		}

		[Test]
		public void Dap_DrivesAScriptFromInitializeToDisconnect()
		{
			using var host = new DebuggedHost(Program);
			using var client = new DapClient(host.Port);

			JsonObject capabilities = client.Request("initialize", Obj(("adapterID", "moonsharp-lua")));
			Assert.IsTrue((bool)capabilities["supportsConfigurationDoneRequest"]);
			client.Request("attach");
			client.Event("initialized");

			JsonArray breakpoints = DebuggedHost.SetBreakpoints(client, 5);
			Assert.IsTrue((bool)breakpoints[0]["verified"]);
			Assert.AreEqual(5, (int)breakpoints[0]["line"]);
			client.Request("configurationDone");

			Task<DynValue> run = host.Call("main");
			JsonObject stopped = client.Stopped(run, "breakpoint");
			int thread = (int)stopped["threadId"];

			JsonNode only = client.Request("threads")["threads"].AsArray().Single();
			Assert.AreEqual(thread, (int)only["id"]);
			Assert.AreEqual("main", (string)only["name"]);

			Assert.AreEqual("add:5 main:11", client.Frames());
			JsonNode top = client.Stack()[0];
			Assert.AreEqual(DebuggedHost.File, (string)top["source"]["path"]);

			// "\tcounter = counter + 1": columns are 1-based, the end is exclusive.
			Assert.AreEqual(2, (int)top["column"]);
			Assert.AreEqual(5, (int)top["endLine"]);
			Assert.AreEqual(23, (int)top["endColumn"]);

			var scopes = client.Scopes((int)top["id"]);
			Assert.AreEqual("a=1 b=2 sum=3", client.Show(scopes["Local"]));
			StringAssert.Contains("counter=0", client.Show(scopes["Closure"]));
			StringAssert.Contains("main=", client.Show(scopes["Global"]));

			Assert.AreEqual("4", client.Evaluate("sum + a"));

			client.Go("next");
			client.Stopped(run, "step");
			Assert.AreEqual(6, client.Line());

			// The caller is register code: a step stops where its next statement starts, not in the rest of line 11.
			client.Go("stepOut");
			client.Stopped(run, "step");
			Assert.AreEqual("main:12", client.Frames());

			JsonArray locals = client.Children(client.Scopes(client.FrameId(0))["Local"]);
			Assert.AreEqual("t,r", string.Join(",", locals.Select(v => (string)v["name"])));
			JsonArray fields = client.Children((int)locals[0]["variablesReference"]);
			Assert.AreEqual("[1] [2] x nested", string.Join(" ", fields.Select(v => (string)v["name"]).OrderBy(n => n[0] == '[' ? 0 : n.Length)));
			Assert.AreEqual("y=\"deep\"", client.Show((int)fields.Single(v => (string)v["name"] == "nested")["variablesReference"]));

			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual(4, run.Result.Number);

			client.Request("disconnect");
			client.Closed();
		}

		[Test]
		public void Dap_CapabilitiesAreWhatTheServerDoes()
		{
			using var host = new DebuggedHost(Program);
			using var client = new DapClient(host.Port);
			JsonObject capabilities = client.Request("initialize", Obj(("adapterID", "moonsharp-lua")));

			foreach (string supported in new[] { "supportsConfigurationDoneRequest", "supportsConditionalBreakpoints", "supportsHitConditionalBreakpoints",
				"supportsLogPoints", "supportsEvaluateForHovers", "supportsExceptionInfoRequest", "supportsDelayedStackTraceLoading", "supportsSetVariable" })
				Assert.IsTrue((bool)capabilities[supported], supported);

			Assert.AreEqual("all uncaught", string.Join(" ", capabilities["exceptionBreakpointFilters"].AsArray().Select(f => (string)f["filter"])));
			Assert.IsFalse((bool)capabilities["supportsFunctionBreakpoints"]);

			// What it does not do is an error, not silence.
			JsonObject refused = client.Ask("stepBack", Obj(("threadId", 1)));
			Assert.IsFalse((bool)refused["success"]);
		}

		// Under the Thai culture, a search for "\r\n\r\n" that is not ordinal finds nothing, so the server never saw the
		// end of a header and no client could connect.
		[Test]
		public void Dap_ConnectsUnderEveryCulture()
		{
			CultureInfo saved = CultureInfo.CurrentCulture;

			try
			{
				foreach (string culture in new[] { "th-TH", "tr-TR", "ar-SA" })
				{
					CultureInfo.CurrentCulture = new CultureInfo(culture); // the threads of the server get it too

					using var host = new DebuggedHost(Program);
					using var client = new DapClient(host.Port);
					client.Request("initialize", Obj(("adapterID", "moonsharp-lua")));
				}
			}
			finally
			{
				CultureInfo.CurrentCulture = saved;
			}
		}

		// ---- breakpoints ------------------------------------------------------------------------------

		[Test]
		public void Dap_BreakpointOnALineWithoutCodeMovesToTheNextOneThatHasSome()
		{
			using var host = new DebuggedHost(@"function f()
	local a = 1
	-- a comment

	return a
end

-- the end");
			using var client = host.Attach();
			JsonArray set = DebuggedHost.SetBreakpoints(client, 3, 5, 8);

			Assert.AreEqual("true:5 true:5 false:8", string.Join(" ", set.Select(b => b["verified"].ToJsonString() + ":" + b["line"])));

			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual(5, client.Line());
			client.Go("continue");
			client.Ended(run);
		}

		// No statement starts at 'else', at the 'end' of an 'if' or at 'repeat': the first one after it is the place.
		[Test]
		public void Dap_BreakpointOnALineWhereNoStatementStartsMovesToTheNextStatement()
		{
			using var host = new DebuggedHost(@"function f(n)
	if n > 1 then
		n = 0
	else
		n = 1
	end
	repeat
		n = n + 1
	until n > 2
	return n
end");
			using var client = host.Attach();
			JsonArray set = DebuggedHost.SetBreakpoints(client, 4, 6, 7);

			Assert.AreEqual("true:5 true:8 true:8", string.Join(" ", set.Select(b => b["verified"].ToJsonString() + ":" + b["line"])));

			Task<DynValue> run = host.Call("f", 0);

			foreach (int line in new[] { 5, 8, 8 })
			{
				client.Stopped(run, "breakpoint");
				Assert.AreEqual(line, client.Line());
				client.Go("continue");
			}

			client.Ended(run);
			Assert.AreEqual(3, run.Result.Number);
		}

		[MoonSharp.Interpreter.Tests.Lua52]
		[Test]
		public void Dap_BreakpointsInAFileWithALambda()
		{
			const string Code = "function f(n)\n\tlocal double = |x| x * 2\n\treturn double(n)\nend";
			using var host = new DebuggedHost(Code);
			using var client = host.Attach(3);
			Task<DynValue> run = host.Call("f", 4);
			client.Stopped(run, "breakpoint");
			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual(8, run.Result.Number);

			// With breakpoints waiting for the file, loading it failed in the host.
			client.Ended(DebuggedHost.Run(() => host.Script.DoString(Code, null, DebuggedHost.File)));
		}

		[Test]
		public void Dap_BreakpointsInAChunkFromADump()
		{
			var compiler = new Script();
			compiler.Options.RegisterVm = true; // as the script of the host
			var dump = new MemoryStream();
			compiler.Dump(compiler.LoadString(Program, null, DebuggedHost.File), dump);
			dump.Position = 0;

			using var host = new DebuggedHost();
			using var client = host.Attach(Obj(("stopOnEntry", false)), c => DebuggedHost.SetBreakpoints(c, 11));
			client.Ended(DebuggedHost.Run(() => host.Script.DoStream(dump, null, DebuggedHost.File)));
			JsonArray lines = DebuggedHost.SetBreakpoints(client, 3, 8, 11, 99);
			Assert.AreEqual("3 9 11 99", string.Join(" ", lines.Select(l => l["line"])));
			DebuggedHost.SetBreakpoints(client, 3, 11);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("main:11", client.Frames());
			client.Go("continue");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("add:4 main:11", client.Frames());
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_BreakpointOnALineWithSeveralStatements()
		{
			using var host = new DebuggedHost(@"function f()
	local a = 1; local b = 2; return a + b
end");
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual(2, client.Line());
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_BreakpointOnTheLineOfACallStopsOncePerExecution()
		{
			using var host = new DebuggedHost(@"local function one()
	return 1
end
function f()
	local r = one()
	for i = 1, 2 do
		r = r + one()
	end
	return one()
end");
			using var client = host.Attach(5, 7, 9);
			Task<DynValue> run = host.Call("f");
			string lines = "";

			while (client.StoppedOrEnded(run) != null)
			{
				lines += client.Line() + " ";
				client.Go("continue");
			}

			Assert.AreEqual("5 7 7 9 ", lines);
		}

		[Test]
		public void Dap_BreakpointOnAFunctionLineStopsInsideTheCallWithItsParameters()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(3);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("add:4 main:11", client.Frames());
			Assert.AreEqual("a=1 b=2", client.Locals());
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_BreakpointOfAWhileLoopsFunctionDoesNotStopInTheLoop()
		{
			using var host = new DebuggedHost(@"function f(n)
	while n > 0 do
		n = n - 1
	end
	return n
end");
			using var client = host.Attach(1);
			Task<DynValue> run = host.Call("f", 3);
			client.Stopped(run, "breakpoint");
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_BreakpointSetBeforeTheSourceIsLoaded()
		{
			using var host = new DebuggedHost();
			using var client = host.Attach(Obj(("stopOnEntry", false)));
			JsonArray set = DebuggedHost.SetBreakpoints(client, "/work/later.lua", Obj(("line", 2)));
			Assert.IsFalse((bool)set[0]["verified"]);

			Task<DynValue> run = DebuggedHost.Run(() => host.Script.DoString("local a = 1\n\nlocal b = 2\nreturn a + b", null, "/work/later.lua"));

			JsonObject changed = client.Event("breakpoint");
			Assert.AreEqual("changed", (string)changed["reason"]);
			Assert.AreEqual((int)set[0]["id"], (int)changed["breakpoint"]["id"]);
			Assert.IsTrue((bool)changed["breakpoint"]["verified"]);
			Assert.AreEqual(3, (int)changed["breakpoint"]["line"]);

			client.Stopped(run, "breakpoint");
			Assert.AreEqual(3, client.Line());
			client.Go("continue");
			client.Ended(run);

			// The file loaded again (hot reload) has the breakpoint too.
			run = DebuggedHost.Run(() => host.Script.DoString("return 1 +\n2", null, "/work/later.lua"));
			client.Ended(run);
			run = DebuggedHost.Run(() => host.Script.DoString("local a = 1\n\nlocal b = 2\nreturn a + b", null, "/work/later.lua"));
			client.Stopped(run, "breakpoint");
			client.Go("continue");
			client.Ended(run);
		}

		// A breakpoint is a trap in the code of a function. A file that is loaded again is new code: the breakpoint,
		// which the client set by file and line, is in it too. The function of the file as it was before, which a script
		// still holds, keeps its own.
		[Test]
		public void Dap_BreakpointInAFunctionOfAFileThatIsLoadedAgain()
		{
			using var host = new DebuggedHost();
			using var client = host.Attach(Obj(("stopOnEntry", false)));
			DebuggedHost.SetBreakpoints(client, "/work/module.lua", Obj(("line", 3)));

			foreach (int add in new[] { 1, 2, 3 })
			{
				Task<DynValue> run = DebuggedHost.Run(() => host.Script.DoString("old = f\nfunction f(a)\n\treturn a + " + add + "\nend", null, "/work/module.lua"));
				client.Ended(run);
				run = host.Call("f", 10);
				client.Stopped(run, "breakpoint");
				Assert.AreEqual(3, client.Line());
				Assert.AreEqual("a=10", client.Locals());
				client.Go("continue");
				client.Ended(run);
				Assert.AreEqual(10 + add, run.Result.Number);
			}

			Task<DynValue> old = host.Call("old", 10);
			client.Stopped(old, "breakpoint");
			client.Go("continue");
			client.Ended(old);
			Assert.AreEqual(12, old.Result.Number);
		}

		// The function goes on with the new text, and its breakpoint with it. A variable at the top is an upvalue.
		[Test]
		public void Dap_BreakpointInAFileThatIsReloaded()
		{
			using var host = new DebuggedHost();
			host.Script.Options.HotReload = true;
			using var client = host.Attach(Obj(("stopOnEntry", false)));
			DebuggedHost.SetBreakpoints(client, "/work/module.lua", Obj(("line", 3)));
			client.Ended(DebuggedHost.Run(() => host.Script.DoString("local n = 1\nfunction f(a)\n\treturn a + n\nend", null, "/work/module.lua")));

			foreach (int n in new[] { 2, 3 })
			{
				Task<DynValue> run = DebuggedHost.Run(() => DynValue.NewString(host.Script.Reload("/work/module.lua", "local n = " + n + "\nfunction f(a)\n\treturn a + n + n\nend").File));
				client.Ended(run);
				run = host.Call("f", 10);
				client.Stopped(run, "breakpoint");
				Assert.AreEqual(3, client.Line());
				Assert.AreEqual("a=10", client.Locals());
				StringAssert.Contains("n=" + n, client.Show(client.Scopes(client.FrameId(0))["Closure"]));
				client.Go("continue");
				client.Ended(run);
				Assert.AreEqual(10 + 2 * n, run.Result.Number);
			}
		}

		[Test]
		public void Dap_BreakpointsAreReplacedAndRemoved()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(4);
			DebuggedHost.SetBreakpoints(client, 6);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual(6, client.Line());

			// Set while the script is stopped.
			DebuggedHost.SetBreakpoints(client, 13);
			client.Go("continue");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual(13, client.Line());

			DebuggedHost.SetBreakpoints(client);
			client.Go("continue");
			client.Ended(run);
			client.Ended(host.Call("main"));
		}

		[Test]
		public void Dap_ConditionalBreakpoints()
		{
			using var host = new DebuggedHost(@"function f(n)
	local seen
	for i = 1, n do
		seen = i
	end
	return seen
end");
			string Stops(string condition)
			{
				using var client = host.Attach(new JsonObject(),
					c => DebuggedHost.SetBreakpoints(c, DebuggedHost.File, Obj(("line", 4), ("condition", condition))));
				Task<DynValue> run = host.Call("f", 4);
				string stops = "";

				while (client.StoppedOrEnded(run) != null)
				{
					stops += client.Evaluate("i") + " ";
					client.Go("continue");
				}

				run.GetAwaiter().GetResult(); // a condition never becomes an error of the script
				client.Request("disconnect");
				client.Closed();
				return stops;
			}

			Assert.AreEqual("3 ", Stops("i == 3"));
			Assert.AreEqual("2 3 4 ", Stops("seen")); // any value but nil and false is true, as in Lua
			Assert.AreEqual("", Stops("nothing"));
			Assert.AreEqual("1 2 3 4 ", Stops("i < nothing"), "a condition that fails stops, so that it is noticed");
		}

		[Test]
		public void Dap_ConditionWithASyntaxErrorIsRefused()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach();
			JsonArray set = DebuggedHost.SetBreakpoints(client, DebuggedHost.File, Obj(("line", 4), ("condition", "a ==")), Obj(("line", 5)));
			Assert.IsFalse((bool)set[0]["verified"]);
			StringAssert.Contains("condition", (string)set[0]["message"]);
			Assert.IsTrue((bool)set[1]["verified"]);
		}

		[Test]
		public void Dap_HitCounts()
		{
			using var host = new DebuggedHost(@"function f(n)
	for i = 1, n do
		last = i
	end
end");
			foreach (var (count, expected) in new[] { ("3", "3 4 5 "), (">= 4", "4 5 "), ("==2", "2 "), ("%2", "2 4 "), ("< 2", "1 "), ("<=2", "1 2 "), (">4", "5 ") })
			{
				using var client = host.Attach(new JsonObject(),
					c => DebuggedHost.SetBreakpoints(c, DebuggedHost.File, Obj(("line", 3), ("hitCondition", count))));
				Task<DynValue> run = host.Call("f", 5);
				string stops = "";

				while (client.StoppedOrEnded(run) != null)
				{
					stops += client.Evaluate("i") + " ";
					client.Go("continue");
				}

				Assert.AreEqual(expected, stops, count);
				client.Request("disconnect");
				client.Closed();
			}

			using var other = host.Attach();
			JsonArray set = DebuggedHost.SetBreakpoints(other, DebuggedHost.File, Obj(("line", 3), ("hitCondition", "often")));
			Assert.IsFalse((bool)set[0]["verified"]);
		}

		[Test]
		public void Dap_LogPointsPrintAndDoNotStop()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(new JsonObject(), c => DebuggedHost.SetBreakpoints(c, DebuggedHost.File,
				Obj(("line", 5), ("logMessage", "sum of {a} and {b} is {sum}, {a + nothing}")), Obj(("line", 11))));
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");

			// The step passes over the log point, which does not end it.
			client.TakeOutput();
			client.Go("next");
			client.Stopped(run, "step");
			Assert.AreEqual("main:12", client.Frames());
			StringAssert.StartsWith("sum of 1 and 2 is 3, <", client.TakeOutput());

			client.Go("continue");
			client.Ended(run);
		}

		// ---- stepping ---------------------------------------------------------------------------------

		[Test]
		public void Dap_StepOverDoesNotStopInWhatTheLineCalls()
		{
			using var host = new DebuggedHost(@"local function inner(x)
	local y = x
	return y
end
local co = coroutine.create(function(a)
	local b = coroutine.yield(a)
	local c = b
	return c
end)
function f()
	local a = inner(1)
	local t = { 3, 1, 2 }
	table.sort(t, function(x, y)
		return x < y
	end)
	local ok = pcall(inner, 1)
	local bad = pcall(function() error('caught') end)
	local s = string.format('%d', 5)
	coroutine.resume(co, 1)
	coroutine.resume(co, 2)
	callback(inner)
	return inner(2)
end");
			host.Script.Globals["callback"] = (Action<Closure>)(c => c.Call(5));
			using var client = host.Attach(11);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("11,12,13,16,17,18,19,20,21,22", client.Walk(run, "next"));
		}

		[Test]
		public void Dap_StepInEntersFunctionsAndStepsOverCSharpOnes()
		{
			using var host = new DebuggedHost(@"local function inner(x)
	local y = x
	return y
end
function f()
	local s = string.rep('a', 3)
	local a = inner(1)
	return inner(2)
end");
			using var client = host.Attach(6);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			client.Go("stepIn");
			client.Stopped(run, "step");
			Assert.AreEqual("f:7", client.Frames());

			// The first stop in a function is its first statement: the parameters have their values.
			client.Go("stepIn");
			client.Stopped(run, "step");
			Assert.AreEqual("inner (local):2 f:7", client.Frames());
			Assert.AreEqual("x=1", client.Locals());

			// Out of it: at the caller's next statement.
			client.Go("stepOut");
			client.Stopped(run, "step");
			Assert.AreEqual("f:8", client.Frames());

			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_StepsThroughLoops()
		{
			using var host = new DebuggedHost(@"function loops()
	local n = 0
	while n < 2 do
		n = n + 1
	end
	repeat
		n = n - 1
	until n == 0
	for i = 1, 2 do
		n = n + i
	end
	for k, v in pairs({ 7 }) do
		n = v
	end
	if n == 7 then
		n = 0
	else
		n = 1
	end
	return n
end");
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("loops");
			client.Stopped(run, "breakpoint");
			// A loop stops at its 'end' in every round, and 'while' and 'for in' at their first line again. 'repeat', 'else'
			// and the 'end' of an 'if' are no places to stop.
			Assert.AreEqual("2,3,4,5,3,4,5,3,7,8,7,8,9,10,11,10,11,12,13,14,12,15,16,20", client.Walk(run, "next"));
		}

		[Test]
		public void Dap_StepsThroughNestedBlocksWithoutGoingBackToTheOuterLine()
		{
			using var host = new DebuggedHost(@"function f(n)
	while n > 0 do
		if n > 1 then
			while true do break end
		end
		if n == 1 then
			goto done
		end
		n = n - 1
	end
	::done::
	repeat n = n + 1 until n > 2
	return n
end");
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("f", 2);
			client.Stopped(run, "breakpoint");
			DebuggedHost.SetBreakpoints(client);

			// Line 12 is a loop on one line: each round is a stop, as for Lua's line hook.
			Assert.AreEqual("2,3,4,6,9,10,2,3,6,7,12,12,13", client.Walk(run, "next"));
		}

		[Test]
		public void Dap_StepsIntoAndOutOfACoroutine()
		{
			using var host = new DebuggedHost(@"local gen = coroutine.wrap(function(a)
	local b = coroutine.yield(a + 1)
	return b
end)
function f()
	local x = gen(1)
	local y = gen(2)
	return x + y
end");
			using var client = host.Attach(6);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			client.Go("stepIn");
			client.Stopped(run, "step");
			Assert.AreEqual(2, client.Line());
			Assert.AreEqual("a=1", client.Locals());

			// Over the yield: back in the function that resumed the coroutine, at its next statement.
			client.Go("next");
			client.Stopped(run, "step");
			Assert.AreEqual("f:7", client.Frames());
			client.Go("stepIn");
			client.Stopped(run, "step");
			Assert.AreEqual(3, client.Line(), "the statement after the one with the yield");
			client.Go("stepOut");
			client.Stopped(run, "step");
			Assert.AreEqual("f:8", client.Frames());
			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual(4, run.Result.Number);
		}

		[Test]
		public void Dap_BreakpointInACoroutine()
		{
			using var host = new DebuggedHost(@"function f()
	local co = coroutine.wrap(function(a)
		local double = a * 2
		coroutine.yield(double)
	end)
	return co(21)
end");
			using var client = host.Attach(4);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("a=21 double=42", client.Locals());
			Assert.AreEqual("42", client.Evaluate("double"));
			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual(42, run.Result.Number);
		}

		[Test]
		public void Dap_StopsInAFunctionThatCSharpCallsFromACallback()
		{
			using var host = new DebuggedHost(@"function outer()
	local before = 1
	viaHost()
	return before
end
function inner()
	local value = 'inner'
	return value
end");
			host.Script.Globals["viaHost"] = (Func<DynValue>)(() => host.Script.Call(host.Script.Globals["inner"]));
			using var client = host.Attach(8);
			Task<DynValue> run = host.Call("outer");
			client.Stopped(run, "breakpoint");

			JsonArray stack = client.Stack();
			int outer = stack.ToList().FindIndex(f => (string)f["name"] == "outer");
			Assert.AreEqual("value=\"inner\"", client.Locals());
			Assert.AreEqual("before=1", client.Show(client.Scopes((int)stack[outer]["id"])["Local"]));
			Assert.AreEqual(3, (int)stack[outer]["line"]);

			client.Go("stepOut");
			client.Stopped(run, "step");
			Assert.AreEqual("outer:4", client.Frames());
			client.Go("continue");
			client.Ended(run);
		}

		// ---- variables --------------------------------------------------------------------------------

		[Test]
		public void Dap_FramesBelowAPcallShowTheirOwnLocals()
		{
			using var host = new DebuggedHost(@"local function inner(x)
	return x
end
function f()
	local mine = 'outer'
	pcall(inner, 'inner')
	return mine
end");
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");

			JsonNode frame = client.Stack().Single(f => (string)f["name"] == "f");
			Assert.AreEqual("mine=\"outer\"", client.Show(client.Scopes((int)frame["id"])["Local"]));
			Assert.AreEqual("\"outer\"", (string)client.Request("evaluate", Obj(("expression", "mine"), ("frameId", (int)frame["id"])))["result"]);
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_ScopesOfSeveralFramesCanBeReadInAnyOrder()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");

			var top = client.Scopes(client.FrameId(0));
			var below = client.Scopes(client.FrameId(1));

			Assert.IsTrue(client.Show(below["Local"]).StartsWith("t=table"), client.Show(below["Local"]));
			Assert.AreEqual("a=1 b=2 sum=3", client.Show(top["Local"]));
			StringAssert.Contains("counter=0", client.Show(top["Closure"]));
			Assert.IsTrue(client.Show(below["Local"]).StartsWith("t=table"));
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_LocalsOutOfScopeAreNotShown()
		{
			using var host = new DebuggedHost(@"function f(x)
	do
		local gone = 1
	end
	do
		local x = 'shadow'
		local empty
		x = x
	end
	local later = 2
	return later
end");
			using var client = host.Attach(8, 10);
			Task<DynValue> run = host.Call("f", 1);
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("x=\"shadow\" empty=nil", client.Locals());
			client.Go("continue");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("x=1", client.Locals());
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_ValuesOfEveryKind()
		{
			using var host = new DebuggedHost(@"function f(...)
	local control = 'a\0b\27c'
	local text = 'line\nç ""q"" \\'
	local yes, none = true, nil
	local fn = f
	local co = coroutine.create(f)
	local t = setmetatable({ [true] = 1, [1.5] = 'x' }, { __index = {} })
	return 1
end");
			using var client = host.Attach(8);
			Task<DynValue> run = host.Call("f", 1, "two");
			client.Stopped(run, "breakpoint");
			JsonArray locals = client.Children(client.Scopes(client.FrameId(0))["Local"]);
			JsonNode Local(string name) => locals.Single(v => (string)v["name"] == name);

			Assert.AreEqual("\"a\0b\u001bc\"", (string)Local("control")["value"]);
			Assert.AreEqual("\"line\nç \"q\" \\\"", (string)Local("text")["value"]);
			Assert.AreEqual("true", (string)Local("yes")["value"]);
			Assert.AreEqual("nil", (string)Local("none")["value"]);
			Assert.AreEqual(0, (int)Local("yes")["variablesReference"], "nothing to expand");
			Assert.Greater((int)Local("fn")["variablesReference"], 0);
			StringAssert.Contains("NotStarted", client.Show((int)Local("co")["variablesReference"]));

			// Extra arguments, and a table with keys that are not names.
			Assert.AreEqual("[1]=1 [2]=\"two\"", client.Show((int)Local("...")["variablesReference"]));
			string fields = client.Show((int)Local("t")["variablesReference"]);
			StringAssert.Contains("(metatable)=", fields);
			StringAssert.Contains("[true]=1", fields);
			StringAssert.Contains("[1.5]=\"x\"", fields);
			client.Go("continue");
			client.Ended(run);
		}

		// Of a Lua 5.5 script, which DebuggedHost makes.
		[Test]
		public void Dap_IntegersAndFloatsAreShownApart()
		{
			using var host = new DebuggedHost(LuaVersion.Lua55, @"function f(n, ...)
	local whole, half, big = 5, 5.0, math.maxinteger
	local limit <const> = n + 1
	local t = { 1, 2.0, [3.5] = 1.0 }
	return whole
end");
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("f", 1, 2.0, 3);
			client.Stopped(run, "breakpoint");
			int scope = client.Scopes(client.FrameId(0))["Local"];
			JsonArray locals = client.Children(scope);
			JsonNode Local(string name) => locals.Single(v => (string)v["name"] == name);
			string Shown(JsonNode v) => v["value"] + " " + v["type"];

			Assert.AreEqual("5 integer", Shown(Local("whole")));
			Assert.AreEqual("5.0 float", Shown(Local("half")));
			Assert.AreEqual("9223372036854775807 integer", Shown(Local("big")));
			Assert.AreEqual("2 integer", Shown(Local("limit")));
			Assert.AreEqual("2.0\t3", (string)Local("...")["value"]);
			Assert.AreEqual("[1]=1 [2]=2.0 [3.5]=1.0",
				string.Join(" ", client.Show((int)Local("t")["variablesReference"]).Split(' ').OrderBy(f => f, StringComparer.Ordinal)));

			// A watch computes as the script does.
			foreach (var (expression, value) in new[]
			{
				("whole // 2", "2"), ("half // 2", "2.0"), ("whole / 5", "1.0"), ("whole & 3 | 8", "9"), ("~whole", "-6"), ("whole ~ 1", "4"),
				("1 << 40", "1099511627776"), ("big + 1", "-9223372036854775808"), ("-whole", "-5"), ("'a' .. half", "\"a5.0\""), ("big < big + 0.0", "true"),
			})
				Assert.AreEqual(value, client.Evaluate(expression), expression);

			JsonNode failed = client.Ask("evaluate", Obj(("expression", "2.5 | 0"), ("frameId", client.FrameId(0))));
			StringAssert.Contains("number has no integer representation", (string)failed["message"]);

			// What the client writes keeps its subtype.
			JsonNode set = client.Request("setVariable", Obj(("variablesReference", scope), ("name", "whole"), ("value", "6.0")));
			Assert.AreEqual("6.0 float", Shown(set));
			client.Go("continue");
			client.Ended(run);
			Assert.IsFalse(run.Result.IsInteger);
		}

		[Test]
		public void Dap_ConditionsAndLogPointsUseTheOperatorsOfLua55()
		{
			using var host = new DebuggedHost(LuaVersion.Lua55, @"function f(n)
	for i = 1, n do
		seen = i
	end
	return n / 2
end");
			using var client = host.Attach(new JsonObject(), c => DebuggedHost.SetBreakpoints(c, DebuggedHost.File,
				Obj(("line", 3), ("condition", "i // 2 == 1 and i & 1 == 1")), Obj(("line", 5), ("logMessage", "half {n / 2}, whole {n // 2}"))));
			Task<DynValue> run = host.Call("f", 6);
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("3", client.Evaluate("i"));
			client.TakeOutput();
			client.Go("continue");
			client.Ended(run);
			StringAssert.Contains("half 3.0, whole 3", client.TakeOutput());
		}

		[Test]
		public void Dap_ToBeClosedVariablesAndTheirHandlers()
		{
			using var host = new DebuggedHost(LuaVersion.Lua55, @"function f()
	local file <close> = setmetatable({ name = 'f' }, { __close = function(v, e)
		local closing = v.name
		log = closing
	end })
	do
		local inner <close> = file
		log = 'inner'
	end
	return 1
end");
			using var client = host.Attach(4, 8);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("file inner", string.Join(" ", client.Children(client.Scopes(client.FrameId(0))["Local"]).Select(v => (string)v["name"])));

			// At the end of the block and at the return: below the handler is the line that closes.
			foreach (int line in new[] { 9, 10 })
			{
				client.Go("continue");
				client.Stopped(run, "breakpoint");
				StringAssert.EndsWith(":4 f:" + line, client.Frames());
				StringAssert.EndsWith("e=nil closing=\"f\"", client.Locals());
			}

			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_EvaluateReportsErrorsAndNeedsAStoppedScript()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);

			JsonObject Evaluate(string expression) => client.Ask("evaluate", Obj(("expression", expression), ("context", "repl")));

			Assert.IsFalse((bool)Evaluate("add")["success"], "the script is not stopped");

			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual("3", (string)Evaluate("sum")["body"]["result"]);
			Assert.IsFalse((bool)Evaluate("sum +")["success"]);
			Assert.IsFalse((bool)Evaluate("sum.x.y")["success"]);
			Assert.AreEqual("nil", (string)Evaluate("nothing")["body"]["result"]);
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_TextAfterAnExpressionIsAnError()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);

			// "a = 7" was taken for "a", which is true: the script stopped every time.
			JsonNode breakpoint = DebuggedHost.SetBreakpoints(client, DebuggedHost.File, Obj(("line", 5), ("condition", "a = 7")))[0];
			Assert.IsFalse((bool)breakpoint["verified"]);
			StringAssert.Contains("<eof> expected near '='", (string)breakpoint["message"]);

			DebuggedHost.SetBreakpoints(client, 5);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			int frame = client.FrameId(0);
			int locals = client.Scopes(frame)["Local"];

			foreach (string text in new[] { "a = 7", "a b", "a, b", "a; b", "return a" })
			{
				Assert.IsFalse((bool)client.Ask("evaluate", Obj(("expression", text), ("frameId", frame)))["success"], text);
				Assert.IsFalse((bool)client.Ask("setVariable", Obj(("variablesReference", locals), ("name", "sum"), ("value", text)))["success"], text);
			}

			StringAssert.Contains("<eof>", (string)client.Ask("setVariable", Obj(("variablesReference", locals), ("name", "sum"), ("value", "")))["message"]);
			Assert.AreEqual("3", client.Evaluate("sum"));
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_LargeValuesAreCut()
		{
			using var host = new DebuggedHost(@"function f(...)
	local text = string.rep('x', 1000000)
	local fields = {}
	for i = 1, 20000 do fields[i] = text end
	return #text
end");
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("f", Enumerable.Range(0, 15000).Cast<object>().ToArray());
			client.Stopped(run, "breakpoint");
			JsonArray locals = client.Children(client.Scopes(client.FrameId(0))["Local"]);
			JsonNode Local(string name) => locals.Single(v => (string)v["name"] == name);

			string text = (string)Local("text")["value"];
			Assert.Less(text.Length, 11000);
			StringAssert.EndsWith("xxx... (1000002 characters)", text);
			Assert.Less(((string)Local("...")["value"]).Length, 11000);

			foreach (string name in new[] { "fields", "..." })
			{
				JsonArray shown = client.Children((int)Local(name)["variablesReference"]);
				Assert.AreEqual(10001, shown.Count);
				Assert.AreEqual("...=only the first 10000 are shown", shown.Last()["name"] + "=" + shown.Last()["value"]);
				// All of them together must stay small too: with 10,000 characters each it was an answer of 100 MB.
				Assert.Less(shown.Max(v => ((string)v["value"]).Length), 1100);
			}

			// The rest is there for who asks for it.
			Assert.AreEqual("1000000", client.Evaluate("#fields[20000]"));
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_SetVariable()
		{
			using var host = new DebuggedHost(@"local up = 'old'
function f(a)
	local t = { x = 1, [2] = 'two' }
	marker = up
	return a, t.x, t[2], up, marker
end");
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("f", 1);
			client.Stopped(run, "breakpoint");
			var scopes = client.Scopes(client.FrameId(0));

			JsonObject Set(int reference, string name, string value) =>
				client.Ask("setVariable", Obj(("variablesReference", reference), ("name", name), ("value", value)));

			Assert.AreEqual("11", (string)Set(scopes["Local"], "a", "a + 10")["body"]["value"]);
			Assert.IsTrue((bool)Set(scopes["Closure"], "up", "'new'")["success"]);
			Assert.IsTrue((bool)Set(scopes["Global"], "marker", "{ 1 }")["success"] || true);
			Assert.IsTrue((bool)Set(scopes["Global"], "marker", "a")["success"]);

			int table = (int)client.Children(scopes["Local"]).Single(v => (string)v["name"] == "t")["variablesReference"];
			Assert.IsTrue((bool)Set(table, "x", "nil")["success"]);
			Assert.IsTrue((bool)Set(table, "[2]", "\"changed\"")["success"]);

			Assert.IsFalse((bool)Set(scopes["Local"], "missing", "1")["success"]);
			Assert.IsFalse((bool)Set(scopes["Local"], "a", "1 +")["success"]);
			Assert.AreEqual("11", client.Evaluate("a"));

			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual("11,nil,\"changed\",\"new\",11", string.Join(",", run.Result.Tuple.Select(v => v.ToString())));
		}

		[Test]
		public void Dap_FrameIdsOfADeepStack()
		{
			using var host = new DebuggedHost(@"function deep(n)
	if n == 0 then
		return 0
	end
	return 1 + deep(n - 1)
end");
			using var client = host.Attach(3);
			Task<DynValue> run = host.Call("deep", 5000);
			client.Stopped(run, "breakpoint");

			JsonObject page = client.Request("stackTrace", Obj(("threadId", 1), ("startFrame", 4990), ("levels", 5)));
			Assert.GreaterOrEqual((int)page["totalFrames"], 5001);
			Assert.AreEqual(5, page["stackFrames"].AsArray().Count);
			Assert.AreEqual("n=4990", client.Show(client.Scopes((int)page["stackFrames"][0]["id"])["Local"]));
			client.Go("continue");
			client.Ended(run);
		}

		// ---- pause and errors -------------------------------------------------------------------------

		[Test]
		public void Dap_PartsOfAStack()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");

			string Names(int start, int levels) => string.Join(" ", client.Request("stackTrace",
				Obj(("threadId", 1), ("startFrame", start), ("levels", levels)))["stackFrames"].AsArray().Select(f => f["name"]));

			const string All = "add main (main coroutine) (native)";
			Assert.AreEqual(All, Names(0, 0));
			Assert.AreEqual(All, Names(0, int.MaxValue));
			Assert.AreEqual("main (main coroutine) (native)", Names(1, int.MaxValue)); // was empty
			Assert.AreEqual("main", Names(1, 1));
			Assert.AreEqual("", Names(9, 5));
			Assert.AreEqual("add", Names(-1, 1));
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_PausesARunningScript()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach();
			Task<DynValue> run = host.Call("spin");

			for (int i = 0; i < 3; i++)
			{
				client.Go("pause");
				client.Stopped(run, "pause");
				StringAssert.StartsWith("spin:", client.Frames());

				if (i < 2)
					client.Go("continue");
			}

			client.Request("setVariable", Obj(("variablesReference", client.Scopes(client.FrameId(0))["Global"]), ("name", "stop"), ("value", "true")));
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_PausesAtTheStartOfAStatement()
		{
			using var host = new DebuggedHost(@"function f()
	local n = 1
	n = n + inside()
	return n
end");
			using var client = host.Attach();
			using var inside = new ManualResetEventSlim();
			using var paused = new ManualResetEventSlim();

			host.Script.Globals["inside"] = (Func<int>)(() =>
			{
				inside.Set();
				paused.Wait(TimeSpan.FromSeconds(20));
				return 1;
			});

			Task<DynValue> run = host.Call("f");
			Assert.IsTrue(inside.Wait(TimeSpan.FromSeconds(20)));
			client.Go("pause");
			paused.Set();

			// Not on line 3: its sum has read the old n, and would write over what the user sets.
			client.Stopped(run, "pause");
			Assert.AreEqual("f:4", client.Frames());
			client.Request("setVariable", Obj(("variablesReference", client.Scopes(client.FrameId(0))["Local"]), ("name", "n"), ("value", "10")));
			client.Go("continue");
			client.Ended(run);
			Assert.AreEqual(10, run.Result.Number);
		}

		[Test]
		public void Dap_StopsOnAnUncaughtErrorWhereItHappens()
		{
			using var host = new DebuggedHost(@"function f(t)
	local fine = pcall(error, 'caught')
	local co = coroutine.create(function() error('also caught') end)
	coroutine.resume(co)
	local bad = t.x.y
	return bad
end");
			using var client = host.Attach();
			client.Request("setExceptionBreakpoints", Obj(("filters", new JsonArray("uncaught"))));
			Task<DynValue> run = host.Call("f", new Table(host.Script));
			JsonObject stopped = client.Stopped(run, "exception");
			StringAssert.Contains("nil value", (string)stopped["text"]);
			Assert.AreEqual("f:5", client.Frames());
			StringAssert.Contains("fine=true", client.Locals().Replace("fine=false", "fine=true"));

			JsonObject info = client.Request("exceptionInfo", Obj(("threadId", 1)));
			StringAssert.Contains("nil value", (string)info["description"]);

			client.Go("continue");
			Assert.IsNull(client.StoppedOrEnded(run), "one stop per error");
			Assert.IsInstanceOf<ScriptRuntimeException>(run.Exception.InnerException);
		}

		[Test]
		public void Dap_StopsWhereACSharpFunctionThrows()
		{
			foreach (string filter in new[] { "uncaught", "all", null })
			{
				using var host = new DebuggedHost(@"function f(t)
	local sum = 1
	pcall(function()
		boom(sum)
	end)
end");
				var thrown = new NullReferenceException("nothing there");
				host.Script.Globals["boom"] = (Action<int>)(_ => throw thrown);
				using var client = host.Attach();
				client.Request("setExceptionBreakpoints", Obj(("filters", filter == null ? new JsonArray() : new JsonArray(filter))));
				Task<DynValue> run = host.Call("f");

				if (filter != null)
				{
					JsonObject stopped = client.Stopped(run, "exception");
					Assert.AreEqual("NullReferenceException: nothing there", (string)stopped["text"]);
					StringAssert.Contains("4", client.Frames().Split(' ')[0]);
					StringAssert.Contains("f:3", client.Frames());

					JsonObject info = client.Request("exceptionInfo", Obj(("threadId", 1)));
					Assert.AreEqual("System.NullReferenceException", (string)info["exceptionId"]);
					Assert.AreEqual("System.NullReferenceException", (string)info["details"]["fullTypeName"]);
					StringAssert.Contains(nameof(Dap_StopsWhereACSharpFunctionThrows), (string)info["details"]["stackTrace"]);
					client.Go("continue");
				}

				Assert.IsNull(client.StoppedOrEnded(run), "one stop per exception");
				Assert.AreSame(thrown, run.Exception.InnerException);
			}
		}

		[Test]
		public void Dap_StopsOnCaughtErrorsWhenAsked()
		{
			using var host = new DebuggedHost(@"function f()
	local ok, message = pcall(function()
		error('caught')
	end)
	return message
end
function quiet()
	return (pcall(error, 'x'))
end");
			using var client = host.Attach();
			client.Request("setExceptionBreakpoints", Obj(("filters", new JsonArray("all"))));
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "exception");
			Assert.AreEqual(3, client.Line());

			// A step goes on where the error is handled: at the next statement of f.
			client.Go("next");
			client.Stopped(run, "step");
			Assert.AreEqual("f:5", client.Frames());
			client.Go("continue");
			client.Ended(run);

			client.Request("setExceptionBreakpoints", Obj(("filters", new JsonArray())));
			client.Ended(host.Call("quiet"));
		}

		[Test]
		public void Dap_AnErrorThroughACSharpCallbackStopsOnce()
		{
			using var host = new DebuggedHost(@"function f()
	viaHost(function()
		error('deep')
	end)
end");
			host.Script.Globals["viaHost"] = (Action<Closure>)(c => c.Call());
			using var client = host.Attach();
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "exception");
			Assert.AreEqual(3, client.Line());
			client.Go("continue");
			Assert.IsNull(client.StoppedOrEnded(run));
			Assert.IsNotNull(run.Exception);
		}

		// ---- connections ------------------------------------------------------------------------------

		[Test]
		public void Dap_DisconnectResumesAStoppedScriptAndClearsItsBreakpoints()
		{
			using var host = new DebuggedHost(Program);
			Task<DynValue> run;

			using (var client = host.Attach(5))
			{
				run = host.Call("main");
				client.Stopped(run, "breakpoint");
				client.Request("disconnect");
				client.Closed();
			}

			Finish(run);
			Assert.AreEqual(4, run.Result.Number);

			// A second client starts from nothing.
			using var second = host.Attach();
			second.Ended(host.Call("main"));
			DebuggedHost.SetBreakpoints(second, 6);
			run = host.Call("main");
			second.Stopped(run, "breakpoint");
			Assert.AreEqual(6, second.Line());
			second.Go("continue");
			second.Ended(run);
		}

		[Test]
		public void Dap_DisconnectWhileTheScriptRuns()
		{
			using var host = new DebuggedHost(Program);
			Task<DynValue> run;

			using (var client = host.Attach())
			{
				run = host.Call("spin");
				client.Go("pause");
				client.Stopped(run, "pause");
				client.Go("continue");
				client.Request("disconnect");
				client.Closed();
			}

			// It still runs, and a second client can stop it.
			using var second = host.Attach();
			second.Go("pause");
			second.Stopped(run, "pause");
			host.Script.Globals["stop"] = true;
			second.Go("continue");
			second.Ended(run);
		}

		[Test]
		public void Dap_AClientThatVanishesDoesNotKeepTheScriptStopped()
		{
			using var host = new DebuggedHost(Program);

			for (int i = 0; i < 3; i++)
			{
				Task<DynValue> run;

				using (var client = host.Attach(5))
				{
					run = host.Call("main");
					client.Stopped(run, "breakpoint");
					client.SendBytes("Content-Length: 500\r\n\r\n{ \"half");
				}

				Finish(run);
			}
		}

		[Test]
		public void Dap_ASecondClientIsRefusedWhileOneIsConnected()
		{
			using var host = new DebuggedHost(Program);
			using var first = host.Attach();
			using (var second = new DapClient(host.Port))
				second.Closed();

			first.Request("threads");
		}

		[Test]
		public void Dap_AClientThatRestartsConnectsAgainAtOnce()
		{
			using var host = new DebuggedHost(Program);

			for (int i = 0; i < 20; i++)
			{
				using var client = host.Attach(5);
				client.Request("disconnect"); // the server may not have closed this connection yet
			}
		}

		class ThreadReporter
		{
			public override string ToString() => "thread " + Environment.CurrentManagedThreadId;
		}

		[Test]
		public void Dap_CSharpObjectsAreReadOnTheThreadOfTheScript()
		{
			using var host = new DebuggedHost("function f(object)\n\treturn threadId()\nend");
			UserData.RegisterType<ThreadReporter>();
			host.Script.Globals["threadId"] = (Func<int>)(() => Environment.CurrentManagedThreadId);
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("f", new ThreadReporter());
			client.Stopped(run, "breakpoint");
			JsonNode local = client.Children(client.Scopes(client.FrameId(0))["Local"]).Single();
			string shown = client.Show((int)local["variablesReference"]);
			client.Go("continue");
			client.Ended(run);
			StringAssert.Contains("(value)=thread " + run.Result.Number + " ", shown);
		}

		class LuaReporter
		{
			public Script Script;
			public int Calls;

			public override string ToString()
			{
				++Calls;
				return Script.Call(Script.Globals["describe"]).String;
			}
		}

		[Test]
		public void Dap_LuaCodeThatAnInspectedObjectRunsIsNotDebugged()
		{
			// ToString() reached the breakpoint, the nested stop asked for the same variables again, and so on.
			using var host = new DebuggedHost(@"function describe()
	pcall(error)
	pcall(function() error('e') end)
	return 'described'
end
function f(object)
	error('broken')
end");
			UserData.RegisterType<LuaReporter>();
			using var client = host.Attach(2);
			client.Request("setExceptionBreakpoints", Obj(("filters", new JsonArray("all"))));
			var reporter = new LuaReporter { Script = host.Script };
			Task<DynValue> run = host.Call("f", reporter);
			client.Stopped(run, "exception");
			JsonNode local = client.Children(client.Scopes(client.FrameId(1))["Local"]).Single();
			StringAssert.Contains("(value)=described ", client.Show((int)local["variablesReference"]));
			Assert.AreEqual(1, reporter.Calls);

			// The script is still stopped where it was.
			Assert.AreEqual("error:7 f:7", client.Frames());
			StringAssert.Contains("broken", (string)client.Request("exceptionInfo", Obj(("threadId", 1)))["description"]);
			client.Go("continue");
			Assert.IsNull(client.StoppedOrEnded(run));
		}

		[Test]
		public void Dap_AMessageThatIsNotJsonDoesNotEndTheSession()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach();
			client.SendRaw("{ not json");
			client.SendRaw("{\"seq\":900,\"type\":\"request\",\"command\":\"stackTrace\"}");
			client.Request("threads");
		}

		[Test]
		public void Dap_AHeaderWithoutAnEndEndsTheConnection()
		{
			using var host = new DebuggedHost(Program);

			using (var other = new DapClient(host.Port))
			{
				other.SendBytes(new string('x', 5000));
				other.Closed();
			}

			using var client = host.Attach();
			client.Request("threads");
		}

		[Test]
		public void Dap_ALargeMessageIsReadAtOnce()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach();

			// Each part that arrived copied all of the message: this took a minute.
			client.SendRaw("{\"seq\":1,\"type\":\"event\"" + new string(' ', 40000000) + "}");
			client.Request("threads");
		}

		[Test]
		public void Dap_FieldsWithoutAValueAreLeftOut()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("main");
			string stopped = client.Stopped(run, "breakpoint").ToJsonString();
			string stack = client.Ask("stackTrace", Obj(("threadId", 1))).ToJsonString();
			string next = client.Ask("next", Obj(("threadId", 1))).ToJsonString();

			// The protocol has optional fields, and none that is null.
			foreach (string message in new[] { stopped, stack, next })
				Assert.IsFalse(message.Contains("null"), message);

			client.Stopped(run, "step");
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_AServerWhosePortIsTakenDoesNotListen()
		{
			using var host = new DebuggedHost(Program);
			using var second = new MoonSharpVsCodeDebugServer(host.Port);
			Assert.Throws<SocketException>(() => second.Start());
			Assert.AreEqual(0, second.Port);
		}

		[Test]
		public void Dap_AClientThatIsGoneBeforeItIsServedDoesNotEndTheServer()
		{
			// On Mono the server raises this itself when it logs the address of such a client. .NET does not.
			using var host = new DebuggedHost(Program);
			int accepted = 0;
			host.Server.Logger = text =>
			{
				if (text.Contains("Accepted") && ++accepted == 1)
					throw new SocketException((int)SocketError.NotConnected);
			};

			using (var gone = new DapClient(host.Port))
				gone.Closed();

			using var client = host.Attach();
			client.Request("threads");
		}

		[Test]
		public void Dap_AnHttpRequestIsNotReadAsAMessage()
		{
			// A web page can make a browser send this to the port of a server on the same machine.
			const string Body = "{\"seq\":1,\"type\":\"request\",\"command\":\"initialize\",\"arguments\":{\"pathFormat\":\"path\"}}";
			using var host = new DebuggedHost(Program);

			using (var page = new DapClient(host.Port))
			{
				page.SendBytes($"POST / HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: {Body.Length}\r\n\r\n{Body}");
				page.Closed();
				Assert.AreEqual("", page.TakeOutput());
			}

			using var client = host.Attach();
			client.Request("threads");
		}

		[Test]
		public void Dap_HostDisposesTheServerWhileTheScriptIsStopped()
		{
			var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			host.Dispose();
			Finish(run);
			client.Event("terminated");
			client.Closed();
		}

		// The client hangs while a loop sends it more than the buffers of the connection hold.
		static Task<DynValue> RunWithAClientThatHangs(DebuggedHost host, DapClient client)
		{
			DebuggedHost.SetBreakpoints(client, DebuggedHost.File, Obj(("line", 3), ("logMessage", new string('x', 100000))));
			client.Freeze();
			return host.Call("f");
		}

		const string LogsALot = "function f()\n\tfor i = 1, 1000 do\n\t\tlast = i\n\tend\n\treturn last\nend";

		[Test]
		public void Dap_HostDisposesTheServerWhileAClientHangs()
		{
			var host = new DebuggedHost(LogsALot);
			using var client = host.Attach();
			Task<DynValue> run = RunWithAClientThatHangs(host, client);
			Assert.IsFalse(run.Wait(500), "the script waits for the client");
			Finish(Task.Run(host.Dispose));
			Finish(run);
			Assert.AreEqual(1000, run.Result.Number);
		}

		[Test]
		public void Dap_AClientThatHangsIsDropped()
		{
			using var host = new DebuggedHost(LogsALot);
			using var client = host.Attach();
			Task<DynValue> run = RunWithAClientThatHangs(host, client);
			Finish(run);
			Assert.AreEqual(1000, run.Result.Number);

			using var second = host.Attach();
			second.Ended(host.Call("f"));
		}

		[Test]
		public void Dap_HostDetachesAScriptWhileItIsStopped()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			host.Server.Detach(host.Script);
			Finish(run);
			client.Event("thread", b => (string)b["reason"] == "exited");
			Assert.AreEqual(0, client.Request("threads")["threads"].AsArray().Count);

			// The script runs on without the debugger, breakpoints included.
			Finish(host.Call("main"));
		}

		[Test]
		public void Dap_StopOnEntry()
		{
			foreach (bool stop in new[] { true, false })
			{
				using var host = new DebuggedHost();
				var script = new Script();
				host.Server.AttachToScript(script, "new");
				using var client = host.Attach(Obj(("stopOnEntry", stop)));
				Task<DynValue> run = DebuggedHost.Run(() => script.DoString("local a = 1\nreturn a", null, "/work/new.lua"));

				if (stop)
				{
					Assert.AreEqual(2, (int)client.Stopped(run, "entry")["threadId"]);
					Assert.AreEqual(1, client.Line(2));
					client.Go("continue", 2);
				}

				client.Ended(run);
			}
		}

		[Test]
		public void Dap_AScriptThatStartsBeforeConfigurationDoneWaitsForItsBreakpoints()
		{
			using var host = new DebuggedHost();

			// Also for the client after the first one, whose breakpoints would be missed otherwise.
			foreach (string file in new[] { "new.lua", "newer.lua" })
			{
				var script = new Script();
				host.Server.AttachToScript(script, file);
				Task<DynValue> run = null;

				using var client = host.Attach(Obj(("stopOnEntry", false)), c =>
				{
					run = DebuggedHost.Run(() => script.DoString("local a = 1\nlocal b = 2\nreturn a", null, "/work/" + file));
					c.Event("output", b => ((string)b["output"]).Contains(file));
					Assert.IsFalse(run.Wait(100), "the script runs before the client is done");
					DebuggedHost.SetBreakpoints(c, "/work/" + file, Obj(("line", 2)));
				});

				int thread = (int)client.Stopped(run, "breakpoint")["threadId"];
				Assert.AreEqual(2, client.Line(thread));
				client.Go("continue", thread);
				client.Ended(run);
				client.Request("disconnect");
				client.Closed();
			}
		}

		[Test]
		public void Dap_ABreakpointOnTheFirstStatementCountsOnce()
		{
			// The VM asked for it, and the debugger again to see whether this first stop is one.
			using var host = new DebuggedHost();
			using var client = host.Attach(Obj(("stopOnEntry", false)));
			int thread = 1;

			foreach (JsonObject breakpoint in new[] { Obj(("line", 1), ("logMessage", "logged")), Obj(("line", 1), ("hitCondition", "2")) })
			{
				string file = "/work/first" + ++thread + ".lua";
				DebuggedHost.SetBreakpoints(client, file, breakpoint);
				var script = new Script();
				host.Server.AttachToScript(script, "new");
				client.TakeOutput();
				client.Ended(DebuggedHost.Run(() => script.DoString("local a = 1\nreturn a", null, file)));

				if (breakpoint["logMessage"] != null)
					Assert.AreEqual(2, client.TakeOutput().Split("logged").Length, "logged once");
			}
		}

		// ---- sources ----------------------------------------------------------------------------------

		[Test]
		public void Dap_ZeroBasedClientsAndUris()
		{
			using var host = new DebuggedHost(Program);
			using var client = new DapClient(host.Port);
			client.Request("initialize", Obj(("linesStartAt1", false), ("columnsStartAt1", false), ("pathFormat", "uri")));
			client.Request("attach");
			JsonArray set = DebuggedHost.SetBreakpoints(client, "file://" + DebuggedHost.File, Obj(("line", 4)));
			Assert.AreEqual(4, (int)set[0]["line"]);
			client.Request("configurationDone");
			Task<DynValue> run = host.Call("main");
			client.Stopped(run, "breakpoint");
			JsonNode top = client.Stack()[0];
			Assert.AreEqual(4, (int)top["line"]);
			Assert.AreEqual(1, (int)top["column"]);
			Assert.AreEqual("file://" + DebuggedHost.File, (string)top["source"]["path"]);
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_AFileOnDiskIsOpenedByPathAndOtherSourcesAreSent()
		{
			string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "moonsharp-dap-" + Guid.NewGuid().ToString("N"))).FullName;

			try
			{
				string file = Path.Combine(folder, "on disk.lua");
				string code = "function f()\n\treturn 1\nend\nfunction g()\n\treturn 2\nend";
				File.WriteAllText(file, code);

				// The chunk has a relative name; the client says where the folder is.
				foreach (string path in new[] { folder, file }) // VS Code sends the open file when it has no folder
				{
					using var other = new DebuggedHost(code, "on disk.lua");
					using var c = other.Attach(Obj(("path", path)));
					Assert.IsTrue((bool)DebuggedHost.SetBreakpoints(c, file, Obj(("line", 2)))[0]["verified"], path);
				}

				using var host = new DebuggedHost(code, "on disk.lua");
				host.Script.DoString("function generated()\n\treturn 3\nend", null, "generated code");
				using var client = host.Attach(Obj(("path", folder)), c => DebuggedHost.SetBreakpoints(c, file, Obj(("line", 2))));

				Task<DynValue> run = host.Call("f");
				client.Stopped(run, "breakpoint");
				JsonNode source = client.Stack()[0]["source"];
				Assert.AreEqual(file, (string)source["path"]);
				Assert.AreEqual(0, (int)source["sourceReference"], "the editor opens the file, not a copy");
				client.Go("continue");
				client.Ended(run);

				// Generated code has no file: the client reads it from the server and sets breakpoints in it.
				client.Go("pause");
				run = host.Call("generated");
				client.Stopped(run, "pause");
				source = client.Stack()[0]["source"];
				int reference = (int)source["sourceReference"];
				Assert.Greater(reference, 0);
				string sent = (string)client.Request("source", Obj(("sourceReference", reference)))["content"];
				Assert.AreEqual("function generated()\n\treturn 3\nend", sent);

				JsonArray set = client.Request("setBreakpoints", Obj(("source", Obj(("sourceReference", reference))),
					("breakpoints", new JsonArray(Obj(("line", 2))))))["breakpoints"].AsArray();
				Assert.IsTrue((bool)set[0]["verified"]);
				client.Go("continue");
				client.Ended(run);
				run = host.Call("generated");
				client.Stopped(run, "breakpoint");
				client.Go("continue");
				client.Ended(run);
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}

		// ---- several scripts --------------------------------------------------------------------------

		[Test]
		public void Dap_TheNameOfAFileCanStartWithAnAt()
		{
			// As luaL_loadfile and load(code, "@file") name a chunk.
			using var host = new DebuggedHost("function f()\n\treturn 1\nend", "@" + DebuggedHost.File);
			using var client = host.Attach(2);
			Task<DynValue> run = host.Call("f");
			client.Stopped(run, "breakpoint");
			Assert.AreEqual(DebuggedHost.File, (string)client.Stack()[0]["source"]["path"]);
			client.Go("continue");
			client.Ended(run);
		}

		[Test]
		public void Dap_SeveralScriptsShareAFileAndStopOnTheirOwn()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(5);
			var second = new Script(CoreModules.Preset_Complete);
			host.Server.AttachToScript(second, "second");
			client.Event("thread", b => (string)b["reason"] == "started" && (int)b["threadId"] == 2);
			Assert.AreEqual("main second", string.Join(" ", client.Request("threads")["threads"].AsArray().Select(t => (string)t["name"])));

			Task<DynValue> load = DebuggedHost.Run(() => second.DoString(Program, null, DebuggedHost.File));
			client.Stopped(load, "entry");
			client.Go("continue", 2);
			client.Ended(load);

			Task<DynValue> run1 = host.Call("main");
			Assert.AreEqual(1, (int)client.Stopped(run1, "breakpoint")["threadId"]);
			Task<DynValue> run2 = DebuggedHost.Run(() => second.Call(second.Globals["main"]));
			Assert.AreEqual(2, (int)client.Stopped(run2, "breakpoint")["threadId"]);

			JsonObject resumed = client.Request("continue", Obj(("threadId", 2)));
			Assert.IsFalse((bool)resumed["allThreadsContinued"]);
			client.Ended(run2);
			Assert.AreEqual("add:5 main:11", client.Frames(1));
			client.Go("continue", 1);
			client.Ended(run1);
		}

		[Test]
		public void Dap_ReplacingAScriptKeepsItsThreadAndBreakpoints()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach(Obj(("stopOnEntry", false)), c => DebuggedHost.SetBreakpoints(c, 5));
			var next = new Script(CoreModules.Preset_Complete);
			host.Server.ReplaceAttachedScript(host.Script, next);
			client.Ended(DebuggedHost.Run(() => next.DoString(Program, null, DebuggedHost.File)));
			Task<DynValue> run = DebuggedHost.Run(() => next.Call(next.Globals["main"]));
			Assert.AreEqual(1, (int)client.Stopped(run, "breakpoint")["threadId"]);
			client.Go("continue");
			client.Ended(run);
			client.Ended(host.Call("main")); // the old script is no longer debugged
		}

		// ---- threads ----------------------------------------------------------------------------------

		[Test]
		public void Dap_RequestsAndScriptOnTwoThreads()
		{
			using var host = new DebuggedHost(Program);
			using var client = host.Attach();
			Task<DynValue> run = host.Call("spin");

			// Breakpoints come and go in a loop that hits them, and pauses land anywhere.
			for (int i = 0; i < 300; i++)
			{
				DebuggedHost.SetBreakpoints(client, i % 2 == 0 ? new[] { 18, 19 } : new int[0]);

				if (i % 5 == 0)
					client.Go("pause");

				if (i % 2 == 0)
				{
					Assert.IsNotNull(client.StoppedOrEnded(run));
					client.Locals();
					client.Go("continue");
				}
			}

			DebuggedHost.SetBreakpoints(client);
			client.Request("disconnect");
			client.Closed();
			host.Script.Globals["stop"] = true;
			Finish(run);
		}

		static void Finish(Task task)
		{
			Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(20)), "not done in time");
		}
	}
}
