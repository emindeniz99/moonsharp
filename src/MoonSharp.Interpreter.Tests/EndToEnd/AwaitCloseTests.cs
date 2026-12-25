using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Lua 5.5's variables to be closed ('local x &lt;close&gt;', the fourth value of a generic for) in a script
	/// that waits for C# work (docs/await.md).
	/// </summary>
	[TestFixture]
	public class AwaitCloseTests
	{
		sealed class Host
		{
			public readonly Script Script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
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
				Script.Globals["log"] = DynValue.NewCallback((ctx, args) =>
				{
					Log.Add(args[0].ToPrintString());
					return DynValue.Void;
				});

				// closer(name): a value whose __close is a Lua function, which logs its name and the error.
				// handle(name): one whose __close is a C# function, as a file or a lock of the host has.
				Table meta = new Table(Script);
				meta["__close"] = DynValue.NewCallback((ctx, args) =>
				{
					Log.Add("C# closes " + args[0].Table.Get("name").String + (args.Count > 1 && !args[1].IsNil() ? ": " + args[1].ToPrintString() : ""));
					return DynValue.Void;
				});
				Script.Globals["handle"] = DynValue.NewCallback((ctx, args) =>
				{
					Table t = new Table(Script);
					t["name"] = args[0];
					t.MetaTable = meta;
					return DynValue.NewTable(t);
				});
				Script.DoString(@"
					function closer(name)
						return setmetatable({}, { __close = function(_, e) log('closes ' .. name .. (e and ': ' .. tostring(e) or '')) end })
					end");
			}

			public string Logged { get { return string.Join(", ", Log); } }
		}

		// The check of a dump holds every way out of a function to closing what waits; a script that waits for
		// C# in between is no other code.
		[Test]
		public void AwaitClose_ADumpOfTheScriptDoesWhatItsSourceDoes()
		{
			const string code = @"
				local function work(k) local a <close> = closer('a' .. k) local v = get(k) return v .. '!' end
				local r = work('x')
				for i = 1, 2 do local b <close> = handle('b' .. i) r = r .. get('k' .. i) end
				return r";

			var outcomes = new List<string>();

			foreach (bool dumped in new[] { false, true })
			{
				Host host = new Host();
				DynValue f = host.Script.LoadString(code);

				if (dumped)
				{
					var dump = new System.IO.MemoryStream();
					host.Script.Dump(f, dump);
					dump.Position = 0;
					f = host.Script.LoadStream(dump);
				}

				Task<DynValue> run = host.Script.CallAsync(f);

				foreach (string key in new[] { "x", "k1", "k2" })
				{
					Assert.IsFalse(run.IsCompleted, key);
					host.Pending[key].SetResult(key);
				}

				Assert.IsTrue(run.IsCompleted);
				outcomes.Add(run.Result.String + " | " + host.Logged);
			}

			Assert.AreEqual("x!k1k2 | closes ax, C# closes b1, C# closes b2", outcomes[0]);
			Assert.AreEqual(outcomes[0], outcomes[1]);
		}

		[Test]
		public void AwaitClose_AVariableIsClosedAfterTheWaitWhenItsScopeEnds()
		{
			Host host = new Host();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				do
					local a <close> = closer('a')
					local b <close> = handle('b')
					log('before')
					log(get('x'))
					log('after')
				end
				log('outside')
				return 'end'");

			Assert.AreEqual("before", host.Logged, "nothing is closed while the script waits");
			host.Pending["x"].SetResult("result");
			Assert.AreEqual("before, result, after, C# closes b, closes a, outside", host.Logged);
			Assert.AreEqual("end", run.Result.String);
		}

		[Test]
		public void AwaitClose_AWaitInAFunctionThatReturns()
		{
			Host host = new Host();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local function load(name)
					local file <close> = closer(name)
					return get(name) .. '!'
				end
				return load('x') .. load('y')");

			host.Pending["x"].SetResult("X");
			Assert.AreEqual("closes x", host.Logged);
			host.Pending["y"].SetResult("Y");
			Assert.AreEqual("closes x, closes y", host.Logged);
			Assert.AreEqual("X!Y!", run.Result.String);
		}

		[Test]
		public void AwaitClose_AnErrorOfTheTaskClosesWhatWaits()
		{
			Host host = new Host();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local ok, message = pcall(function()
					local a <close> = closer('a')
					local b <close> = handle('b')
					get('x')
					log('not reached')
				end)
				log('caught ' .. tostring(message))
				local c <close> = closer('c')
				get('y')");

			host.Pending["x"].SetException(new InvalidOperationException("broken"));
			Assert.AreEqual(3, host.Log.Count, host.Logged);
			StringAssert.StartsWith("C# closes b: ", host.Log[0]);
			StringAssert.EndsWith("broken", host.Log[0]);
			StringAssert.StartsWith("closes a: ", host.Log[1]);
			StringAssert.EndsWith("broken", host.Log[1]);
			StringAssert.StartsWith("caught ", host.Log[2]);

			// and an error that nothing catches: closed, then the task of the call fails
			host.Pending["y"].SetException(new InvalidOperationException("again"));
			Assert.IsTrue(run.IsFaulted);
			StringAssert.StartsWith("closes c: ", host.Log[3]);
			StringAssert.Contains("again", run.Exception.InnerException.Message);
		}

		[Test]
		public void AwaitClose_ACloseHandlerCannotWait()
		{
			Host host = new Host();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local ok, message = pcall(function()
					local a <close> = setmetatable({}, { __close = function() get('never') end })
				end)
				return tostring(message)");

			Assert.IsTrue(run.IsCompleted, "nothing waits");
			StringAssert.Contains("attempt to wait for a task across a CLR-call boundary", run.Result.String);
			Assert.AreEqual(2, host.Script.DoString("return 1 + 1").Number);
		}

		[Test]
		public void AwaitClose_ACancelRunsTheHostsOwnHandlersAndNoLuaCode()
		{
			Host host = new Host();
			var stop = new CancellationTokenSource();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local a <close> = closer('a')
				local b <close> = handle('b')
				local function inner()
					local c <close> = handle('c')
					local d <close> = closer('d')
					get('x')
				end
				pcall(inner)
				log('not reached')", cancellationToken: stop.Token);

			stop.Cancel();
			Assert.IsTrue(run.IsCanceled);
			Assert.AreEqual(2, host.Log.Count, host.Logged);
			StringAssert.StartsWith("C# closes c: ", host.Log[0]);
			StringAssert.StartsWith("C# closes b: ", host.Log[1]);

			host.Pending["x"].SetResult("late");
			Assert.AreEqual(2, host.Log.Count, host.Logged);
			Assert.AreEqual(2, host.Script.DoString("return 1 + 1").Number);
		}

		/// <summary>
		/// The coroutines that wait with the cancelled call end with it, the innermost first, as their variables
		/// were declared last.
		/// </summary>
		[Test]
		public void AwaitClose_ACancelClosesTheInnerCoroutinesFirst()
		{
			Host host = new Host();
			var stop = new CancellationTokenSource();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local outer <close> = handle('outer')
				coroutine.wrap(function()
					local middle <close> = handle('middle')
					local lua <close> = closer('lua')
					inner = coroutine.create(function()
						local a <close> = handle('inner')
						get('x')
						log('not reached')
					end)
					coroutine.resume(inner)
					log('not reached')
				end)()", cancellationToken: stop.Token);

			stop.Cancel();
			Assert.IsTrue(run.IsCanceled);
			Assert.AreEqual(3, host.Log.Count, host.Logged);
			StringAssert.StartsWith("C# closes inner: ", host.Log[0]);
			StringAssert.StartsWith("C# closes middle: ", host.Log[1]);
			StringAssert.StartsWith("C# closes outer: ", host.Log[2]);

			host.Pending["x"].SetResult("late");
			Assert.AreEqual(3, host.Log.Count, host.Logged);
			Assert.AreEqual("dead", host.Script.DoString("return coroutine.status(inner)").String);
		}

		[Test]
		public void AwaitClose_AbandonOfACoroutineOfTheHost()
		{
			Host host = new Host();
			Coroutine coroutine = host.Script.CreateCoroutine(host.Script.LoadString(
				"local a <close> = handle('a') local b <close> = closer('b') get('x')")).Coroutine;
			coroutine.Resume();
			coroutine.Abandon();

			Assert.AreEqual(1, host.Log.Count, host.Logged);
			StringAssert.StartsWith("C# closes a", host.Log[0]);
			Assert.AreEqual(CoroutineState.Dead, coroutine.State);

			// once
			coroutine.Abandon();
			Assert.AreEqual(1, host.Log.Count);
		}

		[Test]
		public void AwaitClose_CoroutineCloseOfACoroutineThatWaits()
		{
			Host host = new Host();
			host.Script.DoString(@"
				worker = coroutine.create(function()
					local a <close> = closer('a')
					log('got ' .. get('x'))
				end)");

			// One call resumes it and waits with it; another one closes it meanwhile.
			Task<DynValue> first = host.Script.DoStringAsync("return coroutine.resume(worker)");
			Assert.IsFalse(first.IsCompleted);

			DynValue closed = host.Script.DoString("return coroutine.close(worker), coroutine.status(worker)");
			Assert.IsTrue(closed.Tuple[0].Boolean);
			Assert.AreEqual("dead", closed.Tuple[1].String);
			Assert.AreEqual("closes a", host.Logged);
			Assert.IsNull(host.Script.Globals.Get("worker").Coroutine.Awaited, "a dead coroutine waits for nothing");

			// The work ends: the first call gets what resume gives for a dead coroutine, and nothing of it runs.
			host.Pending["x"].SetResult("late");
			Assert.IsTrue(first.IsCompleted);
			Assert.IsFalse(first.Result.Tuple[0].Boolean);
			StringAssert.Contains("cannot resume dead coroutine", first.Result.Tuple[1].String);
			Assert.AreEqual("closes a", host.Logged);
		}

		[Test]
		public void AwaitClose_AWrappedCoroutineInAForLoopWithAClosingValue()
		{
			Host host = new Host();
			Task<DynValue> run = host.Script.DoStringAsync(@"
				local function pages()
					return coroutine.wrap(function()
						local inside <close> = closer('inside')
						for i = 1, 3 do coroutine.yield(get('page' .. i)) end
					end), nil, nil, closer('loop')
				end

				local all = {}
				for page in pages() do
					all[#all + 1] = page
					if #all == 2 then break end
				end
				log('after the loop')
				return table.concat(all, ' ')");

			host.Pending["page1"].SetResult("one");
			Assert.AreEqual("", host.Logged);
			host.Pending["page2"].SetResult("two");
			Assert.AreEqual("closes loop, after the loop", host.Logged);
			Assert.AreEqual("one two", run.Result.String);

			// to its end
			host.Log.Clear();
			run = host.Script.DoStringAsync(@"
				local n = 0
				for page in coroutine.wrap(function()
					local inside <close> = closer('inside')
					for i = 1, 2 do coroutine.yield(get('p' .. i)) end
				end), nil, nil, handle('loop') do n = n + 1 end
				return n");
			host.Pending["p1"].SetResult("1");
			host.Pending["p2"].SetResult("2");
			Assert.AreEqual("closes inside, C# closes loop", host.Logged);
			Assert.AreEqual(2, run.Result.Number);
		}
	}
}
