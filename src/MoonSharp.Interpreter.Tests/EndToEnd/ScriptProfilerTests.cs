using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using MoonSharp.Interpreter.Diagnostics;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// ScriptProfiler: which function costs the time (docs/profiling.md). The times of a machine that does other work too
	/// vary, so these compare functions that differ by far.
	/// </summary>
	[TestFixture]
	public class ScriptProfilerTests
	{
		static readonly bool[] s_Engines = { false, true };

		class Hero
		{
			public void Move() { Wait(2); }
		}

		static void Wait(double milliseconds)
		{
			Stopwatch watch = Stopwatch.StartNew();
			while (watch.Elapsed.TotalMilliseconds < milliseconds) { }
		}

		static Script NewScript(bool registers)
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.RegisterVm = registers;
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => { Wait(args[0].Number); return DynValue.Nil; }, "wait");
			script.Globals["call"] = DynValue.NewCallback((ctx, args) => script.Call(args[0]), "call");
			return script;
		}

		static ScriptProfiler Profile(Script script, string code)
		{
			var profiler = new ScriptProfiler(script) { Enabled = true };
			script.DoString(code, null, "game");
			profiler.Enabled = false;
			return profiler;
		}

		static ScriptProfileEntry Find(ScriptProfiler profiler, string name)
		{
			ScriptProfileEntry found = profiler.GetFunctions().SingleOrDefault(f => f.FunctionName == name);
			Assert.IsNotNull(found, (name ?? "main chunk") + " is not in\n" + profiler);
			return found;
		}

		[Test]
		public void Profiler_SaysWhichLuaFunctionCostsTheTime()
		{
			foreach (bool registers in s_Engines)
			{
				ScriptProfiler profiler = Profile(NewScript(registers), @"
local function work(n) local x = 0 for i = 1, n do x = x + i % 7 end return x end
local function cheap() return work(200) end
function hot() local x = 0 for i = 1, 20000 do x = x + i % 7 end return x end
function frame() hot() cheap() end
for i = 1, 100 do frame() end");

				ScriptProfileEntry hot = Find(profiler, "hot"), frame = Find(profiler, "frame");
				Assert.AreSame(hot, profiler.GetFunctions()[0], profiler.ToString());
				Assert.AreEqual("game", hot.ChunkName);
				Assert.AreEqual(4, hot.Line);
				Assert.Greater(hot.Samples, 100);
				Assert.Greater(hot.SelfMilliseconds, 0.8 * profiler.TotalMilliseconds, profiler.ToString());
				Assert.GreaterOrEqual(frame.TotalMilliseconds, hot.TotalMilliseconds);
				Assert.Less(frame.SelfMilliseconds, hot.SelfMilliseconds / 4);
				Assert.GreaterOrEqual(Find(profiler, null).TotalMilliseconds, frame.TotalMilliseconds);
				StringAssert.Contains("hot (game:4)", profiler.ToString(1));
				Assert.IsFalse(profiler.ToString(1).Contains("frame"), "one function was asked for");
			}
		}

		[Test]
		public void Profiler_ARecursionCountsOnce()
		{
			ScriptProfiler profiler = Profile(NewScript(true), "local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end fib(22)");
			ScriptProfileEntry fib = Find(profiler, "fib");
			Assert.LessOrEqual(fib.TotalMilliseconds, profiler.TotalMilliseconds * 1.001);
			Assert.Greater(fib.TotalMilliseconds, profiler.TotalMilliseconds / 2);
		}

		[Test]
		public void Profiler_AFunctionInCSharpHasTheTimeItTook()
		{
			UserData.RegisterType<Hero>();

			foreach (bool registers in s_Engines)
			{
				Script script = NewScript(registers);
				script.Globals["hero"] = new Hero();
				ScriptProfiler profiler = Profile(script, @"
function slow() wait(5) end
function quick() for i = 1, 10 do local x = i end end
for i = 1, 4 do slow() quick() hero:Move() end pcall(wait, 5)");

				ScriptProfileEntry wait = Find(profiler, "wait"), slow = Find(profiler, "slow");
				Assert.IsNull(wait.ChunkName);
				Assert.AreEqual(5, wait.Samples);
				Assert.GreaterOrEqual(wait.SelfMilliseconds, 24.9);
				Assert.GreaterOrEqual(slow.TotalMilliseconds, 19.9);
				Assert.Less(slow.SelfMilliseconds, wait.SelfMilliseconds / 2);
				Assert.GreaterOrEqual(Find(profiler, "Hero.Move").SelfMilliseconds, 7.9);
			}
		}

		// Only some of these calls are timed, and stand for the others.
		[Test]
		public void Profiler_AQuickFunctionInCSharpHasTheTimeOfAllItsCalls()
		{
			foreach (bool registers in s_Engines)
			{
				ScriptProfiler profiler = Profile(NewScript(registers), "function many() for i = 1, 10000 do wait(0.004) end end many()");
				ScriptProfileEntry wait = Find(profiler, "wait");
				// They take 40 ms, those that are timed less than 1. On a busy machine the thread stands still now and then, mostly in a
				// call that is not timed: that is time of many, so many can have more than wait. But the two have no more than all.
				Assert.Greater(wait.SelfMilliseconds, 15, profiler.ToString());
				Assert.Less(Find(profiler, "many").SelfMilliseconds + wait.SelfMilliseconds, profiler.TotalMilliseconds + 10, "the time of the calls counts once\n" + profiler);
			}
		}

		[Test]
		public void Profiler_ACallBackIntoLuaIsNotTheTimeOfTheCSharpFunction()
		{
			const string Code = @"
function inner() local x = 0 for i = 1, 300000 do x = x + i % 7 end wait(5) end
function outer() call(inner) end
outer()";

			foreach (bool registers in s_Engines)
			{
				ScriptProfiler profiler = Profile(NewScript(registers), Code);

				// A machine that runs something else can stop the program for longer than the script takes, and the stop is in one of them.
				for (int again = 0; again < 2 && Find(profiler, "call").SelfMilliseconds >= Find(profiler, "inner").TotalMilliseconds / 2; again++)
					profiler = Profile(NewScript(registers), Code);

				ScriptProfileEntry call = Find(profiler, "call"), wait = Find(profiler, "wait"), inner = Find(profiler, "inner");
				Assert.GreaterOrEqual(wait.SelfMilliseconds, 4.9);
				Assert.Less(call.SelfMilliseconds, inner.TotalMilliseconds / 2, profiler.ToString());
				Assert.GreaterOrEqual(Find(profiler, "outer").TotalMilliseconds, wait.TotalMilliseconds);
			}
		}

		// The calls of a game's frame are short: none of these runs as many instructions as lie between two looks.
		[Test]
		public void Profiler_FindsWhatRunsInManyShortCallsOfTheHost()
		{
			foreach (bool registers in s_Engines)
			{
				Script script = NewScript(registers);
				script.DoString("function update() local x = 0 for i = 1, 30 do x = x + i end end function rare() end", null, "game");
				var profiler = new ScriptProfiler(script) { Enabled = true };

				for (int i = 0; i < 3000; i++)
					script.Call(script.Globals["update"]);

				Assert.Greater(Find(profiler, "update").Samples, 50);
				Assert.Greater(Find(profiler, "update").SelfMilliseconds, 0.9 * profiler.TotalMilliseconds);

				Wait(20);
				double before = profiler.TotalMilliseconds;
				script.Call(script.Globals["rare"]);
				Assert.Less(profiler.TotalMilliseconds - before, 15, "the time between two calls is not the script's");
			}
		}

		[Test]
		public void Profiler_ACoroutineCountsForTheCodeThatResumedIt()
		{
			foreach (bool registers in s_Engines)
			{
				ScriptProfiler profiler = Profile(NewScript(registers), @"
function body() for n = 1, 20 do local x = 0 for i = 1, 5000 do x = x + i % 7 end wait(1) coroutine.yield() end end
function run() local co = coroutine.wrap(body) for n = 1, 20 do co() end end
run()");

				ScriptProfileEntry body = Find(profiler, "body");
				Assert.GreaterOrEqual(body.TotalMilliseconds, 19.9);
				Assert.GreaterOrEqual(Find(profiler, "run").TotalMilliseconds, body.TotalMilliseconds * 0.999);
				Assert.Greater(body.Samples, 20);
			}
		}

		[Test]
		public void Profiler_DoesNotCountAWait()
		{
			foreach (bool registers in s_Engines)
			{
				Script script = NewScript(registers);
				TaskCompletionSource<int> source = null;
				script.Globals["load"] = DynValue.NewCallback((ctx, args) => ctx.Await((source = new TaskCompletionSource<int>()).Task), "load");
				var profiler = new ScriptProfiler(script) { Enabled = true };
				Stopwatch watch = Stopwatch.StartNew();
				Task<DynValue> run = script.DoStringAsync(@"
function work() local x = 0 for i = 1, 50000 do x = x + i % 7 end end
work() load() work() load() work() return 1", null, "game");

				while (!run.IsCompleted)
				{
					double before = profiler.TotalMilliseconds;
					Wait(200);
					Assert.AreEqual(before, profiler.TotalMilliseconds);
					source.SetResult(1);
				}

				Assert.AreEqual(1, run.Result.Number);
				Assert.Less(profiler.TotalMilliseconds, watch.Elapsed.TotalMilliseconds - 390, "two waits of 200 ms");
				Assert.Greater(Find(profiler, "work").Samples, 100);
			}
		}

		// A C# function that throws leaves the clock in order: the Lua code after it is Lua's.
		[Test]
		public void Profiler_GoesOnAfterAnErrorInCSharp()
		{
			foreach (bool registers in s_Engines)
			{
				Script script = NewScript(registers);
				script.Globals["fail"] = DynValue.NewCallback((ctx, args) => { throw new ScriptRuntimeException("no"); }, "fail");
				ScriptProfiler profiler = Profile(script, @"
function bad() for i = 1, 5 do pcall(function() fail() end) pcall(fail) end end
function after() local x = 0 for i = 1, 500 do x = x + i % 7 end call(print_nothing) end
function print_nothing() end
bad() for i = 1, 1000 do after() end");

				// On a fast machine no look falls into call: then it is not in the list.
				double inCall = profiler.GetFunctions().Where(f => f.FunctionName == "call").Sum(f => f.SelfMilliseconds);
				Assert.Greater(Find(profiler, "after").SelfMilliseconds, inCall, profiler.ToString());

				double sum = profiler.GetFunctions().Sum(f => f.SelfMilliseconds);
				Assert.Less(Math.Abs(profiler.TotalMilliseconds - sum), profiler.TotalMilliseconds / 10 + 0.1, "all time has a function");
			}
		}

		[Test]
		public void Profiler_LosesNoTimeAfterAnErrorInCSharp()
		{
			foreach (bool registers in s_Engines)
			{
				Script script = NewScript(registers);
				script.Globals["fail"] = DynValue.NewCallback((ctx, args) => { throw new ScriptRuntimeException("no"); }, "fail");
				// 6 microseconds: each of these calls is timed. Of quicker ones only some are, and too few on a fast machine.
				script.DoString("function work() local x = 0 for i = 1, 300 do x = x + i % 7 end end function run() pcall(fail) for i = 1, 3000 do work() wait(0.006) end end");
				var profiler = new ScriptProfiler(script) { Enabled = true };
				Stopwatch watch = Stopwatch.StartNew();
				script.Call(script.Globals["run"]);
				Assert.Greater(profiler.TotalMilliseconds, 0.7 * watch.Elapsed.TotalMilliseconds, profiler.ToString());
			}
		}

		[Test]
		public void Profiler_ChangesNoCountOfTheInterruptHandler()
		{
			foreach (bool registers in s_Engines)
			{
				string[] counts = new string[2];

				for (int on = 0; on < 2; on++)
				{
					Script script = NewScript(registers);
					string asked = " ";
					script.Options.InterruptHandler = n => { if (n != 1 && !asked.EndsWith(" " + n + " ")) asked += n + " "; return n > 100000; }; // by the clock it comes again
					new ScriptProfiler(script).Enabled = on == 1;
					Assert.Throws<ScriptInterruptedException>(() => script.DoString("local t = 0 while true do t = t + #tostring(t) end"));
					counts[on] = asked;
				}

				Assert.AreEqual(counts[0], counts[1]);
			}
		}

		[Test]
		public void Profiler_OneIsOnAtATimeAndAScriptCanTurnItOff()
		{
			Script script = NewScript(true);
			var first = new ScriptProfiler(script);
			var second = new ScriptProfiler(script);
			first.Enabled = true;
			second.Enabled = true;
			Assert.IsFalse(first.Enabled);
			first.Enabled = false;
			Assert.IsTrue(second.Enabled, "the other one is off already");

			script.Globals["profile"] = DynValue.NewCallback((ctx, args) => { second.Enabled = args[0].Boolean; return DynValue.Nil; });
			script.DoString("function spin() local x = 0 for i = 1, 50000 do x = x + i end end profile(false) spin()");
			Assert.AreEqual(0, second.Samples);
			script.DoString("profile(true) spin() profile(false) spin()");
			int samples = second.Samples;
			Assert.Greater(samples, 20);
			Assert.IsFalse(second.Enabled);

			script.DoString("spin()");
			Assert.AreEqual(samples, second.Samples);
			second.Reset();
			Assert.AreEqual(0, second.GetFunctions().Count);
			Assert.AreEqual(0, second.TotalMilliseconds);
			Assert.Throws<ArgumentNullException>(() => new ScriptProfiler(null));
		}
	}
}
