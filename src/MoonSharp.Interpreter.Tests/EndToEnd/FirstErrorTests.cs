using System;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	static class FirstErrorExtensions
	{
		public static int ExtendedFirstError(this FirstErrorTests.Host host) { return 1; }
	}

	/// <summary>The errors a new user of the library meets first say what to do about them.</summary>
	[TestFixture]
	public class FirstErrorTests
	{
		class NotRegistered { }

		internal class Host
		{
			string Secret() { return "s"; }
			public string Open() { return Secret(); }
			public int OneNumber(int n) { return n * 2; }
			public int Pick(int n) { return n; }
			public int Pick(string s) { return s.Length; }
			public Task Wait() { return Task.Delay(1); }
		}

		static Script NewScript()
		{
			UserData.RegisterType<Host>();
			Script s = new Script();
			s.Globals["host"] = new Host();
			return s;
		}

		static string MessageOf(Action code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => code()).Message;
		}

		[Test]
		public void FirstError_UnregisteredTypeNamesTheTypeAndTheCall()
		{
			string expected = "cannot convert clr type " + typeof(NotRegistered) + ": it is not registered, call UserData.RegisterType for it first";
			Script s = new Script();

			Assert.AreEqual(expected, MessageOf(() => s.Globals["x"] = new NotRegistered()));
			Assert.AreEqual(expected, MessageOf(() => s.Globals["X"] = typeof(NotRegistered)));
		}

		[Test]
		public void FirstError_PrivateMember()
		{
			StringAssert.EndsWith(": it has no public member of that name", MessageOf(() => NewScript().DoString("host:Secret()")));
		}

		[Test]
		public void FirstError_MissingArgument()
		{
			Assert.AreEqual("cannot convert a void to a clr type System.Int32 (is an argument missing?)",
				MessageOf(() => NewScript().DoString("host:OneNumber()")));
			Assert.AreEqual("function call doesn't match any overload of Pick", MessageOf(() => NewScript().DoString("host:Pick({})")));
		}

		// The first call after an extension type is registered looks at the overloads again.
		[Test]
		public void FirstError_MissingArgumentAfterAnExtensionType()
		{
			Script s = NewScript();
			s.DoString("host:OneNumber(1)");
			UserData.RegisterExtensionType(typeof(FirstErrorExtensions));

			Assert.AreEqual("cannot convert a void to a clr type System.Int32 (is an argument missing?)",
				MessageOf(() => s.DoString("host:OneNumber()")));
		}

		[Test]
		public void FirstError_AsyncFunction()
		{
			StringAssert.StartsWith("cannot convert clr type System.Threading.Tasks.Task: a script cannot wait for an async function",
				MessageOf(() => NewScript().DoString("host:Wait()")));
		}

		[Test]
		public void FirstError_RequireWithoutPaths()
		{
			Script s = new Script();
			s.Options.ScriptLoader = new FileSystemScriptLoader();

			StringAssert.Contains("\n\tno path to search: set ModulePaths of the script loader", MessageOf(() => s.DoString("require 'util'")));
		}

		[Test]
		public void FirstError_CallOfACoroutine()
		{
			Script s = new Script();
			DynValue co = s.DoString("return coroutine.create(function() end)");

			StringAssert.StartsWith("a thread value is not a function and has no __call metamethod, call Coroutine.Resume",
				Assert.Throws<ArgumentException>(() => s.Call(co)).Message);
		}

		[Test]
		public void FirstError_SecondThread()
		{
			Script s = new Script();
			Exception error = null;
			s.Globals["enter"] = (Action)(() =>
			{
				Thread t = new Thread(() => { try { s.DoString("return 1"); } catch (Exception e) { error = e; } });
				t.Start();
				t.Join();
			});

			s.DoString("enter()");
			Assert.IsTrue(error is InvalidOperationException);
			StringAssert.EndsWith("Use one Script for each thread, or a lock", error.Message);
		}

		// What .NET prints for an exception that nothing catches.
		[Test]
		public void FirstError_TextOfTheExceptionHasThePosition()
		{
			var error = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString("local t\nprint(t.x)", null, "main"));

			Assert.AreEqual("attempt to index local 't' (a nil value)", error.Message);
			StringAssert.StartsWith("MoonSharp.Interpreter.ScriptRuntimeException: main:(2,5-10): attempt to index local 't' (a nil value)", error.ToString());
		}
	}
}
