// Disable warnings about XML documentation
#pragma warning disable 1591


namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing metatable related Lua functions (xxxmetatable and rawxxx).
	/// </summary>
	[MoonSharpModule]
	public class MetaTableModule
	{
		// setmetatable (table, metatable)
		// -------------------------------------------------------------------------------------------------------------------
		// Sets the metatable for the given table. (You cannot change the metatable of other 
		// types from Lua, only from C.) If metatable is nil, removes the metatable of the given table. 
		// If the original metatable has a "__metatable" field, raises an error ("cannot change a protected metatable").
		// This function returns table. 
		[MoonSharpModuleMethod]
		public static DynValue setmetatable(ScriptExecutionContext executionContext, CallbackArguments args)  
		{
			DynValue table = args.AsType(0, "setmetatable", DataType.Table);
			DynValue metatable = MetatableArgument(args);

			DynValue curmeta = executionContext.GetMetamethod(table, "__metatable");

			if (curmeta != null)
			{
				throw new ScriptRuntimeException("cannot change a protected metatable");
			}

			table.Table.MetaTable = metatable.Table;
			return table;
		}

		/// <summary>The second argument of setmetatable and debug.setmetatable: a table, or nil to remove it.</summary>
		internal static DynValue MetatableArgument(CallbackArguments args)
		{
			DynValue metatable = args[1];

			if (args.Count < 2 || (metatable.IsNotNil() && metatable.Type != DataType.Table))
				throw ScriptRuntimeException.BadArgument(1, "setmetatable", "nil or table expected");

			return metatable;
		}

		// getmetatable (object)
		// -------------------------------------------------------------------------------------------------------------------
		// If object does not have a metatable, returns nil. Otherwise, if the object's metatable 
		// has a "__metatable" field, returns the associated value. Otherwise, returns the metatable of the given object. 
		[MoonSharpModuleMethod]
		public static DynValue getmetatable(ScriptExecutionContext executionContext, CallbackArguments args)  
		{
			CheckAny(args, 0, "getmetatable");
			DynValue obj = args[0];
			Table meta = null;

			if (obj.Type.CanHaveTypeMetatables())
			{
				meta = executionContext.GetScript().GetTypeMetatable(obj.Type);
			}
			
			
			if (obj.Type == DataType.Table)
			{
				meta = obj.Table.MetaTable;
			}

			if (meta == null)
				return DynValue.Nil;
			else if (meta.RawGet("__metatable") != null)
				return meta.Get("__metatable");
			else
				return DynValue.NewTable(meta);
		}

		// luaL_checkany: nil will do, a missing argument will not.
		private static void CheckAny(CallbackArguments args, int argNum, string funcName)
		{
			if (args.Count <= argNum)
				throw ScriptRuntimeException.BadArgumentValueExpected(argNum, funcName);
		}

		// rawget (table, index)
		// -------------------------------------------------------------------------------------------------------------------
		// Gets the real value of table[index], without invoking any metamethod. table must be a table; index may be any value.
		[MoonSharpModuleMethod]
		public static DynValue rawget(ScriptExecutionContext executionContext, CallbackArguments args)  
		{
			DynValue table = args.AsType(0, "rawget", DataType.Table);
			CheckAny(args, 1, "rawget");
			DynValue index = args[1];
			executionContext.KeyWork(index);

			return table.Table.Get(index);
		}

		// rawset (table, index, value)
		// -------------------------------------------------------------------------------------------------------------------
		// Sets the real value of table[index] to value, without invoking any metamethod. table must be a table, 
		// index any value different from nil and NaN, and value any Lua value.
		// This function returns table. 
		[MoonSharpModuleMethod]
		public static DynValue rawset(ScriptExecutionContext executionContext, CallbackArguments args)  
		{
			DynValue table = args.AsType(0, "rawset", DataType.Table);
			CheckAny(args, 1, "rawset");
			CheckAny(args, 2, "rawset");
			DynValue index = args[1];

			if (index.IsNil())
				throw ScriptRuntimeException.TableIndexIsNil().WithoutLuaPosition();

			if (index.Type == DataType.Number && double.IsNaN(index.Number))
				throw ScriptRuntimeException.TableIndexIsNaN().WithoutLuaPosition();

			executionContext.KeyWork(index);
			Execution.VM.LuaValue key = index.ToLuaValue();
			table.Table.SetValue(ref key, args[2].ToLuaValue());

			return table;
		}

		// rawequal (v1, v2)
		// -------------------------------------------------------------------------------------------------------------------
		// Checks whether v1 is equal to v2, without invoking any metamethod. Returns a boolean. 
		[MoonSharpModuleMethod]
		public static DynValue rawequal(ScriptExecutionContext executionContext, CallbackArguments args)  
		{
			CheckAny(args, 0, "rawequal");
			CheckAny(args, 1, "rawequal");
			DynValue v1 = args[0];
			DynValue v2 = args[1];

			return executionContext.Result(v1.Equals(v2)); 
		}

		//rawlen (v)
		// -------------------------------------------------------------------------------------------------------------------
		//Returns the length of the object v, which must be a table or a string, without invoking any metamethod. Returns an integer number.	
		[MoonSharpModuleMethod]
		public static DynValue rawlen(ScriptExecutionContext executionContext, CallbackArguments args) 
		{
			if (args[0].Type != DataType.String && args[0].Type != DataType.Table)
			{
				throw ScriptRuntimeException.BadArgument(0, "rawlen", "table or string", args[0].Type.ToErrorTypeString(), false);
			}

			return executionContext.Result(args[0].Type == DataType.Table ? args[0].Table.Length : args[0].String.Length);
		}



	}
}
