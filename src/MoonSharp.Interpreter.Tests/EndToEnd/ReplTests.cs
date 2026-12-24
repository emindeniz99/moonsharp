using System.Collections.Generic;
using MoonSharp.Interpreter.REPL;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class ReplTests
	{
		static ReplInterpreter Repl(LuaVersion version, out Script script)
		{
			script = new Script(CoreModules.Preset_Complete, version);
			return new ReplInterpreter(script) { HandleClassicExprsSyntax = true, HandleDynamicExprs = true };
		}

		[Test]
		public void Repl_AnExpressionNeedsNoEqualsSignInLua55()
		{
			Script script;
			ReplInterpreter repl = Repl(LuaVersion.Lua55, out script);

			Assert.AreEqual("5.0", repl.Evaluate("10 / 2").ToPrintString(script));
			Assert.AreEqual("5.0", repl.Evaluate("=10 / 2").ToPrintString(script));
			Assert.AreEqual("a\t1.0\t2", repl.Evaluate("'a', 1.0, 2").ToPrintString(script));
			Assert.AreEqual("3", repl.Evaluate("?7 // 2").ToPrintString(script));

			// Statements, calls and comments as before, once each.
			Assert.AreEqual(DataType.Void, repl.Evaluate("n = 0").Type);
			Assert.AreEqual(DataType.Void, repl.Evaluate("(function() n = n + 1 end)()").Type);
			Assert.AreEqual(DataType.Void, repl.Evaluate("-- n").Type);
			Assert.AreEqual("1", repl.Evaluate("n").ToPrintString(script));

			// More lines when the first is not complete.
			Assert.IsNull(repl.Evaluate("for i = 1, 2 do"));
			Assert.IsTrue(repl.HasPendingCommand);
			Assert.AreEqual(DataType.Void, repl.Evaluate("n = n + i end").Type);
			Assert.AreEqual("4", repl.Evaluate("n").ToPrintString(script));
		}

		[Test]
		public void Repl_AnErrorIsThatOfTheCodeAsTyped()
		{
			Script script;
			ReplInterpreter repl = Repl(LuaVersion.Lua55, out script);

			StringAssert.Contains("near '='", Assert.Throws<SyntaxErrorException>(() => repl.Evaluate("n = = 1")).Message);
			// A syntax error of code that the expression loads does not make it a statement: it would run twice.
			int calls = 0;
			script.Globals["bad"] = DynValue.NewCallback((c, a) => { ++calls; return script.DoString("x = = 1"); });
			Assert.Throws(Is.InstanceOf<InterpreterException>(), () => repl.Evaluate("bad()"));
			Assert.AreEqual(1, calls);
			Assert.IsFalse(repl.HasPendingCommand);
		}

		[Test]
		public void Repl_Lua52WantsTheEqualsSign()
		{
			Script script;
			ReplInterpreter repl = Repl(LuaVersion.Lua52, out script);

			Assert.AreEqual("5", repl.Evaluate("=10 / 2").ToPrintString(script));
			Assert.Throws<SyntaxErrorException>(() => repl.Evaluate("10 / 2"));
		}

		[Test]
		public void Repl_DebugDebugPrintsNumbersOfTheVersion()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var lines = new Queue<string>(new[] { "=10 / 2", "cont" });
				var printed = new List<string>();
				var script = new Script(CoreModules.Preset_Complete | CoreModules.Debug, version);
				script.Options.DebugInput = prompt => lines.Dequeue();
				script.Options.DebugPrint = printed.Add;
				script.DoString("debug.debug()");
				Assert.AreEqual(version == LuaVersion.Lua55 ? "5.0" : "5", string.Join("|", printed.ToArray()));
			}
		}
	}
}
