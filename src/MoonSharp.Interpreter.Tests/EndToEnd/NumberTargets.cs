using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

[assembly: MoonSharp.Interpreter.MoonSharpUserDataTypes(
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.SByteEnum), typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.ByteEnum),
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int16Enum), typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt16Enum),
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int32Enum), typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt32Enum),
	typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int64Enum), typeof(MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt64Enum),
	// For NativeAOT, which cannot make a delegate for a value type that no code names.
	typeof(System.Func<sbyte>), typeof(System.Func<byte>), typeof(System.Func<short>), typeof(System.Func<ushort>), typeof(System.Func<int>), typeof(System.Func<uint>),
	typeof(System.Func<long>), typeof(System.Func<ulong>), typeof(System.Func<float>), typeof(System.Func<decimal>), typeof(System.Func<double>),
	typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.SByteEnum>), typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.ByteEnum>),
	typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int16Enum>), typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt16Enum>),
	typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int32Enum>), typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt32Enum>),
	typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.Int64Enum>), typeof(System.Func<MoonSharp.Interpreter.Tests.EndToEnd.NumberTargets.UInt64Enum>))]

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What C# gets for a number of a script, for every numeric type and every enum base, through each kind of
	/// member. The rule is the result of .NET 8 on x64, on every runtime and processor and in every binding mode.
	/// Used by <see cref="NumberTargetsTests"/> and, for hardwired code, by src/TestRunners/HardwireCheck, so
	/// nothing here needs NUnit.
	/// </summary>
	public static class NumberTargets
	{
		public enum SByteEnum : sbyte { None } public enum ByteEnum : byte { None } public enum Int16Enum : short { None } public enum UInt16Enum : ushort { None }
		public enum Int32Enum : int { None } public enum UInt32Enum : uint { None } public enum Int64Enum : long { None } public enum UInt64Enum : ulong { None }

		// What the C# side received last.
		static object Seen;

		public abstract class Target<T> : ITarget where T : struct
		{
			public T Field;
			public static T StaticField;
			private T m_Value;

			protected Target() { }
			protected Target(T x) { Seen = x; }

			public T Property { get { return m_Value; } set { Seen = value; m_Value = value; } }
			public string this[T i] { get { Seen = i; return ""; } set { Seen = i; } }
			public void Take(T x) { Seen = x; }
			public static void Static(T x) { Seen = x; }
			public void Optional(T x = default(T)) { Seen = x; }
			public void Nullable(T? x) { Seen = x; }
			public void Ref(ref T x) { Seen = x; }
			public void Params(params T[] x) { Seen = x[0]; }
			public void Array(T[] x) { Seen = x[0]; }
			public void Function(Func<T> x) { Seen = x(); }
			public T Echo(T x) { Seen = x; return x; }
			public Func<T> Getter() { T x = m_Value; return () => x; }
			public List<T> List() { return new List<T> { m_Value }; }
			public Dictionary<string, T> Dictionary() { return new Dictionary<string, T> { { "k", m_Value } }; }
			public object Object() { return m_Value; }
			public void OutRef(ref T x) { }
			void ITarget.SetAll(object x) { m_Value = Field = StaticField = (T)x; }
		}

		[MoonSharpUserData] public class SByteTarget : Target<sbyte> { public SByteTarget() { } public SByteTarget(sbyte x) : base(x) { } }
		[MoonSharpUserData] public class ByteTarget : Target<byte> { public ByteTarget() { } public ByteTarget(byte x) : base(x) { } }
		[MoonSharpUserData] public class Int16Target : Target<short> { public Int16Target() { } public Int16Target(short x) : base(x) { } }
		[MoonSharpUserData] public class UInt16Target : Target<ushort> { public UInt16Target() { } public UInt16Target(ushort x) : base(x) { } }
		[MoonSharpUserData] public class Int32Target : Target<int> { public Int32Target() { } public Int32Target(int x) : base(x) { } }
		[MoonSharpUserData] public class UInt32Target : Target<uint> { public UInt32Target() { } public UInt32Target(uint x) : base(x) { } }
		[MoonSharpUserData] public class Int64Target : Target<long> { public Int64Target() { } public Int64Target(long x) : base(x) { } }
		[MoonSharpUserData] public class UInt64Target : Target<ulong> { public UInt64Target() { } public UInt64Target(ulong x) : base(x) { } }
		[MoonSharpUserData] public class SingleTarget : Target<float> { public SingleTarget() { } public SingleTarget(float x) : base(x) { } }
		[MoonSharpUserData] public class DecimalTarget : Target<decimal> { public DecimalTarget() { } public DecimalTarget(decimal x) : base(x) { } }
		[MoonSharpUserData] public class DoubleTarget : Target<double> { public DoubleTarget() { } public DoubleTarget(double x) : base(x) { } }
		[MoonSharpUserData] public class SByteEnumTarget : Target<SByteEnum> { public SByteEnumTarget() { } public SByteEnumTarget(SByteEnum x) : base(x) { } }
		[MoonSharpUserData] public class ByteEnumTarget : Target<ByteEnum> { public ByteEnumTarget() { } public ByteEnumTarget(ByteEnum x) : base(x) { } }
		[MoonSharpUserData] public class Int16EnumTarget : Target<Int16Enum> { public Int16EnumTarget() { } public Int16EnumTarget(Int16Enum x) : base(x) { } }
		[MoonSharpUserData] public class UInt16EnumTarget : Target<UInt16Enum> { public UInt16EnumTarget() { } public UInt16EnumTarget(UInt16Enum x) : base(x) { } }
		[MoonSharpUserData] public class Int32EnumTarget : Target<Int32Enum> { public Int32EnumTarget() { } public Int32EnumTarget(Int32Enum x) : base(x) { } }
		[MoonSharpUserData] public class UInt32EnumTarget : Target<UInt32Enum> { public UInt32EnumTarget() { } public UInt32EnumTarget(UInt32Enum x) : base(x) { } }
		[MoonSharpUserData] public class Int64EnumTarget : Target<Int64Enum> { public Int64EnumTarget() { } public Int64EnumTarget(Int64Enum x) : base(x) { } }
		[MoonSharpUserData] public class UInt64EnumTarget : Target<UInt64Enum> { public UInt64EnumTarget() { } public UInt64EnumTarget(UInt64Enum x) : base(x) { } }

		public static readonly Type[] Types =
		{
			typeof(SByteTarget), typeof(ByteTarget), typeof(Int16Target), typeof(UInt16Target), typeof(Int32Target), typeof(UInt32Target), typeof(Int64Target), typeof(UInt64Target), typeof(SingleTarget), typeof(DecimalTarget), typeof(DoubleTarget),
			typeof(SByteEnumTarget), typeof(ByteEnumTarget), typeof(Int16EnumTarget), typeof(UInt16EnumTarget), typeof(Int32EnumTarget), typeof(UInt32EnumTarget), typeof(Int64EnumTarget), typeof(UInt64EnumTarget),
		};

		// A number of a script and what it is as sbyte, byte, short, ushort, int, uint, long, ulong, float and decimal;
		// "-" where the call is a script error. A double takes every number as it is.
		public static readonly string[] Expected =
		{
			"0", "0 0 0 0 0 0 0 0 0 0",
			"-0.0", "0 0 0 0 0 0 0 0 -0 0",
			"0.5", "0 0 0 0 0 0 0 0 0.5 0.5",
			"1.5", "2 2 2 2 2 2 2 2 1.5 1.5",
			"2.5", "2 2 2 2 2 2 2 2 2.5 2.5",
			"-0.5", "0 0 0 0 0 0 0 0 -0.5 -0.5",
			"-0.6", "-1 - -1 - -1 - -1 - -0.600000024 -0.6",
			"-1", "-1 - -1 - -1 - -1 - -1 -1",
			"127.4", "127 127 127 127 127 127 127 127 127.400002 127.4",
			"127.5", "- 128 128 128 128 128 128 128 127.5 127.5",
			"128", "- 128 128 128 128 128 128 128 128 128",
			"-128.5", "-128 - -128 - -128 - -128 - -128.5 -128.5",
			"-129", "- - -129 - -129 - -129 - -129 -129",
			"255.4", "- 255 255 255 255 255 255 255 255.399994 255.4",
			"255.5", "- - 256 256 256 256 256 256 255.5 255.5",
			"256", "- - 256 256 256 256 256 256 256 256",
			"32767.5", "- - - 32768 32768 32768 32768 32768 32767.5 32767.5",
			"-32768.5", "- - -32768 - -32768 - -32768 - -32768.5 -32768.5",
			"65535.5", "- - - - 65536 65536 65536 65536 65535.5 65535.5",
			"2147483647", "- - - - 2147483647 2147483647 2147483647 2147483647 2.14748365E+09 2147483647",
			"2147483647.4", "- - - - 2147483647 2147483647 2147483647 2147483647 2.14748365E+09 2147483647.4",
			"2147483647.5", "- - - - - 2147483648 2147483648 2147483648 2.14748365E+09 2147483647.5",
			"2147483648", "- - - - - 2147483648 2147483648 2147483648 2.14748365E+09 2147483648",
			"-2147483648.4", "- - - - -2147483648 - -2147483648 - -2.14748365E+09 -2147483648.4",
			"-2147483648.5", "- - - - -2147483648 - -2147483648 - -2.14748365E+09 -2147483648.5",
			"-2147483649", "- - - - - - -2147483649 - -2.14748365E+09 -2147483649",
			"4294967295.4", "- - - - - 4294967295 4294967295 4294967295 4.2949673E+09 4294967295.4",
			"4294967295.5", "- - - - - - 4294967296 4294967296 4.2949673E+09 4294967295.5",
			"4503599627370497", "- - - - - - 4503599627370497 4503599627370497 4.50359963E+15 4503599627370500",
			"9007199254740992", "- - - - - - 9007199254740992 9007199254740992 9.00719925E+15 9007199254740990",
			"9.223372036854775e18", "- - - - - - 9223372036854774784 9223372036854774784 9.22337204E+18 9223372036854780000",
			"9.223372036854776e18", "- - - - - - - 9223372036854775808 9.22337204E+18 9223372036854780000",
			"1.844674407370955e19", "- - - - - - - 18446744073709549568 1.84467441E+19 18446744073709600000",
			"1.8446744073709552e19", "- - - - - - - - 1.84467441E+19 18446744073709600000",
			"-9.223372036854776e18", "- - - - - - -9223372036854775808 - -9.22337204E+18 -9223372036854780000",
			"-9.223372036854778e18", "- - - - - - - - -9.22337204E+18 -9223372036854780000",
			"0.1", "0 0 0 0 0 0 0 0 0.100000001 0.1",
			"123456789.12345679", "- - - - 123456789 123456789 123456789 123456789 123456792 123456789.123457",
			"10000000000000000", "- - - - - - 10000000000000000 10000000000000000 1.00000003E+16 10000000000000000",
			"7.9e28", "- - - - - - - - 7.90000014E+28 79000000000000000000000000000",
			"8e28", "- - - - - - - - 7.99999955E+28 -",
			"3.4028235677973366e38", "- - - - - - - - Infinity -",
			"1e300", "- - - - - - - - Infinity -",
			"5e-324", "0 0 0 0 0 0 0 0 0 0",
			"1/0", "- - - - - - - - Infinity -",
			"-1/0", "- - - - - - - - -Infinity -",
			"0/0", "- - - - - - - - NaN -",
		};

		// The same for a Lua 5.5 script: an integer arrives exactly or not at all, and a float with a fraction is no integer.
		public static readonly string[] Expected55 =
		{
			"0", "0 0 0 0 0 0 0 0 0 0",
			"1", "1 1 1 1 1 1 1 1 1 1",
			"-1", "-1 - -1 - -1 - -1 - -1 -1",
			"127", "127 127 127 127 127 127 127 127 127 127",
			"128", "- 128 128 128 128 128 128 128 128 128",
			"-128", "-128 - -128 - -128 - -128 - -128 -128",
			"-129", "- - -129 - -129 - -129 - -129 -129",
			"255", "- 255 255 255 255 255 255 255 255 255",
			"256", "- - 256 256 256 256 256 256 256 256",
			"32767", "- - 32767 32767 32767 32767 32767 32767 32767 32767",
			"32768", "- - - 32768 32768 32768 32768 32768 32768 32768",
			"-32768", "- - -32768 - -32768 - -32768 - -32768 -32768",
			"-32769", "- - - - -32769 - -32769 - -32769 -32769",
			"65535", "- - - 65535 65535 65535 65535 65535 65535 65535",
			"65536", "- - - - 65536 65536 65536 65536 65536 65536",
			"2147483647", "- - - - 2147483647 2147483647 2147483647 2147483647 2.14748365E+09 2147483647",
			"2147483648", "- - - - - 2147483648 2147483648 2147483648 2.14748365E+09 2147483648",
			"-2147483648", "- - - - -2147483648 - -2147483648 - -2.14748365E+09 -2147483648",
			"-2147483649", "- - - - - - -2147483649 - -2.14748365E+09 -2147483649",
			"4294967295", "- - - - - 4294967295 4294967295 4294967295 4.2949673E+09 4294967295",
			"4294967296", "- - - - - - 4294967296 4294967296 4.2949673E+09 4294967296",
			"9007199254740992", "- - - - - - 9007199254740992 9007199254740992 9.00719925E+15 9007199254740992",
			"9007199254740993", "- - - - - - 9007199254740993 9007199254740993 9.00719925E+15 9007199254740993",
			"-9007199254740993", "- - - - - - -9007199254740993 - -9.00719925E+15 -9007199254740993",
			"123456789012345678", "- - - - - - 123456789012345678 123456789012345678 1.23456791E+17 123456789012345678",
			"math.maxinteger", "- - - - - - 9223372036854775807 9223372036854775807 9.22337204E+18 9223372036854775807",
			"math.mininteger", "- - - - - - -9223372036854775808 - -9.22337204E+18 -9223372036854775808",
			"0.0", "0 0 0 0 0 0 0 0 0 0",
			"-0.0", "0 0 0 0 0 0 0 0 -0 0",
			"3.0", "3 3 3 3 3 3 3 3 3 3",
			"-3.0", "-3 - -3 - -3 - -3 - -3 -3",
			"255.0", "- 255 255 255 255 255 255 255 255 255",
			"256.0", "- - 256 256 256 256 256 256 256 256",
			"2147483648.0", "- - - - - 2147483648 2147483648 2147483648 2.14748365E+09 2147483648",
			"9007199254740992.0", "- - - - - - 9007199254740992 9007199254740992 9.00719925E+15 9007199254740990",
			"9.223372036854775e18", "- - - - - - 9223372036854774784 9223372036854774784 9.22337204E+18 9223372036854780000",
			"9.223372036854776e18", "- - - - - - - 9223372036854775808 9.22337204E+18 9223372036854780000",
			"1.8446744073709552e19", "- - - - - - - - 1.84467441E+19 18446744073709600000",
			"-9.223372036854776e18", "- - - - - - -9223372036854775808 - -9.22337204E+18 -9223372036854780000",
			"0.5", "- - - - - - - - 0.5 0.5",
			"-0.5", "- - - - - - - - -0.5 -0.5",
			"1.5", "- - - - - - - - 1.5 1.5",
			"2.5", "- - - - - - - - 2.5 2.5",
			"127.5", "- - - - - - - - 127.5 127.5",
			"2147483647.5", "- - - - - - - - 2.14748365E+09 2147483647.5",
			"4503599627370495.5", "- - - - - - - - 4.50359963E+15 4503599627370500",
			"0.1", "- - - - - - - - 0.100000001 0.1",
			"1e300", "- - - - - - - - Infinity -",
			"5e-324", "- - - - - - - - 0 0",
			"1/0", "- - - - - - - - Infinity -",
			"-1/0", "- - - - - - - - -Infinity -",
			"0/0", "- - - - - - - - NaN -",
		};

		// How the number gets to C#: o is the object, T its type, n the number.
		static readonly string[] s_Ways =
		{
			"o:Take(n)", "T.Static(n)", "o.Property = n", "o.Field = n", "T.StaticField = n", "local _ = o[n]", "o[n] = 'x'", "o:Optional(n)", "o:Nullable(n)",
			"o:Ref(n)", "o:Params(n)", "o:Array({ n })", "o:Function(function() return n end)", "T.__new(n)", "o:Echo(n)",
		};

		/// <summary>
		/// Runs every number through every way for the types, which the caller has registered, and returns what differs.
		/// Every value that arrived then goes back to the script, which has to see the number that C# holds.
		/// </summary>
		public static List<string> Check(LuaVersion version = LuaVersion.Lua52)
		{
			string[] table = version == LuaVersion.Lua55 ? Expected55 : Expected;
			var wrong = new List<string>();

			foreach (Type t in Types)
			{
				Type value = t.BaseType.GetGenericArguments()[0], number = value.IsEnum ? Enum.GetUnderlyingType(value) : value;
				int column = System.Array.IndexOf(new[] { typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(decimal) }, number);
				var script = new Script(CoreModules.Preset_Complete, version);
				object o = Activator.CreateInstance(t);
				script.Globals["o"] = UserData.Create(o);
				script.Globals["T"] = UserData.CreateStatic(t);
				DynValue[] ways = s_Ways.Select(w => script.LoadString("local n = ...; " + w)).ToArray();

				for (int i = 0; i < table.Length; i += 2)
				{
					DynValue n = script.DoString("return " + table[i]);
					string text = column < 0 ? null : table[i + 1].Split(' ')[column];
					object expected = text == null ? n.Number : text == "-" ? null : Parse(text, number);

					for (int w = 0; w < ways.Length; w++)
					{
						object got = null;
						string error = null;
						Seen = null;

						try
						{
							script.Call(ways[w], n);
							got = s_Ways[w].Contains("Field") ? t.BaseType.GetField(s_Ways[w].StartsWith("T") ? "StaticField" : "Field").GetValue(o) : Seen;
						}
						catch (ScriptRuntimeException ex)
						{
							error = ex.Message;
						}

						if (got != null && value.IsEnum)
							got = Convert.ChangeType(got, number, CultureInfo.InvariantCulture);

						if (error != null ? expected != null || !IsRightError(error, n, version) : !Equals(got, expected))
							wrong.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} with n = {2} gives {3}, not {4}", t.Name, s_Ways[w], table[i], error ?? got ?? "nothing", expected ?? "an error"));
					}
				}
			}

			return wrong;
		}

		static bool IsRightError(string error, DynValue n, LuaVersion version)
		{
			if (version == LuaVersion.Lua52)
				return error.StartsWith("cannot convert a number to a clr type");

			return error.Contains(n.IsInteger ? "integer " + n.Integer.ToString(CultureInfo.InvariantCulture) + " is out of range for "
				: Math.Floor(n.Number) != n.Number && !double.IsNaN(n.Number) ? " has no integer representation: use // or math.floor" : "cannot convert a number to a clr type");
		}

		// A list is a table, or a userdata that counts from 0 where another test registered its type.
		// How a value of C# gets to the script: o is the object, T its type; each gives the value that Echo or Property got.
		static readonly string[] s_WaysBack = { "o:Echo(n)", "o.Property", "o.Field", "T.StaticField", "o:Getter()()", "(function(l) return l[type(l) == 'table' and 1 or 0] end)(o:List())", "select(2, o:OutRef(n))", "o:Dictionary().k", "o:Object()" };

		/// <summary>
		/// What a script gets for the values of C#: math.type and the text, or what is wrong.
		/// </summary>
		public static List<string> CheckBack(LuaVersion version)
		{
			var wrong = new List<string>();

			foreach (Type t in Types)
			{
				Type value = t.BaseType.GetGenericArguments()[0];

				if (value.IsEnum)
					continue; // a registered enum is a userdata

				var script = new Script(CoreModules.Preset_Complete, version);
				var o = (ITarget)Activator.CreateInstance(t);
				script.Globals["o"] = UserData.Create(o);
				script.Globals["T"] = UserData.CreateStatic(t);
				DynValue[] ways = s_WaysBack.Select(w => script.LoadString("local n = ...; return " + w)).ToArray();

				foreach (object x in Samples(value))
				{
					o.SetAll(x);
					bool integer = version == LuaVersion.Lua55 && !(x is float || x is double || x is decimal) && !(x is ulong && (ulong)x > long.MaxValue);
					string expected = integer ? "integer " + Convert.ToString(x, CultureInfo.InvariantCulture) : "float " + Convert.ToDouble(x).ToString("R", CultureInfo.InvariantCulture);

					for (int w = 0; w < ways.Length; w++)
					{
						// Echo and OutRef take the number that the script holds, so they come after a value that has one.
						string got;

						try
						{
							DynValue v = script.Call(ways[w], DynValue.FromObject(script, x)).ToScalar();
							got = v.Type != DataType.Number ? v.Type.ToString() : v.IsInteger ? "integer " + v.Integer.ToString(CultureInfo.InvariantCulture) : "float " + v.Number.ToString("R", CultureInfo.InvariantCulture);
						}
						catch (ScriptRuntimeException ex)
						{
							got = ex.Message;
						}

						// A ulong or a decimal that no number holds does not come back as an argument.
						bool argument = s_WaysBack[w].Contains("(n)");

						if (got != expected && !(argument && got.Contains("cannot convert a number to a clr type")))
							wrong.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} of {2} gives {3}, not {4}", t.Name, s_WaysBack[w], x, got, expected));
					}
				}
			}

			return wrong;
		}

		static IEnumerable<object> Samples(Type type)
		{
			string[] texts = { "0", "1", "-1", "100", "-128", "255", "65535", "2147483647", "4294967295", "9007199254740993", "9223372036854775807", "-9223372036854775808", "18446744073709551615" };

			foreach (string text in type == typeof(float) || type == typeof(double) || type == typeof(decimal) ? new[] { "0", "3", "-1.5", "1048576" } : texts)
			{
				object x;

				try { x = Convert.ChangeType(text, type, CultureInfo.InvariantCulture); }
				catch (OverflowException) { continue; }

				yield return x;
			}
		}

		public interface ITarget { void SetAll(object x); }

		static object Parse(string text, Type type)
		{
			// Mono cannot parse these as a float.
			if (type == typeof(float) && text.EndsWith("Infinity"))
				return text[0] == '-' ? float.NegativeInfinity : float.PositiveInfinity;

			return Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
		}
	}
}
