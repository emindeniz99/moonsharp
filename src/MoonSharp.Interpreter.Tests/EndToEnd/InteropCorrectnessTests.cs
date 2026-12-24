using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Interop;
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
			public void Fire() { if (Fired != null) Fired(); }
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
		static WeakReference SubscribeThenDrop(out WeakReference script)
		{
			var sender = new EventSender();
			Script s = new Script();
			s.Globals["sender"] = sender;
			s.DoString("count = 0 sender.Fired.add(function() count = count + 1 end)");
			sender.Fire();
			Assert.AreEqual(1, s.Globals.Get("count").Number);
			script = new WeakReference(s);
			return new WeakReference(sender);
		}

		[Test]
		public void Interop_Event_SubscribedSenderCanBeCollected()
		{
			try
			{
				UserData.RegisterType<EventSender>();
				WeakReference script;
				WeakReference sender = SubscribeThenDrop(out script);

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				// The event descriptor is global and used to hold every sender and its handlers forever.
				Assert.IsFalse(sender.IsAlive, "sender kept alive by the event descriptor");
				Assert.IsFalse(script.IsAlive, "script kept alive by the event descriptor");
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
