using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	static class FirstErrorExtensions
	{
		public static int ExtendedFirstError(this FirstErrorTests.Host host) { return 1; }
	}

	/// <summary>The errors a new user of the library meets first say what to do about them.</summary>
	[TestFixture]
	public class FirstErrorTests
	{
		class NotRegistered { }

		[MoonSharpUserData]
		class MarkedOnly { }

		internal class Host
		{
			string Secret() { return "s"; }
			public string Open() { return Secret(); }
			public int OneNumber(int n) { return n * 2; }
			public int Pick(int n) { return n; }
			public int Pick(string s) { return s.Length; }
			internal readonly TaskCompletionSource<bool> Work = new TaskCompletionSource<bool>();
			public Task Wait() { return Work.Task; }
			public Task Pending { get { return Task.Delay(1); } }
		}

		static Script NewScript()
		{
			UserData.RegisterType<Host>();
			Script s = new Script();
			s.Globals["host"] = new Host();
			return s;
		}

		static string MessageOf(Action code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => code()).Message;
		}

		[Test]
		public void FirstError_UnregisteredTypeNamesTheTypeAndTheCall()
		{
			string expected = "cannot convert clr type " + typeof(NotRegistered) + ": it is not registered, call UserData.RegisterType for it first";
			Script s = new Script();

			Assert.AreEqual(expected, MessageOf(() => s.Globals["x"] = new NotRegistered()));
			Assert.AreEqual(expected, MessageOf(() => s.Globals["X"] = typeof(NotRegistered)));
		}

		// The type of a game that forgot the call: MoonSharp.Generated is what the source generator writes.
		[Test]
		public void FirstError_AMarkedTypeNamesTheCallThatRegistersAll()
		{
			string expected = "cannot convert clr type " + typeof(MarkedOnly) + ": it has [MoonSharpUserData] but is not registered, "
				+ "call MoonSharp.Generated.GeneratedUserData.RegisterAll() once at the start, or UserData.RegisterType for it";
			Script s = new Script();

			Assert.AreEqual(expected, MessageOf(() => s.Globals["x"] = new MarkedOnly()));
			Assert.AreEqual(expected, MessageOf(() => s.Globals["X"] = typeof(MarkedOnly)));
		}

		// Half of an odd number, for an int of C#: it works for every even one.
		[Test]
		public void FirstError_AFractionForAnIntNamesTheNumberAndTheWayOut()
		{
			UserData.RegisterType<Host>();
			Script s = new Script(LuaVersion.Lua55);
			s.Globals["host"] = new Host();

			s.DoString("host:OneNumber(4 / 2)");
			StringAssert.EndsWith("(number 2.5 has no integer representation: use // or math.floor)", MessageOf(() => s.DoString("host:OneNumber(5 / 2)")));
			s.DoString("host:OneNumber(5 // 2)");
		}

		[Test]
		public void FirstError_PrivateMember()
		{
			StringAssert.EndsWith(": it has no public member of that name", MessageOf(() => NewScript().DoString("host:Secret()")));
		}

		[Test]
		public void FirstError_MissingArgument()
		{
			Assert.AreEqual("bad argument #1 'n' to 'OneNumber' (int expected, got no value)",
				MessageOf(() => NewScript().DoString("host:OneNumber()")));
			Assert.AreEqual("function call doesn't match any overload of Pick", MessageOf(() => NewScript().DoString("host:Pick({})")));
		}

		// The parameter, its type as C# writes it, and what the script gave: in each kind of binding the same.
		[Test]
		public void FirstError_AnArgumentOfAnotherKind()
		{
			Script s = NewScript();

			Assert.AreEqual("bad argument #1 'n' to 'OneNumber' (int expected, got string)", MessageOf(() => s.DoString("host:OneNumber('strong')")));
			Assert.AreEqual("bad argument #1 'n' to 'OneNumber' (int expected, got table)", MessageOf(() => s.DoString("host:OneNumber({})")));
			Assert.AreEqual("bad argument #1 'n' to 'OneNumber' (int expected, got Host)", MessageOf(() => s.DoString("host:OneNumber(host)")));

			// A number that does not fit says what is wrong with the number.
			StringAssert.Contains(s.Options.LanguageVersion == LuaVersion.Lua55 ? "out of range" : "cannot convert a number to a clr type System.Int32", MessageOf(() => s.DoString("host:OneNumber(1099511627776)")));
		}

		// Whatever calls the method: the script, pcall, C# and a C# function that is called by another one.
		[Test]
		public void FirstError_AnArgumentNamesTheMethod()
		{
			const string expected = "bad argument #1 'n' to 'OneNumber' (int expected, got string)";
			Script s = NewScript();
			DynValue method = s.DoString("return host.OneNumber");
			s.Globals["outer"] = DynValue.NewCallback((c, a) => c.Call(a[0], a[1]), "outer");
			s.Globals["outer2"] = DynValue.NewCallback((c, a) => s.Call(a[0], a[1]), "outer2");
			s.Globals["lambda"] = (Action<int>)(n => { });

			foreach (bool registers in new[] { true, false })
			{
				s.Options.RegisterVm = registers;
				StringAssert.EndsWith(expected, s.DoString("return select(2, pcall(function() host:OneNumber('x') end))").String);
				StringAssert.EndsWith(expected, s.DoString("return select(2, pcall(host.OneNumber, 'x'))").String);
				Assert.AreEqual(expected, MessageOf(() => s.DoString("outer(host.OneNumber, 'x')")));
				Assert.AreEqual(expected, MessageOf(() => s.DoString("outer2(host.OneNumber, 'x')")));
				// The compiler's name of a lambda says nothing.
				Assert.AreEqual("bad argument #1 'n' (int expected, got string)", MessageOf(() => s.DoString("lambda('x')")));
			}

			Assert.AreEqual(expected, MessageOf(() => s.Call(method, "x")));
		}

		internal class Shop
		{
			public void Sell(int item, int price) { }
			public static void Close(int day, int hour) { }
		}

		// However the call is made, with a frame for the function or without, the text is one.
		[Test]
		public void FirstError_EachWayToCallNamesTheMethodInTheSameWay()
		{
			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.Preoptimized })
			{
				UserData.UnregisterType<Shop>();
				UserData.RegisterType<Shop>(mode);

				foreach (bool registers in new[] { true, false })
				{
					Script s = new Script();
					s.Options.RegisterVm = registers;
					s.Globals["shop"] = new Shop();
					s.Globals["Shop"] = typeof(Shop);

					foreach (string name in new[] { "Sell", "Close" })
					{
						string f = name == "Sell" ? "shop.Sell" : "Shop.Close";
						string method = name == "Sell" ? "shop:Sell" : "Shop.Close";

						foreach (string call in new[]
						{
							"f(1, 'x')", "local r = f(1, 'x')", "return f(1, 'x')", method + "(1, 'x')", "return " + method + "(1, 'x')", "for i = 1, 3 do " + method + "(1, i == 3 and 'x' or i) end",
							"check(pcall(f, 1, 'x'))", "check(xpcall(f, function(m) return m end, 1, 'x'))", "check(pcall(function() f(1, 'x') end))",
							"check(coroutine.resume(coroutine.create(f), 1, 'x'))", "check(coroutine.resume(coroutine.create(function() " + method + "(1, 'x') end)))",
							"coroutine.wrap(function() coroutine.yield() f(1, 'x') end)()", "local t = setmetatable({}, { __index = function() return f(1, 'x') end }) return t.a",
							"(('a'):gsub('a', function() f(1, 'x') end))", "table.sort({ 1, 2 }, function() f(1, 'x') end)",
						})
						{
							string code = "local f = " + f + " local function check(ok, m) assert(not ok) error(m, 0) end " + (call[0] == '(' ? "local r = " + call : call);

							if (call.StartsWith("coroutine.wrap"))
								code = code.Replace(" end)()", " end) local w = 1").Replace("coroutine.wrap(", "local go = coroutine.wrap(") + " go() go()";

							StringAssert.EndsWith("bad argument #2 '" + (name == "Sell" ? "price" : "hour") + "' to '" + name + "' (int expected, got string)",
								Assert.Throws<ScriptRuntimeException>(() => s.DoString(code), code).DecoratedMessage, mode + ", register code " + registers + ": " + code);
						}
					}
				}
			}
		}

		[Test]
		public void FirstError_CallOfAFunctionThatTheScriptDoesNotDefine()
		{
			Script s = new Script();

			StringAssert.StartsWith("a nil value is not a function and has no __call metamethod: does the script define the function that you call, and did the script load?",
				Assert.Throws<ArgumentException>(() => s.Call(s.Globals["on_hit"], 5)).Message);
		}

		// The first call after an extension type is registered looks at the overloads again.
		[Test]
		public void FirstError_MissingArgumentAfterAnExtensionType()
		{
			Script s = NewScript();
			s.DoString("host:OneNumber(1)");
			UserData.RegisterExtensionType(typeof(FirstErrorExtensions));

			Assert.AreEqual("bad argument #1 'n' to 'OneNumber' (int expected, got no value)",
				MessageOf(() => s.DoString("host:OneNumber()")));
		}

		[Test]
		public void FirstError_AsyncFunction()
		{
			// in a plain call; with DoStringAsync the script waits (AwaitTests)
			Assert.AreEqual("attempt to wait for a task in a call that cannot wait (use CallAsync or a coroutine)",
				MessageOf(() => NewScript().DoString("host:Wait()")));

			Script s = NewScript();
			Task<DynValue> run = s.DoStringAsync("host:Wait() return 1");
			Assert.IsFalse(run.IsCompleted);
			((Host)s.Globals["host"]).Work.SetResult(true);
			Assert.IsTrue(run.Wait(10000));

			// a task that no method returned
			StringAssert.StartsWith("cannot convert clr type System.Threading.Tasks.Task: a script waits for a task that a method returns",
				MessageOf(() => NewScript().DoString("return host.Pending")));
		}

		[Test]
		public void FirstError_RequireWithoutPaths()
		{
			Script s = new Script();
			s.Options.ScriptLoader = new FileSystemScriptLoader();

			StringAssert.Contains("\n\tno path to search: set ModulePaths of the script loader", MessageOf(() => s.DoString("require 'util'")));
		}

		[Test]
		public void FirstError_CallOfACoroutine()
		{
			Script s = new Script();
			DynValue co = s.DoString("return coroutine.create(function() end)");

			StringAssert.StartsWith("a thread value is not a function and has no __call metamethod, call Coroutine.Resume",
				Assert.Throws<ArgumentException>(() => s.Call(co)).Message);
		}

		[Test]
		public void FirstError_SecondThread()
		{
			Script s = new Script();
			Exception error = null;
			s.Globals["enter"] = (Action)(() =>
			{
				Thread t = new Thread(() => { try { s.DoString("return 1"); } catch (Exception e) { error = e; } });
				t.Start();
				t.Join();
			});

			s.DoString("enter()");
			Assert.IsTrue(error is InvalidOperationException);
			StringAssert.EndsWith("Use one Script for each thread, or a lock", error.Message);
		}

		static Exception Caught(Script script, string code)
		{
			try
			{
				script.DoString(code, null, "main.lua");
				return null;
			}
			catch (Exception e)
			{
				return e;
			}
		}

		// The first lines of what .NET prints for an exception that nothing catches, and Unity below the message.
		static void HasTrace(string[] lines, string trace)
		{
			StringAssert.StartsWith(string.Join("\n", lines) + "\n", trace);
		}

		[Test]
		public void FirstError_StackTraceHasTheCallsOfTheScript()
		{
			Exception error = Caught(new Script(), @"local t = {}
				function t.go(n) error('no') end
				local function f(n)
					t.go(n)
				end
				table.sort({ 2, 1 }, function() f(1) end)");

			Assert.AreEqual("no", error.Message);
			HasTrace(new string[] {
				"  at error ()",
				"  at t.go () (at main.lua:2)",
				"  at f () (at main.lua:4)",
				"  at <main.lua:6> () (at main.lua:6)",
				"  at sort ()",
				"  at main chunk () (at main.lua:6)" }, error.StackTrace);
			StringAssert.Contains("Processor", error.StackTrace); // the calls of C# follow
		}

		[Lua52]
		[Test]
		public void FirstError_TextOfTheExceptionHasThePosition()
		{
			string text = Caught(new Script(), "local t\nprint(t.x)").ToString();

			StringAssert.StartsWith("MoonSharp.Interpreter.ScriptRuntimeException: main.lua:(2,5-10): attempt to index local 't' (a nil value)", text);
			Assert.AreEqual(2, text.Split(new string[] { "  at main chunk () (at main.lua:2)\n" }, StringSplitOptions.None).Length, text);
		}

		[Test]
		public void FirstError_StackTraceOfASyntaxErrorStartsAtTheError()
		{
			HasTrace(new string[] { "  at main chunk () (at main.lua:2)" }, Caught(new Script(), "local x\nlocal = 1").StackTrace);

			Script s = new Script();
			s.Globals["compile"] = (Action)(() => s.LoadString("\n\nlocal = 1", null, "util.lua"));
			HasTrace(new string[] { "  at main chunk () (at util.lua:3)" }, Caught(s, "compile()").StackTrace);
		}

		[Test]
		public void FirstError_StackTraceOfADeepRecursionIsShort()
		{
			string trace = Caught(new Script(), "local function f(n) return 1 + f(n + 1) end\nf(1)").StackTrace;

			StringAssert.Contains(" more\n", trace);
			StringAssert.Contains("  at main chunk () (at main.lua:2)\n", trace);
			Assert.IsTrue(trace.Length < 20000, trace.Length.ToString());
		}

		// The list had an item for each of the 131,072 calls: 10 to 20 MB for as long as the host kept the exception.
		[Test]
		public void FirstError_AnEndlessRecursionKeepsTwoHundredCalls()
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = new Script();
				s.Options.RegisterVm = registers;
				s.Globals["clr"] = (Action)(() => { throw new InvalidOperationException("of the game"); });
				var ex = (InterpreterException)Caught(s, "local function f(n) return f(n + 1) + 1 end\nf(1)");

				StringAssert.EndsWith("stack overflow", ex.Message);
				Assert.AreEqual(201, ex.CallStack.Count);
				StringAssert.StartsWith("... ", ex.CallStack[100].Name);
				Assert.IsNull(ex.CallStack[100].Location);
				Assert.AreEqual(1, ex.CallStack[99].Location.FromLine);
				Assert.AreEqual(1, ex.CallStack[101].Location.FromLine);
				Assert.AreEqual(2, ex.CallStack[200].Location.FromLine);

				Assert.AreEqual(201, ex.ScriptStack.Count);
				ScriptStackFrame gap = ex.ScriptStack[100];
				Assert.Greater(gap.Omitted, 10000);
				Assert.AreEqual(ex.CallStack[100].Name, gap.ToString());
				Assert.AreEqual(gap.Omitted, ex.CallStack[200].FrameIndex + 1 - 200);
				Assert.AreEqual(0, ex.ScriptStack[99].Omitted);
				Assert.AreEqual(2, ex.ScriptStack[200].Line);
				StringAssert.Contains("  ... " + (gap.Omitted + 100) + " more\n", ex.StackTrace);

				// The outermost ones are on a line of their own: the first after the gap too.
				ex = (InterpreterException)Caught(s, "local function f(n) if n == 0 then local t; t.x = 1 end\nif n < 200 then return f(n - 1) + 1 end\nreturn f(n - 1) + 1 end\nf(400)");
				Assert.AreEqual(2, ex.CallStack[99].Location.FromLine);
				Assert.AreEqual(3, ex.CallStack[101].Location.FromLine);

				// 200 calls are all there, one more is not.
				foreach (int calls in new[] { 200, 201 })
				{
					ex = (InterpreterException)Caught(s, "local function f(n) if n == 0 then local t; t.x = 1 end return f(n - 1) + 1 end\nf(" + (calls - 2) + ")");
					Assert.AreEqual(calls, ex.ScriptStack.Sum(f => Math.Max(f.Omitted, 1)));
					Assert.AreEqual(calls == 200 ? 0 : 1, ex.ScriptStack.Sum(f => f.Omitted));
				}

				var clr = Assert.Throws<InvalidOperationException>(() => s.DoString("local function f(n) if n == 0 then clr() end return f(n - 1) + 1 end f(1000)"));
				Assert.AreEqual(201, ((IReadOnlyList<ScriptStackFrame>)clr.Data[InterpreterException.ScriptStackKey]).Count);
			}
		}

		// Every error made the name of each function on the stack that has none of its own, also when pcall caught it.
		[Test]
		public void FirstError_TheNameOfAFunctionWithoutOneIsMadeOnce()
		{
			var s = new Script();
			s.Options.RegisterVm = true;
			DynValue f = s.DoString("return function() error('x') end");
			string[] names = new string[2];

			for (int i = 0; i < 2; i++)
				names[i] = Assert.Throws<ScriptRuntimeException>(() => s.Call(f)).CallStack.Select(c => c.Name).Single(n => n != null && n.StartsWith("<"));

			StringAssert.StartsWith("<chunk_", names[0]);
			Assert.AreSame(names[0], names[1]);
		}

		[Test]
		public void FirstError_ExceptionsOfEndlessRecursionsAreSmall()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Script s = new Script();
			DynValue f = s.DoString("local function f(n) return f(n + 1) + 1 end return function() f(1) end");
			Assert.Throws<ScriptRuntimeException>(() => s.Call(f));
			var kept = new List<Exception>();
			long before = GC.GetTotalMemory(true); // not what is allocated: each recursion makes its stacks anew

			for (int i = 0; i < 5; i++)
				kept.Add(Assert.Throws<ScriptRuntimeException>(() => s.Call(f)));

			// 11 MB for each before
			Assert.Less((GC.GetTotalMemory(true) - before) / kept.Count, 200000);
			GC.KeepAlive(kept);
		}

		// The frames that a dead coroutine keeps for debug.traceback: 72 bytes for each of 131,072, which no memory limit
		// counted when they were copied.
		[Test]
		public void FirstError_ACoroutineThatDiesDeepInARecursionKeepsTwoHundredCalls()
		{
			foreach (bool registers in new[] { true, false })
			{
				var s = new Script(CoreModules.Preset_Complete);
				s.Options.RegisterVm = registers;
				DynValue r = s.DoString(@"
					local function last(n) local t
						t.x = 1 end
					local function f(n) if n == 0 then last() end
						return f(n - 1) + 1 end
					local function first(n)
						return f(n) + 1 end
					local function die(n)
						local co = coroutine.create(first)
						assert(not coroutine.resume(co, n))
						return co
					end
					local deep, short = die(5000), die(150)
					local info, names = debug.getinfo(deep, 199, 'Sln'), {}
					for i = 0, 205 do local l = debug.getinfo(deep, i, 'n') names[#names + 1] = l and (l.name or '?') or 'none' end
					return debug.traceback(deep), debug.traceback(short), deep, info.currentline, table.concat(names, ' ')");

				// The first 10 and the last 11 levels, as before: the same text for both depths.
				Assert.AreEqual(r.Tuple[1].String, r.Tuple[0].String);
				StringAssert.Contains("\n\t...", r.Tuple[0].String);
				Assert.AreEqual(7, r.Tuple[3].Number, "first is the outermost call");
				StringAssert.StartsWith("last f f f", r.Tuple[4].String);
				StringAssert.EndsWith("f f f ? none none none none none none", r.Tuple[4].String);

				WatchItem[] calls = r.Tuple[2].Coroutine.GetStackTrace(0);
				Assert.AreEqual(201, calls.Length);
				Assert.AreEqual("... 4803 more", calls[100].Name);
				Assert.AreEqual(3, calls[0].Location.FromLine);
				Assert.AreEqual(4, calls[1].Location.FromLine);

				for (int i = 2; i < 200; i++)
					Assert.AreEqual(i == 100 ? 0 : 5, i == 100 ? 0 : calls[i].Location.FromLine, i.ToString());

				Assert.AreEqual(7, calls[200].Location.FromLine);
			}
		}

		[Test]
		public void FirstError_ExceptionThatWasNotThrownHasNoStackTrace()
		{
			var error = new ScriptRuntimeException("never thrown");

			Assert.IsNull(error.StackTrace);
			Assert.AreEqual("MoonSharp.Interpreter.ScriptRuntimeException: never thrown", error.ToString());
		}

		// The exception of a C# function reaches the host as it is, with the calls of the script in its Data.
		[Test]
		public void FirstError_ExceptionOfTheHostKnowsTheScript()
		{
			var thrown = new InvalidOperationException("db down");
			Script s = new Script();
			s.Globals["query"] = DynValue.NewCallback((context, args) => { throw thrown; }, "query");

			Exception caught = Caught(s, "local function load_all()\n  query()\nend\ntable.sort({ 2, 1 }, function() load_all() end)");

			Assert.IsTrue(ReferenceEquals(thrown, caught));
			Assert.AreEqual("  at query ()\n  at load_all () (at main.lua:2)\n  at <main.lua:4> () (at main.lua:4)\n  at sort ()\n  at main chunk () (at main.lua:4)\n",
				caught.Data[InterpreterException.ScriptStackTraceKey]);
		}
	}
}
