using System;
using System.Text;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Results of registered methods called from Lua. A reflected method gives its result to the VM as a
	/// value, without a <see cref="DynValue"/> around it, and <c>ObjectToLuaValue</c> converts numbers, strings
	/// and booleans directly. Both are shortcuts past <see cref="DynValue.FromObject"/>, so each test checks
	/// that a script sees what the general conversion gives: the same values, the same errors, and custom
	/// converters still first.
	/// </summary>
	[TestFixture]
	public class MethodResultConversionTests
	{
		public class Item
		{
			public int A = 7;
		}

		public struct Pair
		{
			public int x, y;
		}

		public enum Registered { One = 1, Two = 2 }
		public enum Plain { Three = 3 }

		public class NotRegistered { }

		public class SelfDescribed : IUserDataType
		{
			public DynValue Index(Script script, DynValue index, bool isDirectIndexing) { return DynValue.NewString("idx:" + index.String); }
			public bool SetIndex(Script script, DynValue index, DynValue value, bool isDirectIndexing) { return false; }
			public DynValue MetaIndex(Script script, string metaname) { return null; }
		}

		public class Source
		{
			public Item TheItem = new Item();
			public Table TheTable;

			public int Int() { return 42; }
			public double Double() { return 1.5; }
			public float Float() { return 0.25f; }
			public decimal Decimal() { return 12.5m; }
			public long Long() { return 1L << 40; }
			public ulong ULong() { return 1UL << 41; }
			public sbyte SByte() { return -3; }
			public bool True() { return true; }
			public bool False() { return false; }
			public string String() { return "text"; }
			public string NullString() { return null; }
			public char Char() { return 'c'; }
			public StringBuilder Builder() { return new StringBuilder("built"); }
			public Item Class() { return TheItem; }
			public Item NullClass() { return null; }
			public Pair Struct() { return new Pair { x = 3, y = 4 }; }
			public Pair? NullableStruct() { return new Pair { x = 5, y = 6 }; }
			public Pair? NullStruct() { return null; }
			public int? NullableInt() { return 9; }
			public int? NullInt() { return null; }
			public Registered Enum() { return Registered.Two; }
			public Plain PlainEnum() { return Plain.Three; }
			public object BoxedInt() { return 11; }
			public object BoxedString() { return "boxed"; }
			public Table Table() { return TheTable; }
			public DynValue Dyn() { return DynValue.NewString("dyn"); }
			public DynValue Tuple() { return DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2)); }
			public SelfDescribed Self() { return new SelfDescribed(); }
			public NotRegistered Unconvertible() { return new NotRegistered(); }
			public void Nothing() { }
			public int WithContext(ScriptExecutionContext context) { return context != null ? 21 : -1; }
			public int WithOut(out string s) { s = "out"; return 5; }
			public int Overloaded(int a) { return a + 1; }
			public string Overloaded(string a) { return a + "!"; }
			public static int Static() { return 77; }
		}

		// What a script can tell about a value.
		const string Describe = @"function describe(...)
			local n = select('#', ...)
			local v = ...
			local t = type(v)
			if t == 'userdata' then
				local function get(k) local ok, a = pcall(function() return v[k] end) return ok and a or nil end
				return n .. ':userdata:' .. tostring(get('A') or get('x'))
			elseif t == 'table' then return n .. ':table:' .. tostring(v[1])
			else return n .. ':' .. t .. ':' .. tostring(v) end
		end";

		static readonly string[] s_Methods =
		{
			"Int", "Double", "Float", "Decimal", "Long", "ULong", "SByte", "True", "False", "String", "NullString",
			"Char", "Builder", "Class", "NullClass", "Struct", "NullableStruct", "NullStruct", "NullableInt",
			"NullInt", "Enum", "PlainEnum", "BoxedInt", "BoxedString", "Table", "Dyn", "Self",
		};

		static Script NewScript(Source src)
		{
			UserData.RegisterType<Source>();
			UserData.RegisterType<Item>();
			UserData.RegisterType<Pair>();
			UserData.RegisterType<Registered>();
			UserData.RegisterType<SelfDescribed>();
			Script s = new Script();
			src.TheTable = new Table(s, DynValue.NewString("first"));
			s.Globals["src"] = src;
			s.DoString(Describe);
			return s;
		}

		static Type[] s_Types = { typeof(Source), typeof(Item), typeof(Pair), typeof(Registered), typeof(SelfDescribed) };

		void EveryResultIsWhatFromObjectGives(bool exactInt64)
		{
			using (new RegistrySnapshot(s_Types))
			{
				Source src = new Source();
				Script s = NewScript(src);
				s.Options.ExactInt64Interop = exactInt64;
				DynValue describe = s.Globals.Get("describe");

				foreach (string name in s_Methods)
				{
					object clr = typeof(Source).GetMethod(name).Invoke(src, null);
					string general = s.Call(describe, DynValue.FromObject(s, clr)).String;
					string fromMethod = s.DoString("return describe(src:" + name + "())").String;
					Assert.AreEqual(general, fromMethod, name);

					// Script.Call with objects converts with the same shortcut.
					Assert.AreEqual(general, s.Call(describe, clr).String, name + " as an argument");
				}
			}
		}

		[Test]
		public void MethodResults_AreWhatFromObjectGives()
		{
			EveryResultIsWhatFromObjectGives(false);
		}

		[Test]
		public void MethodResults_AreWhatFromObjectGives_ExactInt64()
		{
			EveryResultIsWhatFromObjectGives(true);
		}

		[Lua52]
		[Test]
		public void MethodResults_HaveTheExpectedValues()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Source());

				Assert.AreEqual("1:number:42", s.DoString("return describe(src:Int())").String);
				Assert.AreEqual("1:number:1.5", s.DoString("return describe(src:Double())").String);
				Assert.AreEqual("1:number:-3", s.DoString("return describe(src:SByte())").String);
				Assert.AreEqual("1:boolean:true", s.DoString("return describe(src:True())").String);
				Assert.AreEqual("1:boolean:false", s.DoString("return describe(src:False())").String);
				Assert.AreEqual("1:string:text", s.DoString("return describe(src:String())").String);
				Assert.AreEqual("1:nil:nil", s.DoString("return describe(src:NullString())").String);
				Assert.AreEqual("1:string:c", s.DoString("return describe(src:Char())").String);
				Assert.AreEqual("1:string:built", s.DoString("return describe(src:Builder())").String);
				Assert.AreEqual("1:userdata:7", s.DoString("return describe(src:Class())").String);
				Assert.AreEqual("1:nil:nil", s.DoString("return describe(src:NullClass())").String);
				Assert.AreEqual("1:userdata:3", s.DoString("return describe(src:Struct())").String);
				Assert.AreEqual("1:userdata:5", s.DoString("return describe(src:NullableStruct())").String);
				Assert.AreEqual("1:nil:nil", s.DoString("return describe(src:NullStruct())").String);
				Assert.AreEqual("1:number:9", s.DoString("return describe(src:NullableInt())").String);
				Assert.AreEqual("1:nil:nil", s.DoString("return describe(src:NullInt())").String);
				Assert.AreEqual("1:number:3", s.DoString("return describe(src:PlainEnum())").String);
				Assert.AreEqual("1:number:11", s.DoString("return describe(src:BoxedInt())").String);
				Assert.AreEqual("1:table:first", s.DoString("return describe(src:Table())").String);
				Assert.AreEqual("1:string:dyn", s.DoString("return describe(src:Dyn())").String);
				Assert.AreEqual("2:number:1", s.DoString("return describe(src:Tuple())").String);
				Assert.AreEqual("1:userdata:idx:A", s.DoString("return describe(src:Self())").String);
				Assert.AreEqual("0:nil:nil", s.DoString("return describe(src:Nothing())").String, "a void method gives no value");
				Assert.AreEqual("1:number:21", s.DoString("return describe(src:WithContext())").String);
				Assert.AreEqual("2:number:5", s.DoString("return describe(src:WithOut())").String);
				Assert.AreEqual("out", s.DoString("local a, b = src:WithOut() return b").String);
				Assert.AreEqual("1:number:6", s.DoString("return describe(src:Overloaded(5))").String);
				Assert.AreEqual("1:string:x!", s.DoString("return describe(src:Overloaded('x'))").String);
				Assert.AreEqual("1:number:77", s.DoString("return describe(src.Static())").String);
				Assert.AreEqual(true, s.DoString("return src:Enum() == src:Enum() and src:Class() == src:Class()").Boolean);
				Assert.AreEqual(119, s.DoString("local t = 0 for i = 1, 3 do t = t + src:Int() - src:SByte() - src:Double() * 2 end return t + src:Int() - src:Int() - 7").Number);
			}
		}

		[Test]
		public void MethodResults_AnUnconvertibleResultIsStillAnError()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Source());
				ScriptRuntimeException fromMethod = Assert.Throws<ScriptRuntimeException>(() => s.DoString("return src:Unconvertible()"));
				ScriptRuntimeException general = Assert.Throws<ScriptRuntimeException>(() => DynValue.FromObject(s, new NotRegistered()));
				Assert.AreEqual(general.Message, fromMethod.Message);
			}
		}

		[Lua52]
		[Test]
		public void MethodResults_ACustomConverterStillWins()
		{
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Source());
				DynValue describe = s.Globals.Get("describe");
				var converters = Script.GlobalOptions.CustomConverters;

				try
				{
					converters.SetClrToScriptCustomConversion(typeof(sbyte), (script, o) => DynValue.NewString("sbyte " + o));
					converters.SetClrToScriptCustomConversion(typeof(StringBuilder), (script, o) => DynValue.NewNumber(((StringBuilder)o).Length));
					converters.SetClrToScriptCustomConversion(typeof(Item), (script, o) => DynValue.NewNumber(((Item)o).A));
					// A converter that declines (null) leaves the value to the standard conversion.
					converters.SetClrToScriptCustomConversion(typeof(float), (script, o) => null);

					Assert.AreEqual("1:string:sbyte -3", s.DoString("return describe(src:SByte())").String);
					Assert.AreEqual("1:number:5", s.DoString("return describe(src:Builder())").String);
					Assert.AreEqual("1:number:7", s.DoString("return describe(src:Class())").String);
					Assert.AreEqual("1:number:0.25", s.DoString("return describe(src:Float())").String);
					Assert.AreEqual("1:number:42", s.DoString("return describe(src:Int())").String, "other types are not affected");

					Assert.AreEqual("1:string:sbyte 4", s.Call(describe, (sbyte)4).String, "as an argument of Script.Call");
					Assert.AreEqual("1:number:0.5", s.Call(describe, 0.5f).String);
				}
				finally
				{
					converters.SetClrToScriptCustomConversion(typeof(sbyte), (Func<Script, object, DynValue>)null);
					converters.SetClrToScriptCustomConversion(typeof(StringBuilder), (Func<Script, object, DynValue>)null);
					converters.SetClrToScriptCustomConversion(typeof(Item), (Func<Script, object, DynValue>)null);
					converters.SetClrToScriptCustomConversion(typeof(float), (Func<Script, object, DynValue>)null);
				}

				Assert.AreEqual("1:number:-3", s.DoString("return describe(src:SByte())").String);
				Assert.AreEqual("1:userdata:7", s.DoString("return describe(src:Class())").String);
			}
		}

		[Test]
		public void MethodResults_ACallFromCSharpGetsItsOwnDynValue()
		{
			// Only the VM takes the result as a value. A host that calls the method's callback gets a
			// DynValue of its own, which it may keep and change.
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Source());
				DynValue method = s.DoString("return src.Int");
				DynValue self = s.Globals.Get("src");

				DynValue a = s.Call(method, self);
				DynValue b = s.Call(method, self);
				Assert.AreEqual(42, a.Number);
				Assert.AreNotSame(a, b);
				Assert.IsFalse(a.ReadOnly);

				DynValue viaPcall = s.DoString("return select(2, pcall(src.Int, src)) + select(2, pcall(src.Class, src)).A");
				Assert.AreEqual(49, viaPcall.Number);
			}
		}

		[Lua52]
		[Test]
		public void MethodResults_SurviveNestedCallsAndCoroutines()
		{
			// The result waits in one slot of the processor until the call returns; calls nested in the
			// arguments, in a metamethod and in another coroutine must not mix their results up.
			using (new RegistrySnapshot(s_Types))
			{
				Script s = NewScript(new Source());
				Assert.AreEqual("6:text!:43:7", s.DoString(@"
					local co = coroutine.wrap(function() while true do coroutine.yield(src:Class().A) end end)
					local a = src:Overloaded(src:Overloaded(src:Overloaded(src:Overloaded(2))))
					local b = src:Overloaded(src:String())
					local c = src:Overloaded(src:Int())
					return a .. ':' .. b .. ':' .. c .. ':' .. co()").String);
			}
		}
	}
}
