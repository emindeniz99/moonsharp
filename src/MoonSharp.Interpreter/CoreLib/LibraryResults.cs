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
		/// Two results of a library function, as <see cref="Result(ScriptExecutionContext, LuaValue)"/> gives one: on
		/// the value stack, without a tuple, when the processor called the function.
		/// </summary>
		public static DynValue Results(this ScriptExecutionContext executionContext, LuaValue a, LuaValue b)
		{
			if (executionContext == null || !executionContext.RunsLibraryFunction)
				return DynValue.NewTuple(NewResult(a), NewResult(b));

			executionContext.ChargeResult(ref a);
			executionContext.ChargeResult(ref b);

			int first;
			LuaValue[] results = executionContext.ReserveResults(2, out first);
			results[first].Set(a);
			results[first + 1].Set(b);
			return ScriptExecutionContext.ResultInContext;
		}

		/// <summary>
		/// Three results, as <see cref="Results(ScriptExecutionContext, LuaValue, LuaValue)"/> gives two.
		/// </summary>
		public static DynValue Results(this ScriptExecutionContext executionContext, LuaValue a, LuaValue b, LuaValue c)
		{
			if (executionContext == null || !executionContext.RunsLibraryFunction)
				return DynValue.NewTuple(NewResult(a), NewResult(b), NewResult(c));

			executionContext.ChargeResult(ref a);
			executionContext.ChargeResult(ref b);
			executionContext.ChargeResult(ref c);

			int first;
			LuaValue[] results = executionContext.ReserveResults(3, out first);
			results[first].Set(a);
			results[first + 1].Set(b);
			results[first + 2].Set(c);
			return ScriptExecutionContext.ResultInContext;
		}

		static DynValue NewResult(LuaValue value)
		{
			return value.Type == DataType.Number || value.Type == DataType.Boolean || value.Type == DataType.String
				? NewValue(value) : value.ToDynValue();
		}

		public static DynValue Results(this ScriptExecutionContext executionContext, double a, double b)
		{
			return Results(executionContext, LuaValue.FromNumber(a), LuaValue.FromNumber(b));
		}

		/// <summary>
		/// The first <paramref name="count"/> of <paramref name="values"/> as results, which then let go of them.
		/// </summary>
		public static DynValue Results(this ScriptExecutionContext executionContext, LuaValue[] values, int count)
		{
			if (executionContext != null && executionContext.RunsLibraryFunction)
			{
				for (int i = 0; i < count; i++)
					executionContext.ChargeResult(ref values[i]);

				int first;
				LuaValue[] results = executionContext.ReserveResults(count, out first);

				for (int i = 0; i < count; i++)
				{
					results[first + i].Set(values[i]);
					values[i].Object = null;
				}

				return ScriptExecutionContext.ResultInContext;
			}

			var tuple = new DynValue[count];

			for (int i = 0; i < count; i++)
			{
				tuple[i] = NewResult(values[i]);
				values[i].Object = null;
			}

			return DynValue.NewTuple(tuple);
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
