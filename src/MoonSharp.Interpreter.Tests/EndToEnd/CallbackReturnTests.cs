using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// ScriptExecutionContext.Return leaves a result with the processor. A callback that then does something else
	/// before it returns, or returns another value, must not damage the script's stack or lose its result.
	/// </summary>
	[TestFixture]
	public class CallbackReturnTests
	{
		static Script NewScript()
		{
			Script s = new Script(CoreModules.Preset_Default);
			s.Globals["drop"] = DynValue.NewCallback((ctx, args) => { ctx.Return(1, 2, 3); return DynValue.NewNumber(99); });
			s.Globals["twice"] = DynValue.NewCallback((ctx, args) => { ctx.Return(1, 2, 3); return ctx.Return(4, 5); });
			s.Globals["thenOne"] = DynValue.NewCallback((ctx, args) => { ctx.Return(1, 2, 3); return ctx.Return(5.0); });
			s.Globals["thenNull"] = DynValue.NewCallback((ctx, args) => { ctx.Return(1, 2, 3); return null; });
			return s;
		}

		static string Run(Script s, string code)
		{
			DynValue r = s.DoString(code);
			return r.Type == DataType.Tuple ? string.Join(" ", System.Array.ConvertAll(r.Tuple, v => v.ToPrintString())) : r.ToPrintString();
		}

		[Test]
		public void ResultsThatAreNotReturnedAreDropped()
		{
			Script s = NewScript();

			Assert.AreEqual("5 6 99 nil nil 7", Run(s, "local x, y = 5, 6 local a, b, c = drop() local z = 7 return x, y, a, b, c, z"));
			Assert.AreEqual("198", Run(s, "return drop() + drop()"));
			Assert.AreEqual("99 99", Run(s, "return tostring(drop()), tostring(drop())"));
			Assert.AreEqual("3 99 99 99", Run(s, "local t = { drop(), drop(), drop() } return #t, t[1], t[2], t[3]"));
			Assert.AreEqual("1,1,1,1,1", Run(s, "local t = {} for i = 1, 5 do t[i] = select('#', drop()) end return table.concat(t, ',')"));
			Assert.AreEqual("5 nil 1", Run(s, "local x = 5 local a, b = thenNull() return x, a, select('#', thenNull())"));
		}

		[Test]
		public void TheLastReturnCounts()
		{
			Script s = NewScript();

			Assert.AreEqual("2 4 5", Run(s, "local t = { twice() } return #t, t[1], t[2]"));
			Assert.AreEqual("5 6 4 5 nil 7", Run(s, "local x, y = 5, 6 local a, b, c = twice() local z = 7 return x, y, a, b, c, z"));
			Assert.AreEqual("4 2", Run(s, "return tostring((twice())), select('#', twice())"));
			Assert.AreEqual("9", Run(s, "return twice() + thenOne()"));
			Assert.AreEqual("5 nil 1", Run(s, "local a, b = thenOne() return a, b, select('#', thenOne())"));
			Assert.AreEqual("4 5", Run(s, "return pcall(twice)").Substring(5));
		}
	}
}
