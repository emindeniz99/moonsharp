using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// Not nested: the generator writes a part of it only when every class around it is partial too.
	[MoonSharpUserData]
	public partial struct GeneratedPoint { public float X; public float Y { get; set; } }

	/// <summary>
	/// Allocation budgets of members of registered types used from Lua, in bytes per use, measured as
	/// <see cref="AllocationBudgetTests"/> does. MOONSHARP_ALLOC_REPORT=1 prints every row.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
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

			public int Number { get; set; }
			public bool Flag { get; set; }
			public string Text { get; set; }
			public Color Color { get; set; }
			public Item Thing { get; set; }
			public Point Place { get; set; }
			public double Field;
			public static int Shared { get; set; }
			internal Table Table;
			public Table GetTable() { return Table; }
			public Color GetColor() { return Color.Green; }
			public Item GetThing() { return Thing; }

			public void GetPosition(out float x, out float y, out float z) { x = 1000.5f; y = 2000; z = 3000; }
			public bool TryGet(string key, out int value) { value = 1000 + key.Length; return key != ""; }
			public string Two(ref string a) { string b = a; a = "x"; return b; }
			public Color Many(out Item thing, out long big, out char c, out Table table) { thing = Thing; big = 1L << 40; c = 'c'; table = Table; return Color.Green; }
			public int Six(out int b, out int c, out int d, out int e, out int f) { b = 2; c = 3; d = 4; e = 5; f = 6; return 1; }
			public void Values(out DynValue none, out DynValue tuple, out object o) { none = null; tuple = DynValue.NewTuple(DynValue.NewNumber(8), DynValue.NewNumber(9)); o = "o"; }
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
			script.Globals["Host"] = typeof(GeneratedHost);
			host.Thing = new Item();
			host.Table = new Table(script);
			return script;
		}

		[Test]
		public void AllocationBudget_InteropMembersGenerated()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(GeneratedHost), typeof(Item), typeof(Color), typeof(Point), typeof(GeneratedPoint)))
			{
				GeneratedHost host;
				Script script = GeneratedScript(out host);
				UserData.RegisterType<Point>();
				UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(GeneratedPoint)));
				script.Globals["p"] = new Point();
				script.Globals["s"] = new GeneratedPoint();

				// i * 16 is past the numbers whose DynValue a script shares, which would hide one.
				foreach (object[] row in new[]
				{
					new object[] { "o:Quiet(red)", 0 },
					new object[] { "o:Quiet(c, 1)", 0 },
					new object[] { "o:Quiet(i, 1)", 24 }, // the box
					new object[] { "o:Quiet2('a', 'b', 'c')", 48 }, // the array
					new object[] { "x = o[1]", 0 },
					new object[] { "x = o.Number", 0 },
					new object[] { "x = o.Flag", 0 },
					new object[] { "x = o.Text", 0 },
					new object[] { "x = o.Color", 0 },
					new object[] { "x = o.Field", 0 },
					new object[] { "x = Host.Shared", 0 },
					new object[] { "x = s.X + s.Y", 0 },
					new object[] { "o.Number = i * 16", 0 },
					new object[] { "o.Flag = true", 0 },
					new object[] { "o.Text = 'a'", 0 },
					new object[] { "o.Color = red", 0 },
					new object[] { "o.Thing = c", 0 },
					new object[] { "o.Place = p", 0 },
					new object[] { "o.Field = i * 16", 0 },
					new object[] { "Host.Shared = i * 16", 0 },
					new object[] { "s.X = i * 16", 0 },
					new object[] { "s.Y = i * 16", 0 },
					new object[] { "x = o:GetTable()", 0 },
					new object[] { "x = o:Equals(c)", 0 },
					new object[] { "x = o:GetHashCode()", 0 },
					new object[] { "x = o:GetColor()", 0 },
					new object[] { "x = o:GetThing()", 56 }, // the UserData
					new object[] { "x = o.Thing", 56 },
					new object[] { "x = o.Place", 88 }, // the UserData and the box
					new object[] { "local _, a, b, c = o:GetPosition() x = a + b + c", 0 },
					new object[] { "local ok, v = o:TryGet('abc') x = v", 0 },
					new object[] { "local a, b = o:Two('a')", 0 },
				})
				{
					Action<long> loop = AllocationBudgetTests.LuaLoop(script,
						"local o, c, red, p, s, Host = o, c, red, p, s, Host\nreturn function(n) local x for i = 1000, n + 999 do " + row[0] + " end return x end");
					AllocationBudgetTests.AssertBudget("Generated " + row[0], loop, 1000, (int)row[1]);
				}
			}
		}

		[Test]
		public void Interop_GeneratedSeveralResults_AreWhatReflectionGives()
		{
			using (new RegistrySnapshot(typeof(GeneratedHost), typeof(Item), typeof(Color)))
			{
				GeneratedHost host, reflected = new GeneratedHost();
				Script generated = GeneratedScript(out host);
				UserData.UnregisterType<GeneratedHost>();
				UserData.RegisterType<GeneratedHost>(InteropAccessMode.Reflection);
				Script script = new Script();
				script.Globals["o"] = reflected;
				reflected.Thing = host.Thing;
				reflected.Table = new Table(script);

				string[] calls =
				{
					"o:GetPosition()", "o:TryGet('abc')", "o:TryGet('')", "o:Two('b')", "o:Two(nil)", "o:Many()", "o:Six()", "o:Values()",
					"(o:GetPosition())", "select(2, o:GetPosition())", "select('#', o:GetPosition())", "pcall(o.GetPosition, o)", "pcall(o.Two, o, {})",
					"xpcall(function() return o:Many() end, print)", "coroutine.wrap(o.GetPosition)(o)", "coroutine.resume(coroutine.create(o.TryGet), o, 'a')",
					"#{ o:GetPosition() }", "table.unpack({ o:Six() })", "math.max(select(2, o:GetPosition()))", "string.gsub('ab', '%w', function(x) return o:Two(x) end)",
					"setmetatable({}, { __index = function(t, k) return o:Two(k) end }).key", "setmetatable({}, { __call = o.Two })", "(function(...) return ... end)(o:Six())",
					"(function() local a, b, c, d, e = o:GetPosition() return e, d, c, b, a end)()", "(function() local t = {} t.a, t.b = o:TryGet('q') return t.a, t.b end)()",
					"(function() for a, b in o.Two, o, 'c' do return a, b end end)()", "o:TryGet('a') and 1", "1 + select(2, o:TryGet('a'))",
				};

				for (int converters = 0; converters < 2; converters++)
				{
					try
					{
						if (converters == 1)
						{
							Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<float>((s, x) => DynValue.NewString("f" + (int)x));
							Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<int>((s, x) => DynValue.NewTuple(DynValue.NewNumber(x), DynValue.NewString("i")));
							Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<string>((s, x) => DynValue.NewString("s" + x));
						}

						foreach (string call in calls)
							Assert.AreEqual(Describe(script, call), Describe(generated, call), call + " with converters: " + converters);

						generated.Options.ExactInt64Interop = script.Options.ExactInt64Interop = true;
						Assert.AreEqual(Describe(script, "o:Many()"), Describe(generated, "o:Many()"));
						generated.Options.ExactInt64Interop = script.Options.ExactInt64Interop = false;
					}
					finally
					{
						Script.GlobalOptions.CustomConverters.Clear();
					}
				}

				Assert.AreEqual("nil 1000.5 2000 3000 ", Describe(generated, "o:GetPosition()"));

				// A host that runs the member itself, without a context, gets a tuple.
				var member = (OverloadedMethodMemberDescriptor)((DispatchingUserDataDescriptor)MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(GeneratedHost))).FindMember("GetPosition");
				Assert.AreEqual(4, member.GetCallbackFunction(generated, host).Invoke(generated.CreateDynamicExecutionContext(), new DynValue[0]).Tuple.Length);
			}
		}

		static string Describe(Script script, string call)
		{
			DynValue v;

			try
			{
				v = script.DoString("return " + call);
			}
			catch (ScriptRuntimeException ex)
			{
				return ex.Message;
			}

			string text = "";

			foreach (DynValue item in v.Type == DataType.Tuple ? v.Tuple : new[] { v })
				text += (item.Type == DataType.Table ? "table" : item.Type == DataType.Number ? item.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : item.ToPrintString()) + " "; // the number, whichever way the version writes it

			return text;
		}

		[Test]
		public void Callback_ReturnsSeveralResults()
		{
			Script script = new Script();
			script.Globals["two"] = DynValue.NewCallback((c, a) => c.Return("a", 2));
			script.Globals["three"] = DynValue.NewCallback((c, a) => c.Return(1.5, true, (string)null));
			script.Globals["four"] = DynValue.NewCallback((c, a) => c.Return(1, 2f, 3L, 4u));
			script.Globals["five"] = DynValue.NewCallback((c, a) => c.Return(1, a.Count, script.Globals, DynValue.Nil, "e"));
			script.Globals["void"] = DynValue.NewCallback((c, a) => c.Return(1, DynValue.Void));

			Assert.AreEqual("a 2 ", Describe(script, "two()"));
			Assert.AreEqual("1.5 true nil ", Describe(script, "three()"));
			Assert.AreEqual("1 2 3 4 ", Describe(script, "four()"));
			Assert.AreEqual("1 3 table nil e ", Describe(script, "five(7, 8, 9)"));
			Assert.AreEqual(script.Globals.Get("void").Callback.Invoke(script.CreateDynamicExecutionContext(), new DynValue[0]).Tuple.Length, 2);
			Assert.AreEqual("true a 2 ", Describe(script, "pcall(two)"));
			Assert.AreEqual("a", script.Call(script.Globals.Get("two")).Tuple[0].String);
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
