using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// Makes the standard library of a Lua 5.5 script out of the registered Lua 5.2 modules: adds what Lua 5.3
	/// to 5.5 added, replaces what they changed and removes what they removed. A module that the script did not
	/// ask for stays absent.
	/// </summary>
	internal static class Library55
	{
		public static void Install(Table globals)
		{
			if (globals.RawGetValue("tostring").Type != DataType.Nil)
				Add(globals, "tostring", tostring);

			BasicLibrary55.Install(globals);

			Table math = globals.RawGetValue("math").Object as Table;

			if (math != null)
				MathLibrary55.Install(math);

			Table strings = globals.RawGetValue("string").Object as Table;

			if (strings != null)
			{
				StringLibrary55.Install(strings);
				Utf8Library55.Install(globals);
			}

			Table table = globals.RawGetValue("table").Object as Table;

			if (table != null)
				TableLibrary55.Install(table);

			Table coroutine = globals.RawGetValue("coroutine").Object as Table;

			if (coroutine != null)
			{
				Add(coroutine, "isyieldable", isyieldable);
				Add(coroutine, "close", close);
			}

			// bit32 left the language with Lua 5.4, where the operators replace it; unpack and loadstring left
			// with 5.2 and table.maxn with 5.3, and this interpreter kept them in its Lua 5.2.
			foreach (string gone in new string[] { "bit32", "unpack", "loadstring" })
			{
				if (globals.RawGetValue(gone).Type != DataType.Nil)
					globals.Set(gone, DynValue.Nil);
			}
		}

		// coroutine.close(co): closes the variables that wait in a suspended or dead coroutine and leaves it dead.
		// A coroutine cannot close itself here, as it could not before Lua 5.5.
		static DynValue close(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// Without an argument, the running coroutine.
			Coroutine coroutine = args.Count == 0 ? executionContext.GetCallingCoroutine() : args.AsType(0, "close", DataType.Thread).Coroutine;

			switch (coroutine.State)
			{
				case CoroutineState.NotStarted:
				case CoroutineState.Suspended:
				case CoroutineState.ForceSuspended:
				case CoroutineState.Dead:
					DynValue error = coroutine.Type == Coroutine.CoroutineType.Coroutine ? coroutine.Processor.Coroutine_Close(executionContext) : null;
					return error == null ? DynValue.True : DynValue.NewTuple(DynValue.False, error);
				default:
					// A __close handler closes the coroutine whose close runs it: that close goes on and closes
					// the rest. Lua ends the handler here; ours goes on after the call.
					if (coroutine.Type == Coroutine.CoroutineType.Coroutine && coroutine.Processor.IsBeingClosed)
						return DynValue.True;

					if (coroutine != executionContext.GetCallingCoroutine())
						throw new ScriptRuntimeException("cannot close a normal coroutine");

					throw new ScriptRuntimeException(coroutine.State == CoroutineState.Main ? "cannot close main thread" : "cannot close a running coroutine");
			}
		}

		// coroutine.isyieldable([co]): whether the coroutine, by default the running one, is not the main one and
		// is not inside a C# function that calls a script function without being able to yield.
		static DynValue isyieldable(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Coroutine coroutine = args.Count == 0 ? executionContext.GetCallingCoroutine() : args.AsType(0, "isyieldable", DataType.Thread).Coroutine;
			return DynValue.NewBoolean(coroutine.State != CoroutineState.Main
				&& (coroutine.Type != Coroutine.CoroutineType.Coroutine || coroutine.Processor.CanYield));
		}

		// A float as Lua 5.5 writes it; everything else as before.
		static DynValue tostring(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = args.GetLuaValue(0);

			if (args.Count > 0 && Processor.IsNumber(v.Type))
			{
				// Numbers have a metatable only when the host gave them one.
				if (executionContext.GetScript().GetTypeMetatable(DataType.Number) == null)
					return executionContext.Result(v.Type == LuaValue.IntegerType ? LuaInteger.ToString(v.Integer) : NumberFormatting.ToLua55String(v.Number));

				if (v.Type == DataType.Number && executionContext.GetMetamethod(args[0], "__tostring") == null)
					return executionContext.Result(NumberFormatting.ToLua55String(v.Number));
			}

			// A table or a userdata whose metatable has a string __name is called by it.
			if ((v.Type == DataType.Table || v.Type == DataType.UserData) && executionContext.GetMetamethod(args[0], "__tostring") == null)
				return executionContext.Result(executionContext.ToPrintString(args[0]));

			return BasicModule.tostring(executionContext, args);
		}

		public static void Add(Table table, string name, Func<ScriptExecutionContext, CallbackArguments, DynValue> function)
		{
			DynValue callback = DynValue.NewCallback(function, name);

			// As the module's own functions (ModuleRegister): no copy of the arguments, results in the context.
			callback.Callback.ReadsArgumentsInPlace = true;
			callback.Callback.ReusesContext = true;
			CallbackFunction replaced = table.RawGetValue(name).Object as CallbackFunction;

			// The processor calls some library functions itself; the function that replaces one is called that way too.
			if (replaced != null)
				callback.Callback.BuiltinId = replaced.BuiltinId;

			table.Set(name, callback);
		}

		/// <summary>
		/// An argument that has to be a number: the number, or that of a string that reads as one.
		/// </summary>
		public static LuaValue Number(CallbackArguments args, int index, string function)
		{
			LuaValue v = args.GetLuaValue(index);
			LuaValue number;

			if (Processor.IsNumber(v.Type))
				return v;

			if (v.Type == DataType.String && LuaInteger.TryParseNumber(v.String, out number))
				return number;

			if (index >= args.Count)
				throw ScriptRuntimeException.BadArgumentNoValue(args.NumberInMessage(index), function, DataType.Number);

			throw ScriptRuntimeException.BadArgument(args.NumberInMessage(index), function, DataType.Number, args[index].Type, false);
		}

		/// <summary>
		/// An argument that has to be an integer, or a float or a string with the value of one.
		/// </summary>
		public static long Integer(CallbackArguments args, int index, string function)
		{
			LuaValue v = Number(args, index, function);
			long i;

			if (!TryInteger(ref v, out i))
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(index), function, "number has no integer representation");

			return i;
		}

		/// <summary>
		/// Whether an optional argument is there and not nil. A call that returned nothing is nil in the middle of a list: s:sub(2, f(), 3).
		/// </summary>
		internal static bool IsGiven(CallbackArguments args, int index)
		{
			DataType type = args.Count > index ? args.TypeAt(index) : DataType.Nil;
			return type != DataType.Nil && type != DataType.Void;
		}

		/// <summary>
		/// <see cref="Integer"/> for an argument that can be missing or nil.
		/// </summary>
		public static long Optional(CallbackArguments args, int index, string function, long otherwise)
		{
			return IsGiven(args, index) ? Integer(args, index, function) : otherwise;
		}

		/// <summary>
		/// Nil, a message and an error number, which is an integer since Lua 5.3; any other result as it is.
		/// </summary>
		public static DynValue Failure(ScriptExecutionContext executionContext, DynValue result)
		{
			if (executionContext.Lua55 && result.Type == DataType.Tuple && result.Tuple.Length == 3 && result.Tuple[0].IsNil() && result.Tuple[2].Type == DataType.Number)
				result.Tuple[2] = DynValue.NewInteger((long)result.Tuple[2].Number);

			return result;
		}

		public static bool TryInteger(ref LuaValue v, out long i)
		{
			return Processor.ToInteger(ref v, out i);
		}

		/// <summary>
		/// An argument that has to be a string: the string, or the text of a number.
		/// </summary>
		public static string String(CallbackArguments args, int index, string function)
		{
			LuaValue v = args.GetLuaValue(index);

			if (v.Type == DataType.String)
				return (string)v.Object;

			if (v.Type == DataType.Number)
				return NumberFormatting.ToLua55String(v.Number);

			if (v.Type == LuaValue.IntegerType)
				return LuaInteger.ToString(v.Integer);

			if (index >= args.Count)
				throw ScriptRuntimeException.BadArgumentNoValue(args.NumberInMessage(index), function, DataType.String);

			throw ScriptRuntimeException.BadArgument(args.NumberInMessage(index), function, DataType.String, args[index].Type, false);
		}

		public static double Float(ref LuaValue v)
		{
			return Processor.ToFloat(ref v);
		}
	}
}
