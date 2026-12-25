// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing table Lua iterators (pairs, ipairs, next)
	/// </summary>
	[MoonSharpModule]
	public class TableIteratorsModule
	{
		// The iterators of pairs and ipairs. A generic for runs them without a call (Processor.IteratorStep).
		internal static readonly DynValue Next = Iterator(next, Processor.BuiltinNext);
		internal static readonly DynValue NextIndex = Iterator(__next_i, Processor.BuiltinNextIndex);

		/// <summary>
		/// The iterator of Luau's loop over a table, which works on the state of the loop only. It is called for
		/// what <see cref="Table.NextInOrder"/> refuses.
		/// </summary>
		internal static readonly DynValue InOrder = Iterator((executionContext, args) =>
		{
			throw new ScriptRuntimeException("invalid key to 'next'");
		}, Processor.BuiltinInOrder);

		static DynValue Iterator(Func<ScriptExecutionContext, CallbackArguments, DynValue> function, int builtinId)
		{
			DynValue v = CallbackFunction.NewInternal(function);
			v.Callback.MovesValues = true;
			v.Callback.BuiltinId = (short)builtinId;
			return v.AsReadOnly();
		}

		// ipairs (t)
		// -------------------------------------------------------------------------------------------------------------------
		// If t has a metamethod __ipairs, calls it with t as argument and returns the first three results from the call.
		// Otherwise, returns three values: an iterator function, the table t, and 0, so that the construction
		//	  for i,v in ipairs(t) do body end
		// will iterate over the pairs (1,t[1]), (2,t[2]), ..., up to the first integer key absent from the table. 
		[MoonSharpModuleMethod]
		public static DynValue ipairs(ScriptExecutionContext executionContext, CallbackArguments args) 
		{
			LuaValue plain = args.GetLuaValue(0);

			// the usual table: three results on the stack, where a generic for takes them without a tuple
			if (plain.Type == DataType.Table && ((Table)plain.Object).MetaTable == null)
				return executionContext.Results(NextIndex.ToLuaValue(), plain, executionContext.Lua55 ? LuaValue.FromInteger(0) : LuaValue.FromNumber(0));

			DynValue table = args[0];

			// Lua 5.4 dropped __ipairs: a table is read through __index. An object from C# keeps its own.
			DynValue result = executionContext.Lua55 && table.Type == DataType.Table ? null : CallMetamethod(executionContext, table, "__ipairs");

			return result ?? DynValue.NewTuple(NextIndex, table.CheckType("ipairs", DataType.Table, 0), executionContext.Whole(0));
		}

		// pairs (t)
		// -------------------------------------------------------------------------------------------------------------------
		// If t has a metamethod __pairs, calls it with t as argument and returns the first three results from the call.
		// Otherwise, returns three values: the next function, the table t, and nil, so that the construction
		//     for k,v in pairs(t) do body end
		// will iterate over all key–value pairs of table t.
		// See function next for the caveats of modifying the table during its traversal. 
		[MoonSharpModuleMethod]
		public static DynValue pairs(ScriptExecutionContext executionContext, CallbackArguments args) 
		{
			LuaValue plain = args.GetLuaValue(0);

			if (plain.Type == DataType.Table && ((Table)plain.Object).MetaTable == null)
			{
				if (!executionContext.Lua55)
					return executionContext.Results(Next.ToLuaValue(), plain, LuaValue.Nil);

				// Lua 5.5: four, the last for a value to close
				if (executionContext.RunsLibraryFunction)
				{
					int first;
					LuaValue[] results = executionContext.ReserveResults(4, out first);
					results[first].Set(Next.ToLuaValue());
					results[first + 1].Set(plain);
					results[first + 2].Set(LuaValue.Nil);
					results[first + 3].Set(LuaValue.Nil);
					return ScriptExecutionContext.ResultInContext;
				}
			}

			DynValue table = args[0];

			DynValue result = CallMetamethod(executionContext, table, "__pairs");

			if (result != null)
				return result;

			table.CheckType("pairs", DataType.Table, 0);

			// Lua 5.4 and later: a fourth value, which the loop closes when it ends.
			return executionContext.Lua55 ? DynValue.NewTuple(Next, table, DynValue.Nil, DynValue.Nil)
				: DynValue.NewTuple(Next, table, DynValue.Nil);
		}

		static readonly CallbackFunction s_FirstThree = new CallbackFunction(
			(executionContext, args) => DynValue.NewTuple(args[0], args[1], args[2]), "pairs");

		static readonly CallbackFunction s_FirstFour = new CallbackFunction(
			(executionContext, args) => DynValue.NewTuple(args[0], args[1], args[2], args[3]), "pairs");

		/// <summary>
		/// The call of the metamethod with the table, cut or filled to three results, or null without one.
		/// </summary>
		private static DynValue CallMetamethod(ScriptExecutionContext executionContext, DynValue table, string metamethod)
		{
			DynValue meta = executionContext.GetMetamethod(table, metamethod);

			if (meta == null)
				return null;

			return DynValue.NewTailCallReq(new TailCallData() { Function = meta, Args = new[] { table }, Continuation = executionContext.Lua55 ? s_FirstFour : s_FirstThree });
		}

		// next (table [, index])
		// -------------------------------------------------------------------------------------------------------------------
		// Allows a program to traverse all fields of a table. Its first argument is a table and its second argument is an 
		// index in this table. next returns the next index of the table and its associated value. 
		// When called with nil as its second argument, next returns an initial index and its associated value. 
		// When called with the last index, or with nil in an empty table, next returns nil. If the second argument is absent, 
		// then it is interpreted as nil. In particular, you can use next(t) to check whether a table is empty.
		// The order in which the indices are enumerated is not specified, even for numeric indices. 
		// (To traverse a table in numeric order, use a numerical for.)
		// The behavior of next is undefined if, during the traversal, you assign any value to a non-existent field in the table. 
		// You may however modify existing fields. In particular, you may clear existing fields. 
		[MoonSharpModuleMethod]
		public static DynValue next(ScriptExecutionContext executionContext, CallbackArguments args) 
		{
			DynValue table = args.AsType(0, "next", DataType.Table);
			DynValue index = args[1];

			LuaValue key = default(LuaValue), value = default(LuaValue);
			int steps;

			if (!executionContext.Next(table.Table, index.ToLuaValue(), ref key, ref value, out steps))
				throw new ScriptRuntimeException("invalid key to 'next'").WithoutLuaPosition();

			executionContext.LibraryWork(steps);

			if (executionContext.Lua55)
				Table.ToIntegerKey(ref key);

			return key.Type == DataType.Nil ? DynValue.Nil : executionContext.Results(key, value);
		}

		static DynValue NextOfLongIndex(ScriptExecutionContext executionContext, DynValue table, long next)
		{
			DynValue key = DynValue.NewInteger(next);
			DynValue val = StringLib.LuaPatterns.Index(executionContext, table, key);

			return val.IsNotNil() ? DynValue.NewTuple(key, val) : DynValue.Nil;
		}

		// __next_i (table [, index])
		// -------------------------------------------------------------------------------------------------------------------
		// Allows a program to traverse all fields of an array. index is an integer number
		public static DynValue __next_i(ScriptExecutionContext executionContext, CallbackArguments args) 
		{
			DynValue table = args.AsType(0, "!!next_i!!", DataType.Table);
			DynValue index = args.AsType(1, "!!next_i!!", DataType.Number);

			int idx = Interop.Converters.NumericConversions.TruncateToInt32(index.Number) + 1;

			// By hand with an index that no list reaches: Lua 5.5 adds one as integers do, around the end.
			if (index.IsInteger && index.Integer != idx - 1)
				return NextOfLongIndex(executionContext, table, unchecked(index.Integer + 1));

			DynValue val = table.Table.Get(idx);

			// Lua 5.3 and later look for a missing element with __index.
			if (val.Type == DataType.Nil && index.IsInteger && table.Table.MetaTable != null)
				val = StringLib.LuaPatterns.Index(executionContext, table, DynValue.NewInteger(idx));
			
			if (val.IsNotNil())
			{
				return DynValue.NewTuple(executionContext.Whole(idx), val);
			}
			else
			{
				return DynValue.Nil;
			}
		}
	}
}
