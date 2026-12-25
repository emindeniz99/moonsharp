using System;
using System.Collections.Generic;
using System.Threading;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A Script is for one thread at a time (ScriptOptions.CheckThreadAccess). A second thread that enters while
	/// the first is inside gets an InvalidOperationException, and the refusal leaves nothing behind.
	/// </summary>
	[TestFixture]
	class ThreadGuardTests
	{
		const string Code = @"
			function a(how)
				if how == 'call' then nest(function() return 1 end) end
				if how == 'resume' then coroutine.resume(coroutine.create(function() return 1 end)) end
				if how == 'wrap' then coroutine.wrap(function() return 1 end)() end
				block()
				return 'a done'
			end
			function b() return 'b ran' end";

		// Runs a(how) on another thread up to block(), then calls enter on this one.
		static void WhileAnotherThreadIsInside(string how, bool inACoroutine, Action<Script> enter)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			ManualResetEvent inside = new ManualResetEvent(false), release = new ManualResetEvent(false);
			Exception failure = null;
			DynValue result = null;

			script.Globals["block"] = (Action)(() => { inside.Set(); release.WaitOne(); });
			script.Globals["nest"] = (Func<DynValue, DynValue>)(f => script.Call(f));
			script.DoString(Code);

			Thread thread = new Thread(() =>
			{
				try
				{
					DynValue a = script.Globals.Get("a"), arg = DynValue.NewString(how);
					result = inACoroutine ? script.CreateCoroutine(a).Coroutine.Resume(arg) : script.Call(a, arg);
				}
				catch (Exception ex)
				{
					failure = ex;
					inside.Set();
				}
			});

			thread.Start();
			inside.WaitOne();

			try
			{
				enter(script);
			}
			finally
			{
				release.Set();
				thread.Join();
			}

			Assert.IsNull(failure, how);
			Assert.AreEqual("a done", result.String, how);
			// The first thread is out: the script is free for this one.
			Assert.AreEqual("b ran", script.Call(script.Globals.Get("b")).String, how);
		}

		[Test]
		public void ThreadGuard_ASecondThreadIsRefused()
		{
			foreach (bool inACoroutine in new[] { false, true })
			{
				foreach (string how in new[] { "plain", "call", "resume", "wrap" })
				{
					WhileAnotherThreadIsInside(how, inACoroutine, script =>
					{
						string where = how + (inACoroutine ? " in a coroutine" : "");
						DynValue b = script.Globals.Get("b");

						Assert.Throws<InvalidOperationException>(() => script.Call(b), where);
						Assert.Throws<InvalidOperationException>(() => b.Function.Call<string>(), "typed call, " + where);
						Assert.Throws<InvalidOperationException>(() => script.CreateCoroutine(b).Coroutine.Resume(), "resume, " + where);
					});
				}
			}
		}

		// Threads that enter at the same moment: one gets in and has its own result, the others are refused, and
		// afterwards the script is free. The check once read and wrote the owner in separate steps: two threads ran
		// on one stack, and the lost count kept every later thread out for good.
		[Test]
		public void ThreadGuard_ThreadsThatEnterAtOnce()
		{
			Script script = new Script(CoreModules.None);
			DynValue f = script.DoString("return function(a) return a + 1 end");
			int entered = 0;
			Exception failure = null;
			System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();

			// By time: a machine with one core takes longer to get two threads into the same moment.
			ThreadStart work = () =>
			{
				for (int i = 0; failure == null && time.ElapsedMilliseconds < 1500; i++)
				{
					try
					{
						double result = script.Call(f, DynValue.NewNumber(i)).Number;
						Interlocked.Increment(ref entered);

						if (result != i + 1)
							failure = new Exception("f(" + i + ") gave " + result);
					}
					catch (InvalidOperationException)
					{
						// refused
					}
					catch (Exception ex)
					{
						failure = ex;
					}
				}
			};

			Thread first = new Thread(work), second = new Thread(work);
			first.Start();
			second.Start();
			first.Join();
			second.Join();

			Assert.IsNull(failure, failure != null ? failure.ToString() : "");
			Assert.Greater(entered, 0);
			Assert.AreEqual(1.0, script.DoString("return 1").Number);
		}

		[Test]
		public void ThreadGuard_ARefusedEntryLeavesNoLevelBehind()
		{
			// More refusals than C# may nest into the VM (200 levels).
			WhileAnotherThreadIsInside("plain", false, script =>
			{
				DynValue b = script.Globals.Get("b");

				for (int i = 0; i < 250; i++)
				{
					Assert.Throws<InvalidOperationException>(() => script.Call(b));
					Assert.Throws<InvalidOperationException>(() => b.Function.Call<string>());
					Assert.Throws<InvalidOperationException>(() => script.CreateCoroutine(b).Coroutine.Resume());
				}

				Assert.AreEqual("fine", new Script(CoreModules.Preset_Complete).DoString("return 'fine'").String);
			});
		}

		// A load changes the code and the sources of the Script, which the thread inside reads.
		[Test]
		public void ThreadGuard_ASecondThreadCannotLoadCode()
		{
			byte[] dump;

			using (var stream = new System.IO.MemoryStream())
			{
				Script other = new Script();
				other.Dump(other.LoadString("return 7"), stream);
				dump = stream.ToArray();
			}

			foreach (bool inACoroutine in new[] { false, true })
			{
				WhileAnotherThreadIsInside("plain", inACoroutine, script =>
				{
					int sources = script.SourceCodeCount;

					var loads = new Action[]
					{
						() => script.LoadString("return 1"),
						() => script.DoString("return 1"),
						() => script.LoadFunction("function() return 1 end"),
						() => script.LoadStream(new System.IO.MemoryStream(System.Text.Encoding.ASCII.GetBytes("return 1"))),
						() => script.LoadStream(new System.IO.MemoryStream(dump)),
					};

					foreach (Action load in loads)
					{
						var e = Assert.Throws<InvalidOperationException>(() => load());
						StringAssert.Contains("two different threads", e.Message);
					}

					Assert.AreEqual(sources, script.SourceCodeCount);
				});
			}
		}

		// Loads at the same moment: one gets in, the others are refused, and what was loaded is whole.
		[Test]
		public void ThreadGuard_ThreadsThatLoadAtOnce()
		{
			byte[] dump;

			using (var stream = new System.IO.MemoryStream())
			{
				Script other = new Script();
				other.Dump(other.LoadString("return 7"), stream);
				dump = stream.ToArray();
			}

			Script script = new Script();
			int loaded = 0, refused = 0;
			Exception failure = null;
			System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
			var threads = new Thread[3];

			for (int k = 0; k < threads.Length; k++)
			{
				int kind = k;

				threads[k] = new Thread(() =>
				{
					for (int i = 0; failure == null && time.ElapsedMilliseconds < 1000; i++)
					{
						try
						{
							if (kind == 0)
								script.LoadString("local t = { x" + i + " = 1 } return function(a) return a + t.x" + i + " end");
							else if (kind == 1)
								script.LoadStream(new System.IO.MemoryStream(dump));
							else
								script.CreateDynamicExpression("x" + i + " + 1");

							Interlocked.Increment(ref loaded);
						}
						catch (InvalidOperationException ex) when (ex.Message.Contains("two different threads"))
						{
							Interlocked.Increment(ref refused);
						}
						catch (Exception ex)
						{
							failure = ex;
						}
					}
				});
			}

			foreach (Thread thread in threads)
				thread.Start();

			foreach (Thread thread in threads)
				thread.Join();

			Assert.IsNull(failure, failure != null ? failure.ToString() : "");
			Assert.Greater(loaded, 0);
			Assert.AreEqual(1, script.DoString("return 1").Number, "the script is free again");
		}

		// Stops a load at its end, where the debugger hears of the source.
		class BlockingDebugger : IDebugger
		{
			public readonly ManualResetEvent Inside = new ManualResetEvent(false), Release = new ManualResetEvent(false);
			public bool Armed;

			public void SetSourceCode(SourceCode sourceCode)
			{
				if (Armed)
				{
					Armed = false;
					Inside.Set();
					Release.WaitOne();
				}
			}

			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public DebuggerAction GetAction(int ip, SourceRef sourceref) { return new DebuggerAction { Action = DebuggerAction.ActionType.Run }; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
		}

		// A load is stopped on its way: no luck is needed. One that fails opens the script again.
		[Test]
		public void ThreadGuard_ACallDuringALoadIsRefused()
		{
			Script script = new Script();
			DynValue f = script.LoadString("return 3");
			var debugger = new BlockingDebugger();
			Exception inLoad = null;
			var thread = new Thread(() =>
			{
				try { script.LoadString("return 1"); }
				catch (Exception ex) { inLoad = ex; }
			});

			script.AttachDebugger(debugger);
			debugger.Armed = true;
			thread.Start();
			debugger.Inside.WaitOne();

			try
			{
				Assert.Throws<InvalidOperationException>(() => script.Call(f));
				Assert.Throws<InvalidOperationException>(() => script.LoadString("return 2"));
				Assert.Throws<InvalidOperationException>(() => script.CreateDynamicExpression("1"));
			}
			finally
			{
				debugger.Release.Set();
				thread.Join();
			}

			Assert.IsNull(inLoad);
			Assert.AreEqual(3, script.Call(f).Number);
			Assert.Throws<SyntaxErrorException>(() => script.LoadString("return ="));
			Assert.Throws<SyntaxErrorException>(() => script.CreateDynamicExpression("="));

			thread = new Thread(() => script.Call(f));
			thread.Start();
			thread.Join();
			Assert.AreEqual(3, script.Call(f).Number);
		}

		[Test]
		public void ThreadGuard_ALoadIsFreeWhileNoCallRuns()
		{
			Script script = new Script();
			DynValue f = script.LoadString("return 1");
			DynValue g = null;
			Exception failure = null;

			Thread thread = new Thread(() =>
			{
				try { g = script.LoadString("return 2"); }
				catch (Exception ex) { failure = ex; }
			});

			thread.Start();
			thread.Join();

			Assert.IsNull(failure);
			Assert.AreEqual(3, script.Call(f).Number + script.Call(g).Number);

			// Inside a call, on the call's thread: a callback that loads, and load itself.
			script.Globals["compile"] = (Func<string, DynValue>)(code => script.LoadString(code));
			Assert.AreEqual(9, script.DoString("return compile('return 4')() + load('return 5')()").Number);

			// Without the check, as before.
			script.Options.CheckThreadAccess = false;
			Assert.AreEqual(6, script.DoString("return compile('return 6')()").Number);
		}
	}
}
