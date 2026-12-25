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
			return executionContext != null && executionContext.RunsLibraryFunction
				? executionContext.Return(integer) : NewValue(Integer(executionContext, integer));
		}

		public static DynValue Result(this ScriptExecutionContext executionContext, int integer)
		{
			return Result(executionContext, (long)integer);
		}

		/// <summary>
		/// The value <see cref="Result(ScriptExecutionContext, long)"/> returns.
		/// </summary>
		public static LuaValue Integer(ScriptExecutionContext executionContext, long integer)
		{
			if (executionContext != null && executionContext.Lua55)
				return LuaValue.FromInteger(integer);

			return LuaValue.FromNumber(integer);
		}

		/// <summary>
		/// <see cref="Integer"/> as a new value, for a result among several.
		/// </summary>
		public static DynValue Whole(this ScriptExecutionContext executionContext, long integer)
		{
			return executionContext != null && executionContext.Lua55 ? DynValue.NewInteger(integer) : DynValue.NewNumber((double)integer);
		}

		/// <summary>
		/// The text of a value as tostring and print give it: a float as the script's version of Lua writes it, and
		/// in a Lua 5.5 script a table or a userdata by the string __name of its metatable (luaL_tolstring).
		/// </summary>
		public static string ToPrintString(this ScriptExecutionContext executionContext, DynValue value)
		{
			if (value.Type == DataType.Number && !value.IsInteger && executionContext.Lua55)
				return NumberFormatting.ToLua55String(value.Number);

			string text = value.ToPrintStringPlain(executionContext.GetScript());

			if ((value.Type == DataType.Table || value.Type == DataType.UserData) && executionContext.Lua55)
			{
				Table meta = executionContext.GetMetatable(value);
				string name = meta != null ? meta.RawGetValue("__name").Object as string : null;

				if (name != null)
					return name + text.Substring(text.IndexOf(':'));
			}

			return text;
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

		/// <summary>
		/// Two whole numbers, integers for a Lua 5.5 script (<see cref="Integer"/>).
		/// </summary>
		public static DynValue Results(this ScriptExecutionContext executionContext, long a, long b)
		{
			if (executionContext == null || !executionContext.RunsLibraryFunction)
				return DynValue.NewTuple(Whole(executionContext, a), Whole(executionContext, b));

			int first;
			LuaValue[] results = executionContext.ReserveResults(2, out first);

			if (executionContext.Lua55)
			{
				results[first].SetInteger(a);
				results[first + 1].SetInteger(b);
			}
			else
			{
				results[first].SetNumber(a);
				results[first + 1].SetNumber(b);
			}

			return ScriptExecutionContext.ResultInContext;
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
				case LuaValue.IntegerType: return DynValue.NewInteger(value.Integer);
				case DataType.Boolean: return DynValue.NewBoolean(value.Number != 0);
				case DataType.String: return DynValue.NewString(value.String);
				default: return value.ToDynValue();
			}
		}
	}
}
