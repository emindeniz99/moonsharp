using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What a test completes by hand: a type with the awaiter pattern that the interpreter does not know, as
	/// ValueTask, Unity's Awaitable and UniTask are. A struct with a struct awaiter, as two of those.
	/// </summary>
	public struct Manual<T>
	{
		public sealed class Source
		{
			public bool Done;
			public T Result;
			public Exception Error;
			public Action Continuation;

			public Manual<T> Awaitable { get { return new Manual<T>(this); } }

			public void Complete(T result)
			{
				Result = result;
				Done = true;

				if (Continuation != null)
					Continuation();
			}

			public void Fail(Exception error)
			{
				Error = error;
				Done = true;

				if (Continuation != null)
					Continuation();
			}
		}

		readonly Source m_Source;

		public Manual(Source source) { m_Source = source; }

		public Awaiter GetAwaiter() { return new Awaiter(m_Source); }

		public struct Awaiter : INotifyCompletion
		{
			readonly Source m_Source;

			public Awaiter(Source source) { m_Source = source; }

			public bool IsCompleted { get { return m_Source.Done; } }

			public void OnCompleted(Action continuation) { m_Source.Continuation = continuation; }

			public T GetResult()
			{
				if (m_Source.Error != null)
					throw m_Source.Error;

				return m_Source.Result;
			}
		}
	}

	/// <summary>The same without a result, as ValueTask and Awaitable.</summary>
	public struct ManualVoid
	{
		readonly Manual<int>.Source m_Source;

		public ManualVoid(Manual<int>.Source source) { m_Source = source; }

		public Awaiter GetAwaiter() { return new Awaiter(m_Source); }

		public struct Awaiter : INotifyCompletion
		{
			readonly Manual<int>.Source m_Source;

			public Awaiter(Manual<int>.Source source) { m_Source = source; }

			public bool IsCompleted { get { return m_Source.Done; } }

			public void OnCompleted(Action continuation) { m_Source.Continuation = continuation; }

			public void GetResult()
			{
				if (m_Source.Error != null)
					throw m_Source.Error;
			}
		}
	}

	public class AwaitItem
	{
		public string Name { get; set; }
	}

	/// <summary>
	/// A service of a game whose methods return tasks. The test completes them by hand.
	/// </summary>
	public class AwaitService
	{
		public TaskCompletionSource<string> Text = new TaskCompletionSource<string>();
		public TaskCompletionSource<int> Number = new TaskCompletionSource<int>();
		public TaskCompletionSource<double> Real = new TaskCompletionSource<double>();
		public TaskCompletionSource<bool> Flag = new TaskCompletionSource<bool>();
		public TaskCompletionSource<AwaitItem> Item = new TaskCompletionSource<AwaitItem>();
		public TaskCompletionSource<long> Long = new TaskCompletionSource<long>();
		public TaskCompletionSource<DynValue> Value = new TaskCompletionSource<DynValue>();
		public Manual<string>.Source ManualText = new Manual<string>.Source();
		public Manual<int>.Source ManualNumber = new Manual<int>.Source();
		public Manual<int>.Source ManualNothing = new Manual<int>.Source();
		public static TaskCompletionSource<string> Shared = new TaskCompletionSource<string>();
		public string LastKey;

		public Task<string> GetText(string key) { LastKey = key; return Text.Task; }
		public Task<int> GetNumber() { return Number.Task; }
		public Task<double> GetReal() { return Real.Task; }
		public Task<bool> GetFlag() { return Flag.Task; }
		public Task<AwaitItem> GetItem() { return Item.Task; }
		public Task<long> GetLong() { return Long.Task; }
		public Task<DynValue> GetValue() { return Value.Task; }
		public Task Wait() { return Text.Task; }
		public Task<string> Done(string text) { return Task.FromResult(text + "!"); }
		public Task<string> Nothing() { return null; }
		public Manual<string> GetManualText() { return ManualText.Awaitable; }
		public Manual<int> GetManualNumber() { return ManualNumber.Awaitable; }
		public ManualVoid ManualWait() { return new ManualVoid(ManualNothing); }
		public static Task<string> GetShared() { return Shared.Task; }

		// overloads: the task of the one that the arguments choose
		public Task<string> Pick(string a) { return Task.FromResult("string " + a); }
		public Task<string> Pick(double a, double b) { return Task.FromResult("numbers " + (a + b)); }

		public string Plain(string text) { return text + "?"; }
	}

	[TestFixture]
	public class AwaitInteropTests
	{
		// The three ways of reflection, and null for the descriptors that the source generator wrote.
		static readonly InteropAccessMode?[] s_Modes = { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized, null };

		static void WithService(InteropAccessMode? mode, Action<Script, AwaitService> test)
		{
			UserData.UnregisterType<AwaitService>();
			UserData.UnregisterType<AwaitItem>();

			if (mode != null)
			{
				UserData.RegisterType<AwaitService>(mode.Value);
				UserData.RegisterType<AwaitItem>(mode.Value);
			}
			else
			{
				UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(AwaitService)));
				UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(AwaitItem)));
			}

			try
			{
				Script script = new Script(CoreModules.Preset_Complete);
				AwaitService service = new AwaitService();
				script.Globals["service"] = service;
				script.Globals["Service"] = typeof(AwaitService);
				test(script, service);
			}
			finally
			{
				UserData.UnregisterType<AwaitService>();
				UserData.UnregisterType<AwaitItem>();
			}
		}

		static string Name(InteropAccessMode? mode)
		{
			return mode == null ? "generated" : mode.ToString();
		}

		[Test]
		public void AwaitInterop_AMethodThatReturnsATaskWaits()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					Task<DynValue> run = script.DoStringAsync("return service:GetText('k') .. service.Plain('x')");

					Assert.IsFalse(run.IsCompleted, Name(mode));
					Assert.AreEqual("k", service.LastKey);
					service.Text.SetResult("page");
					Assert.AreEqual("pagex?", run.Result.String, Name(mode));
				});
			}
		}

		[Test]
		public void AwaitInterop_ResultsOfEveryKind()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					Task<DynValue> run = script.DoStringAsync(@"
						local n, r, f, item, long, v = service:GetNumber(), service:GetReal(), service:GetFlag(), service:GetItem(), service:GetLong(), service:GetValue()
						return n, r, f, item.Name, long, v.x, select('#', service:Wait())");

					service.Number.SetResult(42);
					service.Real.SetResult(1.5);
					service.Flag.SetResult(true);
					service.Item.SetResult(new AwaitItem { Name = "sword" });
					service.Long.SetResult(1L << 40);
					Table table = new Table(script);
					table["x"] = "table";
					service.Value.SetResult(DynValue.NewTable(table));
					Assert.IsFalse(run.IsCompleted, Name(mode));
					service.Text.SetResult("unused");

					DynValue[] results = run.Result.Tuple;
					Assert.AreEqual(42, results[0].Number);
					Assert.AreEqual(1.5, results[1].Number);
					Assert.AreEqual(true, results[2].Boolean);
					Assert.AreEqual("sword", results[3].String);
					Assert.AreEqual((double)(1L << 40), results[4].Number);
					Assert.AreEqual("table", results[5].String);
					Assert.AreEqual(0, results[6].Number, "a Task without a result gives no value");
				});
			}
		}

		[Test]
		public void AwaitInterop_ATaskThatIsDoneNeedsNoAsyncCall()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					Assert.AreEqual("a!", script.DoString("return service:Done('a')").String, Name(mode));
					Assert.AreEqual("string a|numbers 3", script.DoString("return service:Pick('a') .. '|' .. service:Pick(1, 2)").String);
					Assert.IsTrue(script.DoString("return service:Nothing()").IsNil(), "a null task is nil");

					ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("return service:GetText('k')"));
					StringAssert.Contains("attempt to wait for a task in a call that cannot wait", ex.Message);
				});
			}
		}

		[Test]
		public void AwaitInterop_AnExceptionOfTheTaskIsAScriptError()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					Task<DynValue> run = script.DoStringAsync("local ok, err = pcall(service.GetText, service, 'k') return tostring(ok) .. ' ' .. err");
					service.Text.SetException(new InvalidOperationException("no network"));
					StringAssert.StartsWith("false ", run.Result.String);
					StringAssert.Contains("no network", run.Result.String);
				});
			}
		}

		[Test]
		public void AwaitInterop_AStaticMethod()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					AwaitService.Shared = new TaskCompletionSource<string>();
					Task<DynValue> run = script.DoStringAsync("return Service.GetShared()");
					Assert.IsFalse(run.IsCompleted);
					AwaitService.Shared.SetResult("static");
					Assert.AreEqual("static", run.Result.String);
				});
			}
		}

		[Test]
		public void AwaitInterop_ATypeWithTheAwaiterPatternWaits()
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				WithService(mode, (script, service) =>
				{
					Task<DynValue> run = script.DoStringAsync("return service:GetManualText() .. service:GetManualNumber() .. select('#', service:ManualWait())");

					Assert.IsFalse(run.IsCompleted, Name(mode));
					service.ManualText.Complete("m");
					service.ManualNumber.Complete(7);
					Assert.IsFalse(run.IsCompleted, Name(mode));
					service.ManualNothing.Complete(0);
					Assert.AreEqual("m70", run.Result.String, Name(mode));
				});

				WithService(mode, (script, service) =>
				{
					Task<DynValue> run = script.DoStringAsync("local ok, err = pcall(service.GetManualText, service) return err");
					service.ManualText.Fail(new InvalidOperationException("pattern failed"));
					StringAssert.Contains("pattern failed", run.Result.String);

					// done already: no wait
					service.ManualNumber.Complete(9);
					Assert.AreEqual(9, script.DoString("return service:GetManualNumber()").Number);
				});
			}
		}

		public class Cached
		{
			static readonly Task<string> s_Text = Task.FromResult("cached");
			static readonly Task<double> s_Number = Task.FromResult(1.5);
			static readonly Task s_Nothing = Task.FromResult(0);

			public Task<string> Text() { return s_Text; }
			public Task<double> Number() { return s_Number; }
			public Task Nothing() { return s_Nothing; }
			public override string ToString() { return "cached"; }
		}

		// Called in a loop, so that the garbage of one call can be told from that of the loop.
		static double BytesPerCall(Script script, string call)
		{
			DynValue loop = script.LoadString("local n = ... for i = 1, n do " + call + " end");
			return AllocationBudgetTests.BytesPerIteration(n => script.Call(loop, DynValue.NewNumber(n)), 2000);
		}

		[Test]
		public void AwaitInterop_ATaskThatIsDoneMakesNoGarbage()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			UserData.RegisterType<Cached>(InteropAccessMode.Reflection);

			try
			{
				Script script = new Script();
				script.Globals["c"] = new Cached();
				Task<string> text = Task.FromResult("cached");
				Task nothing = Task.FromResult(0);
				script.Globals["text"] = DynValue.NewCallback((ctx, args) => ctx.Await(text));
				script.Globals["nothing"] = DynValue.NewCallback((ctx, args) => ctx.Await(nothing));

				script.Globals["same"] = DynValue.NewCallback((ctx, args) => ctx.Return("cached"));

				// A callback: what the same call makes without a task.
				double callback = BytesPerCall(script, "local s = same()");
				Assert.AreEqual(callback, BytesPerCall(script, "local s = text()"), "ctx.Await(Task<string>)");
				Assert.AreEqual(callback, BytesPerCall(script, "nothing()"), "ctx.Await(Task)");

				// A reflected method: the same.
				double plain = BytesPerCall(script, "local s = c:ToString()");
				Assert.AreEqual(plain, BytesPerCall(script, "local s = c:Text()"), "Task<string>");
				Assert.AreEqual(plain, BytesPerCall(script, "local x = c:Number()"), "Task<double>");
				Assert.AreEqual(plain, BytesPerCall(script, "c:Nothing()"), "Task");
			}
			finally
			{
				UserData.UnregisterType<Cached>();
			}
		}

		// Work that makes no object of its own, so that a measurement shows what the wait itself makes.
		sealed class Reusable : ScriptAwaitable
		{
			public bool Done;
			public Action Continuation;

			public override bool IsCompleted { get { return Done; } }
			public override void OnCompleted(Action continuation) { Continuation = continuation; }
			public override DynValue GetResult(Script script) { return DynValue.Void; }
		}

		/// <summary>
		/// What one wait costs on top of the work itself: the request (two objects, 80 bytes on 64-bit .NET). The
		/// driver of CallAsync, its task and its continuation are made once per call that waits, not per wait.
		/// </summary>
		[Test]
		public void AwaitInterop_AWaitMakesOneRequest()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			Script script = new Script();
			Reusable work = new Reusable();
			script.Globals["wait"] = DynValue.NewCallback((ctx, args) =>
			{
				work.Done = false;
				return ctx.Await(work);
			});
			script.Globals["same"] = DynValue.NewCallback((ctx, args) => DynValue.Void);
			DynValue waits = script.LoadString("local n = ... for i = 1, n do wait() end");
			DynValue calls = script.LoadString("local n = ... for i = 1, n do same() end");

			Func<DynValue, Action<long>> run = loop => n =>
			{
				Task<DynValue> task = script.CallAsync(loop, DynValue.NewNumber(n));

				while (!task.IsCompleted)
				{
					work.Done = true;
					work.Continuation();
				}
			};

			double perCall = AllocationBudgetTests.BytesPerIteration(run(calls), 2000);
			double perWait = AllocationBudgetTests.BytesPerIteration(run(waits), 2000);

			Assert.LessOrEqual(perWait - perCall, 80, "bytes for one wait");
			Assert.Greater(perWait - perCall, 0, "the measurement sees the request");
		}

		[Test]
		public void AwaitInterop_ADelegateThatReturnsATaskWaits()
		{
			Script script = new Script();
			var pending = new Dictionary<string, TaskCompletionSource<string>>();
			script.Globals["get"] = (Func<string, Task<string>>)(key =>
			{
				pending[key] = new TaskCompletionSource<string>();
				return pending[key].Task;
			});
			var manual = new Manual<string>.Source();
			script.Globals["manual"] = (Func<Manual<string>>)(() => manual.Awaitable);

			Task<DynValue> run = script.DoStringAsync("return get('a') .. get('b') .. manual()");
			pending["a"].SetResult("1");
			pending["b"].SetResult("2");
			manual.Complete("3");
			Assert.AreEqual("123", run.Result.String);
		}

		[Test]
		public void AwaitInterop_AnAsyncMethodOfCSharp()
		{
			Script script = new Script();
			var gate = new TaskCompletionSource<int>();
			script.Globals["twice"] = (Func<int, Task<int>>)(async n => n * 2 + await gate.Task);
			script.Globals["nothing"] = (Func<Task>)(async () => { await gate.Task; });

			Task<DynValue> run = script.DoStringAsync("return twice(20) + select('#', nothing())");
			Assert.IsFalse(run.IsCompleted);
			gate.SetResult(2);
			Assert.AreEqual(42, run.Result.Number);
		}
	}
}
