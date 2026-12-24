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

			Table math = globals.RawGetValue("math").Object as Table;

			if (math != null)
				MathLibrary55.Install(math);

			// bit32 left the language with Lua 5.4: the operators replace it.
			if (globals.RawGetValue("bit32").Type != DataType.Nil)
				globals.Set("bit32", DynValue.Nil);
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

			return BasicModule.tostring(executionContext, args);
		}

		public static void Add(Table table, string name, Func<ScriptExecutionContext, CallbackArguments, DynValue> function)
		{
			DynValue callback = DynValue.NewCallback(function, name);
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
				throw ScriptRuntimeException.BadArgumentNoValue(index, function, DataType.Number);

			throw ScriptRuntimeException.BadArgument(index, function, DataType.Number, args[index].Type, false);
		}

		/// <summary>
		/// An argument that has to be an integer, or a float or a string with the value of one.
		/// </summary>
		public static long Integer(CallbackArguments args, int index, string function)
		{
			LuaValue v = Number(args, index, function);
			long i;

			if (!TryInteger(ref v, out i))
				throw ScriptRuntimeException.BadArgument(index, function, "number has no integer representation");

			return i;
		}

		public static bool TryInteger(ref LuaValue v, out long i)
		{
			return Processor.ToInteger(ref v, out i);
		}

		public static double Float(ref LuaValue v)
		{
			return Processor.ToFloat(ref v);
		}

		public static bool Less(ref LuaValue l, ref LuaValue r)
		{
			return Processor.NumberLess(ref l, ref r);
		}
	}
}
