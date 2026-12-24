using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// The table library as Lua 5.5 has it (ltablib.c): positions are integers, the functions read and write
	/// through <c>__index</c>, <c>__newindex</c> and <c>__len</c>, and <c>move</c> and <c>create</c> exist.
	/// <c>sort</c> is shared with Lua 5.2.
	/// </summary>
	internal static class TableLibrary55
	{
		public static void Install(Table table)
		{
			table.Set("maxn", DynValue.Nil);
			Library55.Add(table, "insert", insert);
			Library55.Add(table, "remove", remove);
			Library55.Add(table, "unpack", unpack);
			Library55.Add(table, "concat", concat);
			Library55.Add(table, "move", move);
			Library55.Add(table, "create", create);
		}

		static DynValue Checked(CallbackArguments args, int index, string function)
		{
			DynValue t = args[index];

			// Anything with the metamethods the function needs would do for Lua; tables do here.
			return t.Type == DataType.Table ? t : args.AsType(index, function, DataType.Table, false);
		}

		static long Optional(CallbackArguments args, int index, string function, long otherwise)
		{
			return args.Count > index && args.TypeAt(index) != DataType.Nil ? Library55.Integer(args, index, function) : otherwise;
		}

		static LuaValue Key(long i)
		{
			return LuaValue.FromInteger(i);
		}

		// t[i], through __index when the table has no such element.
		static LuaValue Get(ScriptExecutionContext executionContext, DynValue t, long i)
		{
			LuaValue key = Key(i);
			LuaValue v = t.Table.RawGetValue(ref key);

			if (v.Type != DataType.Nil || t.Table.MetaTable == null)
				return v;

			return LuaPatterns.Index(executionContext, t, DynValue.NewInteger(i)).ToLuaValue();
		}

		// t[i] = v, through __newindex when the table has no such element.
		static void Set(ScriptExecutionContext executionContext, DynValue t, long i, LuaValue v)
		{
			LuaValue key = Key(i);

			for (int loop = 0; loop < 100; loop++)
			{
				if (t.Type == DataType.Table && (t.Table.MetaTable == null || t.Table.RawGetValue(ref key).Type != DataType.Nil))
				{
					t.Table.SetValue(ref key, v);
					return;
				}

				DynValue h = executionContext.GetMetamethod(t, "__newindex");

				if (h == null || h.IsNil())
				{
					if (t.Type != DataType.Table)
						throw ScriptRuntimeException.IndexType(t).WithoutLuaPosition();

					t.Table.SetValue(ref key, v);
					return;
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					executionContext.Call(h, t, DynValue.NewInteger(i), v.ToDynValue());
					return;
				}

				t = h;
			}

			throw ScriptRuntimeException.LoopInNewIndex().WithoutLuaPosition();
		}

		static DynValue insert(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue t = Checked(args, 0, "insert");
			long end = (long)TableModule.GetTableLength(executionContext, t) + 1;
			long position = end;

			if (args.Count == 3)
			{
				position = Library55.Integer(args, 1, "insert");

				if (position < 1 || position > end)
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(1), "insert", "position out of bounds");
			}
			else if (args.Count != 2)
			{
				throw new ScriptRuntimeException("wrong number of arguments to 'insert'");
			}

			// Nothing to ask a metatable: the table moves its own elements.
			if (t.Table.MetaTable == null)
				return TableModule.insert(executionContext, args);

			LuaValue value = args.GetLuaValue(args.Count - 1);

			for (long i = end; i > position; i--)
			{
				Set(executionContext, t, i, Get(executionContext, t, i - 1));

				if ((i & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			Set(executionContext, t, position, value);
			return DynValue.Void;
		}

		static DynValue remove(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue t = Checked(args, 0, "remove");
			long size = TableModule.GetTableLength(executionContext, t);
			long position = Optional(args, 1, "remove", size);

			// The position after the last element is allowed, and any position in an empty table that is its size.
			if (position != size && (position < 1 || position > size + 1))
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(1), "remove", "position out of bounds");

			if (t.Table.MetaTable == null && position >= 1 && position <= size)
				return TableModule.remove(executionContext, args);

			LuaValue removed = Get(executionContext, t, position);

			for (; position < size; position++)
			{
				Set(executionContext, t, position, Get(executionContext, t, position + 1));

				if ((position & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			Set(executionContext, t, position, LuaValue.Nil);
			return removed.Type == DataType.Nil ? DynValue.Nil : executionContext.Result(removed);
		}

		static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			long first = Optional(args, 1, "unpack", 1);
			DynValue t = args[0];
			bool plain = t.Type == DataType.Table && t.Table.MetaTable == null;
			long last = args.Count > 2 && args.TypeAt(2) != DataType.Nil ? Library55.Integer(args, 2, "unpack")
				: TableModule.GetTableLength(executionContext, plain ? t : Checked(args, 0, "unpack"));

			// The range of a plain table that fits its positions is what Lua 5.2 unpacks too.
			if (plain && first >= int.MinValue && last <= int.MaxValue)
				return TableModule.unpack(executionContext, args);

			if (first > last)
				return DynValue.Void;

			if ((ulong)last - (ulong)first >= TableModule.MaxUnpackResults)
				throw new ScriptRuntimeException("too many results to unpack");

			DynValue[] values = new DynValue[last - first + 1];
			executionContext.LibraryWork(values.Length / 4);

			for (int i = 0; i < values.Length; i++)
				values[i] = Get(executionContext, t, first + i).ToDynValue();

			return DynValue.NewTuple(values);
		}

		static DynValue concat(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue t = Checked(args, 0, "concat");
			long first = Optional(args, 2, "concat", 1);
			long last = args.Count > 3 && args.TypeAt(3) != DataType.Nil ? Library55.Integer(args, 3, "concat") : TableModule.GetTableLength(executionContext, t);

			if (t.Table.MetaTable == null && first >= int.MinValue && last <= int.MaxValue)
				return TableModule.concat(executionContext, args);

			string separator = args.Count > 1 && args.TypeAt(1) != DataType.Nil ? Library55.String(args, 1, "concat") : "";
			StringBuilder text = new StringBuilder();

			for (long i = first; i <= last; i++)
			{
				LuaValue v = Get(executionContext, t, i);
				string s = v.Type == DataType.Number ? NumberFormatting.ToLua55String(v.Number) : v.CastToString();

				if (s == null)
					throw new ScriptRuntimeException("invalid value (at index {0}) in table for 'concat'", i);

				LongText.CheckLength(text.Length + (long)s.Length + separator.Length);
				text.Append(s);

				if (i != last)
					text.Append(separator);

				executionContext.CheckBuffer(text.Length);

				if (((i - first) & 1023) == 1023)
					executionContext.LibraryWork(1024);
			}

			return executionContext.Result(text.ToString());
		}

		static DynValue move(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue source = Checked(args, 0, "move");
			long from = Library55.Integer(args, 1, "move");
			long end = Library55.Integer(args, 2, "move");
			long to = Library55.Integer(args, 3, "move");
			DynValue target = args.Count > 4 && args.TypeAt(4) != DataType.Nil ? Checked(args, 4, "move") : source;

			if (end >= from)
			{
				if (!(from > 0 || end < long.MaxValue + from))
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(2), "move", "too many elements to move");

				long count = end - from + 1;

				if (to > long.MaxValue - count + 1)
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(3), "move", "destination wrap around");

				// Backwards when the ranges overlap and the target is behind the source.
				bool forward = to > end || to <= from || target.Table != source.Table;

				for (long k = 0; k < count; k++)
				{
					long i = forward ? k : count - 1 - k;
					Set(executionContext, target, to + i, Get(executionContext, source, from + i));

					if ((k & 1023) == 1023)
						executionContext.LibraryWork(1024);
				}
			}

			return target;
		}

		static DynValue create(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			long sequence = Library55.Integer(args, 0, "create");
			long fields = Optional(args, 1, "create", 0);

			if (sequence < 0 || sequence > int.MaxValue)
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(0), "create", "out of range");

			if (fields < 0 || fields > int.MaxValue)
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(1), "create", "out of range");

			// The sizes are a hint, and a table here grows as it is filled.
			return DynValue.NewTable(new Table(executionContext.GetScript()));
		}
	}
}
