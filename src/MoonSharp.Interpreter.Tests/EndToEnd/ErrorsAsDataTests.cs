using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What a tool reads of an error without its text: the kind, the position with columns, the variable, the calls.
	/// </summary>
	[TestFixture]
	public class ErrorsAsDataTests
	{
		static InterpreterException Error(Script s, string code)
		{
			return Assert.Catch<InterpreterException>(() => s.DoString(code, null, "main.lua"));
		}

		static string Position(InterpreterException ex)
		{
			return ex.ChunkName + " " + ex.Line + ":" + ex.Column + "-" + ex.EndLine + ":" + ex.EndColumn;
		}

		static string Variable(InterpreterException ex)
		{
			return (ex.VariableKind ?? "none") + " " + (ex.VariableName ?? "unknown");
		}

		static string Calls(IEnumerable<ScriptStackFrame> calls)
		{
			return string.Join("; ", calls.Select(f => (f.FunctionName ?? "main") + (f.ChunkName == null ? "" : "@" + f.ChunkName + " " + f.Line + ":" + f.Column + "-" + f.EndLine + ":" + f.EndColumn)));
		}

		// The code between the columns is the code with the error: nobody has to know whether they count from 0 or from 1.
		static void AssertCode(string marked, string code)
		{
			InterpreterException ex = Error(new Script(), code);
			Assert.AreEqual(ex.Line, ex.EndLine, code);
			Assert.AreEqual(marked, code.Split('\n')[ex.Line - 1].Substring(ex.Column - 1, ex.EndColumn - ex.Column), code);
		}

		[Test]
		public void ErrorData_ColumnsCountFromOneAndEndBehindTheCode()
		{
			AssertCode("=", "x = = 1");
			AssertCode("t.x = 1", "local t\n  t.x = 1");
			AssertCode("return t.x", "local t = nil return t.x");
			Assert.AreEqual("main.lua 1:1-1:17", Position(Error(new Script(), "return ('x').y.z")));
			Assert.AreEqual("main.lua 2:5-3:4", Position(Error(new Script(), "x = [[a\nb]] [[c\nd]] = 1")));
			Assert.AreEqual("main.lua 2:1-2:1", Position(Error(new Script(), "x = (\n"))); // the end of the file
		}

		[Test]
		public void ErrorData_LuaLocationsKeepTheColumnsThatAreKnown()
		{
			Script s = new Script();
			s.Options.UseLuaErrorLocations = true;

			Assert.AreEqual("main.lua 1:5-1:6", Position(Error(s, "x = = 1")));
			Assert.AreEqual("main.lua 2:3-2:10", Position(Error(s, "local t\n  t.x = 1")));
			Assert.AreEqual("main.lua 3:0-3:0", Position(Error(s, "local s = 'ab' return s\n .. {}\n .. 'x'"))); // an operator has a line only
		}

		[Test]
		public void ErrorData_VariableHasItsKindAndName()
		{
			foreach (string[] pair in new[]
			{
				new[] { "local t = nil return t.x", "local t" },
				new[] { "nothing()", "global nothing" },
				new[] { "local t = {} return t.a.b", "field a" },
				new[] { "local t = {} t:go()", "method go" },
				new[] { "local t local function f() return #t end f()", "upvalue t" },
				new[] { "local t = {} return t.n + 1", "field n" },
				new[] { "local t = {} return t[1].name", "field unknown" },
				new[] { "return 'a' < 1", "none unknown" },
				new[] { "error(\"attempt to index a nil value (field 'x')\")", "none unknown" },
			})
				Assert.AreEqual(pair[1], Variable(Error(new Script(), pair[0])), pair[0]);
		}

		[Test]
		public void ErrorData_Kinds()
		{
			Assert.AreEqual(ScriptErrorKind.Runtime, Error(new Script(), "error('x')").Kind);
			Assert.AreEqual(ScriptErrorKind.Runtime, Error(new Script(), "json.parse('{')").Kind);
			Assert.AreEqual(ScriptErrorKind.Syntax, Error(new Script(), "x = = 1").Kind);
			Assert.AreEqual(ScriptErrorKind.Syntax, Error(new Script(), "dynamic.eval('1 +')").Kind);

			Script limited = new Script();
			limited.MemoryLimit = 1 << 20;
			InterpreterException memory = Error(limited, "local s = 'x'\nwhile true do s = s .. s end");
			Assert.AreEqual(ScriptErrorKind.Memory, memory.Kind);
			Assert.AreEqual(2, memory.Line);

			// a script that says so has no lack of memory
			Assert.AreEqual(ScriptErrorKind.Runtime, Error(new Script(), "error('not enough memory', 0)").Kind);

			Script stopped = new Script();
			stopped.Options.InterruptHandler = instructions => true;
			InterpreterException interrupted = Error(stopped, "local n = 0\nlocal function spin()\n while true do n = n + 1 end end\nspin()");
			Assert.AreEqual(ScriptErrorKind.Interrupted, interrupted.Kind);
			Assert.AreEqual("main.lua 3", interrupted.ChunkName + " " + interrupted.Line);
			Assert.AreEqual("spin", interrupted.ScriptStack[0].FunctionName);
		}

		[Test]
		public void ErrorData_AnErrorObjectHasThePlaceWhereItWasRaised()
		{
			Assert.AreEqual("main.lua 2:7-2:19", Position(Error(new Script(), "\n error({code = 7})")));
			Assert.AreEqual(" 0:0-0:0", Position(Error(new Script(), "error('text', 0)")));
		}

		[Test]
		public void ErrorData_StackIsAList()
		{
			InterpreterException ex = Error(new Script(), "local t = {}\nfunction t.go() error('no') end\nlocal function f()\n  t.go()\nend\ntable.sort({ 2, 1 }, function() f() end)");

			Assert.AreEqual("error; t.go@main.lua 2:22-2:28; f@main.lua 4:7-4:9; <main.lua:6>@main.lua 6:34-6:36; sort; main@main.lua 6:11-6:41", Calls(ex.ScriptStack));
			Assert.AreEqual("t.go () (at main.lua:2)", ex.ScriptStack[1].ToString());
			Assert.IsTrue(ReferenceEquals(ex.ScriptStack, ex.ScriptStack));
			Assert.AreEqual(0, new ScriptRuntimeException("never thrown").ScriptStack.Count);
			Assert.AreEqual("main@main.lua 1:5-1:6", Calls(Error(new Script(), "x = = 1").ScriptStack));
		}

		// A host function can look at its exception before it throws it: there are no calls yet.
		[Test]
		public void ErrorData_StackIsReadBeforeTheErrorLeavesItsFunction()
		{
			Script s = new Script();
			s.Globals["fail"] = DynValue.NewCallback((context, args) =>
			{
				var ex = new ScriptRuntimeException("no");
				Assert.AreEqual(0, ex.ScriptStack.Count);
				throw ex;
			}, "fail");

			Assert.AreEqual("fail; main@main.lua 1:5-1:7", Calls(Error(s, "fail()").ScriptStack));
		}

		// require is written in Lua: its own calls are of no use to anyone.
		[Test]
		public void ErrorData_StackHasNoCodeOfTheLibrary()
		{
			Script s = new Script();
			s.Options.ScriptLoader = new Loaders.UnityAssetsScriptLoader(new Dictionary<string, string>() { { "module.lua", "error('no')" } });
			Assert.AreEqual("error; main@module.lua 1:6-1:12; main@main.lua 1:9-1:17", Calls(Error(s, "require 'module'").ScriptStack));
		}

		[Test]
		public void ErrorData_ExceptionOfTheHostHasTheListInItsData()
		{
			Script s = new Script();
			s.Globals["query"] = DynValue.NewCallback((context, args) => { throw new InvalidOperationException("db down"); }, "query");

			Exception caught = Assert.Catch<InvalidOperationException>(() => s.DoString("\nquery()", null, "main.lua"));
			Assert.AreEqual("query; main@main.lua 2:6-2:8", Calls((IReadOnlyList<ScriptStackFrame>)caught.Data[InterpreterException.ScriptStackKey]));
		}

		const string Failing = "local t = {}\nreturn t.a.b";
		const string Data = "main.lua 2:1-2:13 field a Runtime main@main.lua 2:1-2:13";

		static string All(InterpreterException ex)
		{
			return Position(ex) + " " + Variable(ex) + " " + ex.Kind + " " + Calls(ex.ScriptStack);
		}

		[Test]
		public void ErrorData_IsTheSameOnEveryWayOut()
		{
			Assert.AreEqual(Data, All(Error(new Script(), Failing)));

			Script s = new Script();
			DynValue function = s.LoadString(Failing, null, "main.lua");
			Assert.AreEqual(Data, All(Assert.Catch<InterpreterException>(() => s.Call(function))));
			Assert.AreEqual(Data, All(Assert.Catch<InterpreterException>(() => function.Function.Call())));
			Assert.AreEqual(Data, All(Assert.Catch<InterpreterException>(() => s.CreateCoroutine(function).Coroutine.Resume())));
			Assert.AreEqual(Data, All(Assert.Catch<InterpreterException>(() => s.DoStringAsync(Failing, null, "main.lua").GetAwaiter().GetResult())));
			Assert.AreEqual(Data, All(Assert.Catch<InterpreterException>(() => s.CallAsync(function).GetAwaiter().GetResult())));

			// coroutine.wrap puts the place of its call in front of the text; the fields stay those of the error
			s.Globals["f"] = function;
			Assert.AreEqual(Data, All(Error(s, "coroutine.wrap(f)()")));
		}

		[Test]
		public void ErrorData_SurvivesTheWaitForATask()
		{
			Script s = new Script();
			s.Globals["work"] = (Func<Task>)(async () => { await Task.Yield(); throw new InvalidOperationException("db down"); });

			InterpreterException ex = Assert.Catch<InterpreterException>(() => s.DoStringAsync("\nwork()", null, "main.lua").GetAwaiter().GetResult());
			Assert.AreEqual(ScriptErrorKind.Host, ex.Kind);
			Assert.AreEqual("main.lua 2:5-2:7", Position(ex));
			Assert.IsTrue(ex.InnerException is InvalidOperationException);

			ex = Assert.Catch<InterpreterException>(() => s.DoStringAsync("pcall(work) " + Failing, null, "main.lua").GetAwaiter().GetResult());
			Assert.AreEqual(Data, All(ex));
		}

		[Test]
		public void ErrorData_ACopyKeepsIt()
		{
			var copy = new ScriptRuntimeException((ScriptRuntimeException)Error(new Script(), Failing));
			Assert.AreEqual(Data, All(copy));

			bool nested = Script.GlobalOptions.RethrowExceptionNested;

			try
			{
				Script.GlobalOptions.RethrowExceptionNested = true;
				Assert.AreEqual(Data, All(Error(new Script(), Failing)));
				InterpreterException syntax = Error(new Script(), "x = = 1");
				Assert.AreEqual("main.lua 1:5-1:6", Position(syntax));
				Assert.AreEqual("main@main.lua 1:5-1:6", Calls(syntax.ScriptStack));
			}
			finally
			{
				Script.GlobalOptions.RethrowExceptionNested = nested;
			}
		}

		// The sources of a script are numbered; those of the outer one are others, or are not there at all.
		[Test]
		public void ErrorData_OfAScriptThatAnotherOneCalled()
		{
			Script inner = new Script();

			for (int i = 0; i < 10; i++)
				inner.DoString("return 1", null, "chunk" + i);

			Script outer = new Script();
			outer.Globals["run"] = (Action)(() => inner.DoString(Failing, null, "main.lua"));
			InterpreterException ex = Assert.Catch<InterpreterException>(() => outer.DoString("run()", null, "outer.lua"));

			Assert.AreEqual(Data, All(ex));
			StringAssert.StartsWith("  at main chunk () (at main.lua:2)\n", ex.StackTrace);
		}

		// The list of the calls is for whoever can see the exception: the host, a C# function in between, a debugger.
		[Test]
		public void Errors_OnlyAnErrorThatLeavesTheScriptHasItsCalls()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			ScriptRuntimeException kept = null, seen = null;
			script.Globals["fail"] = (Action)(() => { throw kept = new ScriptRuntimeException("from C#"); });
			script.Globals["call"] = (Action<Closure>)(f =>
			{
				try { f.Call(); }
				catch (ScriptRuntimeException ex) { seen = ex; throw; }
			});

			string message = script.DoString("local function f() fail() end local ok, m = pcall(f) return m", null, "main").String;
			StringAssert.StartsWith("main:", message);
			StringAssert.EndsWith("from C#", message);
			Assert.IsNull(kept.CallStack);
			Assert.AreEqual(0, kept.ScriptStack.Count);

			// The function that C# called has no pcall of its own: the error leaves its run of the script.
			script.DoString("local function inner() error('x') end pcall(function() call(function() inner() return 1 end) end)", null, "main");
			Assert.IsNotNull(seen.CallStack);
			StringAssert.StartsWith("inner", seen.CallStack[1].Name);

			ScriptRuntimeException left = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local function f() fail() end f()", null, "main"));
			Assert.AreSame(kept, left);
			Assert.Greater(left.ScriptStack.Count, 1);

			// A message handler sees the calls that run.
			string trace = script.DoString("local function deep() error('y') end local function f() deep() return 1 end local ok, m = xpcall(f, debug.traceback) return m", null, "main").String;
			StringAssert.Contains("deep", trace);
		}
	}
}
