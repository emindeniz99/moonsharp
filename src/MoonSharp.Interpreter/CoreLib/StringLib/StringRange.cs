// Disable warnings about XML documentation
#pragma warning disable 1591


using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	internal class StringRange
	{
		public int Start { get; set; }
		public int End { get; set; }

		public StringRange()
		{
			Start = 0;
			End = 0;
		}

		public StringRange(int start, int end)
		{
			Start = start;
			End = end;
		}

		public static StringRange FromLuaRange(DynValue start, DynValue end, int? defaultEnd = null)
		{
			int i = start.IsNil() ? 1 : ToIndex(start.Number);
			int j = end.IsNil() ? (defaultEnd ?? i) : ToIndex(end.Number);

			return new StringRange(i, j);
		}

		// The index of string.sub and string.byte, here and in the VM's fast calls (Processor_Builtins), and the
		// init and count of the pattern functions (LuaPatterns.OptInt).
		// Lua 5.2 reads an index as a 64-bit integer and cuts the fraction. No string is longer than int.MaxValue,
		// so an index past the int range does the same as the nearest int. What is outside the 64-bit range (an
		// infinity) or not a number gives the most negative integer, as lua5.2 does on x86-64. A plain (int) cast
		// wraps on .NET 8 and saturates from .NET 9.
		/// <summary>
		/// A position or a count that a script gave as the number <paramref name="v"/>. A Lua 5.5 script has to
		/// give an integer, or a float with the value of one.
		/// </summary>
		internal static int ToIndex(ScriptExecutionContext executionContext, CallbackArguments args, int arg, string name, ref LuaValue v)
		{
			if (v.Type == LuaValue.IntegerType)
				return v.Integer <= int.MinValue ? int.MinValue : v.Integer >= int.MaxValue ? int.MaxValue : (int)v.Integer;

			int index = ToIndex(v.Number);
			long whole;

			// Only a number that is not the index it gives can be a fraction; then the version decides.
			if (index != v.Number && executionContext != null && executionContext.Lua55 && !LuaInteger.TryFromDouble(v.Number, out whole))
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(arg), name, "number has no integer representation");

			return index;
		}

		internal static int ToIndex(double d)
		{
			if (!(d >= -9223372036854775808.0 && d < 9223372036854775808.0) || d <= int.MinValue)
				return int.MinValue;

			return d >= int.MaxValue ? int.MaxValue : (int)d;
		}


		// Returns the substring of s that starts at i and continues until j; i and j can be negative. 
		// If, after the translation of negative indices, i is less than 1, it is corrected to 1. 
		// If j is greater than the string length, it is corrected to that length. 
		// If, after these corrections, i is greater than j, the function returns the empty string. 		
		public string ApplyToString(string value)
		{
			return Apply(value, Start, End);
		}

		public static string Apply(string value, int start, int end)
		{
			int i = start < 0 ? start + value.Length + 1 : start;
			int j = end < 0 ? end + value.Length + 1 : end;

			if (i < 1) i = 1;
			if (j > value.Length) j = value.Length;

			if (i > j)
				return string.Empty;

			return LongText.Substring(value, i - 1, j - i + 1);
		}

		public int Length()
		{
			return (End - Start) + 1;
		}
	}
}
