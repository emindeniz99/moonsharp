using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A script that waits for C# work, where it is easy to get wrong: work that answers too early, too often or
	/// never, a wait together with the other forced yield, what is left of a call that was stopped.
	/// </summary>
	[TestFixture]
	public class AwaitEdgeTests
	{
		// Work whose OnCompleted does what the test says with the action.
		sealed class Work : ScriptAwaitable
		{
			public bool Done;
			public int Results;
			public Action<Work, Action> Subscribe;
			public Action Continuation;

			public override bool IsCompleted { get { return Done; } }
			public override void OnCompleted(Action continuation) { Continuation = continuation; Subscribe(this, continuation); }
			public override DynValue GetResult(Script script) { Results++; return DynValue.NewNumber(7); }
		}

		static Script NewScript(Work work, List<string> log = null)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => { work.Done = false; return ctx.Await(work); });
			script.Globals["log"] = DynValue.NewCallback((ctx, args) => { log.Add(args[0].ToPrintString()); return DynValue.Void; });
			return script;
		}

		[Test]
		public void AwaitEdge_WorkThatAnswersInsideOnCompleted()
		{
			Work work = new Work { Subscribe = (w, action) => { w.Done = true; action(); } };
			Task<DynValue> run = NewScript(work).DoStringAsync("local n = 0 for i = 1, 50 do n = n + wait() end return n");

			Assert.IsTrue(run.IsCompleted);
			Assert.AreEqual(350, run.Result.Number);
			Assert.AreEqual(50, work.Results, "the result of each wait is taken once");
		}

		[Test]
		public void AwaitEdge_WorkThatAnswersTwice()
		{
			var log = new List<string>();
			Work work = new Work { Subscribe = (w, action) => { } };
			Task<DynValue> run = NewScript(work, log).DoStringAsync("log(wait()) log(wait()) return 'end'");

			Action first = work.Continuation;
			work.Done = true;
			first();
			first(); // the second wait is not done: nothing may run
			Assert.AreEqual("7", string.Join(",", log));
			Assert.IsFalse(run.IsCompleted);

			work.Done = true;
			work.Continuation();
			work.Continuation();
			Assert.AreEqual("7,7", string.Join(",", log));
			Assert.AreEqual("end", run.Result.String);
			Assert.AreEqual(2, work.Results);
		}

		[Test]
		public void AwaitEdge_WorkThatAnswersOnAnotherThreadWhileItIsAskedTo()
		{
			// The answer races with the end of OnCompleted, 2000 times: the script goes on exactly once each time.
			Work work = new Work();
			work.Subscribe = (w, action) => ThreadPool.QueueUserWorkItem(_ => { w.Done = true; action(); });
			Task<DynValue> run = NewScript(work).DoStringAsync("local n = 0 for i = 1, 2000 do n = n + wait() end return n");

			Assert.IsTrue(run.Wait(TimeSpan.FromSeconds(60)), "the script came to its end");
			Assert.AreEqual(14000, run.Result.Number);
			Assert.AreEqual(2000, work.Results);
		}

		[Test]
		public void AwaitEdge_WorkThatNeverAnswersCanBeStopped()
		{
			Work work = new Work { Subscribe = (w, action) => { } };
			var stop = new CancellationTokenSource();
			Script script = NewScript(work);
			Coroutine coroutine = script.CreateCoroutine(script.LoadString("wait() return 1")).Coroutine;
			Task<DynValue> run = coroutine.ResumeAsync(stop.Token);

			Assert.IsFalse(run.IsCompleted);
			stop.Cancel();
			Assert.IsTrue(run.IsCanceled);

			// dead for good, not a second life
			Assert.AreEqual(CoroutineState.Dead, coroutine.State);
			Assert.IsNull(coroutine.Awaited);
			var error = Assert.Throws<ScriptRuntimeException>(() => coroutine.Resume());
			StringAssert.Contains("cannot resume dead coroutine", error.Message);

			work.Done = true;
			work.Continuation();
			work.Continuation();
			Assert.AreEqual(1, work.Results, "the late answer is taken once and dropped");
			Assert.AreEqual(2, script.DoString("return 1 + 1").Number);
		}

		[Test]
		public void AwaitEdge_AWrappedCoroutineThatWaitsWhereItsCallerCannot()
		{
			var log = new List<string>();
			Work work = new Work { Subscribe = (w, action) => { } };
			Script script = NewScript(work, log);

			Task<DynValue> run = script.DoStringAsync(@"
				inner = coroutine.create(function() local v = wait() log('inner ' .. v) return v end)
				local ok, message
				table.sort({ 2, 1 }, function(a, b) ok, message = coroutine.resume(inner) return a < b end)
				log(tostring(ok) .. ' ' .. tostring(message))
				log(coroutine.status(inner))
				return 'outer goes on'");

			Assert.IsTrue(run.IsCompleted, "the outer script did not wait");
			Assert.AreEqual("outer goes on", run.Result.String);

			// The error is the coroutine's own, in its line, and the sort goes on.
			StringAssert.StartsWith("false chunk_1:(2,", log[0]);
			StringAssert.Contains("attempt to wait for a task in a coroutine that was resumed in a call that cannot wait", log[0]);
			Assert.AreEqual("dead", log[1]);
			Assert.AreEqual(0, work.Results);
		}

		[Test]
		public void AwaitEdge_AWaitAndTheYieldOfAutoYieldCounter()
		{
			foreach (int counter in new[] { 1, 2, 3, 7, 50 })
			{
				Work work = new Work { Subscribe = (w, action) => { } };
				Script script = NewScript(work);
				Coroutine coroutine = script.CreateCoroutine(script.LoadString("local n = 0 for i = 1, 20 do n = n + wait() + i end return n")).Coroutine;
				coroutine.AutoYieldCounter = counter;

				DynValue result = coroutine.Resume();
				int waits = 0, steps = 0;

				while (coroutine.State == CoroutineState.ForceSuspended)
				{
					Assert.Less(steps++, 100000, "counter " + counter + ": the coroutine comes to its end");

					if (coroutine.Awaited != null)
					{
						Assert.AreSame(work, coroutine.Awaited);
						Assert.IsFalse(work.Done, "counter " + counter + ": a wait that is over is no longer named");
						work.Done = true;
						waits++;
					}

					result = coroutine.Resume();
				}

				Assert.AreEqual(20, waits, "counter " + counter);
				Assert.AreEqual(20 * 7 + 210, result.Number, "counter " + counter);
			}
		}

		[Test]
		public void AwaitEdge_ANewCallStartsItsOwnCount()
		{
			Work work = new Work { Subscribe = (w, action) => { } };
			Script script = NewScript(work);
			long seen = 0;
			script.Options.InterruptHandler = n => { seen = Math.Max(seen, n); return false; };

			const string Loop = "for i = 1, 20000 do end";
			script.DoString(Loop);
			long plain = seen;
			Assert.Greater(plain, 0);

			// a call that waits and comes to its end, one that is stopped while it waits, one that fails after a wait
			seen = 0;
			Task<DynValue> ended = script.DoStringAsync(Loop + " wait() " + Loop);
			work.Done = true;
			work.Continuation();
			Assert.IsTrue(ended.IsCompleted);
			Assert.Greater(seen, plain, "the count went on after the wait");

			var stop = new CancellationTokenSource();
			Task<DynValue> stopped = script.DoStringAsync(Loop + " wait()", cancellationToken: stop.Token);
			stop.Cancel();
			Assert.IsTrue(stopped.IsCanceled);

			Task<DynValue> failed = script.DoStringAsync(Loop + " wait() error('x')");
			work.Done = true;
			work.Continuation();
			Assert.IsTrue(failed.IsFaulted);

			seen = 0;
			script.DoString(Loop);
			Assert.AreEqual(plain, seen, "a plain call after them");

			seen = 0;
			Task<DynValue> again = script.DoStringAsync(Loop + " wait()");
			long before = seen;
			work.Done = true;
			work.Continuation();
			Assert.IsTrue(again.IsCompleted);
			Assert.AreEqual(plain, before, "a new call that waits");
		}

		/// <summary>
		/// What the continuation or the error handler of a callback's tail call returns is a value of the script. A
		/// request to wait or to yield there was handed to the script as that value, or ended the call silently.
		/// </summary>
		[Test]
		public void AwaitEdge_AContinuationOrAnErrorHandlerCannotWait()
		{
			foreach (bool waits in new[] { true, false })
			{
				Work work = new Work { Subscribe = (w, action) => { } };
				Script script = NewScript(work);
				CallbackFunction request = new CallbackFunction((ctx, args) => waits ? ctx.Await(work) : DynValue.NewYieldReq(new DynValue[0]));
				script.Globals["tail"] = DynValue.NewCallback((ctx, args) => DynValue.NewTailCallReq(
					new TailCallData { Function = args[0], Args = new DynValue[0], Continuation = request, ErrorHandler = request }));
				string expected = waits ? "attempt to wait for a task across a CLR-call boundary" : "attempt to yield across a CLR-call boundary";

				foreach (string body in new[] { "return 7", "error('x')" })
				{
					foreach (string code in new[]
					{
						"local ok, v = pcall(tail, function() BODY end) return 'got', ok, v",
						"local ok, v = pcall(function() return tail(function() BODY end) end) return 'got', ok, v",
						"local ok, v = pcall(function() local v = tail(function() BODY end) return v end) return 'got', ok, v",
					})
					{
						string chunk = code.Replace("BODY", body);
						Coroutine coroutine = script.CreateCoroutine(script.LoadString(chunk)).Coroutine;
						DynValue result = coroutine.Resume();

						Assert.AreEqual(DataType.Tuple, result.Type, chunk);
						Assert.AreEqual("got", result.Tuple[0].String, chunk);
						Assert.IsFalse(result.Tuple[1].Boolean, chunk);
						StringAssert.Contains(expected, result.Tuple[2].String, chunk);
					}
				}
			}
		}

		sealed class Failing : ScriptAwaitable
		{
			public bool Done;
			public int Results;
			public Action Continuation;

			public override bool IsCompleted { get { return Done; } }
			public override void OnCompleted(Action continuation) { Continuation = continuation; }
			public override DynValue GetResult(Script script) { Results++; throw new InvalidOperationException("too late"); }
		}

		/// <summary>
		/// Work that fails after its call was cancelled: the failure is taken, so that a task's exception is not
		/// left unobserved, and it goes to nobody.
		/// </summary>
		[Test]
		public void AwaitEdge_WorkThatFailsAfterACancel()
		{
			Failing work = new Failing();
			Script script = new Script();
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => ctx.Await(work));
			var stop = new CancellationTokenSource();
			Task<DynValue> run = script.DoStringAsync("wait()", cancellationToken: stop.Token);

			stop.Cancel();
			Assert.IsTrue(run.IsCanceled);
			Assert.AreEqual(0, work.Results);

			work.Done = true;
			work.Continuation();
			Assert.AreEqual(1, work.Results);
			Assert.IsTrue(run.IsCanceled);

			// and work that was done when the cancel came
			work = new Failing();
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => ctx.Await(work));
			stop = new CancellationTokenSource();
			run = script.DoStringAsync("wait()", cancellationToken: stop.Token);
			work.Done = true;
			stop.Cancel();
			Assert.AreEqual(1, work.Results);

			// a task: its exception has been read
			var source = new TaskCompletionSource<string>();
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) => ctx.Await(source.Task));
			stop = new CancellationTokenSource();
			run = script.DoStringAsync("wait()", cancellationToken: stop.Token);
			stop.Cancel();

			bool unobserved = false;
			EventHandler<UnobservedTaskExceptionEventArgs> seen = (sender, e) => unobserved |= e.Exception.ToString().Contains("too late for a task");
			TaskScheduler.UnobservedTaskException += seen;

			try
			{
				source.SetException(new InvalidOperationException("too late for a task"));
				script.Globals["wait"] = DynValue.Nil;
				source = null;
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				GC.WaitForPendingFinalizers();
				Assert.IsFalse(unobserved, "the exception of the task was observed");
			}
			finally
			{
				TaskScheduler.UnobservedTaskException -= seen;
			}
		}

		/// <summary>
		/// A number that a wait gives is the one that the same function gives without a wait: an integer in Lua 5.5, and
		/// never one in Lua 5.2, where the product below would wrap around.
		/// </summary>
		[Test]
		public void AwaitEdge_AnIntegerFromAWaitIsTheVersionsNumber()
		{
			Func<object>[] makes = { () => DynValue.NewNumber(4000000000L), () => DynValue.NewTuple(DynValue.NewNumber(4000000000L), DynValue.NewNumber(1L)), () => 4000000000L };
			string[] codes =
			{
				"local x = get()",
				"local ok, x = pcall(get)",
				"local x = coroutine.wrap(function() return (get()) end)()",
				"local x = coroutine.wrap(get)()",
				"local ok, x = coroutine.resume(coroutine.create(get))",
				"local x = setmetatable({}, { __index = get }).x"
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				string expected = version == LuaVersion.Lua52 ? "6.4e+28 4000000000 nil" : "-855667187417874432 4000000000 integer";

				foreach (Func<object> make in makes)
				{
					foreach (string code in codes)
					{
						Script script = new Script(CoreModules.Preset_Complete, version);
						TaskCompletionSource<DynValue> values = null;
						TaskCompletionSource<long> longs = null;
						bool wait = false;
						script.Globals["get"] = DynValue.NewCallback((ctx, args) =>
						{
							object value = make();

							if (!wait)
								return DynValue.FromObject(ctx.GetScript(), value);

							if (value is long)
							{
								longs = new TaskCompletionSource<long>();
								return ctx.Await(longs.Task);
							}

							values = new TaskCompletionSource<DynValue>();
							return ctx.Await(values.Task);
						});
						string text = code + " return tostring(x * x * x) .. ' ' .. tostring(x) .. ' ' .. tostring(math.type and math.type(x))";
						Assert.AreEqual(expected, script.DoString(text).String, version + " without a wait: " + code);

						wait = true;
						Task<DynValue> run = script.DoStringAsync(text);
						Assert.IsFalse(run.IsCompleted);

						if (longs != null)
							longs.SetResult((long)make());
						else
							values.SetResult((DynValue)make());

						Assert.AreEqual(expected, run.Result.String, version + " with a wait: " + code);
					}
				}
			}
		}

		/// <summary>
		/// The same for a host that resumes a coroutine whose body is the C# function: no Lua code takes the value.
		/// </summary>
		[Test]
		public void AwaitEdge_AnIntegerFromACSharpBodyThatWaits()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				foreach (bool wait in new[] { false, true })
				{
					foreach (bool tuple in new[] { false, true })
					{
						Script script = new Script(CoreModules.Preset_Complete, version);
						DynValue number = DynValue.NewNumber(4000000000L), value = tuple ? DynValue.NewTuple(number, number) : number;
						var source = new TaskCompletionSource<DynValue>();
						Coroutine body = script.CreateCoroutine(DynValue.NewCallback((ctx, args) => wait ? ctx.Await(source.Task) : value)).Coroutine;
						DynValue result = body.Resume();

						if (wait)
						{
							source.SetResult(value);
							result = body.Resume();
						}

						foreach (DynValue x in tuple ? result.Tuple : new[] { result })
						{
							Assert.AreEqual(4000000000d, x.Number);
							Assert.AreEqual(version == LuaVersion.Lua55, x.IsInteger, version + (wait ? " with" : " without") + " a wait");
						}
					}
				}
			}
		}

		/// <summary>
		/// The coroutines that the cancelled script resumed end with it. Taking the late result of the work resumed them,
		/// and their Lua code ran after the cancel.
		/// </summary>
		[Test]
		public void AwaitEdge_ACancelEndsTheCoroutinesInside()
		{
			foreach (bool driven in new[] { true, false })
			{
				Script script = new Script(CoreModules.Preset_Complete);
				List<string> log = new List<string>();
				int results = 0;
				bool done = false;
				Action continuation = null;
				script.Globals["log"] = (Action<string>)log.Add;
				script.Globals["wait"] = DynValue.NewCallback((ctx, args) => ctx.Await(ScriptAwaitable.Create(() => done, k => continuation = k,
					() => { results++; return DynValue.NewNumber(1); })));
				const string code = @"
					inner = coroutine.create(function() wait() log('inner') end)
					middle = coroutine.create(function() pcall(coroutine.resume, inner) log('middle') end)
					coroutine.resume(middle)
					log('outer')";

				if (driven)
				{
					var stop = new CancellationTokenSource();
					Task<DynValue> run = script.DoStringAsync(code, cancellationToken: stop.Token);
					stop.Cancel();
					Assert.IsTrue(run.IsCanceled);
					done = true;
					continuation();
					Assert.AreEqual(1, results, "the late result is taken");
				}
				else
				{
					Coroutine coroutine = script.CreateCoroutine(script.LoadString(code)).Coroutine;
					coroutine.Resume();
					coroutine.Abandon();
					done = true;
				}

				Assert.AreEqual("dead dead", script.DoString("return coroutine.status(middle) .. ' ' .. coroutine.status(inner)").String);
				Assert.AreEqual(0, log.Count, string.Join(",", log.ToArray()));
			}
		}

		/// <summary>
		/// A scheduler written in Lua that the game calls with a plain call in each frame: a coroutine of it that
		/// waits for a task fails in its own line, where its pcall catches it, and the scheduler and the other
		/// coroutines go on. The error used to come out of the scheduler's coroutine.resume, in every frame.
		/// </summary>
		[Test]
		public void AwaitEdge_ACoroutineOfAPlainCallCannotWaitAndSaysSoItself()
		{
			Script script = new Script();
			var source = new TaskCompletionSource<string>();
			script.Globals["load"] = DynValue.NewCallback((ctx, args) => ctx.Await(source.Task));
			script.DoString(@"
				local threads = {}
				function start(f) threads[#threads + 1] = coroutine.create(f) end
				function update()
					local log = {}
					for i = 1, #threads do
						if coroutine.status(threads[i]) == 'suspended' then
							local ok, value = coroutine.resume(threads[i])
							log[#log + 1] = tostring(ok) .. ' ' .. tostring(value)
						end
					end
					return table.concat(log, ', ')
				end
				start(function() coroutine.yield('first') load() return 'never' end)
				start(function() coroutine.yield('second') return select(2, pcall(load)) end)
				start(function() coroutine.yield('third') return coroutine.wrap(function() return (select(2, pcall(load))) end)() end)
				start(function() while true do coroutine.yield('goes on') end end)");

			const string text = "attempt to wait for a task in a coroutine that was resumed in a call that cannot wait (use CallAsync for that call)";
			Assert.AreEqual("true first, true second, true third, true goes on", script.Call(script.Globals["update"]).String);
			string second = script.Call(script.Globals["update"]).String;
			StringAssert.StartsWith("false chunk_1:(14,", second, "with the line of the function that waits");
			Assert.AreEqual("false " + text + ", true " + text + ", true " + text + ", true goes on",
				System.Text.RegularExpressions.Regex.Replace(second, @"chunk_1:\([0-9,-]+\): ", ""));
			Assert.AreEqual("true goes on", script.Call(script.Globals["update"]).String);

			// The same scheduler inside CallAsync: the coroutines wait, and the scheduler with them.
			script.DoString("start(function() return load() end)");
			Task<DynValue> run = script.Globals.Get("update").Function.CallAsync();
			Assert.IsFalse(run.IsCompleted);
			source.SetResult("loaded");
			Assert.AreEqual("true goes on, true loaded", run.Result.String);
		}

		[Test]
		public void AwaitEdge_AMessageHandlerOfXpcallCannotWait()
		{
			Work work = new Work { Subscribe = (w, action) => { } };
			Task<DynValue> run = NewScript(work).DoStringAsync("return xpcall(function() error('e') end, function(m) return wait() end)");

			Assert.IsTrue(run.IsCompleted, "nothing waits");
			Assert.IsFalse(run.Result.Tuple[0].Boolean);
			StringAssert.Contains("error in error handling", run.Result.Tuple[1].String);
		}

		// What a stripped player leaves of UniTask: the name, and no GetAwaiter.
		public struct UniTaskLeftover
		{
		}

		public class Stripped
		{
			public UniTaskLeftover Load() { return new UniTaskLeftover(); }
		}

		[Test]
		public void AwaitEdge_AnAwaitableWithoutGetAwaiterSaysWhatToDo()
		{
			// The Mono runner registers every type that a script meets, and a registered type is a value.
			Interop.RegistrationPolicies.IRegistrationPolicy policy = UserData.RegistrationPolicy;

			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
			{
				UserData.RegistrationPolicy = Interop.InteropRegistrationPolicy.Default;
				UserData.RegisterType<Stripped>(mode);

				try
				{
					Script script = new Script();
					script.Globals["game"] = new Stripped();

					var error = Assert.Throws<ScriptRuntimeException>(() => script.DoString("return game:Load()"));
					StringAssert.Contains("Stripped.Load returns ", error.Message);
					StringAssert.Contains("UniTaskLeftover, whose GetAwaiter was removed by code stripping: use generated bindings "
						+ "([MoonSharpUserData] with the source generator), return a Task, or keep the type in link.xml", error.Message);

					// a registered type of such a name is a value like any other
					UserData.RegisterType<UniTaskLeftover>(mode);
					Assert.AreEqual(DataType.UserData, script.DoString("return game:Load()").Type);
				}
				finally
				{
					UserData.UnregisterType<Stripped>();
					UserData.UnregisterType<UniTaskLeftover>();
					UserData.RegistrationPolicy = policy;
				}
			}
		}

		public class Item
		{
			public string Name { get; set; }
		}

		public class Tasks
		{
			public readonly TaskCompletionSource<Item> Item = new TaskCompletionSource<Item>();
			public readonly TaskCompletionSource<int> Number = new TaskCompletionSource<int>();

			public Task Null() { return null; }
			public Task<string> NullOfT() { return null; }
			public Task<Item> Later() { return Item.Task; }
			public Task<int> Fails() { return Number.Task; }
			public object AsObject() { return Number.Task; }
		}

		static void WithTasks(Action<Script, Tasks> test)
		{
			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
			{
				UserData.RegisterType<Tasks>(mode);
				UserData.RegisterType<Item>(mode);

				try
				{
					Script script = new Script();
					Tasks tasks = new Tasks();
					script.Globals["tasks"] = tasks;
					test(script, tasks);
				}
				finally
				{
					UserData.UnregisterType<Tasks>();
					UserData.UnregisterType<Item>();
				}
			}
		}

		[Test]
		public void AwaitEdge_AMethodThatReturnsNullForATask()
		{
			WithTasks((script, tasks) =>
			{
				// nil, as for any method that returns null, and no wait
				Assert.AreEqual("nil nil", script.DoString("return tostring(tasks:NullOfT()) .. ' ' .. tostring(tasks:Null())").String);
			});
		}

		[Test]
		public void AwaitEdge_AMethodDeclaredObjectGivesTheTaskItself()
		{
			WithTasks((script, tasks) =>
			{
				UserData.RegisterType<Task<int>>(InteropAccessMode.Reflection);

				try
				{
					DynValue task = script.DoString("return tasks:AsObject()");
					Assert.AreSame(tasks.Number.Task, task.UserData.Object);
				}
				finally
				{
					UserData.UnregisterType<Task<int>>();
				}
			});
		}

		[Test]
		public void AwaitEdge_ATaskOfARegisteredType()
		{
			WithTasks((script, tasks) =>
			{
				Task<DynValue> run = script.DoStringAsync("return tasks:Later().Name");
				tasks.Item.SetResult(new Item { Name = "sword" });
				Assert.AreEqual("sword", run.Result.String);
			});
		}

		[Test]
		public void AwaitEdge_TheErrorIsTheTasksOwnException()
		{
			WithTasks((script, tasks) =>
			{
				Task<DynValue> run = script.DoStringAsync("return select(2, pcall(function() return tasks:Fails() end))");
				tasks.Number.SetException(new Exception[] { new InvalidOperationException("the first"), new ArgumentException("the second") });

				StringAssert.Contains("the first", run.Result.String);
				Assert.IsFalse(run.Result.String.Contains("One or more errors"), run.Result.String);
			});

			// An error of a script that C# passes on keeps its text, with the position of the call that waited; none when
			// pcall, a C# function, made that call, as without the wait.
			Script outer = new Script();
			var source = new TaskCompletionSource<string>();
			outer.Globals["get"] = DynValue.NewCallback((ctx, args) => ctx.Await(source.Task));
			Task<DynValue> call = outer.DoStringAsync("return select(2, pcall(function() return get() end))");
			source.SetException(new ScriptRuntimeException("from below"));
			StringAssert.EndsWith(": from below", call.Result.String);
			Assert.IsFalse(call.Result.String.Contains("Exception"), call.Result.String);

			source = new TaskCompletionSource<string>();
			call = outer.DoStringAsync("return select(2, pcall(get))");
			source.SetException(new ScriptRuntimeException("from below"));
			Assert.AreEqual("from below", call.Result.String);
		}
	}
}
