using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// The integers of a Lua 5.5 script on their way from and to C#: exact, with a script error for a value that the
	/// C# type does not hold.
	/// </summary>
	internal static class IntegerConversions
	{
		/// <summary>
		/// The number that a C# value of a numeric type is for a script: in a Lua 5.5 script an integral type is an integer,
		/// except a ulong above long.MaxValue. False for every other object, an enum too.
		/// </summary>
		internal static bool TryToNumber(bool lua55, object o, out LuaValue number)
		{
			double d;
			bool isNumber = NumericConversions.TryToDouble(o, out d);
			number = isNumber ? ToNumber(lua55, o, d) : LuaValue.Nil;
			return isNumber;
		}

		/// <summary>
		/// As <see cref="TryToNumber"/>, for a number that is known as a double already.
		/// </summary>
		internal static LuaValue ToNumber(bool lua55, object o, double d)
		{
			long i;
			return lua55 && TryToInteger(o, out i) ? LuaValue.FromInteger(i) : LuaValue.FromNumber(d);
		}

		// A test of a sealed type is a comparison of pointers (NumericConversions.TryToDouble).
		static bool TryToInteger(object o, out long i)
		{
			if (o is int) i = (int)o;
			else if (o is long) i = (long)o;
			else if (o is uint) i = (uint)o;
			else if (o is short) i = (short)o;
			else if (o is ushort) i = (ushort)o;
			else if (o is byte) i = (byte)o;
			else if (o is sbyte) i = (sbyte)o;
			else if (o is ulong)
			{
				i = unchecked((long)(ulong)o);
				return i >= 0;
			}
			else
			{
				i = 0;
				return false;
			}

			return true;
		}

		/// <summary>
		/// The number of an enum, by its underlying type.
		/// </summary>
		internal static LuaValue EnumToNumber(bool lua55, object value)
		{
			if (!lua55)
				return LuaValue.FromNumber(Convert.ToDouble(value));

			if (Convert.GetTypeCode(value) == TypeCode.UInt64 && Convert.ToUInt64(value) > long.MaxValue)
				return LuaValue.FromNumber(Convert.ToUInt64(value));

			return LuaValue.FromInteger(Convert.ToInt64(value));
		}

		/// <summary>
		/// Which numeric type this is, or Empty. Type.GetTypeCode says Int32 for an enum too, and asks more on IL2CPP.
		/// </summary>
		internal static TypeCode CodeOf(Type type)
		{
			return type == TypeOf<int>.Value ? TypeCode.Int32 : type == TypeOf<double>.Value ? TypeCode.Double
				: type == TypeOf<float>.Value ? TypeCode.Single : type == TypeOf<long>.Value ? TypeCode.Int64
				: type == TypeOf<uint>.Value ? TypeCode.UInt32 : type == TypeOf<byte>.Value ? TypeCode.Byte
				: type == TypeOf<short>.Value ? TypeCode.Int16 : type == TypeOf<ushort>.Value ? TypeCode.UInt16
				: type == TypeOf<sbyte>.Value ? TypeCode.SByte : type == TypeOf<ulong>.Value ? TypeCode.UInt64
				: type == TypeOf<decimal>.Value ? TypeCode.Decimal : TypeCode.Empty;
		}

		/// <summary>
		/// A number of a script as an enum; null for a type that is none, else as <see cref="ToClr"/>.
		/// </summary>
		internal static object ToEnum(ref LuaValue number, Type type, bool strict, out string error)
		{
			error = null;

			if (!Compatibility.Framework.Do.IsEnum(type))
				return null;

			Type underlying = Enum.GetUnderlyingType(type);
			object value = ToClr(ref number, underlying, CodeOf(underlying), strict, out error);
			return value != null ? Enum.ToObject(type, value) : null;
		}

		/// <summary>
		/// A number of a script as a C# numeric type, in a box; null for a number that has no conversion, and for another type
		/// (<paramref name="code"/> is Empty). With <paramref name="strict"/>, the rule of a Lua 5.5 script, a float with a
		/// fraction is no integer. <paramref name="error"/> says what is wrong with an integer or a fraction.
		/// </summary>
		internal static object ToClr(ref LuaValue number, Type type, TypeCode code, bool strict, out string error)
		{
			error = null;

			if (code == TypeCode.Empty)
				return null;

			if (number.Type != LuaValue.IntegerType)
			{
				double d = number.Number;

				if (strict && code <= TypeCode.UInt64 && Math.Floor(d) != d && !double.IsNaN(d))
				{
					error = NoInteger(d);
					return null;
				}

				object converted = NumericConversions.DoubleToType(type, d);
				return code == TypeCode.Double || !(converted is double) ? converted : null;
			}

			long i = number.Integer;

			switch (code)
			{
				case TypeCode.Int32: if (i == (int)i) return (int)i; break;
				case TypeCode.Int64: return i;
				case TypeCode.Double: return (double)i;
				case TypeCode.Single: return (float)(double)i;
				case TypeCode.UInt64: if (i >= 0) return (ulong)i; break;
				case TypeCode.UInt32: if (i == (uint)i) return (uint)i; break;
				case TypeCode.Byte: if (i == (byte)i) return (byte)i; break;
				case TypeCode.Int16: if (i == (short)i) return (short)i; break;
				case TypeCode.UInt16: if (i == (ushort)i) return (ushort)i; break;
				case TypeCode.SByte: if (i == (sbyte)i) return (sbyte)i; break;
				case TypeCode.Decimal: return (decimal)i;
				default: return null;
			}

			error = OutOfRange(i, code.ToString());
			return null;
		}

		/// <summary>
		/// Whether an integral type holds the integer.
		/// </summary>
		internal static bool Fits(long i, TypeCode type)
		{
			switch (type)
			{
				case TypeCode.SByte: return i == (sbyte)i;
				case TypeCode.Byte: return i == (byte)i;
				case TypeCode.Int16: return i == (short)i;
				case TypeCode.UInt16: return i == (ushort)i;
				case TypeCode.Int32: return i == (int)i;
				case TypeCode.UInt32: return i == (uint)i;
				case TypeCode.UInt64: return i >= 0;
				default: return true;
			}
		}

		// Lua's text for its library.
		internal const string NO_INTEGER = "number has no integer representation";

		/// <summary>
		/// For a C# type, whose rule a script cannot see: with the number and what to do. Only Lua 5.5 scripts get it.
		/// </summary>
		internal static string NoInteger(double number)
		{
			return "number " + ExactInteger.FormatNumber(number) + " has no integer representation: use // or math.floor";
		}

		internal static string OutOfRange(long integer, long min, long max)
		{
			// The type with this range; ulong is the one that ends where long does and begins at 0.
			string type = min == 0 ? (max == byte.MaxValue ? "Byte" : max == ushort.MaxValue ? "UInt16" : max == uint.MaxValue ? "UInt32" : "UInt64")
				: max == sbyte.MaxValue ? "SByte" : max == short.MaxValue ? "Int16" : "Int32";

			return OutOfRange(integer, type);
		}

		static string OutOfRange(long integer, string type)
		{
			return "integer " + LuaInteger.ToString(integer) + " is out of range for " + type;
		}

		internal static ScriptRuntimeException BadValue(string member, string message)
		{
			return new ScriptRuntimeException("bad value for '{0}' ({1})", member, message);
		}

		/// <summary>
		/// The error of an argument of a C# member, or of the value for a property or field. Generated code gives its method in
		/// place of the name of a parameter, when each parameter takes the argument at its place.
		/// </summary>
		internal static ScriptRuntimeException BadArgument(CallbackArguments args, int index, object parameter, string message)
		{
			var method = parameter as FunctionMemberDescriptorBase;

			if (method != null) // a params array is the last and takes the rest
				parameter = method.Parameters[Math.Min(args.IsMethodCall ? index - 1 : index, method.Parameters.Length - 1)].Name;

			if (args.IsValue)
				return BadValue((string)parameter, message);

			string start = string.Format("bad argument #{0} '{1}'", args.NumberInMessage(index) + 1, parameter);
			return new ScriptRuntimeException(start + " (" + message + ")") { NameAt = start.Length };
		}
	}
}
