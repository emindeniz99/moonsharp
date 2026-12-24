using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// The results of the standard library's functions.
	/// </summary>
	internal static class LibraryResults
	{
		/// <summary>
		/// A number, a string or a boolean as the result of a library function: through
		/// <see cref="ScriptExecutionContext.Return(double)"/>, without a <see cref="DynValue"/>, when the
		/// processor called the function; otherwise the new writable DynValue a C# caller of the callback or of
		/// the module's static method always got (that caller may pass the context of its own callback, or null).
		/// Only for the function's own return value: library code that reads the result of another library
		/// function would find a placeholder.
		/// </summary>
		public static DynValue Result(this ScriptExecutionContext executionContext, LuaValue value)
		{
			return executionContext != null && executionContext.RunsLibraryFunction ? executionContext.Return(value) : NewValue(value);
		}

		public static DynValue Result(this ScriptExecutionContext executionContext, double number)
		{
			return Result(executionContext, LuaValue.FromNumber(number));
		}

		/// <summary>
		/// A whole number that Lua 5.3 and later give as an integer (a length, a count, a position): an integer
		/// for a Lua 5.5 script, else a float as before.
		/// </summary>
		public static DynValue Result(this ScriptExecutionContext executionContext, long integer)
		{
			return Result(executionContext, Integer(executionContext, integer));
		}

		public static DynValue Result(this ScriptExecutionContext executionContext, int integer)
		{
			return Result(executionContext, Integer(executionContext, integer));
		}

		/// <summary>
		/// The value <see cref="Result(ScriptExecutionContext, long)"/> returns.
		/// </summary>
		public static LuaValue Integer(ScriptExecutionContext executionContext, long integer)
		{
			return executionContext != null && executionContext.Lua55 ? LuaValue.FromInteger(integer) : LuaValue.FromNumber(integer);
		}

		/// <summary>
		/// <see cref="Integer"/> as a new value, for a result among several.
		/// </summary>
		public static DynValue Whole(this ScriptExecutionContext executionContext, long integer)
		{
			return executionContext != null && executionContext.Lua55 ? DynValue.NewInteger(integer) : DynValue.NewNumber(integer);
		}

		/// <summary>
		/// The text of a value as tostring and print give it: a float as the script's version of Lua writes it.
		/// </summary>
		public static string ToPrintString(this ScriptExecutionContext executionContext, DynValue value)
		{
			if (value.Type == DataType.Number && !value.IsInteger && executionContext.Lua55)
				return NumberFormatting.ToLua55String(value.Number);

			return value.ToPrintString();
		}

		public static DynValue Result(this ScriptExecutionContext executionContext, string str)
		{
			return Result(executionContext, LuaValue.FromString(str));
		}

		public static DynValue Result(this ScriptExecutionContext executionContext, bool boolean)
		{
			return Result(executionContext, LuaValue.FromBoolean(boolean));
		}

		/// <summary>
		/// A new writable DynValue for a number, a string or a boolean.
		/// </summary>
		public static DynValue NewValue(LuaValue value)
		{
			switch (value.Type)
			{
				case DataType.Number: return DynValue.NewNumber(value.Number);
				case LuaValue.IntegerType: return DynValue.NewInteger(value.Integer);
				case DataType.Boolean: return DynValue.NewBoolean(value.Number != 0);
				case DataType.String: return DynValue.NewString(value.String);
				default: return value.ToDynValue();
			}
		}
	}
}
