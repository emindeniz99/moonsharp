using System;
using System.Threading;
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
	}
}
