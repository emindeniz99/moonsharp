using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using NUnit.Framework;

namespace DotNetCoreTestRunner
{
	// Here and not in the shared tests: netstandard2.0 and net45 have no ValueTask. The interpreter has no reference
	// to it either and finds it by its GetAwaiter, as it finds Unity's Awaitable and UniTask.
	//
	// In a trimmed program reflection finds GetAwaiter only when something keeps it. NativeAOT does not keep it for
	// code that awaits the type: without the DynamicDependency lines the three tests failed under nativeaot.sh, and
	// Stripped() shows what a script gets then. Generated bindings await in typed code and need nothing.
	[TestFixture]
	public class ValueTaskTests
	{
		const DynamicallyAccessedMemberTypes Members = DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

		// An awaitable that only a script awaits: nothing keeps its GetAwaiter in a trimmed program.
		public struct OwnTask
		{
			public TaskAwaiter<int> GetAwaiter() { return Task.FromResult(5).GetAwaiter(); }
		}

		public class Work
		{
			public readonly TaskCompletionSource<string> Text = new TaskCompletionSource<string>();
			public readonly TaskCompletionSource<bool> End = new TaskCompletionSource<bool>();

			public ValueTask<int> Done() { return new ValueTask<int>(42); }
			public ValueTask<string> Later() { return new ValueTask<string>(Text.Task); }
			public ValueTask Nothing() { return new ValueTask(End.Task); }
			public OwnTask Stripped() { return new OwnTask(); }
		}

		[DynamicDependency(Members, typeof(ValueTask))]
		[DynamicDependency(Members, typeof(ValueTask<int>))]
		[DynamicDependency(Members, typeof(ValueTask<string>))]
		[DynamicDependency(Members, typeof(ValueTaskAwaiter))]
		[DynamicDependency(Members, typeof(ValueTaskAwaiter<int>))]
		[DynamicDependency(Members, typeof(ValueTaskAwaiter<string>))]
		static Script NewScript(Work work)
		{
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

		[Test]
		public void ValueTask_WhoseGetAwaiterWasStrippedSaysWhatToDo()
		{
			Script script = NewScript(new Work());

			// Found by a JIT, gone in a NativeAOT program.
			if (RuntimeFeature.IsDynamicCodeSupported)
			{
				Assert.AreEqual(5, script.DoString("return work:Stripped()").Number);
				return;
			}

			var error = Assert.Throws<ScriptRuntimeException>(() => script.DoString("return work:Stripped()"));
			StringAssert.Contains("Work.Stripped returns DotNetCoreTestRunner.ValueTaskTests+OwnTask, whose GetAwaiter was removed by code stripping", error.Message);
			StringAssert.Contains("use generated bindings", error.Message);
		}
	}
}
