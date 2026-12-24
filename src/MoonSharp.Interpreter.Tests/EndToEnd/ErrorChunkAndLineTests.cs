using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// InterpreterException.ChunkName and Line: the position the interpreter gave an error, for hosts, which must
	/// not read it from the text of the message: a script writes that.
	/// </summary>
	[TestFixture]
	public class ErrorChunkAndLineTests
	{
		static InterpreterException Error(string code)
		{
			Script s = new Script(CoreModules.Preset_Default);
			return Assert.Catch<InterpreterException>(() => s.DoString(code, null, "main.lua"));
		}

		static void AssertAt(int line, string code)
		{
			InterpreterException ex = Error(code);
			Assert.AreEqual("main.lua", ex.ChunkName, code);
			Assert.AreEqual(line, ex.Line, code);
		}

		[Test]
		public void AnErrorHasThePositionThatItsMessageShows()
		{
			AssertAt(2, "\nerror('boom')");
			AssertAt(4, "local function f()\n error('boom', 2) end\n\nf()");
			AssertAt(3, "\n\nlocal t = nil return t.x");
			AssertAt(2, "\nassert(false, 'no')");
			AssertAt(2, "\nstring.rep()");
			AssertAt(3, "x = 1\ny = 2\nz = = 3");
			AssertAt(2, "\nlocal f = assert(load('x = = 1', 'inner'))");
		}

		[Test]
		public void TheErrorInACoroutineKeepsItsLine()
		{
			AssertAt(2, "local f = coroutine.wrap(function()\n error('inside') end)\nf()");
		}

		[Test]
		public void ATextThatLooksLikeAPositionIsNotOne()
		{
			foreach (string code in new[]
			{
				"error('evil.lua:(99,1-2): fake', 0)",
				"local ok, m = pcall(error, 'deep') error(m, 0)",
				"local ok, m = pcall(function() error('deep') end) error(m, 0)",
				"local f, m = load('x = = 1', 'inner') error(m, 0)",
			})
			{
				InterpreterException ex = Error(code);
				Assert.IsNull(ex.ChunkName, code);
				Assert.AreEqual(0, ex.Line, code);
			}

			// With a level, the position is that of the level, whatever the text says.
			AssertAt(2, "\nerror('evil.lua:(99,1-2): fake')");
		}
	}
}
