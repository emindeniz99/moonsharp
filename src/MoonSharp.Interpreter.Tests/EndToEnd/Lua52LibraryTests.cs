using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Differences that random calls of the standard library showed between MoonSharp and Lua 5.2.4
	/// (src/DevTools/Research/Lua52/programs/library.py), each cut down. Every expected value is what lua5.2 gives
	/// for the same script, unless a comment says otherwise.
	/// </summary>
	[TestFixture]
	public class Lua52LibraryTests
	{
		// put(...) writes its arguments, numbers with every digit; fail(f, ...) writes the message of an error.
		static void Check(string expected, string code)
		{
			Assert.AreEqual(expected, new Script(CoreModules.Preset_Complete).DoString(@"
				local out = {}
				local function put(...)
					local t = table.pack(...)
					for i = 1, t.n do t[i] = type(t[i]) == 'number' and string.format('%.17g', t[i]) or tostring(t[i]) end
					out[#out + 1] = table.concat(t, ' ')
				end
				local function fail(...) out[#out + 1] = select(2, pcall(...)) end
				" + code + "\nreturn table.concat(out, '|')").String);
		}

		// The level went into the stack trace as a fraction: pcall(error, 'm', 5e-324) ended the host with an
		// IndexOutOfRangeException. Lua cuts the fraction, and level 0 adds no position and leaves a number as it is.
		[Test]
		public void Error_CutsTheFractionOfItsLevel()
		{
			Check("m|m|m|m number number", @"
				fail(error, 'm', 5e-324)
				fail(error, 'm', 0.5)
				fail(function() error('m', 0.9) end)
				put('m', type(select(2, pcall(error, 5, 0.5))), type(select(2, pcall(error, 5, 1/0))))");
		}
	}
}
