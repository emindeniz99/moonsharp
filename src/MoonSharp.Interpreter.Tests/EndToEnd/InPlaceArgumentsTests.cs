using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Generated bindings read an argument where it lies on the stack of the VM when there is nothing to convert
	/// (CallbackArguments.TryGetInt32 and the others). Each value must arrive as through reflection, which does not do
	/// that, on both engines and in both versions of Lua.
	/// </summary>
	[TestFixture]
	public class InPlaceArgumentsTests
	{
		public enum Small : byte { A, B, C = 200 }
		public enum Wide : long { A, B, Big = 1L << 60 }
		public enum Unsigned : ulong { A, B }

		[MoonSharpUserData]
		public struct Spot
		{
			public int X;
			public Spot(int x) { X = x; }
		}

		[MoonSharpUserData]
		public class Taker
		{
			static string Text(object v) { return Convert.ToString(v, CultureInfo.InvariantCulture); }

			public string SByte(sbyte v) { return Text(v); }
			public string Byte(byte v) { return Text(v); }
			public string Short(short v) { return Text(v); }
			public string UShort(ushort v) { return Text(v); }
			public string Int(int v) { return Text(v); }
			public string UInt(uint v) { return Text(v); }
			public string Long(long v) { return Text(v); }
			public string ULong(ulong v) { return Text(v); }
			public string Float(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }
			public string Double(double v) { return BitConverter.DoubleToInt64Bits(v).ToString(CultureInfo.InvariantCulture); }
			public string SmallEnum(Small v) { return Text((long)v); }
			public string WideEnum(Wide v) { return Text((long)v); }
			public string UnsignedEnum(Unsigned v) { return Text((ulong)v); }
			public string Bool(bool v) { return Text(v); }
			public string Str(string v) { return v ?? "null"; }
			public string Tab(Table v) { return v == null ? "null" : "table " + v.Length; }
			public string Fun(Closure v) { return v == null ? "null" : "function " + v.Call().Number; }
			public string Struct(Spot v) { return "spot " + v.X; }
			public string Self(Taker v) { return v == null ? "null" : "taker"; }
			public string Optional(int v = 7) { return Text(v); }
			public string All(int a, string b, Spot c, double d, Taker e) { return a + " " + b + " " + c.X + " " + d.ToString(CultureInfo.InvariantCulture) + " " + (e != null); }

			public int Value { get; set; }
		}

		static readonly string[] s_Methods = { "SByte", "Byte", "Short", "UShort", "Int", "UInt", "Long", "ULong", "Float", "Double", "SmallEnum",
			"WideEnum", "UnsignedEnum", "Bool", "Str", "Tab", "Fun", "Struct", "Self", "Optional" };

		// The border of each type from both sides, as float and, in Lua 5.5, as integer; and everything that is no number.
		static readonly string[] s_Values = { "", "nil", "0", "-0.0", "1", "-1", "2.0", "2.5", "-2.5", "127", "128", "-128", "-129", "255", "256", "32767", "32768",
			"-32768", "-32769", "65535", "65536", "2147483647", "2147483648", "-2147483648", "-2147483649", "2147483648.0", "4294967295", "4294967296",
			"2^53", "2^53 + 1", "-2^53", "9007199254740991", "9007199254740993", "9223372036854775807", "-9223372036854775807 - 1", "2^63", "-2^63", "2^64", "1e300", "-1e300", "1/0",
			"-1/0", "0/0", "0.1", "'12'", "'x'", "''", "true", "false", "{1, 2}", "function() return 5 end", "print", "spot", "me", "two()", "none()" };

		static void InEveryWay(Action<Script, string> test)
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (bool registers in new[] { false, true })
				{
					var script = new Script(version);
					script.Options.RegisterVm = registers;
					test(script, version + (registers ? ", registers" : ", stack"));
				}
		}

		static void Register(bool generated)
		{
			foreach (Type type in new[] { typeof(Taker), typeof(Spot) })
			{
				UserData.UnregisterType(type);

				if (generated)
					UserData.RegisterType(GeneratedUserData.CreateDescriptor(type));
				else
					UserData.RegisterType(type, InteropAccessMode.Reflection);
			}
		}

		static void Fill(Script script)
		{
			script.Globals["me"] = new Taker();
			script.Globals["spot"] = new Spot(4);
			script.DoString("function two() return 3, 4 end function none() end");
		}

		static Dictionary<string, string> Results(bool generated)
		{
			var results = new Dictionary<string, string>();
			Register(generated);

			InEveryWay((script, mode) =>
			{
				Fill(script);

				foreach (string method in s_Methods)
					foreach (string value in s_Values)
						results[mode + ": " + method + "(" + value + ")"] = script.DoString("local ok, r = pcall(function() local me = me return (me:" + method + "(" + value + ")) end) return tostring(r)", null, "c").String;

				foreach (string value in s_Values)
					if (value != "")
						results[mode + ": Value = " + value] = script.DoString("local ok, r = pcall(function() local me = me me.Value = " + value + " return me.Value end) return tostring(r)", null, "c").String;
			});

			return results;
		}

		[Test]
		public void InPlaceArguments_GiveWhatReflectionGives()
		{
			using (new RegistrySnapshot(typeof(Taker), typeof(Spot)))
			{
				Dictionary<string, string> expected = Results(false), got = Results(true);
				var wrong = new List<string>();

				foreach (KeyValuePair<string, string> e in expected)
					if (got[e.Key] != e.Value)
						wrong.Add(e.Key + " gives " + got[e.Key] + ", not " + e.Value);

				Assert.AreEqual("", string.Join("\n", wrong.ToArray()));
				Assert.AreEqual(4 * (s_Methods.Length * s_Values.Length + s_Values.Length - 1), got.Count);
			}
		}

		// get_Value and set_Value run the code of the property, under their own name and that of their parameter. The members
		// themselves are the same; a runtime gives them in an order of its own.
		[Test]
		public void InPlaceArguments_AccessorsAndMembersAreThoseOfReflection()
		{
			var results = new List<string>[] { new List<string>(), new List<string>() };

			using (new RegistrySnapshot(typeof(Taker), typeof(Spot)))
			{
				for (int k = 0; k < 2; k++)
				{
					Register(k == 1);
					List<string> list = results[k];

					foreach (Type type in new[] { typeof(Taker), typeof(Spot) })
						foreach (KeyValuePair<string, IMemberDescriptor> m in ((DispatchingUserDataDescriptor)UserData.GetDescriptorForType(type, false)).Members)
							list.Add(type.Name + "." + m.Key + ": " + m.Value.Name + " " + m.Value.IsStatic + " " + m.Value.MemberAccess);

					list.Sort(string.CompareOrdinal);

					InEveryWay((script, mode) =>
					{
						Fill(script);

						foreach (string code in new[] { "me:get_Value()", "me.get_Value(me)", "me.get_Value()", "me:set_Value(3)", "me:set_Value(3, 4)", "me:set_Value()", "me:set_Value(nil)",
							"me:set_Value('x')", "me:set_Value(2.5)", "me:set_Value(2^40)", "me.set_Value(5)", "me:set_Value({})", "me.Value", "Taker.get_Value()", "Taker.Value", "spot.X", "Spot.X" })
						{
							script.Globals["Taker"] = UserData.CreateStatic(typeof(Taker));
							script.Globals["Spot"] = UserData.CreateStatic(typeof(Spot));
							list.Add(mode + ": " + code + " = " + script.DoString("local t = table.pack(pcall(function() return " + code + " end)) for i = 1, t.n do t[i] = tostring(t[i]) end return table.concat(t, ' ') .. ' ' .. me.Value", null, "c").String);
						}
					});
				}
			}

			Assert.AreEqual(string.Join("\n", results[0].ToArray()), string.Join("\n", results[1].ToArray()));
		}

		static void Forget(CustomConvertersCollection converters)
		{
			converters.SetScriptToClrCustomConversion(DataType.Number, typeof(int), null);
			converters.SetScriptToClrCustomConversion(DataType.String, typeof(string), null);
			converters.SetScriptToClrCustomConversion(DataType.UserData, typeof(Spot), null);
			converters.SetScriptToClrCustomConversion(DataType.String, typeof(Version), null);
		}

		// A converter counts from the call after it is set until the call after it is removed.
		[Test]
		public void InPlaceArguments_AskTheConvertersOfNow()
		{
			CustomConvertersCollection converters = Script.GlobalOptions.CustomConverters;

			using (new RegistrySnapshot(typeof(Taker), typeof(Spot)))
			{
				Register(true);

				try
				{
					InEveryWay((script, mode) =>
					{
						Fill(script);
						DynValue run = script.DoString("local me, spot = me, spot return function() return me:Int(1) .. me:Str('a') .. me:Struct(spot) .. me:Double(0) .. me:SmallEnum(1) end");
						Assert.AreEqual("1aspot 401", script.Call(run).String, mode);

						converters.SetScriptToClrCustomConversion(DataType.Number, typeof(int), v => (int)v.Number + 100);
						Assert.AreEqual("101aspot 401", script.Call(run).String, mode);
						converters.SetScriptToClrCustomConversion(DataType.String, typeof(string), v => v.String + "!");
						converters.SetScriptToClrCustomConversion(DataType.UserData, typeof(Spot), v => new Spot(9));
						Assert.AreEqual("101a!spot 901", script.Call(run).String, mode);
						converters.SetScriptToClrCustomConversion(DataType.Number, typeof(int), null);
						Assert.AreEqual("1a!spot 901", script.Call(run).String, mode);
						Forget(converters);
						Assert.AreEqual("1aspot 401", script.Call(run).String, mode);
					});
				}
				finally
				{
					Forget(converters);
				}
			}
		}

		// The conversion of one argument runs Lua that needs a larger stack: those after it lie in another array then.
		[Test]
		public void InPlaceArguments_FollowAStackThatMoves()
		{
			CustomConvertersCollection converters = Script.GlobalOptions.CustomConverters;

			using (new RegistrySnapshot(typeof(Taker), typeof(Spot)))
			{
				Register(true);

				try
				{
					InEveryWay((script, mode) =>
					{
						Forget(converters);
						Fill(script);
						DynValue deep = script.DoString("local function f(n) if n == 0 then return 0 end local a, b, c, d = n, n, n, n return f(n - 1) + a - b end return function() return f(20000) end");
						converters.SetScriptToClrCustomConversion(DataType.String, typeof(string), v => v.String + script.Call(deep).Number);
						DynValue r = script.DoString("local function g(me, spot, a, b, c) local r = me:All(a, b, spot, c, me) return r .. ' ' .. a .. b .. c end return g(me, spot, 11, 'b', 2.5)");
						Assert.AreEqual("11 b0 4 2.5 True 11b2.5", r.String, mode);
					});
				}
				finally
				{
					Forget(converters);
				}
			}
		}

		// Below the arguments lie the function and the locals of the script that calls it.
		[Test]
		public void InPlaceArguments_AnIndexOutsideTheArgumentsReadsNothing()
		{
			CustomConvertersCollection converters = Script.GlobalOptions.CustomConverters;

			foreach (bool registers in new[] { true, false })
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Options.RegisterVm = registers;
				int asked = 0;
				var callback = new CallbackFunction((context, args) =>
				{
					foreach (int index in new[] { -1, -2, -3, -4, -5, -100000, int.MinValue, args.Count, int.MaxValue })
					{
						for (DataType type = DataType.Nil; type <= DataType.YieldRequest; type++)
							Assert.IsNull(args.TryGetObject(index, type), index + " " + type);

						Assert.IsFalse(args.TryGetInt32(index, out int i) || args.TryGetInt64(index, out long l) || args.TryGetDouble(index, out double d), index.ToString());
						Assert.IsNull(args.RawGet(index, false), index.ToString());
						Assert.AreEqual(DataType.Void, args[index].Type);
						asked++;
					}

					return DynValue.Nil;
				}) { UsesArgumentsOnlyDuringCall = true };
				script.Globals["take"] = DynValue.NewCallback(callback);

				try
				{
					foreach (bool converter in new[] { false, true })
					{
						if (converter)
							converters.SetScriptToClrCustomConversion(DataType.String, typeof(Version), v => null);

						script.DoString("local function f(s, n, t) local a, b, c = 'secret', 7, {} take(1, 'x') return a, b, c end f('p', 5, {})");
					}
				}
				finally
				{
					Forget(converters);
				}

				Assert.AreEqual(18, asked);
			}
		}
	}
}
