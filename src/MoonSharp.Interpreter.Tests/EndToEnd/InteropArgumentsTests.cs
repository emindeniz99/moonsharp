using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Arguments of registered methods called from Lua. An argument that already has the parameter's type
	/// reaches the method without a <see cref="DynValue"/> around it; these tests check that every value
	/// arrives, or fails, as <see cref="DynValue.ToObject(Type)"/> converts it.
	/// </summary>
	[TestFixture]
	public class InteropArgumentsTests
	{
		public class Item { public int A = 7; }
		public class SubItem : Item { }
		public struct Point { public int X; }
		public enum Color { Red, Green }

		public class Sink
		{
			public object Got = "nothing";

			public void Object(object x) { Got = x; }
			public void String(string x) { Got = x; }
			public void Builder(StringBuilder x) { Got = x == null ? null : x.ToString(); }
			public void Char(char x) { Got = x; }
			public void Bool(bool x) { Got = x; }
			public void Int(int x) { Got = x; }
			public void Byte(byte x) { Got = x; }
			public void Long(long x) { Got = x; }
			public void ULong(ulong x) { Got = x; }
			public void Float(float x) { Got = x; }
			public void Double(double x) { Got = x; }
			public void Decimal(decimal x) { Got = x; }
			public void NullableInt(int? x) { Got = x; }
			public void NullablePoint(Point? x) { Got = x; }
			public void Item(Item x) { Got = x; }
			public void SubItem(SubItem x) { Got = x; }
			public void Point(Point x) { Got = x; }
			public void Color(Color x) { Got = x; }
			public void Table(Table x) { Got = x; }
			public void Closure(Closure x) { Got = x; }
			public void Callback(CallbackFunction x) { Got = x; }
			public void Dyn(DynValue x) { Got = x.Type + " " + x.ToObject(); }

			public void ParamStrings(params string[] x) { Got = x; }
			public void ParamObjects(int a, params object[] x) { Got = x; }

			public string Over(Item a) { return "item"; }
			public string Over(string a) { return "string"; }
			public string Over(Item a, double b) { return "item double"; }
			public string Over(Item a, string b) { return "item string"; }
			public string Over(Item a, int b, string c) { return "three"; }
		}

		static readonly string[] s_Methods =
		{
			"Object", "String", "Builder", "Char", "Bool", "Int", "Byte", "Long", "ULong", "Float", "Double", "Decimal",
			"NullableInt", "NullablePoint", "Item", "SubItem", "Point", "Color", "Table", "Closure", "Callback",
		};

		static readonly Type[] s_Types = { typeof(Sink), typeof(Item), typeof(SubItem), typeof(Point), typeof(Color) };

		static Script NewScript(Sink sink, InteropAccessMode mode)
		{
			foreach (Type t in s_Types)
				UserData.RegisterType(t, mode);

			Script s = new Script(CoreModules.Preset_Complete | CoreModules.Int64);
			s.Globals["sink"] = sink;
			s.Globals["item"] = new Item();
			s.Globals["sub"] = new SubItem();
			s.Globals["point"] = new Point { X = 3 };
			s.Globals["color"] = Color.Green;
			s.Globals["static"] = UserData.CreateStatic<Item>();
			s.DoString(@"
				values = { 5, -5, 1.5, 300, 1e10, 1e30, 0/0, 'text', '12', '', true, false, {}, function() end, print,
					item, sub, point, color, static, int64('9007199254740993'), uint64('18446744073709551615'), int64(4) }
				function none() end");
			return s;
		}

		static string Describe(object o)
		{
			return o == null ? "null" : o.GetType().Name + " " + o;
		}

		static string Result(Func<object> f)
		{
			try
			{
				return Describe(f());
			}
			catch (ScriptRuntimeException ex)
			{
				return "error: " + ex.Message;
			}
			catch (Exception ex)
			{
				// A number outside the range of an enum's integer type stays a double, which no enum takes.
				if (ex is ArgumentException || ex is InvalidCastException)
					return "not an enum";

				throw;
			}
		}

		static void CompareWithGeneralConversion()
		{
			foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized })
			{
				using (new RegistrySnapshot(s_Types))
				{
					Sink sink = new Sink();
					Script s = NewScript(sink, mode);
					List<DynValue> values = s.Globals.Get("values").Table.Values.ToList();
					values.Add(DynValue.Nil);
					Assert.AreEqual(24, values.Count);

					foreach (string name in s_Methods)
					{
						Type type = typeof(Sink).GetMethod(name).GetParameters()[0].ParameterType;
						DynValue call = s.DoString("return function(x) sink:" + name + "(x) end");
						DynValue method = s.DoString("return sink." + name);

						// The first call looks for extension methods, and reports a wrong argument as a missing overload.
						Result(() => { s.Call(call, DynValue.Nil); return null; });

						foreach (DynValue v in values)
						{
							string general = Result(() =>
							{
								object o = v.ToObject(type);
								return o is StringBuilder ? o.ToString() : type == typeof(Color) && !(o is Color) ? (Color)(int)o : o;
							});
							string what = name + "(" + v + ") " + mode;
							Assert.AreEqual(general, Result(() => { s.Call(call, v); return sink.Got; }), what);

							// A call from C# passes a list of arguments, not the value stack.
							Assert.AreEqual(general, Result(() => { s.Call(method, v); return sink.Got; }), what + " from C#");
						}
					}
				}
			}
		}

		[Test]
		public void InteropArguments_ArriveAsTheGeneralConversionGivesThem()
		{
			CompareWithGeneralConversion();
		}

		[Test]
		public void InteropArguments_ACustomConverterStillWins()
		{
			var converters = Script.GlobalOptions.CustomConverters;
			var set = new List<KeyValuePair<DataType, Type>>();

			Action<DataType, Type, Func<DynValue, object>> add = (from, to, f) =>
			{
				converters.SetScriptToClrCustomConversion(from, to, f);
				set.Add(new KeyValuePair<DataType, Type>(from, to));
			};

			try
			{
				add(DataType.String, typeof(string), v => "converted " + v.String);
				add(DataType.Number, typeof(int), v => (int)v.Number + 1);
				add(DataType.Number, typeof(object), v => "number " + v.Number);
				add(DataType.UserData, typeof(Item), v => v.UserData.Object is SubItem ? new Item() : null); // null declines
				add(DataType.Table, typeof(Table), v => null);

				CompareWithGeneralConversion();

				using (new RegistrySnapshot(s_Types))
				{
					Sink sink = new Sink();
					Script s = NewScript(sink, InteropAccessMode.Reflection);
					s.DoString("sink:String('a')");
					Assert.AreEqual("converted a", sink.Got);
					s.DoString("sink:Int(4)");
					Assert.AreEqual(5, sink.Got);
				}
			}
			finally
			{
				foreach (var pair in set)
					converters.SetScriptToClrCustomConversion(pair.Key, pair.Value);
			}
		}

		[Test]
		public void InteropArguments_MissingExtraAndMultipleValues()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Sink sink = new Sink();
				Script s = NewScript(sink, InteropAccessMode.Reflection);

				s.DoString("sink:String()");
				Assert.IsNull(sink.Got);
				s.DoString("sink:String(none())");
				Assert.IsNull(sink.Got);
				s.DoString("sink:String((function() return 'first', 'second' end)())");
				Assert.AreEqual("first", sink.Got);
				s.DoString("sink:ParamStrings(none(), 'a')");
				Assert.AreEqual(",a", string.Join(",", (string[])sink.Got));
				s.DoString("sink:Int(1)");
				Assert.AreEqual("cannot convert a void to a clr type System.Int32",
					Assert.Throws<ScriptRuntimeException>(() => s.DoString("sink:Int()")).Message);

				s.DoString("sink:Dyn('x')");
				Assert.AreEqual("String x", sink.Got);
				s.DoString("sink:Dyn(item)");
				Assert.AreEqual("UserData " + typeof(Item).FullName, sink.Got);
			}
		}

		[Test]
		public void InteropArguments_ParamsArrays()
		{
			using (new RegistrySnapshot(s_Types.Concat(new[] { typeof(string[]) }).ToArray()))
			{
				Sink sink = new Sink();
				Script s = NewScript(sink, InteropAccessMode.Reflection);
				UserData.RegisterType<string[]>();
				string[] own = { "own" };
				s.Globals["array"] = UserData.Create(own);

				s.DoString("sink:ParamStrings()");
				Assert.AreEqual(0, ((string[])sink.Got).Length);
				s.DoString("sink:ParamStrings('a', 2, true)");
				Assert.AreEqual("a,2,True", string.Join(",", (string[])sink.Got));
				s.DoString("sink:ParamStrings((function() return 'a', 'b' end)())");
				Assert.AreEqual("a,b", string.Join(",", (string[])sink.Got));
				s.DoString("sink:ParamStrings(array)");
				Assert.AreSame(own, sink.Got, "one array is passed as it is");

				s.DoString("sink:ParamObjects(1, 'a', nil, item)");
				object[] got = (object[])sink.Got;
				Assert.AreEqual(3, got.Length);
				Assert.AreEqual("a", got[0]);
				Assert.IsNull(got[1]);
				Assert.IsTrue(got[2] is Item);
				s.DoString("sink:ParamObjects(1)");
				Assert.AreEqual(0, ((object[])sink.Got).Length);
			}
		}

		[Test]
		public void InteropArguments_OverloadsByUserDataType()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Sink(), InteropAccessMode.Reflection);
				const string calls = @"return sink:Over(item) .. ',' .. sink:Over('a') .. ',' .. sink:Over(item, 1.5) .. ','
					.. sink:Over(sub, 'b') .. ',' .. sink:Over(item, 1, 'c') .. ',' .. sink:Over(nil, 'd')";

				// The second round takes the choices the first one cached.
				for (int i = 0; i < 2; i++)
					Assert.AreEqual("item,string,item double,item string,three,item string", s.DoString(calls).String);
			}
		}
	}
}
