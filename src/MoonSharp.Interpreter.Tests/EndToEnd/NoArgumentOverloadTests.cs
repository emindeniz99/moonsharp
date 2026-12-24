using System.Threading;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// Every public method that takes "params DynValue[]" and has a twin with "params object[]", called without Lua
	// arguments. The C# compilers of Unity 2021.3 to 6000.0 call that ambiguous (CS0121) when no overload without
	// params is there; the compiler of the .NET SDK takes the DynValue one. UnityTestSources compiles this file with an
	// older compiler (-p:UnityCompiler), so a new pair without such an overload stops the build there.
	[TestFixture]
	public class NoArgumentOverloadTests
	{
		[Test]
		public void NoArguments_EveryCallCompilesAndRuns()
		{
			Script s = new Script();
			DynValue f = s.LoadString("return 7");
			object asObject = f;
			CancellationToken token = CancellationToken.None;

			Assert.AreEqual(7, s.Call(f).Number);
			Assert.AreEqual(7, s.Call(asObject).Number);
			Assert.AreEqual(7, f.Function.Call().Number);
			Assert.AreEqual(7, s.CreateCoroutine(f).Coroutine.Resume().Number);

			Assert.AreEqual(7, f.Function.CallAsync().Result.Number);
			Assert.AreEqual(7, f.Function.CallAsync(token).Result.Number);
			Assert.AreEqual(7, s.CallAsync(f).Result.Number);
			Assert.AreEqual(7, s.CallAsync(f, token).Result.Number);
			Assert.AreEqual(7, s.CallAsync(asObject).Result.Number);
			Assert.AreEqual(7, s.CallAsync(asObject, token).Result.Number);
			Assert.AreEqual(7, s.CreateCoroutine(f).Coroutine.ResumeAsync().Result.Number);
			Assert.AreEqual(7, s.CreateCoroutine(f).Coroutine.ResumeAsync(token).Result.Number);

			// With the context of a C# function that a script calls.
			s.Globals["inner"] = DynValue.NewCallback((context, args) =>
				DynValue.NewTuple(s.CreateCoroutine(f).Coroutine.Resume(context), s.CreateCoroutine(f).Coroutine.ResumeAsync(context).Result));
			Assert.AreEqual(14, s.DoString("local a, b = inner() return a + b").Number);
		}
	}
}
