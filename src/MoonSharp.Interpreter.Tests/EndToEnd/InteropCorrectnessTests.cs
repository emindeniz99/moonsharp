using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class InteropCorrectnessTests
	{
		public class HashProbe { }
		public class HashProbeOther { }

		public struct HashPoint
		{
			public int X;
			public HashPoint(int x) { X = x; }
		}

		public class EventSender
		{
			public event Action Fired;
			// Five parameters: too many for a delegate of a function, so one delegate serves a list of handlers.
			public event Action<string, string, string, string, string> Listed;
			public void Fire() { if (Fired != null) Fired(); if (Listed != null) Listed("", "", "", "", ""); }
		}

		public class OverloadA { }
		public class OverloadB { }
		public class OverloadC { }
		public class OverloadD { }
		public class OverloadE { }
		public class OverloadF { }
		public class OverloadG { }

		public class OverloadPicker
		{
			public string Pick(OverloadA a) { return "A"; }
			public string Pick(OverloadB b) { return "B"; }
			public string Pick(OverloadC c) { return "C"; }
			public string Pick(OverloadD d) { return "D"; }
			public string Pick(OverloadE e) { return "E"; }
			public string Pick(OverloadF f) { return "F"; }
			public string Pick(OverloadG g) { return "G"; }
		}

		static readonly Type[] OverloadArgTypes =
		{
			typeof(OverloadA), typeof(OverloadB), typeof(OverloadC), typeof(OverloadD),
			typeof(OverloadE), typeof(OverloadF), typeof(OverloadG),
		};

		// The overloads of Math.Abs, and a method without one for double.
		public class DecimalOverloads
		{
			public decimal Abs(decimal x) { return Math.Abs(x); }
			public double Abs(double x) { return Math.Abs(x); }
			public string Kind(decimal x) { return "decimal"; }
			public string Kind(float x) { return "float"; }
			public string Kind(byte x) { return "byte"; }
			public string Kind(string x) { return "string"; }
		}

		[Test]
		[Lua52]
		public void Interop_Overloads_DoubleBeatsDecimal()
		{
			UserData.RegisterType<DecimalOverloads>();
			var script = new Script();
			script.Globals["o"] = new DecimalOverloads();

			// decimal rounds to 15 digits and ends at 7.9e28.
			Assert.AreEqual(0.1 + 0.2, script.DoString("return o:Abs(-(0.1 + 0.2))").Number);
			Assert.AreEqual(1e300, script.DoString("return o:Abs(-1e300)").Number);
			Assert.IsTrue(double.IsNaN(script.DoString("return o:Abs(0/0)").Number));
			// Without an overload for double, decimal is still the best for a number.
			Assert.AreEqual("decimaldecimal", script.DoString("return o:Kind(1) .. o:Kind(1.5)").String);
		}

		// The processor decides what a cast of NaN or of a huge number to int gives: 0 or the largest int on ARM64, so
		// that a[0/0] = 99 wrote the first element there.
		[Test]
		public void Interop_ArrayIndexThatIsNoIndex()
		{
			UserData.RegisterType<int[]>();
			UserData.RegisterType<int[,]>();

			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
			{
				var script = new Script(CoreModules.Preset_Complete, version);
				var array = new[] { 10, 20, 30 };
				script.Globals["a"] = array;
				script.Globals["g"] = new int[2, 2];

				foreach (string code in new[] { "return a[0/0]", "a[0/0] = 99", "return a[1e300]", "a[-1e300] = 99", "return g[0/0, 1]", "g[1, 0/0] = 99" })
					Assert.Throws<ScriptRuntimeException>(() => script.DoString(code), version + ": " + code);

				CollectionAssert.AreEqual(new[] { 10, 20, 30 }, array);
			}
		}

		[Test]
		public void Interop_MissingField_NamesAKeyThatIsNoString()
		{
			UserData.RegisterType<HashProbe>();
			var script = new Script();
			script.Globals["o"] = new HashProbe();

			foreach (string code in new[] { "return o[1.5]", "o[1.5] = 2", "local k = 1.5 return o[k]" })
			{
				var ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString(code));
				StringAssert.Contains("cannot access field 1.5 of userdata<", ex.Message);
			}
		}

		public class WiredBase { public virtual int Size(int x) { return x; } }
		public class Wired : WiredBase
		{
			public override int Size(int x) { return -x; }
			public int Size(long x) { return 0; }
		}

		[Test]
		public void Interop_Wiring_OverrideIsCalledThroughItsFirstType()
		{
			var table = new Table(null);
			new StandardUserDataDescriptor(typeof(Wired), InteropAccessMode.Reflection).PrepareForWiring(table);
			Table overloads = table.Get("members").Table.Get("Size").Table.Get("overloads").Table;

			// ((Wired)o).Size(1) is Size(long) in C#. HardwireCheck runs the generated code.
			Assert.AreEqual(typeof(Wired).FullName + " " + typeof(WiredBase).FullName,
				string.Join(" ", overloads.Values.Select(v => v.Table.Get("decltype").String).OrderBy(x => x.Length).ToArray()));
		}

		[Test]
		public void Interop_Wiring_TellsInFromRef()
		{
			var table = new Table(null);
			new StandardUserDataDescriptor(typeof(InteropModesTests.InOperands), InteropAccessMode.Reflection).PrepareForWiring(table);
			Table parameter = table.Get("members").Table.Get("Plus").Table.Get("overloads").Table.Get(1).Table.Get("params").Table.Get(1).Table;

			Assert.IsTrue(parameter.Get("ref").Boolean);
			Assert.IsTrue(parameter.Get("in").Boolean);
		}

		[Test]
		public void Interop_Hash_DistinctUserDataHashApart()
		{
			try
			{
				UserData.RegisterType<HashProbe>();
				var hashes = new HashSet<int>();

				for (int i = 0; i < 1000; i++)
					hashes.Add(UserData.Create(new HashProbe()).GetHashCode());

				// They used to share the constant 999, which made a table keyed by userdata a linked list.
				Assert.Greater(hashes.Count, 990);
			}
			finally
			{
				UserData.UnregisterType<HashProbe>();
			}
		}

		[Test]
		public void Interop_Hash_DistinctCoroutinesHashApart()
		{
			Script s = new Script();
			DynValue body = s.DoString("return function() end");
			var hashes = new HashSet<int>();

			for (int i = 0; i < 200; i++)
				hashes.Add(s.CreateCoroutine(body).GetHashCode());

			Assert.Greater(hashes.Count, 190);
		}

		[Test]
		public void Interop_Hash_StaticUserDataOfDifferentTypesHashApart()
		{
			try
			{
				UserData.RegisterType<HashProbe>();
				UserData.RegisterType<HashProbeOther>();

				Assert.AreNotEqual(UserData.CreateStatic<HashProbe>().GetHashCode(), UserData.CreateStatic<HashProbeOther>().GetHashCode());
				Assert.AreEqual(UserData.CreateStatic<HashProbe>().GetHashCode(), UserData.CreateStatic<HashProbe>().GetHashCode());
			}
			finally
			{
				UserData.UnregisterType<HashProbe>();
				UserData.UnregisterType<HashProbeOther>();
			}
		}

		[Test]
		public void Interop_Hash_EqualUserDataHashEqual()
		{
			try
			{
				UserData.RegisterType<HashProbe>();
				UserData.RegisterType<HashPoint>();

				var obj = new HashProbe();
				DynValue a = UserData.Create(obj), b = UserData.Create(obj);
				Assert.IsTrue(a.Equals(b));
				Assert.AreEqual(a.GetHashCode(), b.GetHashCode());

				// Two boxes of equal structs are equal values, so they must hash alike.
				DynValue p = UserData.Create(new HashPoint(3)), q = UserData.Create(new HashPoint(3));
				Assert.IsTrue(p.Equals(q));
				Assert.AreEqual(p.GetHashCode(), q.GetHashCode());

				Script s = new Script();
				s.Globals["a"] = a;
				s.Globals["b"] = b;
				s.Globals["p"] = p;
				s.Globals["q"] = q;
				Assert.AreEqual(3, s.DoString("local t = {} t[a] = 1 t[p] = 2 return t[b] + t[q]").Number);
			}
			finally
			{
				UserData.UnregisterType<HashProbe>();
				UserData.UnregisterType<HashPoint>();
			}
		}

		[Test]
		public void Interop_OverloadCache_SevenUserDataSignaturesPickTheRightOverload()
		{
			try
			{
				UserData.RegisterType<OverloadPicker>();
				foreach (Type t in OverloadArgTypes)
					UserData.RegisterType(t);

				Script s = new Script();
				s.Globals["picker"] = new OverloadPicker();
				string[] names = { "A", "B", "C", "D", "E", "F", "G" };

				for (int i = 0; i < names.Length; i++)
					s.Globals["arg" + names[i]] = Activator.CreateInstance(OverloadArgTypes[i]);

				// More signatures than the 5 cache slots, in several orders, so slots get reused.
				string[] order = "ABCDEFGABCDEFGGFEDCBAACEGBDFAGBFCED".Select(c => c.ToString()).ToArray();

				foreach (string n in order)
					Assert.AreEqual(n, s.DoString("return picker:Pick(arg" + n + ")").String, "call with " + n);
			}
			finally
			{
				UserData.UnregisterType<OverloadPicker>();
				foreach (Type t in OverloadArgTypes)
					UserData.UnregisterType(t);
			}
		}

		// Subscribes a script handler and fires it once; nothing outside keeps the sender or the script.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeThenDrop(string name, out WeakReference script)
		{
			var sender = new EventSender();
			Script s = new Script();
			s.Globals["sender"] = sender;
			s.DoString("count = 0 sender." + name + ".add(function() count = count + 1 end)");
			sender.Fire();
			Assert.AreEqual(1, s.Globals.Get("count").Number);
			script = new WeakReference(s);
			return new WeakReference(sender);
		}

		[Test]
		public void Interop_Event_SubscribedSenderCanBeCollected()
		{
			SubscribedSenderCanBeCollected("Fired");
		}

		[Test]
		public void Interop_Event_SubscribedSenderCanBeCollected_ListOfHandlers()
		{
			SubscribedSenderCanBeCollected("Listed");
		}

		static void SubscribedSenderCanBeCollected(string name)
		{
			try
			{
				UserData.RegisterType<EventSender>();
				// Many: Mono's collector takes whatever is left on the stack for a reference, so it may keep a few.
				var senders = new List<WeakReference>();
				var scripts = new List<WeakReference>();

				for (int i = 0; i < 20; i++)
				{
					WeakReference script;
					senders.Add(SubscribeThenDrop(name, out script));
					scripts.Add(script);
				}

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				// The event descriptor is global and used to hold every sender and its handlers forever.
				Assert.Less(senders.Count(w => w.IsAlive), 5, "senders kept alive by the event descriptor");
				Assert.Less(scripts.Count(w => w.IsAlive), 5, "scripts kept alive by the event descriptor");
			}
			finally
			{
				UserData.UnregisterType<EventSender>();
			}
		}

		[Test]
		public void Interop_Event_LiveSenderKeepsItsHandlers()
		{
			try
			{
				UserData.RegisterType<EventSender>();
				var sender = new EventSender();
				int hits = 0;
				Script s = new Script();
				s.Globals["sender"] = sender;
				s.Globals["hit"] = (Action)(() => hits++);
				s.DoString("function h() hit() end sender.Fired.add(h) sender.Fired.add(h)");
				s = null;

				GC.Collect();
				GC.WaitForPendingFinalizers();

				// Handlers live as long as their sender, even when nothing else holds the script; a handler
				// added twice runs twice.
				sender.Fire();
				Assert.AreEqual(2, hits);
				Script again = new Script();
				again.Globals["sender"] = sender;
				again.DoString("n = 0 function g() n = n + 1 end sender.Fired.add(g)");
				sender.Fire();
				Assert.AreEqual(1, again.Globals.Get("n").Number);

				again.DoString("sender.Fired.remove(g)");
				sender.Fire();
				Assert.AreEqual(1, again.Globals.Get("n").Number);
			}
			finally
			{
				UserData.UnregisterType<EventSender>();
			}
		}

		// Gives count senders a handler and drops them: every second one without a remove.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static void SubscribeAndDrop(Script s, int count)
		{
			DynValue visit = s.Globals.Get("visit");

			for (int i = 0; i < count; i++)
				s.Call(visit, new EventSender(), i % 2 == 0);
		}

		static string VisitSenders(string name)
		{
			return ("hits = 0 function h() hits = hits + 1 end function drop(sender) sender.Fired.remove(h) end " +
				"function visit(sender, remove) sender.Fired.add(h) if remove then drop(sender) end end").Replace("Fired", name);
		}

		[Test]
		public void Interop_Event_LiveSendersKeepTheirHandlersAmongManyDropped()
		{
			LiveSendersKeepTheirHandlersAmongManyDropped("Fired");
			LiveSendersKeepTheirHandlersAmongManyDropped("Listed");
		}

		static void LiveSendersKeepTheirHandlersAmongManyDropped(string name)
		{
			try
			{
				UserData.RegisterType<EventSender>();
				Script s = new Script();
				s.DoString(VisitSenders(name));
				DynValue visit = s.Globals.Get("visit");
				var live = new List<EventSender>();

				for (int i = 0; i < 100; i++)
				{
					live.Add(new EventSender());
					s.Call(visit, live[i], false);
					SubscribeAndDrop(s, 50);

					if (i % 10 == 0)
						GC.Collect();
				}

				foreach (EventSender sender in live)
					sender.Fire();

				Assert.AreEqual(100, s.Globals.Get("hits").Number);

				// add and remove still find what the senders have: a second add and one remove leave one handler.
				foreach (EventSender sender in live)
				{
					s.Call(visit, sender, true);
					sender.Fire();
				}

				Assert.AreEqual(200, s.Globals.Get("hits").Number);

				foreach (EventSender sender in live)
				{
					s.Call(s.Globals.Get("drop"), sender);
					sender.Fire();
				}

				Assert.AreEqual(200, s.Globals.Get("hits").Number);
			}
			finally
			{
				UserData.UnregisterType<EventSender>();
			}
		}

		// One descriptor serves every Script, so its table is shared by threads that have a Script each.
		[Test]
		public void Interop_Event_ScriptsOnSeveralThreadsShareTheTable()
		{
			ScriptsOnSeveralThreadsShareTheTable("Fired");
			ScriptsOnSeveralThreadsShareTheTable("Listed");
		}

		static void ScriptsOnSeveralThreadsShareTheTable(string name)
		{
			try
			{
				UserData.RegisterType<EventSender>();
				var errors = new List<string>();
				var threads = new List<System.Threading.Thread>();

				for (int t = 0; t < 4; t++)
				{
					threads.Add(new System.Threading.Thread(() =>
					{
						try
						{
							Script s = new Script();
							s.DoString(VisitSenders(name));
							DynValue visit = s.Globals.Get("visit");

							for (int i = 0; i < 5000; i++)
							{
								var sender = new EventSender();
								s.Call(visit, sender, false);
								sender.Fire();
								s.Call(visit, sender, i % 2 == 0);
							}

							if (s.Globals.Get("hits").Number != 5000)
								throw new InvalidOperationException(s.Globals.Get("hits").Number + " hits");
						}
						catch (Exception ex)
						{
							lock (errors)
								errors.Add(ex.ToString());
						}
					}));
				}

				foreach (var thread in threads)
					thread.Start();

				foreach (var thread in threads)
					thread.Join();

				Assert.AreEqual("", string.Join("\n", errors.ToArray()));
			}
			finally
			{
				UserData.UnregisterType<EventSender>();
			}
		}

		// The table behind the handlers was a ConditionalWeakTable. Mono's grows with every key it ever had, to
		// 1.4 million slots, and every collection reads all of them.
		[Test]
		public void Interop_Event_DroppedSendersLeaveNoEntries()
		{
			try
			{
				var descriptor = (DispatchingUserDataDescriptor)UserData.RegisterType<EventSender>();
				Script s = new Script();
				s.DoString(VisitSenders("Listed"));

				for (int i = 0; i < 40; i++)
				{
					SubscribeAndDrop(s, 500);
					GC.Collect();
				}

				object fired = descriptor.Members.Single(m => m.Key == "Listed").Value;
				var table = (System.Collections.IDictionary)typeof(EventMemberDescriptor)
					.GetField("m_Subscriptions", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(fired);
				Assert.Less(table.Count, 2000, "entries after 20,000 senders, 10,000 of them without a remove");
			}
			finally
			{
				UserData.UnregisterType<EventSender>();
			}
		}

		public class CharAndGrid
		{
			public char Field;
			public DateTime[,] Grid = new DateTime[2, 2]; // int[,] is a userdata in other fixtures
			public int[] Row = { 1, 2 };
			public string C(char c) { return c + "=" + (int)c; }
			public string Pick(char c) { return "char"; }
			public string Pick(double d) { return "number"; }
		}

		// A number for a char was the first character of the number's text: 65 arrived as '6', -1 as '-'.
		[Test]
		public void Interop_ANumberIsNoChar()
		{
			UserData.RegisterType<CharAndGrid>();
			Script s = new Script();
			s.Globals["o"] = new CharAndGrid();

			foreach (string call in new[] { "o:C(65)", "o:C(-1)", "o:C(0.5)", "(function() o.Field = 65 end)()" })
			{
				DynValue r = s.DoString("return pcall(function() return " + call + " end)");
				Assert.AreEqual(false, r.Tuple[0].Boolean, call);
				// The first call of a method finds no overload; a cached one fails in the conversion.
				string message = r.Tuple[1].String;
				Assert.IsTrue(message.Contains("cannot convert a number to a clr type System.Char")
					|| message.Contains("function call doesn't match any overload"), call + ": " + message);
			}

			Assert.AreEqual("A=65", s.DoString("return o:C('A')").String);
			Assert.AreEqual("A=65", s.DoString("return o:C(string.char(65))").String);
			Assert.AreEqual("number", s.DoString("return o:Pick(65)").String);
			Assert.AreEqual("char", s.DoString("return o:Pick('x')").String);
			Assert.AreEqual("x", s.DoString("o.Field = 'x' return o.Field").String);
		}

		// Every array is an IList, but the indexer of one with two dimensions throws ArgumentException.
		[Test]
		public void Interop_AnArrayOfRankTwoIsAScriptError()
		{
			UserData.RegisterType<CharAndGrid>();
			Script s = new Script();
			s.Globals["o"] = new CharAndGrid();

			// Where another fixture of the run left System.Array registered (the hardwired descriptors of the
			// Mono runner), or automatic registration on, an array is a userdata and nothing is converted.
			if (UserData.GetDescriptorForObject(new DateTime[1, 1]) == null
				&& !UserData.RegistrationPolicy.AllowTypeAutoRegistration(typeof(DateTime[,])))
			{
				DynValue r = s.DoString("return pcall(function() return o.Grid end)");
				Assert.AreEqual(false, r.Tuple[0].Boolean);
				StringAssert.Contains("cannot convert clr type System.DateTime[,]", r.Tuple[1].String);

				Assert.Throws<ScriptRuntimeException>(() => DynValue.FromObject(s, new DateTime[1, 1]));

				Assert.AreEqual(2.0, s.DoString("return #o.Row").Number);
				Assert.AreEqual(2.0, DynValue.FromObject(s, new[] { new[] { 1 }, new[] { 2 } }).Table.Length);
			}
		}

		public class FractionPicker
		{
			public string Pick(OverloadA a, int n) { return "int"; }
			public string Pick(OverloadA a, float f) { return "float"; }
		}

		[Test]
		public void Interop_OverloadCache_AFractionAndAWholeNumberAreTwoKindsOfCall()
		{
			// The overload chosen for 1.5 must not serve 1 as well, or the choice depends on the call before.
			using (new RegistrySnapshot(typeof(FractionPicker), typeof(OverloadA)))
			{
				UserData.RegisterType<FractionPicker>();
				UserData.RegisterType<OverloadA>();
				Script s = new Script();
				s.Globals["picker"] = new FractionPicker();
				s.Globals["a"] = new OverloadA();
				Assert.AreEqual("float int float int", s.DoString("return picker:Pick(a, 1.5) .. ' ' .. picker:Pick(a, 1) .. ' ' .. picker:Pick(a, 2.5) .. ' ' .. picker:Pick(a, 2)").String);
			}
		}
	}
}
