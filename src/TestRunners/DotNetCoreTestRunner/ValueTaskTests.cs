using System;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using NUnit.Framework;

namespace DotNetCoreTestRunner
{
	// Here and not in the shared tests: netstandard2.0 and net45 have no ValueTask. The interpreter has no reference
	// to it either and finds it by its GetAwaiter, as it finds Unity's Awaitable and UniTask.
	//
	// In a trimmed program (NativeAOT here, a stripped IL2CPP player) reflection finds GetAwaiter only when some C# code
	// awaits that type. Without Kept() these tests fail under nativeaot.sh: the method returns a ValueTask<int> that is
	// "not registered". Generated bindings await in typed code and need nothing.
	[TestFixture]
	public class ValueTaskTests
	{
		public class Work
		{
			public readonly TaskCompletionSource<string> Text = new TaskCompletionSource<string>();
			public readonly TaskCompletionSource<bool> End = new TaskCompletionSource<bool>();

			public ValueTask<int> Done() { return new ValueTask<int>(42); }
			public ValueTask<string> Later() { return new ValueTask<string>(Text.Task); }
			public ValueTask Nothing() { return new ValueTask(End.Task); }
		}

		static async Task<string> Kept(Work work)
		{
			await work.Nothing();
			return await work.Later() + await work.Done();
		}

		static Script NewScript(Work work)
		{
			var kept = new Work();
			kept.Text.SetResult("");
			kept.End.SetResult(true);
			Assert.AreEqual("42", Kept(kept).Result);

			UserData.RegisterType<Work>(InteropAccessMode.Reflection);
			var script = new Script();
			script.Globals["work"] = work;
			return script;
		}

		[Test]
		public void ValueTask_ThatIsDoneIsAResult()
		{
			Assert.AreEqual(43, NewScript(new Work()).DoString("return work:Done() + 1").Number);
		}

		[Test]
		public void ValueTask_ThatIsNotDoneIsAWait()
		{
			var work = new Work();
			Task<DynValue> call = NewScript(work).DoStringAsync("local text = work:Later() work:Nothing() return text .. '!'");

			Assert.IsFalse(call.IsCompleted);
			work.Text.SetResult("late");
			Assert.IsFalse(call.IsCompleted);
			work.End.SetResult(true);
			Assert.AreEqual("late!", call.Result.String);
		}

		[Test]
		public void ValueTask_ThatFailsIsAnErrorOfTheScript()
		{
			var work = new Work();
			Task<DynValue> call = NewScript(work).DoStringAsync("local ok, message = pcall(function() work:Nothing() end) return ok, message");

			work.End.SetException(new InvalidOperationException("no luck"));
			Assert.IsFalse(call.Result.Tuple[0].Boolean);
			StringAssert.Contains("no luck", call.Result.Tuple[1].String);
		}
	}
}
