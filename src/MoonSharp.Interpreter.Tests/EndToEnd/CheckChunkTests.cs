using System.IO;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Script.CheckString and CheckStream compile a chunk and keep nothing of it, so a Script with a memory
	/// limit can check any number of chunks.
	/// </summary>
	[TestFixture]
	public class CheckChunkTests
	{
		const long Limit = 8 * 1024 * 1024;

		// 24 KB: seven loads of it do not fit into 8 MB.
		static string Big()
		{
			var sb = new StringBuilder("do\n");

			for (int i = 0; i < 2000; i++)
				sb.Append('g').Append(i).Append(" = ").Append(i).Append('\n');

			return sb.Append("end").ToString();
		}

		[Test]
		public void AThousandChecksFitWhereSevenLoadsDoNot()
		{
			string big = Big();
			Script s = new Script(CoreModules.Preset_Default);
			s.MemoryLimit = Limit;
			long before = s.MeasureMemory();
			int sources = s.SourceCodeCount;

			for (int i = 0; i < 1000; i++)
				s.CheckString(big, "big.lua");

			Assert.AreEqual(before, s.MeasureMemory());
			Assert.AreEqual(sources, s.SourceCodeCount);

			Script loads = new Script(CoreModules.Preset_Default);
			loads.MemoryLimit = Limit;
			Assert.Throws<ScriptRuntimeException>(() => { for (int i = 0; i < 1000; i++) loads.Globals[i] = loads.LoadString(big, null, "big.lua"); });
		}

		[Test]
		public void TheChunksAroundACheckRun()
		{
			Script s = new Script(CoreModules.Preset_Default);
			DynValue first = s.LoadString("return function(x) return x + 1 end");
			s.CheckString("return function(x) return x * 100 end");
			DynValue second = s.LoadString("return function(x) return x + 2 end");
			s.CheckString("local a, b = 1, 2 return a + b");

			Assert.AreEqual(11, s.Call(s.Call(first), 10).Number);
			Assert.AreEqual(12, s.Call(s.Call(second), 10).Number);
			Assert.AreEqual(3, s.DoString("return 1 + 2").Number);
		}

		[Test]
		public void ACheckThrowsWhatALoadThrows()
		{
			Script s = new Script(CoreModules.Preset_Default);
			long before = s.MeasureMemory();
			var ex = Assert.Throws<SyntaxErrorException>(() => s.CheckString("x = = 1", "bad.lua"));

			StringAssert.StartsWith("bad.lua:(1,4-5):", ex.DecoratedMessage);
			Assert.AreEqual(before, s.MeasureMemory());
			Assert.AreEqual(5, s.DoString("return 5").Number); // the next load is not a check
			Assert.Less(before, s.MeasureMemory());
		}

		[Test]
		public void ADumpIsCheckedAndNotKept()
		{
			Script s = new Script(CoreModules.Preset_Default);
			var dump = new MemoryStream();
			s.Dump(s.LoadString("local t = {} for i = 1, 10 do t[i] = i end return #t"), dump);
			long before = s.MeasureMemory();
			int sources = s.SourceCodeCount;

			for (int i = 0; i < 100; i++)
			{
				dump.Position = 0;
				s.CheckStream(dump, "dump");
			}

			Assert.AreEqual(before, s.MeasureMemory());
			Assert.AreEqual(sources, s.SourceCodeCount);

			dump.Position = 0;
			Assert.AreEqual(10, s.Call(s.LoadStream(dump)).Number);

			var cut = new MemoryStream(dump.ToArray(), 0, (int)dump.Length / 2);
			Assert.Throws<SyntaxErrorException>(() => s.CheckStream(cut, "cut"));
			Assert.AreEqual(sources + 1, s.SourceCodeCount);
		}
	}
}
