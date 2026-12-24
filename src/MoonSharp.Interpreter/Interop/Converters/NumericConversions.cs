using System;
using System.Collections.Generic;
using System.Globalization;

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
			return t == TypeOf<double>.Value || t == TypeOf<int>.Value || t == TypeOf<float>.Value || t == TypeOf<long>.Value
				|| t == TypeOf<uint>.Value || t == TypeOf<short>.Value || t == TypeOf<ushort>.Value || t == TypeOf<byte>.Value
				|| t == TypeOf<sbyte>.Value || t == TypeOf<ulong>.Value || t == TypeOf<decimal>.Value;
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
				if (type == TypeOf<double>.Value) return d;
				if (type == TypeOf<sbyte>.Value) return Convert.ToSByte(d);
				if (type == TypeOf<byte>.Value) return Convert.ToByte(d);
				if (type == TypeOf<short>.Value) return Convert.ToInt16(d);
				if (type == TypeOf<ushort>.Value) return Convert.ToUInt16(d);
				if (type == TypeOf<int>.Value) return Convert.ToInt32(d);
				if (type == TypeOf<uint>.Value) return Convert.ToUInt32(d);
				if (type == TypeOf<long>.Value) return ToInt64(d);
				if (type == TypeOf<ulong>.Value) return ToUInt64(d);
				if (type == TypeOf<float>.Value) return Convert.ToSingle(d);
				if (type == TypeOf<decimal>.Value) return ToDecimal(d);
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

		// .NET 11 converts exactly: 0.1 is 0.1000000000000000055511151231. Before, and on Mono and IL2CPP, a decimal gets 15
		// digits, so that a price of 0.1 in a script is 0.1.
		static readonly bool s_DecimalNeedsRounding = Convert.ToDecimal(0.1) != 0.1m;

		static decimal ToDecimal(double d)
		{
			return s_DecimalNeedsRounding
				? decimal.Parse(d.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture)
				: Convert.ToDecimal(d);
		}

		static ulong ToUInt64(double d)
		{
			d = Round(d);

			if (!(d >= 0 && d < 18446744073709551616.0))
				throw new OverflowException();

			return checked((ulong)d);
		}

		/// <summary>
		/// The number in a box of one of the CLR numeric types; false for every other object, an enum too. "is" with a
		/// sealed type is a comparison of pointers.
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
	}
}
