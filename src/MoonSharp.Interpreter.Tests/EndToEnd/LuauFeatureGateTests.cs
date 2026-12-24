using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The Luau syntax extensions are opt-in through ScriptOptions.LuauFeatures. These tests cover
	/// the gate itself; the behaviour of each extension when enabled lives in its own fixture.
	/// </summary>
	[TestFixture]
	public class LuauFeatureGateTests
	{
		private static Script NewScript(LuauFeatures features)
		{
			Script s = new Script();
			s.Options.LuauFeatures = features;
			return s;
		}

		// ---------------------------------------------------------------
		// Defaults
		// ---------------------------------------------------------------

		[Test]
		public void Default_IsNone()
		{
			Assert.AreEqual(LuauFeatures.None, new Script().Options.LuauFeatures);
		}

		[Test]
		public void DefaultOptions_ArePropagatedToNewScripts()
		{
			LuauFeatures saved = Script.DefaultOptions.LuauFeatures;

			try
			{
				Script.DefaultOptions.LuauFeatures = LuauFeatures.All;
				Assert.AreEqual(LuauFeatures.All, new Script().Options.LuauFeatures);
			}
			finally
			{
				Script.DefaultOptions.LuauFeatures = saved;
			}
		}

		// ---------------------------------------------------------------
		// Compound assignment is off by default
		// ---------------------------------------------------------------

		[Test]
		[ExpectedException(typeof(SyntaxErrorException))]
		public void CompoundAdd_IsSyntaxErrorWhenDisabled()
		{
			NewScript(LuauFeatures.None).DoString("local x = 1; x += 1; return x;");
		}

		[Test]
		[ExpectedException(typeof(SyntaxErrorException))]
		public void CompoundConcat_IsSyntaxErrorWhenDisabled()
		{
			NewScript(LuauFeatures.None).DoString("local s = 'a'; s ..= 'b'; return s;");
		}

		[Test]
		[ExpectedException(typeof(SyntaxErrorException))]
		public void CompoundSub_IsSyntaxErrorWhenDisabled()
		{
			NewScript(LuauFeatures.None).DoString("local x = 1; x -= 1; return x;");
		}

		[Test]
		public void CompoundAdd_WorksWhenEnabled()
		{
			DynValue res = NewScript(LuauFeatures.CompoundAssignment).DoString("local x = 1; x += 1; return x;");
			Assert.AreEqual(2, res.Number);
		}

		// ---------------------------------------------------------------
		// The flags are independent
		// ---------------------------------------------------------------

		[Test]
		[ExpectedException(typeof(SyntaxErrorException))]
		public void CompoundAssignmentEnabled_DoesNotEnableContinue()
		{
			NewScript(LuauFeatures.CompoundAssignment).DoString("for i = 1, 3 do continue end");
		}

		// ---------------------------------------------------------------
		// With the extensions off, the affected operators lex exactly as before
		// ---------------------------------------------------------------

		[Test]
		public void Disabled_UnaryMinusAfterOperatorsStillParses()
		{
			DynValue res = NewScript(LuauFeatures.None).DoString("return 3 * -2 + 10 / -5 - -1;");
			Assert.AreEqual(-7, res.Number);
		}

		[Test]
		public void Disabled_VarargsAndConcatStillParse()
		{
			DynValue res = NewScript(LuauFeatures.None).DoString(@"
				local function f(...) return 'a' .. select('#', ...) end
				return f(1, 2);");
			Assert.AreEqual("a2", res.String);
		}

		[Test]
		public void Disabled_ComparisonOperatorsStillParse()
		{
			DynValue res = NewScript(LuauFeatures.None).DoString("return 1 <= 2 and 2 >= 1 and 1 ~= 2 and 1 == 1;");
			Assert.AreEqual(true, res.Boolean);
		}
	}
}
