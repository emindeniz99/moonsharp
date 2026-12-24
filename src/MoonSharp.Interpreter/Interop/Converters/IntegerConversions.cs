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
		/// The integer that a C# value is for a Lua 5.5 script: any integral type, or an enum by its value. False for a
		/// ulong above long.MaxValue, which is a float there, and for anything else.
		/// </summary>
		internal static bool TryFromClr(object obj, out long integer)
		{
			// IConvertible answers for an enum with its base type, and without a comparison of types.
			IConvertible value = obj as IConvertible;

			switch (value != null ? value.GetTypeCode() : TypeCode.Empty)
			{
				case TypeCode.SByte:
				case TypeCode.Byte:
				case TypeCode.Int16:
				case TypeCode.UInt16:
				case TypeCode.Int32:
				case TypeCode.UInt32:
				case TypeCode.Int64:
					integer = value.ToInt64(null);
					return true;
				case TypeCode.UInt64:
					ulong u = value.ToUInt64(null);
					integer = unchecked((long)u);
					return u <= long.MaxValue;
				default:
					integer = 0;
					return false;
			}
		}

		/// <summary>
		/// The integer of a Lua 5.5 script as a C# integral type, by its type code.
		/// </summary>
		internal static bool Fits(long integer, TypeCode type)
		{
			switch (type)
			{
				case TypeCode.SByte: return integer == (sbyte)integer;
				case TypeCode.Byte: return integer == (byte)integer;
				case TypeCode.Int16: return integer == (short)integer;
				case TypeCode.UInt16: return integer == (ushort)integer;
				case TypeCode.Int32: return integer == (int)integer;
				case TypeCode.UInt32: return integer == (uint)integer;
				case TypeCode.UInt64: return integer >= 0;
				default: return true;
			}
		}

		internal const string NO_INTEGER = "number has no integer representation";

		internal static string OutOfRange(long integer, long min, long max)
		{
			// The type with this range; ulong is the one that ends where long does and begins at 0.
			string type = min == 0 ? (max == byte.MaxValue ? "Byte" : max == ushort.MaxValue ? "UInt16" : max == uint.MaxValue ? "UInt32" : "UInt64")
				: max == sbyte.MaxValue ? "SByte" : max == short.MaxValue ? "Int16" : "Int32";

			return "integer " + LuaInteger.ToString(integer) + " is out of range for " + type;
		}

		/// <summary>
		/// The error of an argument of a C# member, or of the value for a property or field.
		/// </summary>
		internal static ScriptRuntimeException BadArgument(CallbackArguments args, int index, string parameter, string message)
		{
			return args.IsValue
				? new ScriptRuntimeException("bad value for '{0}' ({1})", parameter, message)
				: new ScriptRuntimeException("bad argument #{0} '{1}' ({2})", args.NumberInMessage(index) + 1, parameter, message);
		}
	}
}
