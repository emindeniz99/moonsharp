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

		// The second Return is the one that counts, and its values lie above those of the first.
		[Test]
		public void ClrCall_TheLastOfTwoReturnsCounts()
		{
			Script script = NewScript();
			script.Globals["twice"] = Direct((c, a) => { c.Return(1, 2); return c.Return("x", "y"); });

			Assert.AreEqual("x y nil", script.DoString("local a, b, c = twice() return a .. ' ' .. b .. ' ' .. tostring(c)").String);
			Assert.AreEqual("x", script.DoString("local a = twice() return a").String);
		}

		// A function of the library without a result, which the VM runs itself.
		[Test]
		public void ClrCall_NoResultOfTheLibraryIsNil()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
				Assert.AreEqual("nil true 5", new Script(version).DoString(@"local t, function_with_results = {}, function() return 5 end
					local insert = table.insert
					local x = insert(t, function_with_results())
					return type(x) .. ' ' .. tostring(x == nil) .. ' ' .. string.format('%d', t[1])").String, version.ToString());
		}

		// A function that belongs to an object converts its results for the script that it came from.
		[Test]
		public void ClrCall_AFunctionOfAnotherScriptKeepsItsOwn()
		{
			using (new RegistrySnapshot(typeof(Whole)))
			{
				UserData.RegisterType<Whole>();
				Script old = new Script(LuaVersion.Lua52);
				old.Globals["w"] = new Whole();
				DynValue ask = old.DoString("return w.Ask");

				foreach (bool registers in new[] { false, true })
				{
					Script script = new Script();
					script.Options.RegisterVm = registers;
					script.Globals["ask"] = ask;
					Whole.Asked = null;
					script.DoString("local x = ask()");
					Assert.AreSame(old, Whole.Asked, registers.ToString());
				}
			}
		}

		public class Whole
		{
			internal static Script Asked;
			public int Ask(Script script) { Asked = script; return 5; }
		}

		// Several results lie above the registers for a moment, and nothing keeps them there.
		[Test]
		public void ClrCall_LetsGoOfSeveralResults()
		{
			Script script = NewScript();
			var made = new System.Collections.Generic.List<System.WeakReference>();
			System.Func<Table> make = () => { var t = new Table(script); made.Add(new System.WeakReference(t)); return t; };
			script.Globals["five"] = Direct((c, a) => c.Return(make(), make(), make(), make(), make()));
			script.Globals["count"] = Direct((c, a) =>
			{
				System.GC.Collect(); System.GC.WaitForPendingFinalizers(); System.GC.Collect();
				return c.Return(made.FindAll(w => w.IsAlive).Count);
			});

			// Up to 3, as in RegisterMembers_LetGoOfArgumentsAndResults: Mono looks for references on the native stack.
			Assert.LessOrEqual(script.DoString("local function f(n) if n > 0 then f(n - 1) end local a, b, c, d, e = five() a, b, c, d, e = nil end f(20) local n = count() return n").Number, 3);
		}

		// Going over long results takes time that no instruction shows.
		[Test]
		public void ClrCall_LongResultsAreWork()
		{
			Script script = NewScript();
			string text = new string('x', 1 << 20);
			script.Globals["pair"] = Direct((c, a) => c.Return(text, text));
			int asked = 0;
			script.Options.InterruptHandler = n => { asked++; return false; };
			script.DoString("local pair = pair for i = 1, 20 do local a, b = pair() end");
			Assert.GreaterOrEqual(asked, 20);
		}
	}
}
