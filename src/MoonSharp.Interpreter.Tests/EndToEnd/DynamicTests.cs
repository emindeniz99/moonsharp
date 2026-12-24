using System;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.Execution;
using NUnit.Framework;
using MoonSharp.Interpreter.CoreLib;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class DynamicTests
	{
		[Test]
		public void DynamicEval_ArithmeticGivesTheResultsOfTheCode()
		{
			Script s = new Script();
			s.DoString("a, b = 7, -2.5");

			foreach (string op in new[] { "+", "-", "*", "/", "%", "^" })
			{
				foreach (string e in new[] { "a {0} b", "b {0} a", "a {0} 2 {0} 3", "-2 {0} 2", "'2' {0} 3" })
				{
					string expression = string.Format(e, op);
					Assert.AreEqual(s.DoString("return " + expression).Number, s.CreateDynamicExpression(expression).Evaluate().Number, expression);
				}
			}

			Assert.AreEqual(512, s.CreateDynamicExpression("2 ^ 3 ^ 2").Evaluate().Number);
		}

		// Watches of the debuggers are dynamic expressions: they must not compute anything else than the script does.
		[Test]
		public void DynamicEval_OperatorsGiveTheResultsOfTheCodeInBothVersions()
		{
			string[] operands = { "7", "-3", "0", "2.0", "2.5", "-0.0", "1e15", "math.maxinteger", "math.mininteger", "2^53", "'3'", "'0x10'", "'2.0'", "'x'", "nil" };
			string[] operators = { "+", "-", "*", "/", "%", "^", "..", "<", "<=", ">", ">=", "==", "~=", "and", "or" };
			string[] operators55 = { "//", "&", "|", "~", "<<", ">>" };

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				bool lua55 = version == LuaVersion.Lua55;
				var script = new Script(CoreModules.Preset_Complete, version);
				var wrong = new List<string>();
				var expressions = new List<string>();

				foreach (string a in operands)
				{
					expressions.AddRange(new[] { "- " + a, "- - " + a, "not " + a, "#" + a });

					if (lua55)
						expressions.Add("~" + a);

					foreach (string b in operands)
						foreach (string op in lua55 ? operators.Concat(operators55) : operators)
							expressions.Add(a + " " + op + " " + b);
				}

				// Once more with variables: the parser computes some operators on constants itself.
				script.DoString("v = { " + string.Join(", ", operands) + " }");
				var names = Enumerable.Range(1, operands.Length).Select(i => "v[" + i + "]");
				expressions.AddRange(names.Select(a => "- " + a));

				if (lua55)
					expressions.AddRange(names.Select(a => "~" + a));

				foreach (string op in lua55 ? operators.Concat(operators55) : operators)
					expressions.AddRange(names.SelectMany(a => names, (a, b) => a + " " + op + " " + b));

				foreach (string e in expressions)
				{
					string compiled = Describe(script, () => script.DoString("return " + e));
					string evaluated = Describe(script, () => script.CreateDynamicExpression(e).Evaluate());

					if (compiled != evaluated)
						wrong.Add(e + ": " + evaluated + " and not " + compiled);
				}

				Assert.AreEqual("", string.Join("\n", wrong.ToArray()), version.ToString());
			}
		}

		static string Describe(Script script, Func<DynValue> run)
		{
			try
			{
				DynValue v = run();
				return (v.IsNil() ? DataType.Nil : v.Type) + " " + (v.IsNil() ? "" : v.ToPrintString(script)) + (v.IsInteger ? " integer" : "");
			}
			catch (InterpreterException)
			{
				return "error";
			}
		}

		[Test]
		public void DynamicAccessEval()
		{
			string script = @"
				return dynamic.eval('5+1');		
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(6, res.Number);
		}

		[Test]
		public void DynamicAccessPrepare()
		{
			string script = @"
				x = dynamic.prepare('5+1');		
				return dynamic.eval(x);
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(6, res.Number);
		}

		[Test]
		public void DynamicAccessScope()
		{
			string script = @"
				a = 3;

				x = dynamic.prepare('a+1');		

				function f()
					a = 5;
					return dynamic.eval(x);
				end

				return f();
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(6, res.Number);
		}

		[Test]
		public void DynamicAccessScopeSecurity()
		{
			string script = @"
				a = 5;

				local x = dynamic.prepare('a');		

				local eval = dynamic.eval;

				local _ENV = { }

				function f()
					return eval(x);
				end

				return f();
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Nil, res.Type);
			//Assert.AreEqual(6, res.Number);
		}

		[Lua52]
		[Test]
		public void DynamicExpression_UnsupportedCodeIsAScriptError()
		{
			Script s = new Script(CoreModules.Preset_Complete);

			foreach (string code in new[] { "...", "function() end", "|x| x", "{ function() end }", "a[function() end]" })
			{
				Assert.Throws<DynamicExpressionException>(() => s.CreateDynamicExpression(code), code);
				Assert.IsFalse(s.DoString("return (pcall(dynamic.eval, '" + code + "'))").Boolean, code);
			}

			DynValue r = s.DoString("local pcall, dynamic, _ENV = pcall, dynamic, 'x' return pcall(dynamic.eval, 'a')");
			Assert.AreEqual("attempt to index a string value", r.Tuple[1].String);
		}

		[Test]
		public void DynamicExpression_TextAfterTheExpressionIsAnError()
		{
			Script s = new Script(CoreModules.Preset_Complete);

			foreach (string code in new[] { "a = 5", "1 2", "a, b", "1; 2", "(1)) + 2" })
				Assert.Throws<SyntaxErrorException>(() => s.CreateDynamicExpression(code), code);

			DynValue r = s.DoString("a = 1 return pcall(dynamic.eval, 'a = 5')");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("<eof> expected near '='", r.Tuple[1].String);
			Assert.AreEqual(3, s.DoString("return dynamic.eval(' (a + 2) -- three')").Number);
		}

		[Test]
		public void DynamicAccessFromCSharp()
		{
			string code = @"
				t = { ciao = { 'hello' } }
				";

			Script script = new Script();
			script.DoString(code);

			DynValue v = script.CreateDynamicExpression("t.ciao[1] .. ' world'").Evaluate();

			Assert.AreEqual(v.String, "hello world");
		}


	}
}
