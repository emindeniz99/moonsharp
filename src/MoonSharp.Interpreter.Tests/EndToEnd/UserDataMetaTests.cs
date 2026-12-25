using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class UserDataMetaTests
	{
		internal class ClassWithLength
		{
			public int Length { get { return 55; } }
		}

		internal class ClassWithCount
		{
			public int Count { get { return 123; } }
		}


		internal class ArithmOperatorsTestClass : IComparable, System.Collections.IEnumerable 
		{
			public int Value { get; set;}

			public ArithmOperatorsTestClass()
			{
			}

			public ArithmOperatorsTestClass(int value)
			{
				Value = value;
			}

			public static ArithmOperatorsTestClass operator -(ArithmOperatorsTestClass o)
			{
				return new ArithmOperatorsTestClass(-o.Value);
			}

			[MoonSharpUserDataMetamethod("__concat")]
			[MoonSharpUserDataMetamethod("__pow")]
			public static int operator +(ArithmOperatorsTestClass o, int v)
			{
				return o.Value + v;
			}

			[MoonSharpUserDataMetamethod("__concat")]
			[MoonSharpUserDataMetamethod("__pow")]
			public static int operator +(int v, ArithmOperatorsTestClass o)
			{
				return o.Value + v;
			}

			[MoonSharpUserDataMetamethod("__concat")]
			[MoonSharpUserDataMetamethod("__pow")]
			public static int operator +(ArithmOperatorsTestClass o1, ArithmOperatorsTestClass o2)
			{
				return o1.Value + o2.Value;
			}

			public static int operator -(ArithmOperatorsTestClass o, int v)
			{
				return o.Value - v;
			}

			public static int operator -(int v, ArithmOperatorsTestClass o)
			{
				return v - o.Value;
			}

			public static int operator -(ArithmOperatorsTestClass o1, ArithmOperatorsTestClass o2)
			{
				return o1.Value - o2.Value;
			}

			public static int operator *(ArithmOperatorsTestClass o, int v)
			{
				return o.Value * v;
			}

			public static int operator *(int v, ArithmOperatorsTestClass o)
			{
				return o.Value * v;
			}

			public static int operator *(ArithmOperatorsTestClass o1, ArithmOperatorsTestClass o2)
			{
				return o1.Value * o2.Value;
			}

			public static int operator /(ArithmOperatorsTestClass o, int v)
			{
				return o.Value / v;
			}

			public static int operator /(int v, ArithmOperatorsTestClass o)
			{
				return v / o.Value;
			}

			public static int operator /(ArithmOperatorsTestClass o1, ArithmOperatorsTestClass o2)
			{
				return o1.Value / o2.Value;
			}


			public static int operator %(ArithmOperatorsTestClass o, int v)
			{
				return o.Value % v;
			}

			public static int operator %(int v, ArithmOperatorsTestClass o)
			{
				return v % o.Value;
			}

			public static int operator %(ArithmOperatorsTestClass o1, ArithmOperatorsTestClass o2)
			{
				return o1.Value % o2.Value;
			}

			public override bool Equals(object obj)
			{
				if (obj is double)
					return ((double)obj) == Value;

				ArithmOperatorsTestClass other = obj as ArithmOperatorsTestClass;
				if (other == null) return false;
				return Value == other.Value;
			}

			public override int GetHashCode()
			{
				return Value.GetHashCode();
			}

			public int CompareTo(object obj)
			{
				if (obj is double)
					return Value.CompareTo((int)(double)obj);

				ArithmOperatorsTestClass other = obj as ArithmOperatorsTestClass;
				if (other == null) return 1;
				return Value.CompareTo(other.Value);
			}

			public System.Collections.IEnumerator GetEnumerator()
			{
				return (new List<int>() { 1, 2, 3 }).GetEnumerator();
			}

			[MoonSharpUserDataMetamethod("__call")]
			public int DefaultMethod()
			{
				return -Value;
			}

			[MoonSharpUserDataMetamethod("__pairs")]
			[MoonSharpUserDataMetamethod("__ipairs")]
			public System.Collections.IEnumerator Pairs()
			{
				return (new List<DynValue>() { 
					DynValue.NewTuple(DynValue.NewString("a"), DynValue.NewString("A")),
					DynValue.NewTuple(DynValue.NewString("b"), DynValue.NewString("B")),
					DynValue.NewTuple(DynValue.NewString("c"), DynValue.NewString("C")) }).GetEnumerator();
			}


		}

		[Test]
		public void Interop_Meta_Pairs()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();
			S.Globals.Set("o", UserData.Create(new ArithmOperatorsTestClass(-5)));

			string @script = @"
				local str = ''
				for k,v in pairs(o) do
					str = str .. k .. v;
				end

				return str;
				";

			Assert.AreEqual("aAbBcC", S.DoString(script).String);
		}

		[Test]
		public void Interop_Meta_IPairs()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();
			S.Globals.Set("o", UserData.Create(new ArithmOperatorsTestClass(-5)));

			string @script = @"
				local str = ''
				for k,v in ipairs(o) do
					str = str .. k .. v;
				end

				return str;
				";

			Assert.AreEqual("aAbBcC", S.DoString(script).String);
		}



		[Test]
		public void Interop_Meta_Iterator()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();
			S.Globals.Set("o", UserData.Create(new ArithmOperatorsTestClass(-5)));

			string @script = @"
				local sum = 0
				for i in o do
					sum = sum + i
				end

				return sum;
				";

			Assert.AreEqual(6, S.DoString(script).Number);
		}







		[Test]
		public void Interop_Meta_Op_Len()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();
			UserData.RegisterType<ClassWithCount>();
			UserData.RegisterType<ClassWithLength>();

			S.Globals.Set("o1", UserData.Create(new ArithmOperatorsTestClass(5)));
			S.Globals.Set("o2", UserData.Create(new ClassWithCount()));
			S.Globals.Set("o3", UserData.Create(new ClassWithLength()));

			Assert.AreEqual(55, S.DoString("return #o3").Number);
			Assert.AreEqual(123, S.DoString("return #o2").Number);

			Assert.Catch<ScriptRuntimeException>(() => S.DoString("return #o1"));
		}



		[Test]
		[Lua52]
		public void Interop_Meta_Equality()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();

			S.Globals.Set("o1", UserData.Create(new ArithmOperatorsTestClass(5)));
			S.Globals.Set("o2", UserData.Create(new ArithmOperatorsTestClass(1)));
			S.Globals.Set("o3", UserData.Create(new ArithmOperatorsTestClass(5)));

			Assert.IsTrue(S.DoString("return o1 == o1").Boolean, "o1 == o1");
			Assert.IsTrue(S.DoString("return o1 != o2").Boolean, "o1 != o2");
			Assert.IsTrue(S.DoString("return o1 == o3").Boolean, "o1 == o3");
			Assert.IsTrue(S.DoString("return o2 != o3").Boolean, "o2 != o3");
			Assert.IsTrue(S.DoString("return o1 == 5 ").Boolean, "o1 == 5 ");
			Assert.IsTrue(S.DoString("return 5 == o1 ").Boolean, "5 == o1 ");
			Assert.IsTrue(S.DoString("return o1 != 6 ").Boolean, "o1 != 6 ");
			Assert.IsTrue(S.DoString("return 6 != o1 ").Boolean, "6 != o1 ");
			Assert.IsTrue(S.DoString("return 'xx' != o1 ").Boolean, "'xx' != o1 ");
			Assert.IsTrue(S.DoString("return o1 != 'xx' ").Boolean, "o1 != 'xx'");
		}

		[Test]
		[Lua52]
		public void Interop_Meta_Comparisons()
		{
			Script S = new Script();
			UserData.RegisterType<ArithmOperatorsTestClass>();

			S.Globals.Set("o1", UserData.Create(new ArithmOperatorsTestClass(1)));
			S.Globals.Set("o2", UserData.Create(new ArithmOperatorsTestClass(4)));

			Assert.IsTrue(S.DoString("return o1 <= o1").Boolean, "o1 <= o1");
			Assert.IsTrue(S.DoString("return o1 <= o2").Boolean, "o1 <= o2");
			Assert.IsTrue(S.DoString("return o1 <  o2").Boolean, "o1 <  o2");

			Assert.IsTrue(S.DoString("return o2 > o1 ").Boolean, "o2 > o1 ");
			Assert.IsTrue(S.DoString("return o2 >= o1").Boolean, "o2 >= o1");
			Assert.IsTrue(S.DoString("return o2 >= o2").Boolean, "o2 >= o2");

			Assert.IsTrue(S.DoString("return o1 <= 4 ").Boolean, "o1 <= 4 ");
			Assert.IsTrue(S.DoString("return o1 <  4 ").Boolean, "o1 <  4 ");

			Assert.IsTrue(S.DoString("return 4 > o1  ").Boolean, "4 > o1  ");
			Assert.IsTrue(S.DoString("return 4 >= o1 ").Boolean, "4 >= o1 ");

			Assert.IsFalse(S.DoString("return o1 > o2 ").Boolean, "o1 > o2 ");
			Assert.IsFalse(S.DoString("return o1 >= o2").Boolean, "o1 >= o2");
			Assert.IsFalse(S.DoString("return o2 < o1 ").Boolean, "o2 < o1 ");
			Assert.IsFalse(S.DoString("return o2 <= o1").Boolean, "o2 <= o1");
		}



		private void OperatorTest(string code, int input, int output)
		{
			Script S = new Script();

			ArithmOperatorsTestClass obj = new ArithmOperatorsTestClass(input);

			UserData.RegisterType<ArithmOperatorsTestClass>();

			S.Globals.Set("o", UserData.Create(obj));

			DynValue v = S.DoString(code);

			Assert.AreEqual(DataType.Number, v.Type);
			Assert.AreEqual(output, v.Number);
		}

		[Test]
		public void Interop_Meta_Call()
		{
			OperatorTest("return o()", 5, -5);
		}


		[Test]
		public void Interop_Meta_Op_Unm()
		{
			OperatorTest("return -o + 5", 5, 0);
			OperatorTest("return -o + -o", 5, -10);
		}

		[Test]
		public void Interop_Meta_Op_Add()
		{
			OperatorTest("return o + 5", 5, 10);
			OperatorTest("return o + o", 5, 10);
			OperatorTest("return 5 + o", 5, 10);
		}

		[Test]
		public void Interop_Meta_Op_Concat()
		{
			OperatorTest("return o .. 5", 5, 10);
			OperatorTest("return o .. o", 5, 10);
			OperatorTest("return 5 .. o", 5, 10);
		}

		[Test]
		public void Interop_Meta_Op_Pow()
		{
			OperatorTest("return o ^ 5", 5, 10);
			OperatorTest("return o ^ o", 5, 10);
			OperatorTest("return 5 ^ o", 5, 10);
		}


		[Test]
		public void Interop_Meta_Op_Sub()
		{
			OperatorTest("return o - 5", 2, -3);
			OperatorTest("return o - o", 2, 0);
			OperatorTest("return 5 - o", 2, 3);
		}

		[Test]
		public void Interop_Meta_Op_Mul()
		{
			OperatorTest("return o * 5", 3, 15);
			OperatorTest("return o * o", 3, 9);
			OperatorTest("return 5 * o", 3, 15);
		}

		[Test]
		public void Interop_Meta_Op_Div()
		{
			OperatorTest("return o / 5", 25, 5);
			OperatorTest("return o / o", 117, 1);
			OperatorTest("return 15 / o", 5, 3);
		}

		[Test]
		public void Interop_Meta_Op_Mod()
		{
			OperatorTest("return o % 5", 16, 1);
			OperatorTest("return o % o", 3, 0);
			OperatorTest("return 5 % o", 3, 2);
		}





		public class Named
		{
			public string Name;
			public int Length { get { return Name.Length; } }
			[MoonSharpUserDataMetamethod("__concat")]
			public string Join(DynValue a, DynValue b) { return Name + "(" + a.ToPrintString() + "," + b.ToPrintString() + ")"; }
			public override string ToString() { return Name; }
		}

		public class Ranked : Named, IComparable
		{
			public int CompareTo(object o) { return string.CompareOrdinal(Name, ((Named)o).Name); }
			public override bool Equals(object o) { return o is Named && ((Named)o).Name.Length == Name.Length; }
			public override int GetHashCode() { return 0; }
		}

		// One callback serves every object of a type: each use must find its own object among the operands.
		[Test]
		public void Interop_Meta_FindsItsObjectAmongTheOperands()
		{
			using (new RegistrySnapshot(typeof(Named), typeof(Ranked)))
			{
				UserData.RegisterType<Named>();
				Script s = new Script();
				s.Globals["a"] = new Named { Name = "a" };
				s.Globals["b"] = new Ranked { Name = "b" }; // has the descriptor of Named
				s.Globals["c"] = new Named { Name = "ccc" };
				s.Globals["d"] = new Ranked { Name = "dd" };

				foreach (string[] row in new[]
				{
					new[] { "return #a .. ' ' .. #c .. ' ' .. #a", "1 3 1" },
					new[] { "return a .. b", "a(a,b)" },
					new[] { "return b .. a", "b(b,a)" },
					new[] { "return 1 .. b", "b(1,b)" },
					new[] { "return b .. 1", "b(b,1)" },
					new[] { "return tostring(a == b) .. tostring(b == a) .. tostring(b == c) .. tostring(c == b)", "falsetruefalsefalse" },
					new[] { "return tostring(a < b) .. tostring(b < a) .. tostring(a <= b) .. tostring(b > a)", "truefalsetruetrue" },
					new[] { "local r = '' for _, x in ipairs { b, d, b } do r = r .. (x .. x) end return r", "b(b,b)dd(dd,dd)b(b,b)" },
					new[] { "local t = { d, b } table.sort(t) return tostring(t[1])", "b" },
					new[] { "return tostring(pcall(function() return a < c end))", "false" },
				})
					Assert.AreEqual(row[1], s.DoString(row[0]).String, row[0]);
			}
		}

		public class Labelled
		{
			public string Name;
		}

		// A converter of the host for objects also has its say in ==, which compares what it gives.
		[Test]
		public void Interop_Equality_AsksTheConverterOfTheHost()
		{
			UserData.RegisterType<Labelled>();
			Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.UserData, typeof(object),
				v => v.UserData.Object is Labelled ? ((Labelled)v.UserData.Object).Name : v.UserData.Object);

			try
			{
				Script s = new Script();
				s.Globals["a"] = new Labelled { Name = "x" };
				s.Globals["b"] = new Labelled { Name = "x" };
				s.Globals["c"] = new Labelled { Name = "y" };
				Assert.AreEqual("true false", s.DoString("return tostring(a == b) .. ' ' .. tostring(a == c)").String);
			}
			finally
			{
				Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.UserData, typeof(object), null);
			}
		}
	}
}
