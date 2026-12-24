using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Allocation budgets of members of registered types used from Lua, in bytes per use, measured as
	/// <see cref="AllocationBudgetTests"/> does. MOONSHARP_ALLOC_REPORT=1 prints every row.
	/// </summary>
	[TestFixture]
	public class InteropAllocationTests
	{
		public class Item { public int A = 1; }
		public struct Point
		{
			public float X, Y, Z;
			public static Point operator +(Point a, Point b) { a.X += b.X; return a; }
		}
		public enum Color { Red, Green }

		public class Host
		{
			public int PropInt { get; set; }
			public bool PropBool { get; set; }
			public string PropString { get; set; }
			public Item PropClass { get; set; }
			public Point PropStruct { get; set; }
			public Color PropEnum { get; set; }
			public int FieldInt;
			public string FieldString;
			public Item FieldClass;
			public static int StaticInt { get; set; }

			public Host()
			{
				PropString = FieldString = "text";
				PropClass = FieldClass = new Item();
			}

			public void Nothing() { }
			public Host Self() { return this; }
			public void Ints(int a, int b, int c) { }
			public void Strings(string a, string b, string c) { }
			public void Classes(Item a, Item b, Item c) { }
			public void Structs(Point a, Point b, Point c) { }
			public void Objects(object a, object b, object c) { }
			public void Tables(Table a, Table b, Table c) { }
			public void Params(params string[] a) { }
			public void Over(Item a) { }
			public void Over(string a) { }
			public void OverTwo(Item a, string b) { }
			public void OverTwo(Item a, double b) { }
			public string this[int i] { get { return "x"; } set { } }
		}

		public class Grid
		{
			public string this[int x, int y] { get { return "x"; } }
		}

		// use, bytes in Reflection mode, bytes in the default mode on .NET
		static readonly object[][] s_Rows =
		{
			new object[] { "x = o.PropInt", 24, 0 },
			new object[] { "x = o.PropBool", 24, 0 },
			new object[] { "x = o.PropString", 0, 0 },
			new object[] { "x = o.PropClass", 56, 56 },
			new object[] { "x = o.PropStruct", 88, 88 },
			new object[] { "x = o.PropEnum", 24, 24 },
			new object[] { "x = o.FieldInt", 24, 0 },
			new object[] { "x = o.FieldString", 0, 0 },
			new object[] { "x = o.FieldClass", 56, 56 },
			new object[] { "x = o.StaticInt", 24, 0 },
			new object[] { "x = o[1]", 24, 0 },
			new object[] { "x = g[1, 2]", 128, 80 },
			new object[] { "x = l[1]", 48, 0 },
			new object[] { "x = a[1]", 24, 24 },
			new object[] { "a[1] = i", 24, 24 },
			new object[] { "x = #l", 24, 0 },
			new object[] { "x = p + p", 88, 88 },
			new object[] { "x = c == d", 0, 0 },
			new object[] { "x = o.Nothing", 0, 0 },
			new object[] { "o.PropInt = i", 24, 0 },
			new object[] { "o.PropBool = true", 24, 0 },
			new object[] { "x = o[i]", 24, 0 },
			new object[] { "o[i] = 'a'", 24, 0 },
			new object[] { "o[1] = 'a'", 24, 0 },
			new object[] { "o.PropString = 'a'", 0, 0 },
			new object[] { "o.PropClass = c", 0, 0 },
			new object[] { "o.PropStruct = p", 0, 0 },
			new object[] { "o.FieldInt = i", 24, 0 },
			new object[] { "o.FieldString = 'a'", 0, 0 },
			new object[] { "o:Nothing()", 0, 0 },
			new object[] { "o:Self():Nothing()", 56, 56 },
			new object[] { "o:Self():nothing()", 56, 56 },
			new object[] { "x = o:Self().Nothing", 352, 352 },
			new object[] { "o:Ints(i, 2, 3)", 72, 0 },
			new object[] { "o:Strings('a', 'b', 'c')", 0, 0 },
			new object[] { "o:Classes(c, c, c)", 0, 0 },
			new object[] { "o:Structs(p, p, p)", 0, 0 },
			new object[] { "o:Objects(i, 'b', c)", 24, 24 },
			new object[] { "o:Tables(t, t, t)", 0, 0 },
			new object[] { "o:Params('a', 'b', 'c')", 48, 48 },
			new object[] { "o:Over(c)", 0, 0 },
			new object[] { "o:Over('a')", 0, 0 },
			new object[] { "o:OverTwo(c, 'a')", 0, 0 },
		};

		static void CheckBudgets(InteropAccessMode mode, int column)
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(Host), typeof(Item), typeof(Point), typeof(Color), typeof(Grid), typeof(List<int>), typeof(int[])))
			{
				UserData.RegisterType<Host>(mode);
				UserData.RegisterType<Item>(mode);
				UserData.RegisterType<Point>(mode);
				UserData.RegisterType<Color>(mode);
				UserData.RegisterType<Grid>(mode);
				UserData.RegisterType<List<int>>(mode);
				UserData.RegisterType<int[]>(mode);

				Script script = new Script();
				script.Globals["o"] = new Host();
				script.Globals["c"] = new Item();
				script.Globals["d"] = new Item();
				script.Globals["p"] = new Point();
				script.Globals["t"] = new Table(script);
				script.Globals["g"] = new Grid();
				script.Globals["l"] = new List<int> { 1, 2, 3 };
				script.Globals["a"] = new int[] { 1, 2, 3 };

				foreach (object[] row in s_Rows)
				{
					Action<long> loop = AllocationBudgetTests.LuaLoop(script,
						"local o, c, d, p, t, g, l, a = o, c, d, p, t, g, l, a\nreturn function(n) local x for i = 1000, n + 999 do " + row[0] + " end return x end");
					AllocationBudgetTests.AssertBudget(mode + " " + row[0], loop, 1000, (int)row[column]);
				}
			}
		}

		[Test]
		public void AllocationBudget_InteropMembersReflection()
		{
			CheckBudgets(InteropAccessMode.Reflection, 1);
		}

		[Test]
		public void AllocationBudget_InteropMembersDefault()
		{
			// Without dynamic code the default mode is reflection.
			CheckBudgets(InteropAccessMode.Default, Script.GlobalOptions.Platform.IsRunningOnAOT() ? 1 : 2);
		}

		[MoonSharpUserData]
		public class GeneratedHost
		{
			public string Seen;
			public double this[int i] { get { return i; } set { } }
			public void TakesEnum(Color c) { Seen = c.ToString(); }
			public void TakesObject(object o) { Seen = o == null ? "null" : o.GetType().Name + " " + o; }
			public void TakesParams(params string[] a) { Seen = string.Join(",", a); }
			public void Quiet(Color c) { }
			public void Quiet(object o, int i) { }
			public void Quiet2(params string[] a) { }
		}

		static Script GeneratedScript(out GeneratedHost host)
		{
			UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(GeneratedHost)));
			UserData.RegisterType<Color>();
			UserData.RegisterType<Item>();
			Script script = new Script();
			script.Globals["o"] = host = new GeneratedHost();
			script.Globals["c"] = new Item();
			script.Globals["red"] = Color.Red;
			return script;
		}

		[Test]
		public void AllocationBudget_InteropMembersGenerated()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(GeneratedHost), typeof(Item), typeof(Color)))
			{
				GeneratedHost host;
				Script script = GeneratedScript(out host);

				foreach (object[] row in new[]
				{
					new object[] { "o:Quiet(red)", 0 },
					new object[] { "o:Quiet(c, 1)", 0 },
					new object[] { "o:Quiet(i, 1)", 24 }, // the box
					new object[] { "o:Quiet2('a', 'b', 'c')", 48 }, // the array
					new object[] { "x = o[1]", 0 },
				})
				{
					Action<long> loop = AllocationBudgetTests.LuaLoop(script,
						"local o, c, red = o, c, red\nreturn function(n) local x for i = 1000, n + 999 do " + row[0] + " end return x end");
					AllocationBudgetTests.AssertBudget("Generated " + row[0], loop, 1000, (int)row[1]);
				}
			}
		}

		[Test]
		public void Interop_GeneratedArguments_AreWhatReflectionGives()
		{
			using (new RegistrySnapshot(typeof(GeneratedHost), typeof(Item), typeof(Color)))
			{
				GeneratedHost host, reflected = new GeneratedHost();
				Script generated = GeneratedScript(out host);
				UserData.UnregisterType<GeneratedHost>();
				UserData.RegisterType<GeneratedHost>(InteropAccessMode.Reflection);
				Script script = new Script();
				script.Globals["o"] = reflected;
				script.Globals["red"] = Color.Red;

				foreach (string[] row in new[]
				{
					new[] { "o:TakesEnum(red)", "Red" },
					new[] { "o:TakesEnum(1)", "Green" },
					new[] { "o:TakesObject(1.5)", "Double 1.5" },
					new[] { "o:TakesObject('a')", "String a" },
					new[] { "o:TakesObject(red)", "Color Red" },
					new[] { "o:TakesObject(true)", "Boolean True" },
					new[] { "o:TakesObject(nil)", "null" },
					new[] { "o:TakesObject()", "null" },
					new[] { "o:TakesParams()", "" },
					new[] { "o:TakesParams('a')", "a" },
					new[] { "o:TakesParams('a', 2, nil)", "a,2," },
				})
				{
					generated.DoString(row[0]);
					Assert.AreEqual(row[1], host.Seen, row[0]);
					script.DoString(row[0]);
					Assert.AreEqual(row[1], reflected.Seen, row[0] + " (reflection)");
				}
			}
		}
	}
}
