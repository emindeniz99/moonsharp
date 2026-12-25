using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A script that waits for C# work: a function returns a task, the script stops at the call and goes on with
	/// the result when the task is done (docs/await.md).
	/// </summary>
	[TestFixture]
	public class AwaitTests
	{
		// A host with one function, get(key), that waits for the task the test completes by hand.
		sealed class Host
		{
			public readonly Script Script = new Script(CoreModules.Preset_Complete);
			public readonly Dictionary<string, TaskCompletionSource<string>> Pending = new Dictionary<string, TaskCompletionSource<string>>();
			public readonly List<string> Log = new List<string>();

			public Host()
			{
				Script.Globals["get"] = DynValue.NewCallback((ctx, args) =>
				{
					var source = new TaskCompletionSource<string>();
					Pending[args[0].String] = source;
					return ctx.Await(source.Task);
				});
				Script.Globals["done"] = DynValue.NewCallback((ctx, args) => ctx.Await(Task.FromResult("at once")));
				Script.Globals["call"] = DynValue.NewCallback((ctx, args) => Script.Call(args[0]));
				Script.Globals["log"] = DynValue.NewCallback((ctx, args) =>
				{
					Log.Add(args[0].ToPrintString());
					return DynValue.Void;
				});
			}

			public Task<DynValue> Run(string code)
			{
				return Script.DoStringAsync(code);
			}
		}

		[Test]
		public void Await_TheScriptStopsAtTheCallAndGoesOnWithTheResult()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run("log('before') local text = get('a') log('after') return text .. '!'");

			Assert.IsFalse(run.IsCompleted, "the script waits");
			Assert.AreEqual("before", string.Join(",", host.Log));

			host.Pending["a"].SetResult("page");

			Assert.IsTrue(run.IsCompleted, "the script went on inside the completion");
			Assert.AreEqual("before,after", string.Join(",", host.Log));
			Assert.AreEqual("page!", run.Result.String);
		}

		[Test]
		public void Await_ATaskThatIsDoneIsNoWait()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run("return done() .. done()");

			Assert.IsTrue(run.IsCompleted);
			Assert.AreEqual("at onceat once", run.Result.String);

			// and so a plain call may make it
			Assert.AreEqual("at once", host.Script.DoString("return done()").String);
		}

		// The text that a wait gives is new to the script, as a string that a C# function returns.
		[Test]
		public void Await_TheTextOfAWaitCountsForTheMemoryLimit()
		{
			Host host = new Host();
			host.Script.MemoryLimit = host.Script.MeasureMemory() + (1 << 20);
			Task<DynValue> run = host.Run("local t = {} return pcall(function() for i = 1, 100 do t[i] = get('a') end end)");
			int waits = 0;

			// 40 KB each: 26 of them fill the megabyte, and a script close to its limit gets a quarter more once
			for (; !run.IsCompleted; waits++)
				host.Pending["a"].SetResult(new string('x', 20000));

			StringAssert.EndsWith("not enough memory", run.Result.Tuple[1].String, "after " + waits + " waits");
			Assert.Less(waits, 34);
		}

		[Test]
		public void Await_SeveralWaitsInLoopsAndInCalledFunctions()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run(@"
				local function fetch(k) return get(k) end
				local t = {}
				for i = 1, 3 do t[#t + 1] = fetch('k' .. i) end
				return table.concat(t, ',')");

			for (int i = 1; i <= 3; i++)
			{
				Assert.IsFalse(run.IsCompleted);
				host.Pending["k" + i].SetResult("v" + i);
			}

			Assert.AreEqual("v1,v2,v3", run.Result.String);
		}

		[Test]
		public void Await_AnExceptionOfTheTaskIsAScriptErrorAtThatLine()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run("local x = 1\nlocal text = get('a')\nreturn text");
			host.Pending["a"].SetException(new InvalidOperationException("no network"));

			Assert.IsTrue(run.IsFaulted);
			ScriptRuntimeException ex = run.Exception.InnerException as ScriptRuntimeException;
			Assert.IsNotNull(ex, run.Exception.InnerException.ToString());
			StringAssert.Contains("no network", ex.Message);
			StringAssert.Contains(":(2,", ex.DecoratedMessage);
			Assert.IsTrue(ex.InnerException is InvalidOperationException);
		}

		[Test]
		public void Await_PcallCatchesTheExceptionOfTheTask()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run(@"
				local ok, err = pcall(function() return get('a') end)
				local ok2, err2 = pcall(get, 'b')
				local ok3, text = pcall(get, 'c')
				return tostring(ok) .. '|' .. tostring(err) .. '|' .. tostring(ok2) .. '|' .. tostring(err2) .. '|' .. tostring(ok3) .. '|' .. text");

			host.Pending["a"].SetException(new InvalidOperationException("first"));
			host.Pending["b"].SetException(new InvalidOperationException("second"));
			host.Pending["c"].SetResult("third");

			string result = run.Result.String;
			StringAssert.StartsWith("false|", result);
			StringAssert.Contains("first|false|", result);
			StringAssert.EndsWith("second|true|third", result);
		}

		[Test]
		public void Await_ACancelledTaskIsAScriptError()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run("local ok, err = pcall(get, 'a') return ok");
			host.Pending["a"].SetCanceled();

			Assert.IsFalse(run.Result.Boolean);
		}

		[Test]
		public void Await_APlainCallCannotWait()
		{
			Host host = new Host();

			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => host.Script.DoString("return get('a')"));
			StringAssert.Contains("attempt to wait for a task in a call that cannot wait", ex.Message);

			// pcall catches it, and the script is usable afterwards
			Assert.AreEqual(false, host.Script.DoString("return (pcall(get, 'a'))").Boolean);
			Assert.AreEqual(3, host.Script.DoString("return 1 + 2").Number);
		}

		[Test]
		public void Await_WhereCSharpIsOnTheStackItIsAnErrorAndNeverBlocks()
		{
			Host host = new Host();
			string[] cases =
			{
				"table.sort({3, 1, 2}, function(a, b) get('x') return a < b end)",
				"string.gsub('abc', '%w', function(c) return get(c) end)",
				"local t = setmetatable({}, { __lt = function() return get('x') end }) table.sort({t, t})",
				"call(function() return get('x') end)",
			};

			foreach (string code in cases)
			{
				Task<DynValue> run = host.Run(code);
				Assert.IsTrue(run.IsFaulted, code);
				StringAssert.Contains("attempt to wait for a task across a CLR-call boundary", run.Exception.InnerException.Message, code);
			}

			// the script is usable afterwards, and nothing waits
			Assert.AreEqual(3, host.Script.DoString("return 1 + 2").Number);
		}

		[Test]
		public void Await_MetamethodsAndTostringWaitLikeAnyCall()
		{
			// The VM calls a metamethod itself, and tostring and pcall hand their call back to it: Lua is on the stack.
			Host host = new Host();
			string[] cases =
			{
				"local t = setmetatable({}, { __index = function(t, k) return get(k) end }) return t.x",
				"return tostring(setmetatable({}, { __tostring = function() return get('x') end }))",
				"return select(2, pcall(function() return get('x') end))",
				"local t = setmetatable({}, { __add = function(a, b) return get('x') end }) return t + 1",
				"local t = setmetatable({}, { __call = function(self, k) return get(k) end }) return t('x')",
			};

			foreach (string code in cases)
			{
				Task<DynValue> run = host.Run(code);
				Assert.IsFalse(run.IsCompleted, code);
				host.Pending["x"].SetResult("four");
				Assert.AreEqual("four", run.Result.String, code);
			}
		}

		[Test]
		public void Await_InsideCoroutineResumeTheOuterScriptSeesNoYield()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run(@"
				local co = coroutine.create(function(a)
					local x = get('a')
					local b = coroutine.yield(x .. a)
					local y = get('b')
					return y .. b
				end)
				local ok1, v1 = coroutine.resume(co, '1')
				log(coroutine.status(co))
				local ok2, v2 = coroutine.resume(co, '2')
				log(coroutine.status(co))
				return tostring(ok1) .. v1 .. tostring(ok2) .. v2");

			host.Pending["a"].SetResult("A");
			Assert.IsFalse(run.IsCompleted);
			host.Pending["b"].SetResult("B");

			Assert.AreEqual("trueA1trueB2", run.Result.String);
			Assert.AreEqual("suspended,dead", string.Join(",", host.Log));
		}

		[Test]
		public void Await_InsideCoroutineWrapAndTwoLevels()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run(@"
				local inner = coroutine.wrap(function()
					for i = 1, 2 do coroutine.yield(get('k' .. i)) end
				end)
				local outer = coroutine.wrap(function()
					coroutine.yield(inner() .. '+')
					coroutine.yield(inner() .. '-')
				end)
				return outer() .. outer()");

			host.Pending["k1"].SetResult("a");
			host.Pending["k2"].SetResult("b");
			Assert.AreEqual("a+b-", run.Result.String);
		}

		[Test]
		public void Await_AnErrorOfTheTaskInsideACoroutineIsTheResultOfResume()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run(@"
				local co = coroutine.create(function() return get('a') end)
				local ok, err = coroutine.resume(co)
				local wrapped = coroutine.wrap(function() return get('b') end)
				local ok2, err2 = pcall(wrapped)
				return tostring(ok) .. tostring(ok2) .. coroutine.status(co)");

			host.Pending["a"].SetException(new Exception("one"));
			host.Pending["b"].SetException(new Exception("two"));
			Assert.AreEqual("falsefalsedead", run.Result.String);
		}

		[Test]
		public void Await_YieldDirectlyInsideCallAsyncIsTheErrorOfTheMainCoroutine()
		{
			Host host = new Host();
			Task<DynValue> run = host.Run("coroutine.yield(1)");

			Assert.IsTrue(run.IsFaulted);
			StringAssert.Contains("attempt to yield from outside a coroutine", run.Exception.InnerException.Message);
			StringAssert.Contains("use coroutine.wrap, or ResumeAsync", run.Exception.InnerException.Message);

			// and both do what the text says
			Assert.AreEqual(1, host.Run("return coroutine.wrap(function() coroutine.yield(1) end)()").Result.Number);
			Assert.AreEqual(1, host.Script.CreateCoroutine(host.Script.LoadString("coroutine.yield(1)")).Coroutine.ResumeAsync().Result.Number);
		}

		[Test]
		public void Await_ErrorsOfAScriptThatNeverWaitedAreTheTasks()
		{
			Host host = new Host();

			Assert.IsTrue(host.Run("error('boom')").Exception.InnerException is ScriptRuntimeException);
			Assert.IsTrue(host.Run("this is no lua").Exception.InnerException is SyntaxErrorException);
		}

		[Test]
		public void Await_CallAsyncOfAFunctionWithArguments()
		{
			Host host = new Host();
			host.Script.DoString("function join(a, b) return get(a) .. get(b) .. a .. b end");

			Task<DynValue> run = host.Script.CallAsync(host.Script.Globals.Get("join"), "x", "y");
			host.Pending["x"].SetResult("1");
			host.Pending["y"].SetResult("2");
			Assert.AreEqual("12xy", run.Result.String);

			Task<DynValue> closure = host.Script.Globals.Get("join").Function.CallAsync(CancellationToken.None, DynValue.NewString("p"), DynValue.NewString("q"));
			host.Pending["p"].SetResult("3");
			host.Pending["q"].SetResult("4");
			Assert.AreEqual("34pq", closure.Result.String);

			// a C# function as the whole call
			Task<DynValue> direct = host.Script.CallAsync(host.Script.Globals.Get("get"), "z");
			host.Pending["z"].SetResult("5");
			Assert.AreEqual("5", direct.Result.String);
		}

		[Test]
		public void Await_TwoCallsWaitAtTheSameTime()
		{
			Host host = new Host();
			Task<DynValue> first = host.Run("return get('a') .. 1");
			Task<DynValue> second = host.Run("return get('b') .. 2");

			// and the script takes plain calls meanwhile
			Assert.AreEqual(3, host.Script.DoString("return 1 + 2").Number);

			host.Pending["b"].SetResult("B");
			Assert.AreEqual("B2", second.Result.String);
			Assert.IsFalse(first.IsCompleted);
			host.Pending["a"].SetResult("A");
			Assert.AreEqual("A1", first.Result.String);
		}

		[Test]
		public void Await_CancellingEndsAScriptThatWaitsAndRunsNoLuaCode()
		{
			Host host = new Host();
			var cancel = new CancellationTokenSource();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local ok, err = pcall(function() return get('a') end)
				log('after the wait')", cancellationToken: cancel.Token);

			Assert.IsFalse(run.IsCompleted);
			cancel.Cancel();

			Assert.IsTrue(run.IsCanceled);
			Assert.AreEqual(0, host.Log.Count);

			// the task's late result is nobody's
			host.Pending["a"].SetResult("late");
			Assert.AreEqual(0, host.Log.Count);
			Assert.AreEqual(3, host.Script.DoString("return 1 + 2").Number);
		}

		// The indexer of Globals gives an object, and a token beside it was an argument of the Lua function.
		[Test]
		public void Await_ATokenIsNeverAnArgumentOfTheScript()
		{
			Script script = new Host().Script;
			script.DoString("function count(...) return select('#', ...) end co = coroutine.create(count)");
			var cancel = new CancellationTokenSource();

			Assert.AreEqual(0, script.CallAsync(script.Globals["count"], cancel.Token).Result.Number);
			Assert.AreEqual(2, script.CallAsync(script.Globals["count"], cancel.Token, 1, "a").Result.Number);
			Assert.AreEqual(2, script.CallAsync(script.Globals.Get("count"), cancel.Token, 1, "a").Result.Number);
			Assert.AreEqual(2, script.Globals.Get("count").Function.CallAsync(cancel.Token, 1, "a").Result.Number);
			Assert.AreEqual(2, script.Globals.Get("co").Coroutine.ResumeAsync(cancel.Token, 1, "a").Result.Number);

			cancel.Cancel();
			Assert.IsTrue(script.CallAsync(script.Globals["count"], cancel.Token).IsCanceled);
		}

		[Test]
		public void Await_ATokenThatIsCancelledStartsNothing()
		{
			Host host = new Host();
			var cancel = new CancellationTokenSource();
			cancel.Cancel();

			Task<DynValue> run = host.Script.DoStringAsync("log('ran')", cancellationToken: cancel.Token);
			Assert.IsTrue(run.IsCanceled);
			Assert.AreEqual(0, host.Log.Count);
		}

		[Test]
		public void Await_TheInstructionCountGoesOnAfterAWait()
		{
			Host host = new Host();
			long seen = 0;
			host.Script.Options.InterruptHandler = n => { seen = n; return n >= 100000; };

			// 30,000 instructions or so between two waits: no part reaches the budget, the whole does.
			Task<DynValue> run = host.Run(@"
				local n = 0
				while true do
					for i = 1, 6000 do n = n + 1 end
					get('a')
				end");

			for (int i = 0; i < 100 && !run.IsCompleted; i++)
				host.Pending["a"].SetResult("x");

			Assert.IsTrue(run.IsFaulted, "a script that waits in a loop is stopped");
			Assert.IsTrue(run.Exception.InnerException is ScriptInterruptedException);
			Assert.GreaterOrEqual(seen, 100000);
			Assert.Less(seen, 120000);
		}

		// The steps of a load count between two instructions, so a wait can come after the count has passed the handler's next
		// call. The count started again then, and no budget stopped this script.
		[Test]
		public void Await_TheInstructionCountGoesOnAfterALoadAndAWait()
		{
			Host host = new Host();
			long seen = 0;
			host.Script.Options.InterruptHandler = n => { seen = n; return n >= 50000; };

			Task<DynValue> run = host.Run(@"
				local text = ('x = 1 '):rep(3000)
				while true do
					load(text)
					get('a')
				end");

			for (int i = 0; i < 100 && !run.IsCompleted; i++)
				host.Pending["a"].SetResult("x");

			Assert.IsTrue(run.IsFaulted, "a script that loads and waits in a loop is stopped");
			Assert.IsTrue(run.Exception.InnerException is ScriptInterruptedException);
			Assert.GreaterOrEqual(seen, 50000);
			Assert.Less(seen, 80000);
		}

		// The same error text as from a function that throws at once: pcall(f) has no position, f() in the script has one.
		[Test]
		public void Await_TheErrorOfATaskHasThePositionOfAnErrorWithoutAWait()
		{
			string[] calls = { "pcall(f)", "pcall(function() f() end)", "pcall(function() return f() end)", "pcall(pcall, f)", "xpcall(f, function(m) return m end)",
				"coroutine.resume(coroutine.create(f))", "pcall(coroutine.wrap(f))", "pcall(tostring, setmetatable({}, { __tostring = f }))",
				"pcall(function() return setmetatable({}, { __index = f }).x end)", "pcall(ipairs, setmetatable({}, { __ipairs = f }))" }; // the last one: Lua 5.5 has no __ipairs

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (bool luaPositions in new[] { false, true })
			{
				foreach (string call in version == LuaVersion.Lua52 ? calls : calls.Take(calls.Length - 1))
				{
					string[] results = new string[2];

					for (int wait = 0; wait < 2; wait++)
					{
						Script s = new Script(CoreModules.Preset_Complete, version);
						s.Options.UseLuaErrorLocations = luaPositions;
						TaskCompletionSource<DynValue> work = new TaskCompletionSource<DynValue>();
						s.Globals["f"] = DynValue.NewCallback((c, a) =>
						{
							if (wait == 0)
								throw new ScriptRuntimeException("broken");

							return c.Await(work.Task);
						});
						Task<DynValue> run = s.DoStringAsync("local t = { " + call + " } for i = 1, #t do t[i] = tostring(t[i]) end return table.concat(t, ' ')");

						if (wait == 1)
							work.SetException(new ScriptRuntimeException("broken"));

						results[wait] = run.Result.String;
					}

					Assert.AreEqual(results[0], results[1], call);
				}
			}
		}

		// The function that waits is itself what string.gsub or table.sort calls.
		[Test]
		public void Await_AFunctionThatWaitsAsACallbackOfTheLibrary()
		{
			Host host = new Host();
			DynValue r = host.Run("return select(2, pcall(string.gsub, 'a', 'a', get)) .. '|' .. select(2, pcall(table.sort, { 'a', 'b' }, get))").Result;
			Assert.AreEqual("attempt to wait for a task across a CLR-call boundary|attempt to wait for a task across a CLR-call boundary", r.String);
		}

		[Test]
		public void Await_ACoroutineThatTheHostsLoopResumes()
		{
			Host host = new Host();
			DynValue function = host.Script.LoadString("local a = get('a') log(a) local b = coroutine.yield(1) log(b) return get('b')");
			Coroutine coroutine = host.Script.CreateCoroutine(function).Coroutine;

			DynValue first = coroutine.Resume();
			Assert.AreEqual(DataType.YieldRequest, first.Type);
			Assert.AreEqual(CoroutineState.ForceSuspended, coroutine.State);
			Assert.IsNotNull(coroutine.Awaited);
			Assert.IsFalse(coroutine.Awaited.IsCompleted);

			// a resume before the task is done runs nothing, frame after frame
			for (int frame = 0; frame < 3; frame++)
				Assert.AreEqual(DataType.YieldRequest, coroutine.Resume().Type);

			Assert.AreEqual(0, host.Log.Count);

			host.Pending["a"].SetResult("A");
			Assert.IsTrue(coroutine.Awaited.IsCompleted);
			Assert.AreEqual(1, coroutine.Resume().Number);
			Assert.AreEqual(CoroutineState.Suspended, coroutine.State);
			Assert.IsNull(coroutine.Awaited);

			Assert.AreEqual(DataType.YieldRequest, coroutine.Resume(DynValue.NewString("B")).Type);
			Assert.AreEqual("A,B", string.Join(",", host.Log));

			host.Pending["b"].SetResult("end");
			Assert.AreEqual("end", coroutine.Resume().String);
			Assert.AreEqual(CoroutineState.Dead, coroutine.State);
		}

		[Test]
		public void Await_ResumeAsyncGivesTheYieldsAndWaitsInBetween()
		{
			Host host = new Host();
			Coroutine coroutine = host.Script.CreateCoroutine(host.Script.LoadString("coroutine.yield(get('a')) return get('b')")).Coroutine;

			Task<DynValue> first = coroutine.ResumeAsync();
			host.Pending["a"].SetResult("A");
			Assert.AreEqual("A", first.Result.String);

			Task<DynValue> second = coroutine.ResumeAsync();
			host.Pending["b"].SetResult("B");
			Assert.AreEqual("B", second.Result.String);
		}

		[Test]
		public void Await_AbandonEndsACoroutine()
		{
			Host host = new Host();
			Coroutine coroutine = host.Script.CreateCoroutine(host.Script.LoadString("get('a') log('went on')")).Coroutine;
			coroutine.Resume();
			coroutine.Abandon();

			Assert.AreEqual(CoroutineState.Dead, coroutine.State);
			host.Pending["a"].SetResult("A");
			Assert.Throws<ScriptRuntimeException>(() => coroutine.Resume());
			Assert.AreEqual(0, host.Log.Count);
		}

		// What Unity's main thread has: work posted to it runs when the loop gets there.
		sealed class Loop : SynchronizationContext
		{
			public readonly Queue<Action> Posted = new Queue<Action>();

			public override void Post(SendOrPostCallback d, object state)
			{
				lock (Posted)
					Posted.Enqueue(() => d(state));
			}

			public int Count { get { lock (Posted) return Posted.Count; } }

			public void RunPosted()
			{
				while (true)
				{
					Action next;

					lock (Posted)
					{
						if (Posted.Count == 0)
							return;

						next = Posted.Dequeue();
					}

					next();
				}
			}
		}

		[Test]
		public void Await_ATaskThatCompletesOnAnotherThreadGoesOnOnTheCallersContext()
		{
			SynchronizationContext before = SynchronizationContext.Current;
			Loop loop = new Loop();
			SynchronizationContext.SetSynchronizationContext(loop);

			try
			{
				Host host = new Host();
				int scriptThread = 0;
				host.Script.Globals["thread"] = DynValue.NewCallback((ctx, args) =>
				{
					scriptThread = Thread.CurrentThread.ManagedThreadId;
					return DynValue.Void;
				});

				Task<DynValue> run = host.Run("local a = get('a') thread() local b = get('b') return a .. b");

				// on another thread: nothing of the script runs there
				Thread other = new Thread(() => host.Pending["a"].SetResult("A"));
				other.Start();
				other.Join();

				for (int i = 0; i < 2000 && loop.Count == 0; i++)
					Thread.Sleep(1);

				Assert.AreEqual(0, scriptThread, "the script did not go on on the other thread");
				Assert.AreEqual(1, loop.Count);

				loop.RunPosted();
				Assert.AreEqual(Thread.CurrentThread.ManagedThreadId, scriptThread);

				// on the context's own thread: in the same frame, inside the completion
				host.Pending["b"].SetResult("B");
				Assert.IsTrue(run.IsCompleted);
				Assert.AreEqual("AB", run.Result.String);
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(before);
			}
		}

		[Test]
		public void Await_AWaitNeedsNoCoroutineModule()
		{
			Script script = new Script(CoreModules.Preset_HardSandbox);
			var source = new TaskCompletionSource<string>();
			script.Globals["get"] = DynValue.NewCallback((ctx, args) => ctx.Await(source.Task));

			Task<DynValue> run = script.DoStringAsync("return get() .. '!'");
			source.SetResult("sandboxed");
			Assert.AreEqual("sandboxed!", run.Result.String);
		}

		[Test]
		public void Await_ATaskWithoutAResultGivesNoValue()
		{
			Script script = new Script();
			var source = new TaskCompletionSource<bool>();
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => ctx.Await((Task)source.Task));

			Task<DynValue> run = script.DoStringAsync("return select('#', wait())");
			source.SetResult(true);
			Assert.AreEqual(0, run.Result.Number);
		}
	}
}
