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

		internal static ScriptRuntimeException OutOfRange(long integer, string typeName)
		{
			return new ScriptRuntimeException("integer {0} is out of range for {1}", LuaInteger.ToString(integer), typeName);
		}
	}
}
