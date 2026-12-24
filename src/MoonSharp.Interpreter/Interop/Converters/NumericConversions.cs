using System;
using System.Collections.Generic;

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// Static functions to handle conversions of numeric types
	/// </summary>
	internal static class NumericConversions
	{
		static NumericConversions()
		{
			NumericTypesOrdered = new Type[]
			{
				typeof(double),
				typeof(decimal),
				typeof(float),
				typeof(long),
				typeof(int),
				typeof(short),
				typeof(sbyte),
				typeof(ulong),
				typeof(uint),
				typeof(ushort),
				typeof(byte),
			};
		}

		/// <summary>
		/// Whether t is one of the CLR numeric types, by reference compares instead of hashing the Type.
		/// Enums are not numeric here (Type.GetTypeCode would say they are).
		/// </summary>
		internal static bool IsNumericType(Type t)
		{
			return t == typeof(double) || t == typeof(int) || t == typeof(float) || t == typeof(long)
				|| t == typeof(uint) || t == typeof(short) || t == typeof(ushort) || t == typeof(byte)
				|| t == typeof(sbyte) || t == typeof(ulong) || t == typeof(decimal);
		}

		/// <summary>
		/// Array of numeric types in order used for some conversions
		/// </summary>
		internal static readonly Type[] NumericTypesOrdered;

		/// <summary>
		/// The cast (int)d as x64 gives it up to .NET 8 and on Mono: a number outside the range, or NaN, gives
		/// int.MinValue. The plain cast saturates on .NET 9 and later and on ARM64, and gives 0 for NaN, so a
		/// script's out-of-range argument would mean something else on each runtime.
		/// </summary>
		internal static int TruncateToInt32(double d)
		{
			return d > -2147483649.0 && d < 2147483648.0 ? (int)d : int.MinValue;
		}

		/// <summary>
		/// The cast (long)d in the same way: a number outside the range, or NaN, gives long.MinValue.
		/// </summary>
		internal static long TruncateToInt64(double d)
		{
			return d >= -9223372036854775808.0 && d < 9223372036854775808.0 ? (long)d : long.MinValue;
		}

		/// <summary>
		/// The cast (ulong)d in the same way: a negative number gives the bits of the long (-1 is every bit),
		/// and 2^64 and above, or NaN, give 0.
		/// </summary>
		internal static ulong TruncateToUInt64(double d)
		{
			if (d < 9223372036854775808.0)
				return unchecked((ulong)TruncateToInt64(d));

			return d < 18446744073709551616.0 ? (ulong)d : 0;
		}

		/// <summary>
		/// Converts a double to another type
		/// </summary>
		internal static object DoubleToType(Type type, double d)
		{
			type = Nullable.GetUnderlyingType(type) ?? type;

			try
			{
				if (type == typeof(double)) return d;
				if (type == typeof(sbyte)) return Convert.ToSByte(d);
				if (type == typeof(byte)) return Convert.ToByte(d);
				if (type == typeof(short)) return Convert.ToInt16(d);
				if (type == typeof(ushort)) return Convert.ToUInt16(d);
				if (type == typeof(int)) return Convert.ToInt32(d);
				if (type == typeof(uint)) return Convert.ToUInt32(d);
				if (type == typeof(long)) return ToInt64(d);
				if (type == typeof(ulong)) return ToUInt64(d);
				if (type == typeof(float)) return Convert.ToSingle(d);
				if (type == typeof(decimal)) return Convert.ToDecimal(d);
			}
			catch (Exception)
			{

			}

			return d;
		}

		/// <summary>
		/// Rounds to the nearest whole number, halves to even. From 2^52 on every double is whole, and IL2CPP's
		/// Math.Round makes an odd one even there, because it adds 0.5 first.
		/// </summary>
		internal static double Round(double d)
		{
			return Math.Abs(d) < 4503599627370496.0 ? Math.Round(d) : d;
		}

		// Convert.ToInt64 and ToUInt64, which use Math.Round. IL2CPP also misses the overflow at exactly 2^63 and 2^64.
		internal static long ToInt64(double d)
		{
			if (!(d >= -9223372036854775808.0 && d < 9223372036854775808.0))
				throw new OverflowException();

			return (long)Round(d);
		}

		static ulong ToUInt64(double d)
		{
			d = Round(d);

			if (!(d >= 0 && d < 18446744073709551616.0))
				throw new OverflowException();

			return checked((ulong)d);
		}

		/// <summary>
		/// The number in a box of one of the CLR numeric types, as <see cref="TypeToDouble"/> converts it; false for
		/// every other object, an enum too. A test of a sealed type is a comparison of pointers.
		/// </summary>
		internal static bool TryToDouble(object o, out double number)
		{
			if (o is double) number = (double)o;
			else if (o is int) number = (int)o;
			else if (o is float) number = (float)o;
			else if (o is long) number = (long)o;
			else if (o is uint) number = (uint)o;
			else if (o is short) number = (short)o;
			else if (o is ushort) number = (ushort)o;
			else if (o is byte) number = (byte)o;
			else if (o is sbyte) number = (sbyte)o;
			else if (o is ulong) number = (ulong)o;
			else if (o is decimal) number = (double)(decimal)o;
			else
			{
				number = 0;
				return false;
			}

			return true;
		}

		/// <summary>
		/// Converts a type to double
		/// </summary>
		internal static double TypeToDouble(Type type, object d)
		{
			if (type != typeof(double) &&
				type != typeof(sbyte) &&
				type != typeof(byte) &&
				type != typeof(short) &&
				type != typeof(ushort) &&
				type != typeof(int) &&
				type != typeof(uint) &&
				type != typeof(long) &&
				type != typeof(ulong) &&
				type != typeof(float) &&
				type != typeof(decimal))
			{
				return (double)d;
			}

			return Convert.ToDouble(d);
		}


	}
}
