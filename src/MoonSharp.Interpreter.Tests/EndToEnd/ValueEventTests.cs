using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Events, above all those whose handlers get numbers, enums or structs (<c>event Action&lt;int&gt; ScoreChanged</c>):
	/// scripts did not find them, and nothing said so. Each test runs with the generated bindings and with reflection, and
	/// the rules also with an event of objects and with one that has too many parameters for a delegate of a function.
	/// </summary>
	[TestFixture]
	public class ValueEventTests
	{
		public enum Mood { Calm, Angry }

		[MoonSharpUserData]
		public struct Point { public int X; }

		public delegate void Four(int a, bool b, string c, Point d);
		public delegate void ByRef(ref int value);
		public delegate void Five(int a, int b, int c, int d, int e);

		[MoonSharpUserData]
		public class Game
		{
			public event Action<int> ScoreChanged;
			public event Action<string> Named;
			public event Action<string, string, string, string, string> Listed;
			public event Action<Mood> MoodChanged;
			public event Action<double?, long> Numbers;
			public event Four All;
			public event Func<int, int> Damage;
			public event ByRef Reference;
			public event Five Many;
			public static event Action<float> Tick;

			public int Accessors;
			Action<int> m_Counted;
			public event Action<int> Counted
			{
				add { Accessors++; if (Accessors == 1) throw new InvalidOperationException("add"); m_Counted += value; }
				remove { m_Counted -= value; }
			}

			public void Score(int n)
			{
				if (ScoreChanged != null) ScoreChanged(n);
				if (Named != null) Named(n.ToString());
				if (Listed != null) Listed(n.ToString(), null, null, null, null);
			}
			public void Feel(Mood m) { if (MoodChanged != null) MoodChanged(m); }
			public void Two(double? a, long b) { if (Numbers != null) Numbers(a, b); }
			public void Every() { if (All != null) All(1, true, "s", new Point { X = 4 }); }
			public int Hit(int n) { return Damage != null ? Damage(n) : -1; }
			public void Count(int n) { if (m_Counted != null) m_Counted(n); }
			public static void Beat(float f) { if (Tick != null) Tick(f); }
			[MoonSharpHidden] public bool Quiet { get { return ScoreChanged == null && Reference == null && Many == null; } }
			[MoonSharpHidden] public static bool StaticQuiet { get { return Tick == null; } }
		}

		static void Each(Action<Script, Game> test)
		{
			foreach (bool generated in new[] { true, false })
			{
				using (new RegistrySnapshot(typeof(Game), typeof(Point), typeof(Mood)))
				{
					MoonSharp.Generated.GeneratedUserData.RegisterDelegateTypes();
					UserData.UnregisterType<Game>();
					UserData.UnregisterType<Point>();
					UserData.UnregisterType<Mood>();

					if (generated)
						UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(Game)));
					else
						UserData.RegisterType<Game>();
					UserData.RegisterType<Point>();

					var game = new Game();
					var script = new Script();
					script.Globals["game"] = game;
					script.Globals["Game"] = typeof(Game);
					script.DoString("log = '' function put(...) for _, v in ipairs({...}) do log = log .. tostring(v) .. ' ' end end");
					test(script, game);
				}
			}
		}

		static void EachRule(Action<Script, Game, string> test)
		{
			foreach (string name in new[] { "ScoreChanged", "Named", "Listed" })
				Each((s, game) => test(s, game, name));
		}

		static void On(Script s, string name, string code)
		{
			s.DoString(code.Replace("EVENT", name));
		}

		static string Log(Script s)
		{
			string log = s.Globals.Get("log").String;
			s.Globals["log"] = "";
			return log.TrimEnd();
		}

		static string Error(Script s, string code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => s.DoString(code)).DecoratedMessage;
		}

		[Test]
		public void ValueEvent_HandlersGetTypedArguments()
		{
			Each((s, game) =>
			{
				s.DoString(@"
					game.ScoreChanged.add(function(n) put(n, math.type and 'five' or 'n') end)
					game.MoodChanged.add(function(m) put(m) end)
					game.Numbers.add(function(a, b) put(a == nil, b) end)
					game.All.add(function(...) local a, b, c, d = ... put(select('#', ...), a, b, c, d.X) end)
					Game.Tick.add(put)");
				game.Score(7);
				Assert.AreEqual(7, int.Parse(Log(s).Split(' ')[0]));
				game.Feel(Mood.Angry);
				Assert.AreEqual("1", Log(s), "an enum that is not registered is a number");
				game.Two(null, 5);
				Assert.AreEqual("true 5", Log(s));
				game.Every();
				Assert.AreEqual("4 1 true s 4", Log(s));
				Game.Beat(0.5f);
				Assert.AreEqual("0.5", Log(s));
				s.DoString("Game.Tick.remove(put)");
				Assert.IsTrue(Game.StaticQuiet);
			});
		}

		[Test]
		public void ValueEvent_ARegisteredEnumArrivesAsItsValue()
		{
			Each((s, game) =>
			{
				UserData.RegisterType<Mood>();
				s.Globals["Mood"] = typeof(Mood);
				s.DoString("game.MoodChanged.add(function(m) put(m == Mood.Angry) end)");
				game.Feel(Mood.Angry);
				Assert.AreEqual("true", Log(s));
			});
		}

		[Test]
		public void ValueEvent_AddedTwiceRunsTwiceAndRemoveTakesOne()
		{
			EachRule((s, game, name) =>
			{
				int before = 0, after = 0;
				game.ScoreChanged += n => before = n;
				game.Named += n => before = int.Parse(n);
				game.Listed += (n, b, c, d, e) => before = int.Parse(n);
				On(s, name, "function f(n) put(n) end game.EVENT.add(f) game.EVENT.add(f)");
				game.ScoreChanged += n => after = n;
				game.Named += n => after = int.Parse(n);
				game.Listed += (n, b, c, d, e) => after = int.Parse(n);
				game.Score(1);
				Assert.AreEqual("1 1", Log(s));
				On(s, name, "game.EVENT.remove(f)");
				game.Score(2);
				Assert.AreEqual("2", Log(s));
				On(s, name, "game.EVENT.remove(f) game.EVENT.remove(f) game.EVENT.remove(function() end)");
				game.Score(3);
				Assert.AreEqual("", Log(s));
				Assert.AreEqual(3, before);
				Assert.AreEqual(3, after);
			});
		}

		[Test]
		public void ValueEvent_RemoveTakesTheLastOfTwoAsInCSharp()
		{
			EachRule((s, game, name) =>
			{
				On(s, name, @"
					function f() put('f') end function g() put('g') end
					game.EVENT.add(f) game.EVENT.add(g) game.EVENT.add(f) game.EVENT.remove(f)");
				game.Score(1);
				Assert.AreEqual("f g", Log(s));
			});
		}

		[Test]
		public void ValueEvent_AHandlerThatThrowsReachesTheHostAndEndsTheEvent()
		{
			EachRule((s, game, name) =>
			{
				On(s, name, "game.EVENT.add(function() put('a') error('boom') end) game.EVENT.add(function() put('b') end)");
				StringAssert.Contains("boom", Assert.Throws<ScriptRuntimeException>(() => game.Score(1)).Message);
				Assert.AreEqual("a", Log(s));

				s.DoString("put(pcall(function() game:Score(1) end))");
				StringAssert.StartsWith("a false", Log(s));
			});
		}

		[Test]
		public void ValueEvent_AHandlerCanRemoveItselfWhileItRuns()
		{
			EachRule((s, game, name) =>
			{
				On(s, name, @"
					function once(n) put('once', n) game.EVENT.remove(once) end
					game.EVENT.add(once)
					game.EVENT.add(function(n) put('always', n) end)");
				game.Score(1);
				game.Score(2);
				Assert.AreEqual("once 1 always 1 always 2", Log(s));
			});
		}

		[Test]
		public void ValueEvent_AResultGoesToTheOneWhoRaisesIt()
		{
			Each((s, game) =>
			{
				Assert.AreEqual(-1, game.Hit(5));
				s.DoString("game.Damage.add(function(n) return n * 2 end)");
				Assert.AreEqual(10, game.Hit(5));
			});
		}

		[Test]
		public void ValueEvent_AnImpossibleHandlerIsAnErrorThatNamesTheEvent()
		{
			Each((s, game) =>
			{
				foreach (string name in new[] { "Reference", "Many" })
				{
					foreach (string call in new[] { "add", "remove" })
					{
						string error = Error(s, "game." + name + "." + call + "(function() end)");
						StringAssert.Contains("Game." + name + ": cannot convert a Lua function to delegate type", error);
						StringAssert.Contains("up to 4 parameters, none by reference", error);
						StringAssert.StartsWith("chunk_", error);
					}
				}

				StringAssert.Contains("function expected", Error(s, "game.ScoreChanged.add(1)"));
				Assert.IsTrue(game.Quiet);
			});
		}

		[Test]
		public void ValueEvent_AnAccessorThatThrowsReachesTheHostAndLeavesNoTrace()
		{
			Each((s, game) =>
			{
				Assert.Throws<InvalidOperationException>(() => s.DoString("game.Counted.add(put)"));
				game.Count(1);
				Assert.AreEqual("", Log(s));
				s.DoString("game.Counted.add(put)");
				game.Count(2);
				Assert.AreEqual("2", Log(s));
			});
		}

		static WeakReference SubscribeAndDrop(Script s, string name)
		{
			var game = new Game();
			s.Globals["other"] = game;
			On(s, name, "other.EVENT.add(put) other = nil");
			game.Score(1);
			return new WeakReference(game);
		}

		[Test]
		public void ValueEvent_TheScriptAndItsFunctionDoNotKeepTheSender()
		{
			EachRule((s, game, name) =>
			{
				// Several, since Mono's collector may take what is left on the stack for a reference to the last.
				var senders = new List<WeakReference>();
				for (int i = 0; i < 20; i++)
					senders.Add(SubscribeAndDrop(s, name));

				s.DoString("collectgarbage()");
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				Assert.Less(senders.FindAll(w => w.IsAlive).Count, 5);
				GC.KeepAlive(s);
			});
		}

		[Test]
		public void ValueEvent_RaisingAllocatesNothing()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			Each((s, game) =>
			{
				s.DoString("local sum = 0 for i = 1, 3 do game.ScoreChanged.add(function(n) sum = sum + n end) end game.Numbers.add(function(a, b) end)"
					+ " game.Named.add(function(name) sum = sum + 1 end)");
				AllocationBudgetTests.AssertBudget("event_with_numbers", n => { for (long i = 0; i < n; i++) { game.Score(1); game.Two(null, i); } }, 1000, 0);
			});
		}

		[Test]
		public void ValueEvent_DescriptorKnowsItsEvent()
		{
			Each((s, game) =>
			{
				var descriptor = (MoonSharp.Interpreter.Interop.BasicDescriptors.DispatchingUserDataDescriptor)UserData.GetDescriptorForType<Game>(false);
				var e = (EventMemberDescriptor)descriptor.FindMember("ScoreChanged");
				Assert.AreEqual(typeof(Action<int>), e.EventInfo.EventHandlerType);
				Assert.IsFalse(e.IsStatic);
				Assert.IsTrue(((EventMemberDescriptor)descriptor.FindMember("Tick")).IsStatic);
			});
		}
	}
}
