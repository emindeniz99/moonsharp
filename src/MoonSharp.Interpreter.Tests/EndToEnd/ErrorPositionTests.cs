using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Where errors say they happened. The expected values of the LikeLua tests are the output of Lua 5.2.4, built
	/// from lua.org's source, for the same script loaded under the name "=c".
	/// </summary>
	[TestFixture]
	public class ErrorPositionTests
	{
		static string Run(string code, bool luaLocations)
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.UseLuaErrorLocations = luaLocations;
			DynValue result = script.DoString(code, null, "c");
			DynValue[] values = result.Type == DataType.Tuple ? result.Tuple : new[] { result };
			return string.Join(" | ", System.Array.ConvertAll(values, v => v.ToPrintString()));
		}

		static void LikeLua(string expected, string code)
		{
			Assert.AreEqual(expected, Run(code, true), code);
		}

		[Test]
		public void CoroutineResume_ErrorHasThePositionInTheCoroutine()
		{
			LikeLua("false | c:2: x", "return coroutine.resume(coroutine.create(function()\n error('x') end))");
			LikeLua("false | c:2: x", "return coroutine.resume(coroutine.create(function() local function g() error('x', 2) end\n g() end))");
			LikeLua("false | x", "return coroutine.resume(coroutine.create(function() error('x', 0) end))");
			LikeLua("false | c:2: attempt to perform arithmetic on a nil value", "return coroutine.resume(coroutine.create(function()\n local x = nil + 1 end))");
			LikeLua("false | c:1: bad argument #1 to 'len' (string expected, got table)", "return coroutine.resume(coroutine.create(function() string.len({}) end))");
			LikeLua("false | c:2: y", "local co = coroutine.create(function() coroutine.yield(1)\n error('y') end) coroutine.resume(co) return coroutine.resume(co)");
			LikeLua("false | c:1: 42 | string", "local a, b = coroutine.resume(coroutine.create(function() error(42) end)) return a, b, type(b)");

			Assert.AreEqual("false | c:(1,57-62): x", Run("return coroutine.resume(coroutine.create(function() error('x') end))", false));
		}

		[Test]
		public void CoroutineResume_ErrorWithoutLuaCodeHasNoPosition()
		{
			LikeLua("false | msg", "return coroutine.resume(coroutine.create(error), 'msg')");
			LikeLua("true | false | x", "return coroutine.resume(coroutine.create(pcall), error, 'x')");
			LikeLua("false | cannot resume dead coroutine", "local co = coroutine.create(function() end) coroutine.resume(co) return coroutine.resume(co)");
			LikeLua("false | cannot resume non-suspended coroutine", "return coroutine.resume(coroutine.running())");
		}

		[Test]
		public void CoroutineWrap_AddsThePositionOfEachCallOnce()
		{
			LikeLua("false | c:2: c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n f() end)");
			LikeLua("false | c:4: c:2: c:1: x", "local f = coroutine.wrap(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return pcall(function()\n\n f() end)");
			LikeLua("false | c:2: c:1: x", "local co = coroutine.create(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return coroutine.resume(co)");
			LikeLua("false | c:2: c:1: gen", "local f = coroutine.wrap(function() coroutine.yield(1) error('gen') end) return pcall(function()\n for x in f do end end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x', 0) end) return pcall(function() f() end)");
			LikeLua("false | c:1: 42 | string", "local f = coroutine.wrap(function() error(42, 0) end) local ok, m = pcall(function() f() end) return ok, m, type(m)");
			LikeLua("false | c:1: cannot resume dead coroutine", "local f = coroutine.wrap(function() end) f() return pcall(function() f() end)");
			LikeLua("false | Hc:1: c:1: x", "local f = coroutine.wrap(function() error('x') end) return xpcall(function() f() end, function(m) return 'H' .. m end)");
		}

		// C# code calls the function: there is no call in Lua code to name.
		[Test]
		public void CoroutineWrap_CalledFromCSharpKeepsThePositionInTheCoroutine()
		{
			LikeLua("false | c:1: x", "return pcall(coroutine.wrap(function() error('x') end))");
			LikeLua("true | false | c:2: c:1: x", "local f = coroutine.wrap(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return pcall(pcall, f)");
			LikeLua("false | Hc:1: x", "return xpcall(coroutine.wrap(function() error('x') end), function(m) return 'H' .. m end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n table.sort({ 3, 2, 1 }, f) end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n string.gsub('abc', '.', f) end)");
			LikeLua("false | cannot resume dead coroutine", "local f = coroutine.wrap(function() end) f() return pcall(f)");
			LikeLua("false | m", "return pcall(coroutine.wrap(error), 'm')");
		}

		[Test]
		public void Coroutines_PassErrorValuesThatAreNotStringsByIdentity()
		{
			LikeLua("false | true", "local t = {} local ok, e = coroutine.resume(coroutine.create(function() error(t) end)) return ok, e == t");
			LikeLua("false | true", "local t = {} local f = coroutine.wrap(function() coroutine.wrap(function() error(t) end)() end) local ok, e = pcall(function() f() end) return ok, e == t");
			LikeLua("false | nil", "local f = coroutine.wrap(function() error() end) return pcall(function() f() end)");
		}

		// The error comes from Lua code below the C# function that pcall calls.
		[Test]
		public void Pcall_OfACSharpFunctionKeepsThePosition()
		{
			LikeLua("false | c:1: x", "return pcall(table.sort, { 3, 2, 1 }, function() error('x') end)");
			LikeLua("false | c:1: x", "return pcall(string.gsub, 'abc', '.', function() error('x') end)");
			LikeLua("false | wrong number of arguments to 'insert'", "return pcall(table.insert, {})");
		}

		[Test]
		public void Pcall_OfErrorCountsPcallAsALevel()
		{
			LikeLua("false | x", "return pcall(error, 'x')");
			LikeLua("false | x", "return pcall(error, 'x', 1)");
			LikeLua("false | c:2: x", "return pcall(function()\n local ok, e = pcall(error, 'x', 2) error(e, 0) end)");
			LikeLua("true | false | c:1: x", "return pcall(function() return xpcall(error, function(m) return m end, 'x', 2) end)");
		}

		[Test]
		public void HostSeesThePositionsOfAWrappedCoroutinesError()
		{
			var script = new Script(CoreModules.Preset_Complete);
			var ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local f = coroutine.wrap(function() error('x') end)\nf()", null, "c"));
			Assert.AreEqual("c:(2,1-3): c:(1,41-46): x", ex.DecoratedMessage);
		}
	}
}
