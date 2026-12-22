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
				case DataType.Boolean: return DynValue.NewBoolean(value.Number != 0);
				default: return DynValue.NewString(value.String);
			}
		}
	}
}
