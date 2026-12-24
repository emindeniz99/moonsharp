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

		[Lua52]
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

		[Lua52]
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

		[Lua52]
		[Test]
		public void AResultSurvivesACallIntoLua()
		{
			Script s = new Script(CoreModules.Preset_Default);
			DynValue rep = s.DoString("return function(n) return ('x'):rep(n), #('y'):rep(n) end");
			DynValue upper = s.DoString("return function(t) return t:upper() end");
			s.Globals["text"] = DynValue.NewCallback((ctx, args) => { DynValue r = ctx.Return("seven"); s.Call(rep, 3); return r; });
			s.Globals["number"] = DynValue.NewCallback((ctx, args) => { DynValue r = ctx.Return(7.0); s.Call(rep, 3); return r; });
			s.Globals["several"] = DynValue.NewCallback((ctx, args) => { DynValue r = ctx.Return(1, "two", 3); s.Call(rep, 3); return r; });
			s.Globals["nested"] = DynValue.NewCallback((ctx, args) => { DynValue r = ctx.Return("outer"); s.Call(upper, s.Call(s.Globals.Get("text"))); return r; });
			s.Globals["closure"] = DynValue.NewCallback((ctx, args) => { DynValue r = ctx.Return("typed"); upper.Function.Call("a"); rep.Function.Call(2.0); return r; });
			s.Globals["failed"] = DynValue.NewCallback((ctx, args) =>
			{
				DynValue r = ctx.Return("kept");
				Assert.Throws<ScriptRuntimeException>(() => s.Call(s.DoString("return function() error(('x'):rep(3)) end")));
				return r;
			});

			Assert.AreEqual("seven", Run(s, "return text()"));
			Assert.AreEqual("7", Run(s, "return number()"));
			Assert.AreEqual("1 two 3", Run(s, "return several()"));
			Assert.AreEqual("outer", Run(s, "return nested()"));
			Assert.AreEqual("typed", Run(s, "return closure()"));
			Assert.AreEqual("kept", Run(s, "return failed()"));
			Assert.AreEqual("seven7", Run(s, "return text() .. number()"));
		}
	}
}
