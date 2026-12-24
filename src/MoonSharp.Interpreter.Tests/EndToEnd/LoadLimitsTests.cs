using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The memory and instruction limits hold while a text is compiled, not only after it.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class LoadLimitsTests
	{
		const long MB = 1024 * 1024;

		static string Repeat(string text, int count)
		{
			return string.Concat(Enumerable.Repeat(text, count));
		}

		// Texts whose compilation takes far more memory than the text: with a size of 100, about a megabyte each.
		static Dictionary<string, string> Shapes(int size)
		{
			return new Dictionary<string, string>
			{
				{ "calls", "local function f() end " + Repeat("f()", 3000 * size) },
				{ "one table", "return {" + Repeat("1.5,", 3000 * size) + "}" },
				{ "one expression", "local a = 1 return a" + Repeat("+a", 3000 * size) },
				{ "deep blocks", Repeat(Repeat("do ", 150) + Repeat("end ", 150), 10 * size) },
				{ "functions", "local t = {} " + Repeat("t[1] = function() end ", 1000 * size) },
				{ "a mistake at the end", Repeat("f()", 3000 * size) + " local local" },
			};
		}

		[Test]
		public void LoadLimits_MemoryIsBoundedWhileAChunkIsCompiled()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			// 120 to 270 MB before.
			const long limit = 16 * MB;

			foreach (KeyValuePair<string, string> shape in Shapes(100))
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Globals["text"] = shape.Value;
				s.MemoryLimit = limit;
				long before = GC.GetTotalMemory(true), peak = 0;
				bool done = false;

				Thread watch = new Thread(() =>
				{
					while (!Volatile.Read(ref done))
					{
						peak = Math.Max(peak, GC.GetTotalMemory(false));
						Thread.Sleep(1);
					}
				});

				watch.Start();
				DynValue r = s.DoString("return pcall(load, text)");
				Volatile.Write(ref done, true);
				watch.Join();

				Assert.IsFalse(r.Tuple[0].Boolean, shape.Key);
				StringAssert.EndsWith("not enough memory", r.Tuple[1].String, shape.Key);
				Assert.Less(peak - before, 5 * limit, shape.Key);

				// What the load held is gone.
				Assert.AreEqual(3, s.DoString("text = nil return load('return 1 + 2')()").Number, shape.Key);
			}
		}

		[Test]
		public void LoadLimits_TheInterruptHandlerRunsInEveryPartOfTheCompiler()
		{
			foreach (KeyValuePair<string, string> shape in Shapes(20))
			{
				long total = 0;
				long limit = long.MaxValue;
				Func<Script> make = () =>
				{
					Script s = new Script(CoreModules.Preset_Complete);
					s.Globals["text"] = shape.Value;
					s.Options.InterruptHandler = executed => (total = executed) > limit;
					return s;
				};

				make().DoString("load(text)");
				long whole = total;
				Assert.Greater(total, 50000, shape.Key);

				// In the parser, between the parser and the emitter, and in the emitter.
				foreach (double part in new[] { 0.2, 0.5, 0.8 })
				{
					limit = (long)(whole * part);
					Script t = make();
					Assert.Throws<ScriptInterruptedException>(() => t.DoString("pcall(load, text)"), shape.Key + " " + part);
					Assert.Less(total, limit + 12000, shape.Key);

					limit = long.MaxValue;
					Assert.AreEqual(6, t.DoString("local n = 0 for i = 1, 3 do n = n + load('for i = 1, 5 do if i == 2 then return i end end')() end return n").Number, shape.Key);
				}
			}
		}

		[Test]
		public void LoadLimits_HoldForEveryFunctionThatCompiles()
		{
			string text = Repeat("f()", 300000);

			foreach (string call in new[] {
				"load(text)", "load(function() local t = text text = nil return t end)", "dofile('m')", "loadfile('m')", "require('m')",
				"dynamic.eval('1' .. ('+1'):rep(100000) .. '+x')",
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Options.ScriptLoader = new TextLoader { Text = text, ModulePaths = new[] { "?" } };
				s.Globals["text"] = text;
				s.Options.InterruptHandler = executed => executed > 100000;
				Assert.Throws<ScriptInterruptedException>(() => s.DoString("return " + call), call);
			}

			// A host that loads outside a call is not in the instruction limit of a call, but in the memory limit.
			Script host = new Script(CoreModules.Preset_Complete);
			host.Options.InterruptHandler = executed => true;
			host.LoadString(text);
			host = new Script(CoreModules.Preset_Complete);
			host.MemoryLimit = 16 * MB;
			Assert.Throws<ScriptRuntimeException>(() => host.LoadString(text));
		}

		sealed class TextLoader : Loaders.ScriptLoaderBase
		{
			public string Text;
			public override bool ScriptFileExists(string name) { return true; }
			public override object LoadFile(string file, Table globalContext) { return Text; }
		}

		[Test]
		public void LoadLimits_AFailedLoadGivesItsMemoryBack()
		{
			// Each load takes 8 of 16 MB for a moment and keeps 0.1 for its text.
			string text = Repeat("f()", 9000) + " local local";
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["text"] = text;
			s.MemoryLimit = 16 * MB;
			long before = s.MeasureMemory();
			DynValue r = s.DoString("local n = 0 for i = 1, 50 do local ok, f = pcall(load, text) if ok and not f then n = n + 1 end end return n");
			Assert.AreEqual(50, r.Number);
			Assert.Less(s.MeasureMemory() - before, 50 * (4 * text.Length + 1000));

			// A mistake that only the emitter finds leaves none of the instructions before it.
			before = s.MeasureMemory();
			Assert.IsTrue(s.DoString("return load(('f()'):rep(1000) .. ' while true do goto nowhere end') == nil").Boolean);
			Assert.Less(s.MeasureMemory() - before, 20000);
			Assert.AreEqual("break", s.DoString("local f, e = load('break') return e:match('break')").String);
		}

		[Test]
		public void LoadLimits_AFailedLoadLeavesNoRoomBehind()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			// The emitter finds the mistake, after it reserved room for the instructions (12 MB for the first text) or
			// filled the arrays of constants and of fields. No measurement counts room that is empty.
			foreach (string text in new[] { Repeat(";", 350000), Repeat("x=1.5 x=2.5 x=3.5 x=4.5 x=5.5 x=6.5 x=7.5 x=8.5 x=9.5 ", 5000) })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				Assert.Throws<SyntaxErrorException>(() => s.LoadString("break"));
				long measured = s.MeasureMemory();
				long before = GC.GetTotalMemory(true);
				Assert.Throws<SyntaxErrorException>(() => s.LoadString(text + " break"));
				Assert.Less(GC.GetTotalMemory(true) - before, 200000);
				Assert.Less(s.MeasureMemory() - measured, 1000);
				Assert.AreEqual(3, s.DoString("local t = { a = 1 } return t.a + 2").Number);
			}
		}

		[Test]
		public void LoadLimits_ADumpIsCountedWhileItIsRead()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString("text = string.dump(load(('f()'):rep(100000)))");
			s.MemoryLimit = s.MeasureMemory() + 8 * MB;
			DynValue r = s.DoString("return pcall(load, text)");
			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.EndsWith("not enough memory", r.Tuple[1].String);
			Assert.AreEqual(3, s.DoString("text = nil return load('return 3')()").Number);
		}

		[Test]
		public void LoadLimits_AHandlerThatCallsLuaDuringALoad()
		{
			foreach (bool loads in new[] { false, true })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				DynValue ready = s.DoString("return function() local t = {} for i = 1, 100 do t[i] = i end return #t end");
				int calls = 0;
				bool inside = false;
				string error = null;

				s.Options.InterruptHandler = executed =>
				{
					if (inside)
						return false;

					inside = true;
					calls++;
					Assert.AreEqual(100, s.Call(ready).Number);

					if (loads)
					{
						try { Assert.AreEqual(5, s.DoString("return 5").Number); }
						catch (ScriptRuntimeException ex) { error = ex.Message; }
					}

					inside = false;
					return false;
				};

				// The chunk is whole, whatever ran in between.
				DynValue r = s.DoString("local f = load('local n = 0 ' .. ('n = n + 1 '):rep(20000) .. 'return n') return f()");
				Assert.AreEqual(20000, r.Number);
				Assert.Greater(calls, 5);
				Assert.AreEqual(loads ? "cannot load a chunk while the interrupt handler runs inside another load" : null, error);
			}
		}
	}
}
