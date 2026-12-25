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
			Library55.Add(table, "sort", sort);
			Library55.Add(table, "move", move);
			Library55.Add(table, "create", create);
		}

		static DynValue Checked(CallbackArguments args, int index, string function)
		{
			DynValue t = args[index];

			// Anything with the metamethods the function needs would do for Lua; tables do here.
			return t.Type == DataType.Table ? t : args.AsType(index, function, DataType.Table, false);
		}

		// The first argument when it is a table without a metatable, read without a DynValue for it.
		static Table PlainTable(CallbackArguments args)
		{
			Table t = args.TableAt(0);
			return t != null && t.MetaTable == null ? t : null;
		}

		// Whether a position is an integer from 1 to last.
		static bool InRange(LuaValue position, long last)
		{
			return position.Type == LuaValue.IntegerType && position.Integer >= 1 && position.Integer <= last;
		}

		// #t as the library asks for it (luaL_len): what __len gives has to be an integer.
		static long Length(ScriptExecutionContext executionContext, DynValue t)
		{
			DynValue handler = t.Table.MetaTable == null ? null : executionContext.GetMetamethod(t, "__len");

			if (handler == null)
				return t.Table.Length;

			LuaValue v = executionContext.Call(handler, t, t).ToScalar().ToLuaValue();
			long length;

			if (v.Type == DataType.String)
				LuaInteger.TryParseNumber(v.String, out v);

			if (!Library55.TryInteger(ref v, out length))
				throw new ScriptRuntimeException("object length is not an integer");

			return length;
		}

		// As Lua 5.2 sorts, but a table with a metatable is read and written through __index and __newindex.
		static DynValue sort(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table table = args.TableAt(0);

			// A read-only table is refused before anything is compared, as in Lua 5.2, also when it is in order.
			if (table == null || table.ReadOnly)
				return TableModule.sort(executionContext, args);

			DynValue t = table.MetaTable == null ? null : args[0];
			long length = t == null ? table.Length : Length(executionContext, t);

			// Lua looks at the order only when there is something to sort.
			if (length < 2)
				return DynValue.Void;

			if (t == null)
				return TableModule.sort(executionContext, args);

			DynValue order = args[1];

			if (order.Type != DataType.Function && order.Type != DataType.ClrFunction && order.IsNotNil())
				args.AsType(1, "sort", DataType.Function, true); // this throws

			if (length >= int.MaxValue)
				throw ScriptRuntimeException.BadArgument(0, "sort", "array too big");

			new MetaSorter { Context = executionContext, List = t, Order = order }.Sort(1, (int)length);
			return DynValue.Void;
		}

		// The sort of TableModule (Lua's auxsort, the same comparisons and exchanges in the same order) on a
		// table that is read and written through its metamethods. A copy, so that the sort of a plain table
		// stays as it is.
		struct MetaSorter
		{
			public ScriptExecutionContext Context;
			public DynValue List;
			public DynValue Order;

			bool LessThan(LuaValue a, LuaValue b)
			{
				Context.LibraryWork(1);

				if (Order.IsNotNil())
					return Context.Call(Order, a.ToDynValue(), b.ToDynValue()).CastToBool();

				if (a.Type == DataType.String && b.Type == DataType.String)
				{
					string x = (string)a.Object, y = (string)b.Object;

					if (x != null && y != null && x.Length >= 1024 && y.Length >= 1024)
						Context.StringWork(System.Math.Min(x.Length, y.Length));

					return string.CompareOrdinal(x, y) < 0;
				}

				return TableModule.LessThanOther(Context, a, b);
			}

			LuaValue At(int i)
			{
				return Get(Context, List, i);
			}

			void Set(int i, LuaValue vi, int j, LuaValue vj)
			{
				TableLibrary55.Set(Context, List, i, vi);
				TableLibrary55.Set(Context, List, j, vj);
			}

			public void Sort(int l, int u)
			{
				while (l < u)
				{
					LuaValue vl = At(l), vu = At(u);

					if (LessThan(vu, vl))
						Set(l, vu, u, vl);

					if (u - l == 1)
						break;

					int i = (int)(((long)l + u) / 2);
					LuaValue pivot = At(i);
					vl = At(l);

					if (LessThan(pivot, vl))
						Set(i, vl, l, pivot);
					else
					{
						vu = At(u);

						if (LessThan(vu, pivot))
							Set(i, vu, u, pivot);
					}

					if (u - l == 2)
						break;

					pivot = At(i);
					Set(i, At(u - 1), u - 1, pivot);
					i = l;
					int j = u - 1;

					while (true)
					{
						LuaValue vi, vj;

						while (LessThan(vi = At(++i), pivot))
						{
							if (i >= u)
								throw new ScriptRuntimeException("invalid order function for sorting");
						}

						while (LessThan(pivot, vj = At(--j)))
						{
							if (j <= l)
								throw new ScriptRuntimeException("invalid order function for sorting");
						}

						if (j < i)
							break;

						Set(i, vj, j, vi);
					}

					Set(u - 1, At(i), i, At(u - 1));

					if (i - l < u - i)
					{
						Sort(l, i - 1);
						l = i + 1;
					}
					else
					{
						Sort(i + 1, u);
						u = i - 1;
					}
				}
			}
		}

		static LuaValue Key(long i)
		{
			return LuaValue.FromInteger(i);
		}

		// t[i], through __index when the table has no such element.
		internal static LuaValue Get(ScriptExecutionContext executionContext, DynValue t, long i)
		{
			LuaValue key = Key(i);
			LuaValue v = t.Table.RawGetValue(ref key);

			if (v.Type != DataType.Nil || t.Table.MetaTable == null)
				return v;

			return LuaPatterns.Index(executionContext, t, DynValue.NewInteger(i)).ToLuaValue();
		}

		// t[i] = v, through __newindex when the table has no such element.
		internal static void Set(ScriptExecutionContext executionContext, DynValue t, long i, LuaValue v)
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
			Table plain = PlainTable(args);

			// The usual calls first: nothing to check that Lua 5.2's function does not check.
			if (plain != null && (args.Count == 2 || (args.Count == 3 && InRange(args.GetLuaValue(1), plain.Length + 1))))
				return TableModule.insert(executionContext, args);

			DynValue t = Checked(args, 0, "insert");
			long end = Length(executionContext, t) + 1;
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

			if (position < end)
				t.Table.LeaveListFor(ref value);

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
			Table plain = PlainTable(args);

			if (plain != null && args.Count == 1 && plain.Length >= 1)
				return TableModule.remove(executionContext, args);

			DynValue t = Checked(args, 0, "remove");
			long size = Length(executionContext, t);
			long position = Library55.Optional(args, 1, "remove", size);

			// The position after the last element is allowed, and any position in an empty table that is its size.
			if (position != size && (position < 1 || position > size + 1))
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(1), "remove", "position out of bounds");

			if (t.Table.MetaTable == null && position >= 1 && position <= size)
				return TableModule.remove(executionContext, args);

			LuaValue removed = Get(executionContext, t, position);
			LuaValue nil = LuaValue.Nil;

			if (position < size && !t.Table.CanLose(size))
				t.Table.LeaveListFor(ref nil);

			for (; position < size; position++)
			{
				Set(executionContext, t, position, Get(executionContext, t, position + 1));

				if ((position & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			Set(executionContext, t, position, nil);
			return removed.Type == DataType.Nil ? DynValue.Nil : executionContext.Result(removed);
		}

		// Whether the functions of Lua 5.2 read the argument as the same position. They read a string as a float.
		static bool IsPosition(CallbackArguments args, int index, long value)
		{
			return value >= int.MinValue && value <= int.MaxValue && args.TypeAt(index) != DataType.String;
		}

		static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table plain = PlainTable(args);

			if (plain != null && args.Count == 1)
				return TableModule.unpack(executionContext, args);

			DynValue t = plain != null ? null : Checked(args, 0, "unpack");
			// Lua asks for the length before it reads the range, also when the range has an end.
			long length = plain != null ? plain.Length : Length(executionContext, t);
			long first = Library55.Optional(args, 1, "unpack", 1);
			long last = Library55.Optional(args, 2, "unpack", length);

			if (first > last)
				return DynValue.Void;

			// The range of a plain table that fits its positions is what Lua 5.2 unpacks too.
			if (plain != null && IsPosition(args, 1, first) && IsPosition(args, 2, last))
				return TableModule.unpack(executionContext, args);

			if ((ulong)last - (ulong)first >= TableModule.MaxUnpackResults)
				throw new ScriptRuntimeException("too many results to unpack");

			t = t ?? args[0];
			// Before the array is made, as TableModule.unpack does.
			executionContext.CheckBuffer(4 * (int)(last - first + 1));
			DynValue[] values = new DynValue[last - first + 1];
			executionContext.LibraryWork(values.Length / 4);

			for (int i = 0; i < values.Length; i++)
				values[i] = Get(executionContext, t, first + i).ToDynValue();

			return DynValue.NewTuple(values);
		}

		static DynValue concat(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table plain = PlainTable(args);
			DynValue t = plain != null ? null : Checked(args, 0, "concat");
			// In the order of Lua: the length, the separator, the range.
			long length = plain != null ? plain.Length : Length(executionContext, t);
			string separator = Library55.IsGiven(args, 1) ? Library55.String(args, 1, "concat") : "";
			long first = Library55.Optional(args, 2, "concat", 1);
			long last = Library55.Optional(args, 3, "concat", length);

			if (first > last)
				return executionContext.Result("");

			if (plain != null && IsPosition(args, 2, first) && IsPosition(args, 3, last))
				return TableModule.Join(executionContext, plain, separator, (int)first, (int)last);

			t = t ?? args[0];

			StringBuilder text = new StringBuilder();

			for (long i = first; ; i++)
			{
				LuaValue v = Get(executionContext, t, i);
				string s = v.Type == DataType.Number ? NumberFormatting.ToLua55String(v.Number) : v.CastToString();

				if (s == null)
					throw new ScriptRuntimeException("invalid value ({1}) at index {0} in table for 'concat'", i, v.Type.ToLuaTypeString());

				LongText.CheckLength(text.Length + (long)s.Length + separator.Length);
				LongText.Append(text, s);

				executionContext.StringWork(s.Length + separator.Length);
				executionContext.CheckBuffer(text.Length);

				// Not in the condition of the loop: the last position can be the largest integer.
				if (i == last)
					break;

				LongText.Append(text, separator);

				if (((i - first) & 1023) == 1023)
					executionContext.LibraryWork(1024);
			}

			return executionContext.Result(LongText.ToString(text));
		}

		static DynValue move(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue source = Checked(args, 0, "move");
			long from = Library55.Integer(args, 1, "move");
			long end = Library55.Integer(args, 2, "move");
			long to = Library55.Integer(args, 3, "move");
			DynValue target = Library55.IsGiven(args, 4) ? Checked(args, 4, "move") : source;

			if (end >= from)
			{
				if (!(from > 0 || end < long.MaxValue + from))
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(2), "move", "too many elements to move");

				long count = end - from + 1;

				if (to > long.MaxValue - count + 1)
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(3), "move", "destination wrap around");

				// Backwards when the ranges overlap and the target is behind the source.
				bool forward = to > end || to <= from || target.Table != source.Table;

				if (!target.Table.KeepsListFor(source.Table, from, end))
					LeaveListFor(executionContext, target.Table, to, source.Table, from, count);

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

		// A value of another kind ends the form in which the target keeps a list of numbers, and that takes memory. So it comes before
		// the first store: a refusal in the middle would have overwritten values. The nil that table.move(t, 2, #t + 1, 1) stores last takes none.
		static void LeaveListFor(ScriptExecutionContext executionContext, Table target, long to, Table source, long from, long count)
		{
			long length = target.Length;
			bool gap = false;

			// A key below 1 is one beside the list, which cannot lose its last value then.
			bool loses = to >= 1 && target.CanLose(length);

			if (to > length || to + (count - 1) < 1)
				return;

			for (long k = to < 1 ? 1 - to : 0; k < count; k++)
			{
				LuaValue key = Key(from + k);
				LuaValue value = source.RawGetValue(ref key);

				// Behind the list a nil changes nothing, but any value after it ends the form. An __index can give one of any kind.
				if ((to + k > length || (loses && to + k == length)) && value.Type == DataType.Nil && source.MetaTable == null)
				{
					gap = true;
				}
				else
				{
					if (gap)
						value = LuaValue.Nil;

					if (target.LeaveListFor(ref value))
						return;
				}

				if ((k & 1023) == 1023)
					executionContext.LibraryWork(1024);
			}
		}

		static DynValue create(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			long sequence = Library55.Integer(args, 0, "create");
			long fields = Library55.Optional(args, 1, "create", 0);

			if (sequence < 0 || sequence > int.MaxValue)
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(0), "create", "out of range");

			if (fields < 0 || fields > int.MaxValue)
				throw ScriptRuntimeException.BadArgument(args.NumberInMessage(1), "create", "out of range");

			// The sizes are a hint, and a table here grows as it is filled.
			return DynValue.NewTable(new Table(executionContext.GetScript()));
		}
	}
}
