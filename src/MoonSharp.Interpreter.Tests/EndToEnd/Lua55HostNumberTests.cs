using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.Serialization;
using MoonSharp.Interpreter.Serialization.Json;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Integers of a Lua 5.5 script where they meet C#: callback arguments, JSON and serialized tables. Members of
	/// userdata are in <see cref="NumberTargetsTests"/>.
	/// </summary>
	[TestFixture]
	public class Lua55HostNumberTests
	{
		static Script Lua55()
		{
			return new Script(CoreModules.Preset_Complete | CoreModules.Json, LuaVersion.Lua55);
		}

		static string Error(Action code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => code()).Message;
		}

		// The arguments of a callback: in a list of their own, and in place on the stack.
		[TestCase(false)]
		[TestCase(true)]
		public void Lua55Host_CallbackArguments(bool inPlace)
		{
			Script script = Lua55();
			script.Globals["long"] = DynValue.NewCallback(new CallbackFunction((c, a) => DynValue.NewInteger(a.AsLong(0, "long"))) { UsesArgumentsOnlyDuringCall = inPlace });
			script.Globals["int"] = DynValue.NewCallback(new CallbackFunction((c, a) => DynValue.NewInteger(a.AsInt(0, "int"))) { UsesArgumentsOnlyDuringCall = inPlace });
			script.Globals["read"] = DynValue.NewCallback(new CallbackFunction((c, a) =>
			{
				long i;
				bool integer = a.TryGetInteger(1, out i);
				return DynValue.NewString(a.TypeAt(1) + " " + integer + " " + (integer ? i.ToString() : "") + " " + a.TryGetInteger(7, out i));
			}) { UsesArgumentsOnlyDuringCall = inPlace });

			Assert.AreEqual(9007199254740993L, script.DoString("return long(9007199254740993)").Integer);
			Assert.AreEqual(long.MaxValue, script.DoString("return long(math.maxinteger)").Integer);
			Assert.AreEqual(long.MinValue, script.DoString("return long(math.mininteger)").Integer);
			Assert.AreEqual(9007199254740993L, script.DoString("return long('9007199254740993')").Integer);
			Assert.AreEqual(3, script.DoString("return long(3.0)").Integer);
			Assert.AreEqual(int.MinValue, script.DoString("return int(-2147483648)").Integer);

			StringAssert.Contains("bad argument #1 to 'long' (number has no integer representation)", Error(() => script.DoString("long(1.5)")));
			StringAssert.Contains("bad argument #1 to 'int' (number has no integer representation)", Error(() => script.DoString("int(2^63)")));
			StringAssert.Contains("bad argument #1 to 'int' (integer 2147483648 is out of range for Int32)", Error(() => script.DoString("int(2147483648)")));
			StringAssert.Contains("number expected, got nil", Error(() => script.DoString("long(nil)")));

			Assert.AreEqual("Number True 9007199254740993 False", script.DoString("return read(0, 9007199254740993)").String);
			Assert.AreEqual("Number False  False", script.DoString("return read(0, 1.0)").String);
			Assert.AreEqual("String False  False", script.DoString("return read(0, '1')").String);
		}

		[Test]
		[Lua52]
		public void Lua55Host_CallbackArgumentsOfLua52AreCutOff()
		{
			Script script = new Script();
			script.Globals["int"] = DynValue.NewCallback((c, a) => DynValue.NewNumber(a.AsInt(0, "int")));
			Assert.AreEqual(1, script.DoString("return int(1.5)").Number);
			Assert.AreEqual(int.MinValue, script.DoString("return int(2^40)").Number);
		}

		[Test]
		public void Lua55Host_JsonKeepsIntegers()
		{
			Script script = Lua55();

			Assert.AreEqual("{\"v\":9007199254740993}", script.DoString("return json.serialize({ v = 9007199254740993 })").String);
			Assert.AreEqual("[9223372036854775807,-9223372036854775808,0,-1]", script.DoString("return json.serialize({ math.maxinteger, math.mininteger, 0, -1 })").String);
			Assert.AreEqual("{\"9007199254740993\":1}", script.DoString("return json.serialize({ [9007199254740993] = 1 })").String);
			Assert.AreEqual("{\"9007199254740992\":1}", script.DoString("return json.serialize({ [2^53] = 1 })").String);
			// A float with the value of an integer is written as one, as the JSON of the hosts has it.
			Assert.AreEqual("[1,1.5,null]", script.DoString("return json.serialize({ 1.0, 1.5, 1/0 })").String);

			Assert.AreEqual("integer 9007199254740993 integer -9223372036854775808 integer 9223372036854775807 float 9.2233720368547758e+18 float float integer",
				script.DoString(@"
					local t = json.parse('[9007199254740993, -9223372036854775808, 9223372036854775807, 9223372036854775808, 1.0, 1e3, 7]')
					local r = {}
					for i, v in ipairs(t) do r[#r + 1] = math.type(v) if i < 5 then r[#r + 1] = tostring(v) end end
					return table.concat(r, ' ')").String);

			// The modes for big integers change only what 64 bits do not hold.
			Assert.AreEqual("integer float integer string", script.DoString(@"
				local text = '[9007199254740993, 18446744073709551615]'
				local a, b = json.parse(text, false, 'int64'), json.parse(text, false, 'string')
				return math.type(a[1]) .. ' ' .. math.type(a[2]) .. ' ' .. math.type(b[1]) .. ' ' .. type(b[2])").String);
		}

		enum Big : ulong { Small = 3, Huge = 18446744073709551615 }

		class Row
		{
			public long Id { get { return 9007199254740993; } }
			public ulong U { get { return ulong.MaxValue; } }
			public int? N { get { return 5; } }
			public double D { get { return 2; } }
			public DayOfWeek Day { get { return DayOfWeek.Friday; } }
			public List<long> Ids { get { return new List<long> { long.MaxValue }; } }
		}

		[Test]
		public void Lua55Host_ObjectsToJsonAndTables()
		{
			Assert.AreEqual("{\"Id\":9007199254740993,\"U\":1.8446744073709552e+19,\"N\":5,\"D\":2,\"Day\":5,\"Ids\":[9223372036854775807]}",
				JsonTableConverter.ObjectToJson(new Row()));

			Table t = ObjectValueConverter.SerializeObjectToDynValue(Lua55(), new Row()).Table;
			Assert.AreEqual("Id True 9007199254740993, U False 0, N True 5, D False 0, Day True 5",
				string.Join(", ", new[] { "Id", "U", "N", "D", "Day" }.Select(k => k + " " + t.Get(k).IsInteger + " " + (t.Get(k).IsInteger ? t.Get(k).Integer : 0)).ToArray()));
			Assert.IsTrue(ObjectValueConverter.SerializeObjectToDynValue(Lua55(), Big.Small).IsInteger);
			Assert.IsFalse(ObjectValueConverter.SerializeObjectToDynValue(Lua55(), Big.Huge).IsInteger);

			// A Lua 5.2 script gets what it always got. Without a script the integers stay until one gets the table.
			Assert.IsFalse(ObjectValueConverter.SerializeObjectToDynValue(new Script(CoreModules.Preset_Complete, LuaVersion.Lua52), new Row()).Table.Get("Id").IsInteger);
			Assert.IsTrue(ObjectValueConverter.SerializeObjectToDynValue(null, new Row()).Table.Get("Id").IsInteger);
			Assert.IsTrue(JsonTableConverter.ParseString("{\"id\":9007199254740993}").Table.Get("id").IsInteger);
		}

		[Test]
		public void Lua55Host_SerializedTableKeepsIntegers()
		{
			foreach (long i in new long[] { 0, 9007199254740993, long.MaxValue, long.MinValue, -5 })
			{
				Script script = Lua55(); // ${ } makes a table without a script, the only kind that Serialize takes
				Table t = script.Call(script.LoadString("local i = ...; return ${ v = i, [i] = true }"), DynValue.NewInteger(i)).Table;
				DynValue back = script.DoString(t.Serialize(true).Replace("${", "{"));

				Assert.AreEqual(i, back.Table.Get("v").Integer, i.ToString());
				Assert.IsTrue(back.Table.Get("v").IsInteger, i.ToString());
				Assert.IsTrue(back.Table.Get(DynValue.NewInteger(i)).Boolean, i.ToString());
			}
		}
	}
}
