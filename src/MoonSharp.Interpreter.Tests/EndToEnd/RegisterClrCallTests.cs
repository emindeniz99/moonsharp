using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Calls of C# functions by register code (Processor.RegisterClrCall): each result goes straight to its register.
	/// </summary>
	[TestFixture]
	public class RegisterClrCallTests
	{
		static Script NewScript()
		{
			Script script = new Script(CoreModules.Preset_SoftSandbox);
			script.Globals["one"] = Direct((c, a) => c.Return("one"));
			script.Globals["three"] = Direct((c, a) => c.Return("a", 2, "c"));
			script.Globals["none"] = Direct((c, a) => DynValue.Void);
			script.Globals["tuple"] = Direct((c, a) => DynValue.NewTuple(DynValue.NewString("t"), DynValue.NewNumber(1)));
			script.Globals["kept"] = Direct((c, a) => { c.Return("lost", "lost"); return DynValue.NewString("own"); });
			script.Globals["fails"] = Direct((c, a) => { throw new ScriptRuntimeException("no " + a.Count); });
			return script;
		}

		static DynValue Direct(System.Func<ScriptExecutionContext, CallbackArguments, DynValue> function)
		{
			return DynValue.NewCallback(new CallbackFunction(function) { UsesArgumentsOnlyDuringCall = true });
		}

		[Test]
		public void ClrCall_GivesAsManyResultsAsAreWanted()
		{
			DynValue result = NewScript().DoString(@"
				local out = {}
				local function log(...)
					local t = { ... }
					for i = 1, select('#', ...) do t[i] = tostring(t[i]) end
					out[#out + 1] = table.concat(t, ' ')
				end
				for _, f in ipairs { one, three, none, tuple, kept } do
					local z, y, x, w = 'z', 'y', 'x', 'w'
					f(1, 2, 3, 4, 5, 6)
					log(z, y, x, w)
					z = f(1)             log(z, y, x, w)
					z, y = f()           log(z, y, x, w)
					z, y, x, w = f(1, 2) log(z, y, x, w)
					log(f(3))
					log((f(3)))
					x = { f() }          log(#x, w)
				end
				return table.concat(out, '|')");

			Assert.AreEqual("z y x w|one y x w|one nil x w|one nil nil nil|one|one|1 nil"
				+ "|z y x w|a y x w|a 2 x w|a 2 c nil|a 2 c|a|3 nil"
				+ "|z y x w|nil y x w|nil nil x w|nil nil nil nil||nil|0 nil"
				+ "|z y x w|t y x w|t 1 x w|t 1 nil nil|t 1|t|2 nil"
				+ "|z y x w|own y x w|own nil x w|own nil nil nil|own|own|1 nil", result.String);
		}

		[Test]
		public void ClrCall_AnErrorNamesTheLineAndTheNextCallIsRight()
		{
			DynValue result = NewScript().DoString(@"local s = 'before'
				local ok, message = pcall(function()
					s = fails(1, 2)
				end)
				local a, b = three()
				return tostring(ok) .. ' ' .. message .. ' ' .. s .. ' ' .. a .. b", null, "chunk");

			StringAssert.StartsWith("false chunk:3", result.String.Replace("(3", "3"));
			StringAssert.EndsWith("no 2 before a2", result.String);
		}

		// The result waits in a field that the functions which the handler calls use too: Script.Call puts it back.
		[Test]
		public void ClrCall_AnInterruptHandlerThatCallsLuaLeavesTheResult()
		{
			Script script = NewScript();
			string text = new string('x', 1 << 20);
			script.Globals["long"] = Direct((c, a) => c.Return(text));
			DynValue other = script.DoString("return function() local a = one() return a end");
			int calls = 0;
			script.Options.InterruptHandler = n => { calls++; script.Call(other); return false; };

			DynValue result = script.DoString("local s = long() return s");

			Assert.Greater(calls, 0);
			Assert.AreEqual(DataType.String, result.Type);
			Assert.AreEqual(text.Length, result.String.Length);
		}

		[Test]
		public void ClrCall_AResultCountsForTheMemoryLimit()
		{
			Script script = NewScript();
			script.MemoryLimit = 8 << 20;
			script.Globals["fresh"] = Direct((c, a) => c.Return(new string('x', 1000)));

			DynValue result = script.DoString(@"local t, n = {}, 0
				local ok, message = pcall(function() for i = 1, 20000 do t[i] = fresh() n = i end end)
				t = nil
				return tostring(ok) .. ' ' .. tostring(n < 5000) .. ' ' .. message");

			StringAssert.StartsWith("false true ", result.String);
			StringAssert.EndsWith("not enough memory", result.String);
		}

		// 100 calls are few instructions: the handler is asked because of the time that they take.
		[Test]
		public void ClrCall_SlowFunctionsAskTheInterruptHandler()
		{
			Script script = NewScript();
			int calls = 0;
			script.Globals["slow"] = Direct((c, a) => { calls++; System.Threading.Thread.Sleep(20); return c.Return(1); });
			script.Options.InterruptHandler = n => calls >= 3;

			Assert.Throws<ScriptInterruptedException>(() => script.DoString("for i = 1, 100 do local a = slow() end"));
			Assert.Less(calls, 10);
		}

		// A method can return the request to call a Lua function, as any other result.
		[Test]
		public void ClrCall_ATailCallGivenAsResultIsMade()
		{
			Script script = NewScript();
			script.Globals["forward"] = (System.Func<DynValue, DynValue, DynValue>)((f, n) => DynValue.NewTailCallReq(f, n));

			Assert.AreEqual("6 6", script.DoString("local function f(n) return n * 2 end local a = forward(f, 3) local b, c = forward(f, 3) return a .. ' ' .. b").ToPrintString().Replace(".0", ""));
		}
	}
}
