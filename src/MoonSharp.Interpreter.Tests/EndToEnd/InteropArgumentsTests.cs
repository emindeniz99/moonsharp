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
	[Lua52]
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

			public int Depth(int n, string s, Script script)
			{
				if (n == 0)
					return 0;

				script.Globals["depth"] = n - 1;
				double inner = script.DoString("return sink:Depth(depth, 'inner' .. depth)").Number;
				return s == (n == 3 ? "outer" : "inner" + n) ? 1 + (int)inner : -100;
			}

			public string Fails(string s, bool fail) { if (fail) throw new InvalidOperationException(s); return s; }
			public int Swap(int a, ref int b, out string c) { c = "c" + a; b = b + a; return b; }
			public object Keep(object a, object b) { return b; }

			Script m_Script;
			public Script Nested { get { return m_Script; } set { m_Script = value; } }
			int m_Countdown;
			public int Countdown
			{
				get { return m_Countdown; }
				set { m_Countdown = value; if (value > 0) m_Script.DoString("sink.Countdown = " + (value - 1)); }
			}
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

		// An argument that cannot be converted names its parameter ("bad argument #1 'x' to 'String' (string expected, got table)"),
		// which the general conversion does not know ("cannot convert a table to a clr type System.String").
		static string NoParameter(string result)
		{
			return result.StartsWith("error: bad argument #1 'x' ") && result.Contains(" expected, got ")
				|| result.StartsWith("error: cannot convert a ") && !result.StartsWith("error: cannot convert a number") ? "error: no conversion" : result;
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
							Assert.AreEqual(NoParameter(general), NoParameter(Result(() => { s.Call(call, v); return sink.Got; })), what);

							// A call from C# passes a list of arguments, not the value stack.
							Assert.AreEqual(NoParameter(general), NoParameter(Result(() => { s.Call(method, v); return sink.Got; })), what + " from C#");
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
				Assert.AreEqual("bad argument #1 'x' to 'Int' (int expected, got no value)",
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

		// The argument array of a finished call serves the next call of the same method.
		[Test]
		public void InteropArguments_CallsDoNotShareAnArray()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Sink sink = new Sink();
				Script s = NewScript(sink, InteropAccessMode.Reflection);

				Assert.AreEqual(3, s.DoString("return sink:Depth(3, 'outer')").Number, "a method that calls itself");
				Assert.AreEqual(3, s.DoString("return sink:Depth(3, 'outer')").Number);

				Assert.Throws<InvalidOperationException>(() => s.DoString("sink:Fails('x', true)"));
				Assert.AreEqual("y", s.DoString("return sink:Fails('y', false)").String, "after a call that threw");

				Assert.AreEqual("5 5 c2 11 11 c1", s.DoString(@"
					local a, b, c = sink:Swap(2, 3)
					local d, e, f = sink:Swap(1, 10)
					return table.concat({ a, b, c, d, e, f }, ' ')").String);

				Assert.AreEqual("a:nil", s.DoString("return sink:Keep(1, 'a') .. ':' .. tostring(sink:Keep(2))").String, "no value stays from the call before");

				sink.Nested = s;
				s.DoString("sink.Countdown = 3");
				Assert.AreEqual(0, sink.Countdown, "a setter that sets itself");
				s.DoString("sink.Nested = nil");
				Assert.IsNull(sink.Nested);
			}
		}

		[Test]
		public void InteropArguments_CallsOnTwoThreadsDoNotShareAnArray()
		{
			using (new RegistrySnapshot(s_Types))
			{
				string[] results = new string[4];
				Script[] scripts = results.Select(_ => NewScript(new Sink(), InteropAccessMode.Reflection)).ToArray();

				var threads = scripts.Select((s, i) => new System.Threading.Thread(() =>
				{
					results[i] = s.DoString(@"
						local me = 'thread " + i + @"'
						for n = 1, 20000 do
							if sink:Keep(n, me) ~= me then return 'mixed up' end
						end
						return me").String;
				})).ToArray();

				foreach (var t in threads) t.Start();
				foreach (var t in threads) t.Join();

				for (int i = 0; i < results.Length; i++)
					Assert.AreEqual("thread " + i, results[i]);
			}
		}

		static readonly InteropAccessMode?[] s_Modes = { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized, null };

		// Null: the descriptor of the source generator.
		static void Register(Type t, InteropAccessMode? mode)
		{
			if (mode == null)
				UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(t));
			else
				UserData.RegisterType(t, mode.Value);
		}

		[MoonSharpUserData]
		public class BoxSink
		{
			internal List<object> Seen = new List<object>();
			public object Field;
			public object Property { set { Seen.Add(value); } }
			public object this[object key] { get { Seen.Add(key); return null; } set { Seen.Add(value); } }
			public void Two(object a, object b) { Seen.Add(a); Seen.Add(b); }
			public void Params(params object[] a) { Seen.AddRange(a); }
			public void Array(object[] a) { Seen.AddRange(a); }
		}

		// Two threads that lock the arguments of Two(true, false) and Two(false, true) hang when every true is one
		// object, and a host that writes into its box would change true for every script.
		[Test]
		public void InteropArguments_EveryObjectArgumentHasABoxOfItsOwn()
		{
			using (new RegistrySnapshot(typeof(BoxSink), typeof(object[])))
			{
				UserData.RegisterType<object[]>();

				foreach (InteropAccessMode? mode in s_Modes)
				{
					UserData.UnregisterType<BoxSink>();
					Register(typeof(BoxSink), mode);

					foreach (string value in new[] { "true", "false", "1", "255" })
					{
						var sink = new BoxSink();
						var items = new object[2];
						Script script = new Script();
						script.Globals["o"] = sink;
						script.Globals["items"] = items;
						script.DoString("local x = " + value + @"
							o:Two(x, x) o:Params(x, x) o:Array({ x, x })
							o.Property = x o.Property = x
							local _ = o[x] _ = o[x] o[1.5] = x
							items[0] = x items[1] = x");
						sink.Seen.AddRange(items);

						for (int i = 0; i < 2; i++)
						{
							script.DoString("o.Field = " + value);
							sink.Seen.Add(sink.Field);
						}

						string which = (mode.HasValue ? mode.ToString() : "generated") + " " + value;
						Assert.AreEqual(15, sink.Seen.Count, which);

						for (int i = 0; i < sink.Seen.Count; i++)
							for (int k = 0; k < i; k++)
								Assert.AreNotSame(sink.Seen[k], sink.Seen[i], which + ", " + k + " and " + i);
					}
				}
			}
		}

		// Its static constructor fails, so every use of a static member does.
		[MoonSharpUserData]
		public class Broken
		{
			public static int Number;
			public static string Text;
			public static int Property { get; set; }
			public static void Method() { }
			static Broken() { throw new InvalidOperationException("broken"); }
		}

		[Test]
		public void InteropArguments_AFailedStaticConstructorIsTheSameErrorInEveryMode()
		{
			using (new RegistrySnapshot(typeof(Broken)))
			{
				foreach (InteropAccessMode? mode in s_Modes)
				{
					UserData.UnregisterType<Broken>();
					Register(typeof(Broken), mode);
					Script script = new Script();
					script.Globals["B"] = UserData.CreateStatic(typeof(Broken));

					foreach (string use in new[] { "B.Number = 1", "B.Text = 'a'", "return B.Number", "return B.Text", "B.Property = 1", "return B.Property", "B.Method()" })
					{
						string which = (mode.HasValue ? mode.ToString() : "generated") + " " + use;
						Exception error = null;

						try { script.DoString(use); }
						catch (Exception ex) { error = ex; }

						Assert.IsNotNull(error, which);
						Assert.AreEqual(typeof(TypeInitializationException), error.GetType(), which);
						Assert.AreEqual("broken", error.InnerException.Message, which);
					}
				}
			}
		}
	}
}
