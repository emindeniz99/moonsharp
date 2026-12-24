using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Serialization.Json;
using NUnit.Framework;


namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class JsonSerializationTests
	{
		[Test]
		public void JsonSerialization_ControlCharactersAreEscaped()
		{
			// A JSON parser rejects a raw character below U+0020, in a key as in a value.
			for (char c = '\0'; c <= ' '; c++)
			{
				string text = "a" + c + c + "b";
				Table t = new Table(null);
				t[text] = text;

				string json = t.TableToJson();

				Assert.IsFalse(json.Any(j => j < ' '), "U+" + ((int)c).ToString("x4") + ": " + json);
				Assert.AreEqual(text, JsonTableConverter.ParseString(json).Table.Get(text).String);
			}
		}

		[Test]
		public void JsonSerialization_ControlCharacterWithoutAShortForm()
		{
			DynValue v = new Script().DoString(@"return json.serialize({ '\1\31\n\127' })");
			Assert.AreEqual("[\"\\u0001\\u001f\\n\u007f\"]", v.String);
		}

		void AssertTableValues(Table t)
		{
			Assert.AreEqual(DataType.Number, t.Get("aNumber").Type);
			Assert.AreEqual(1, t.Get("aNumber").Number);

			Assert.AreEqual(DataType.String, t.Get("aString").Type);
			Assert.AreEqual("2", t.Get("aString").String);

			Assert.AreEqual(DataType.Table, t.Get("anObject").Type);
			Assert.AreEqual(DataType.Table, t.Get("anArray").Type);

			Assert.AreEqual(DataType.String, t.Get("slash").Type);
			Assert.AreEqual("a/b", t.Get("slash").String);

			Table o = t.Get("anObject").Table;

			Assert.AreEqual(DataType.Number, o.Get("aNumber").Type);
			Assert.AreEqual(3, o.Get("aNumber").Number);

			Assert.AreEqual(DataType.String, o.Get("aString").Type);
			Assert.AreEqual("4", o.Get("aString").String);

			Table a = t.Get("anArray").Table;

			//				'anArray' : [ 5, '6', true, null, { 'aNumber' : 7, 'aString' : '8' } ]

			Assert.AreEqual(DataType.Number, a.Get(1).Type);
			Assert.AreEqual(5, a.Get(1).Number);

			Assert.AreEqual(DataType.String, a.Get(2).Type);
			Assert.AreEqual("6", a.Get(2).String);

			Assert.AreEqual(DataType.Boolean, a.Get(3).Type);
			Assert.IsTrue(a.Get(3).Boolean);

			Assert.AreEqual(DataType.Boolean, a.Get(3).Type);
			Assert.IsTrue(a.Get(3).Boolean);

			Assert.AreEqual(DataType.UserData, a.Get(4).Type);
			Assert.IsTrue(JsonNull.IsJsonNull(a.Get(4)));

			Assert.AreEqual(DataType.Table, a.Get(5).Type);
			Table s = a.Get(5).Table;

			Assert.AreEqual(DataType.Number, s.Get("aNumber").Type);
			Assert.AreEqual(7, s.Get("aNumber").Number);

			Assert.AreEqual(DataType.String, s.Get("aString").Type);
			Assert.AreEqual("8", s.Get("aString").String);

			Assert.AreEqual(DataType.Number, t.Get("aNegativeNumber").Type);
			Assert.AreEqual(-9, t.Get("aNegativeNumber").Number);
		}


		[Test]
		public void JsonDeserialization()
		{
			string json = @"{
				'aNumber' : 1,
				'aString' : '2',
				'anObject' : { 'aNumber' : 3, 'aString' : '4' },
				'anArray' : [ 5, '6', true, null, { 'aNumber' : 7, 'aString' : '8' } ],
				'aNegativeNumber' : -9,
				'slash' : 'a\/b'
				}
			".Replace('\'', '\"');

			Table t = JsonTableConverter.ParseString(json).Table;
			AssertTableValues(t);
#pragma warning disable 618 // the name of 2.0, for games that come from there
			AssertTableValues(JsonTableConverter.JsonToTable(json));
#pragma warning restore 618
		}

		[Test]
		public void JsonSerialization()
		{
			string json = @"{
				'aNumber' : 1,
				'aString' : '2',
				'anObject' : { 'aNumber' : 3, 'aString' : '4' },
				'anArray' : [ 5, '6', true, null, { 'aNumber' : 7, 'aString' : '8' } ],
				'aNegativeNumber' : -9,
				'slash' : 'a\/b'
				}
			".Replace('\'', '\"');

			Table t1 = JsonTableConverter.ParseString(json).Table;

			string json2 = JsonTableConverter.TableToJson(t1);

			Table t = JsonTableConverter.ParseString(json2).Table;

			AssertTableValues(t);
		}


		[Test]
		public void JsonObjectSerialization()
		{
			object o = new
			{
				aNumber = 1,
				aString = "2",
				anObject = new
				{
					aNumber = 3,
					aString = "4"
				},
				anArray = new object[]
				{
					5,
					"6",
					true,
					null,
					new
					{
						aNumber = 7,
						aString = "8"
					}
				},
				aNegativeNumber = -9,
				slash = "a/b"
			};


			string json = JsonTableConverter.ObjectToJson(o);

			Table t = JsonTableConverter.ParseString(json).Table;

			AssertTableValues(t);
		}


		[Test]
		public void JsonEmptyArrayDefaultToTable()
		{
			object o = new
			{
				anEmptyArray = new object[] {},
			};


			string json = JsonTableConverter.ObjectToJson(o);

			Table t = JsonTableConverter.ParseString(json).Table;

			Assert.AreEqual(DataType.Table, t.Get("anEmptyArray").Type);
		}


		[Test]
		public void JsonEmptyArrayVsEmptyObject()
		{
			object o = new
			{
				anEmptyObject = new {},
				anEmptyArray = new object[] {},
				anExplicitEmptyArray = JsonEmptyArray.Create(),
			};


			string json = JsonTableConverter.ObjectToJson(o);

			Table t = JsonTableConverter.ParseString(json, null, true).Table;

			Assert.AreEqual(DataType.Table, t.Get("anEmptyObject").Type);
			Assert.True(JsonEmptyArray.IsJsonEmptyArray(t.Get("anEmptyArray")));
			Assert.True(JsonEmptyArray.IsJsonEmptyArray(t.Get("anExplicitEmptyArray")));
		}


		[Test]
		public void JsonRootEmptyArray()
		{
			object[] a = new object[] {};

			string json = JsonTableConverter.ObjectToJson(a);

			DynValue v = JsonTableConverter.ParseString(json, null, true);

			Assert.True(JsonEmptyArray.IsJsonEmptyArray(v));
		}

		private class LinkedNode
		{
			public string Name { get { return "n"; } }
			public LinkedNode Next { get; set; }
			public int WriteOnly { set { } }
			public int this[int index] { get { return index; } }
		}

		// Like Unity's Vector3, whose normalized is a Vector3 again.
		private struct Direction
		{
			public Direction Normalized { get { return new Direction(); } }
		}

		// These overflowed the native stack, which ends the process.
		[Test]
		public void JsonObjectToJson_ObjectsThatDoNotEndAreAnError()
		{
			var node = new LinkedNode();
			node.Next = node;
			var list = new List<object>();
			list.Add(list);

			foreach (object o in new object[] { node, list, new Direction() })
			{
				var ex = Assert.Throws<ScriptRuntimeException>(() => JsonTableConverter.ObjectToJson(o));
				Assert.AreEqual("object nesting exceeds 200 levels", ex.Message);
			}
		}

		[Test]
		public void JsonObjectToJson_LeavesOutWriteOnlyPropertiesAndIndexers()
		{
			Assert.AreEqual("{\"Name\":\"n\",\"Next\":{\"Name\":\"n\",\"Next\":null}}",
				JsonTableConverter.ObjectToJson(new LinkedNode { Next = new LinkedNode() }));
		}

		// German and Turkish use a decimal comma. JSON must not.
		[Test]
		public void JsonSerialize_NumbersIgnoreCulture()
		{
			foreach (string culture in new[] { "de-DE", "tr-TR", "fr-FR" })
			{
				string json = Utils.WithCulture(culture, () =>
					new Script(CoreModules.Json).DoString("return json.serialize({ x = 1.5 })").String);

				Assert.AreEqual("{\"x\":1.5}", json, culture);
			}
		}

		[Test]
		public void TableSerialize_NumbersIgnoreCulture()
		{
			string lua = Utils.WithCulture("de-DE", () =>
			{
				var t = new Table(null);
				t.Set("x", DynValue.NewNumber(2.25));
				return MoonSharp.Interpreter.Serialization.SerializationExtensions.Serialize(t);
			});

			StringAssert.Contains("2.25", lua);
			StringAssert.DoesNotContain("2,25", lua);
		}

		[Test]
		[Lua52]
		public void JsonSerialization_KeysThatAreNoExactIntegersAreLeftOut()
		{
			// From 2^53 on a double stands for several integers, so its digits would name a key nobody wrote.
			Assert.AreEqual("[\"{}\",\"{\\\"9007199254740991\\\":1}\",\"{\\\"-9007199254740991\\\":1}\",\"{}\",\"{}\"]", new Script(CoreModules.Preset_Complete).DoString(@"
				local out = {}
				for i, k in ipairs{ 2^53, 2^53 - 1, 1 - 2^53, 1.5, 1e300 } do out[i] = json.serialize({ [k] = 1 }) end
				return json.serialize(out)").String);
		}
	}
}
