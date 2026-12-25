// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing table Lua functions 
	/// </summary>
	[MoonSharpModule(Namespace = "table")]
	public class TableModule
	{
		internal const int MaxUnpackResults = 1000000;

		[MoonSharpModuleMethod]
		public static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table t = args.TableAt(0) ?? args.AsType(0, "unpack", DataType.Table, false).Table;
			DynValue vi = args.AsType(1, "unpack", DataType.Number, true);
			DynValue vj = args.AsType(2, "unpack", DataType.Number, true);

			int ii = vi.IsNil() ? 1 : Bit32Module.ToInt(vi.Number);
			int ij = vj.IsNil() ? GetTableLength(executionContext, t) : Bit32Module.ToInt(vj.Number);

			if (ii > ij)
				return DynValue.Void;

			// Lua 5.2 fails when the results do not fit on its stack (LUAI_MAXSTACK slots).
			if ((long)ij - ii >= MaxUnpackResults)
				throw new ScriptRuntimeException("too many results to unpack");

			int count = ij - ii + 1;

			// Of up to a million values, in pieces: the handler runs on the way.
			const int Piece = 1 << 14;

			if (executionContext != null)
				executionContext.LibraryWork((count & (Piece - 1)) / 4);

			int unshared = count > 250 ? UnsharedValues(executionContext, t, ii, count) : 0;

			if (executionContext != null && executionContext.RunsLibraryFunction)
			{
				if (count == 1)
					return executionContext.Return(t.RawGetValue(ii));

				if (count <= 250)
				{
					int first;
					LuaValue[] results = executionContext.ReserveResults(count, out first);

					for (int i = 0; i < count; i++)
						if (!t.TryGetArrayValue(ii + i, ref results[first + i]))
							results[first + i].Set(t.RawGetValue(ii + i));

					return ScriptExecutionContext.ResultInContext;
				}

				if (40L * unshared > 16L * count)
				{
					// The values as a '...' tuple (ValueStack.VarArgs) over an array of their own.
					executionContext.CheckBuffer(MemoryMeter.ValueBytes / 2 * count);
					ValueStack values = new ValueStack(count, count);

					for (int i = 0; i < count; i++)
					{
						if ((i & (Piece - 1)) == Piece - 1)
							executionContext.LibraryWork(Piece / 4);

						values.Push(t.RawGetValue(ii + i));
					}

					return executionContext.Return(values.VarArgs(0, count));
				}
			}

			// Before the array and what it holds is made; in characters.
			if (executionContext != null)
				executionContext.CheckBuffer(4 * count + 20 * unshared);

			DynValue[] v = new DynValue[count];

			for (int i = 0; i < count; i++)
			{
				if ((i & (Piece - 1)) == Piece - 1 && executionContext != null)
					executionContext.LibraryWork(Piece / 4);

				v[i] = t.Get(ii + i);
			}

			return DynValue.NewTuple(v);
		}

		/// <summary>
		/// How many of the values need a DynValue of their own: nil, booleans and small integers have a shared one. An array
		/// of LuaValues takes 24 bytes for each value, one of DynValue references 8, and a DynValue 40.
		/// </summary>
		private static int UnsharedValues(ScriptExecutionContext executionContext, Table t, int first, int count)
		{
			int unshared = 0;

			for (int i = 0; i < count; i++)
			{
				if ((i & 4095) == 4095 && executionContext != null)
					executionContext.LibraryWork(1024);

				LuaValue v = t.RawGetValue(first + i);

				if (v.Type != DataType.Nil && v.Type != DataType.Boolean && !(v.Type == DataType.Number && DynValue.IsSharedNumber(v.Number)))
					unshared++;
			}

			return unshared;
		}

		[MoonSharpModuleMethod]
		public static DynValue pack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table t = new Table(executionContext.GetScript());
			DynValue v = DynValue.NewTable(t);

			for (int i = 0; i < args.Count; i++)
				t.SetValue(i + 1, args[i].ToLuaValue());

			t.Set("n", executionContext.Whole(args.Count));

			return v;
		}

		[MoonSharpModuleMethod]
		public static DynValue sort(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "sort", DataType.Table, false);
			DynValue lt = args[1];

			if (lt.Type != DataType.Function && lt.Type != DataType.ClrFunction && lt.IsNotNil())
				args.AsType(1, "sort", DataType.Function, true); // this throws

			// Not at the first exchange: whether sorting a read-only table fails must not depend on its order.
			if (vlist.Table.ReadOnly)
				throw ScriptRuntimeException.ReadOnlyTable();

			new Sorter { Context = executionContext, List = vlist.Table, Comparer = lt }
				.Sort(1, GetTableLength(executionContext, vlist));

			return DynValue.Void;
		}

		/// <summary>
		/// a &lt; b as the operator gives it, for values that are not two floats or two strings.
		/// </summary>
		internal static bool LessThanOther(ScriptExecutionContext context, LuaValue a, LuaValue b)
		{
			// Integers, among themselves or with floats.
			if (Processor.IsNumber(a.Type) && Processor.IsNumber(b.Type))
				return Processor.NumberLess(ref a, ref b);

			LuaValue meta = context.GetLessThanMetamethod(a, b);

			if (meta.Type == DataType.Nil)
				throw ScriptRuntimeException.CompareInvalidType(a.ToDynValue(), b.ToDynValue(), context.Lua55).WithoutLuaPosition();

			if (meta.Type == DataType.Function)
				return context.CallFunction(meta.Function, 2, a, b).ToScalar().CastToBool();

			return context.Call(meta.ToDynValue(), a.ToDynValue(), b.ToDynValue()).CastToBool();
		}

		/// <summary>
		/// Lua 5.2's auxsort (ltablib.c): the same comparisons in the same order, on the table itself, so equal
		/// elements end in the same order and a comparator sees the same calls.
		/// </summary>
		private struct Sorter
		{
			public ScriptExecutionContext Context;
			public Table List;
			public DynValue Comparer;

			// Comparisons are counted for the host's interrupt handler, which can stop a long sort.
			int m_Comparisons;

			// By reference: a number that a list has just written into a LuaValue is slow to copy (the processor has the parts
			// of it on the way to memory). Copies made a sort of 100 numbers 1.29 times as long on IL2CPP. But the values are
			// read with an assignment to a local variable: through a reference each string would cost a write barrier.
			bool LessThan(ref LuaValue a, ref LuaValue b)
			{
				if (++m_Comparisons == 1024)
				{
					m_Comparisons = 0;
					Context.LibraryWork(1024);
				}

				DynValue lt = Comparer;

				if (lt.IsNil())
				{
					if (a.Type == DataType.Number && b.Type == DataType.Number)
						return a.Number < b.Number;
					if (a.Type == DataType.String && b.Type == DataType.String)
					{
						string x = a.String, y = b.String;

						if (x != null && y != null && x.Length >= 1024 && y.Length >= 1024)
							Context.StringWork(Math.Min(x.Length, y.Length));

						return string.CompareOrdinal(x, y) < 0;
					}
					if (a.Type == LuaValue.IntegerType && b.Type == LuaValue.IntegerType)
						return a.Integer < b.Integer;

					return LessThanOther(Context, a, b);
				}
				else if (lt.Type == DataType.Function)
					return Context.CallFunction(lt.Function, 2, a, b).ToScalar().CastToBool();

				return Context.Call(lt, a.ToDynValue(), b.ToDynValue()).CastToBool();
			}

			void Set(int i, ref LuaValue vi, int j, ref LuaValue vj)
			{
				if (vi.Type == DataType.Nil || !List.TrySetArrayValue(i, ref vi))
					List.SetValue(i, vi);

				if (vj.Type == DataType.Nil || !List.TrySetArrayValue(j, ref vj))
					List.SetValue(j, vj);
			}

			public void Sort(int l, int u)
			{
				LuaValue vl = default(LuaValue), vu = vl, vi = vl, vj = vl, pivot = vl;

				while (l < u)
				{
					vl = List.RawGetValue(l);
					vu = List.RawGetValue(u);

					if (LessThan(ref vu, ref vl))
						Set(l, ref vu, u, ref vl);

					if (u - l == 1)
						break;

					int i = (int)(((long)l + u) / 2);
					pivot = List.RawGetValue(i);
					vl = List.RawGetValue(l);

					if (LessThan(ref pivot, ref vl))
						Set(i, ref vl, l, ref pivot);
					else
					{
						vu = List.RawGetValue(u);

						if (LessThan(ref vu, ref pivot))
							Set(i, ref vu, u, ref pivot);
					}

					if (u - l == 2)
						break;

					pivot = List.RawGetValue(i);
					vj = List.RawGetValue(u - 1);
					Set(i, ref vj, u - 1, ref pivot);

					// a[l] <= pivot == a[u - 1] <= a[u]: only l + 1 to u - 2 are left to sort.
					i = l;
					int j = u - 1;

					while (true)
					{
						if (!List.TryGetListValue(++i, ref vi))
							vi = List.RawGetValue(i);

						while (LessThan(ref vi, ref pivot))
						{
							if (i >= u)
								throw new ScriptRuntimeException("invalid order function for sorting");

							if (!List.TryGetListValue(++i, ref vi))
								vi = List.RawGetValue(i);
						}

						if (!List.TryGetListValue(--j, ref vj))
							vj = List.RawGetValue(j);

						while (LessThan(ref pivot, ref vj))
						{
							if (j <= l)
								throw new ScriptRuntimeException("invalid order function for sorting");

							if (!List.TryGetListValue(--j, ref vj))
								vj = List.RawGetValue(j);
						}

						if (j < i)
							break;

						Set(i, ref vj, j, ref vi);
					}

					vi = List.RawGetValue(i);
					vj = List.RawGetValue(u - 1);
					Set(u - 1, ref vi, i, ref vj);

					// The smaller part goes to a recursive call and the loop goes on with the larger one, which
					// keeps the depth under log2(n).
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

		[MoonSharpModuleMethod]
		public static DynValue insert(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "insert", DataType.Table, false);

			// Lua 5.2's tinsert: the argument count, not a nil value, picks the form.
			if (args.Count != 2 && args.Count != 3)
				throw new ScriptRuntimeException("wrong number of arguments to 'insert'");

			int len = GetTableLength(executionContext, vlist);
			Table list = vlist.Table;
			DynValue vpos = args[1];
			DynValue vvalue = args[2];

			if (args.Count == 2)
			{
				vvalue = vpos;
				vpos = executionContext.Whole(len + 1L);
			}
			else
			{
				vpos = args.AsType(1, "insert", DataType.Number, false);
			}

			int pos = Bit32Module.ToInt(vpos.Number);

			// Lua checks the position only when the script gives one: it is below 1 for a __len below 0.
			if (args.Count == 3 && (pos > len + 1 || pos < 1))
				throw new ScriptRuntimeException("bad argument #2 to 'insert' (position out of bounds)");

			LuaValue value = vvalue.ToLuaValue();

			if (pos <= len)
				list.LeaveListFor(ref value);

			for (int i = len; i >= pos; i--)
			{
				list.SetValue(i + 1, list.RawGetValue(i));

				if ((i & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			list.SetValue(pos, value);

			return DynValue.Void;
		}


		[MoonSharpModuleMethod]
		public static DynValue remove(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table list = args.TableAt(0) ?? args.AsType(0, "remove", DataType.Table, false).Table;
			DynValue vpos = args.Count > 1 ? args.AsType(1, "remove", DataType.Number, true) : DynValue.Nil;
			int len = GetTableLength(executionContext, list);

			int pos = vpos.IsNil() ? len : Bit32Module.ToInt(vpos.Number);

			// Lua 5.2's tremove: a position other than #t must be in 1..#t + 1. It returns t[pos], moves
			// the elements after it down and clears the last one (t[0] for an empty table).
			if (pos != len && (pos < 1 || pos > len + 1))
				throw new ScriptRuntimeException("bad argument #1 to 'remove' (position out of bounds)");

			LuaValue removed = list.RawGetValue(pos);
			LuaValue nil = LuaValue.Nil;

			if (pos < len && !list.CanLose(len))
				list.LeaveListFor(ref nil);

			for (; pos < len; pos++)
			{
				list.SetValue(pos, list.RawGetValue(pos + 1));

				if ((pos & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			list.SetValue(pos, nil);
			return removed.Type == DataType.Nil ? DynValue.Nil : executionContext.Result(removed);
		}


		//table.concat (list [, sep [, i [, j]]])
		//Given a list where all elements are strings or numbers, returns the string list[i]..sep..list[i+1] (...) sep..list[j]. 
		//The default value for sep is the empty string, the default for i is 1, and the default for j is #list. If i is greater 
		//than j, returns the empty string. 
		[MoonSharpModuleMethod]
		public static DynValue concat(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// Without a DynValue for the usual arguments: a table, a string and no range.
			Table list = args.TableAt(0) ?? args.AsType(0, "concat", DataType.Table, false).Table;
			string sep = args.GetLuaValue(1).Object as string ?? args.AsType(1, "concat", DataType.String, true).String ?? "";
			DynValue vstart = args.Count > 2 ? args.AsType(2, "concat", DataType.Number, true) : DynValue.Nil;
			DynValue vend = args.Count > 3 ? args.AsType(3, "concat", DataType.Number, true) : DynValue.Nil;
			int start = vstart.IsNil() ? 1 : Bit32Module.ToInt(vstart.Number);
			int end = vend.IsNil() ? GetTableLength(executionContext, list) : Bit32Module.ToInt(vend.Number);

			return Join(executionContext, list, sep, start, end);
		}

		// What table.concat does with its arguments, in both versions of Lua.
		internal static DynValue Join(ScriptExecutionContext executionContext, Table list, string sep, int start, int end)
		{
			if (end < start)
				return executionContext.Result(string.Empty);

			StringBuilder sb = StringLib.LongText.Rent(executionContext.GetScript());
			int longValue = 1024 - sep.Length;
			bool lua55 = executionContext.Lua55;
			LuaValue v = default(LuaValue);

			try
			{
				for (int i = start; i <= end; i++)
				{
					if (!list.TryGetListValue(i, ref v))
						v = list.RawGetValue(i);

					if (v.Type != DataType.Number && v.Type != DataType.String && v.Type != LuaValue.IntegerType)
						throw new ScriptRuntimeException("invalid value ({1}) at index {0} in table for 'concat'", i, v.Type.ToLuaTypeString());

					// A float of a Lua 5.5 script is written as that version writes it.
					string s = v.Type == DataType.String ? (string)v.Object
						: lua55 && v.Type == DataType.Number ? NumberFormatting.ToLua55String(v.Number) : v.CastToString();

					if (s != null && s.Length + sep.Length >= LongText.Long)
						LongText.CheckLength(sb.Length + (long)s.Length + sep.Length);

					if (i != start)
						sb.Append(sep);

					sb.Append(s);

					if (s != null && s.Length > longValue)
					{
						executionContext.StringWork(s.Length + sep.Length);
						executionContext.CheckBuffer(sb.Length);
					}

					// Lets the host's interrupt handler stop a concatenation of millions of values.
					if (((i - start) & 1023) == 1023)
					{
						executionContext.LibraryWork(1024);
						LongText.CheckLength(sb.Length);
						executionContext.CheckBuffer(sb.Length);
					}

					if (i == int.MaxValue)
						break;
				}
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}

			return executionContext.Result(LongText.Release(executionContext.GetScript(), sb));
		}

		//table.maxn (table)
		//Lua 5.1's function, which Lua 5.2's default build (LUA_COMPAT_ALL) keeps: the largest positive numerical
		//index of the table, or zero. It reads the table raw and counts fractional keys too, as Lua does.
		[MoonSharpModuleMethod]
		public static DynValue maxn(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table t = args.AsType(0, "maxn", DataType.Table, false).Table;
			double max = 0;
			int n = 0;
			executionContext.LibraryWork(t.Places >> 3); // the places of keys that are gone have no key

			foreach (DynValue key in t.Keys)
			{
				if (key.Type == DataType.Number && key.Number > max)
					max = key.Number;

				if ((++n & 1023) == 0)
					executionContext.LibraryWork(1024);
			}

			return executionContext.Result(max);
		}

		private static int GetTableLength(ScriptExecutionContext executionContext, Table list)
		{
			return list.MetaTable == null ? list.Length : GetTableLength(executionContext, DynValue.NewTable(list));
		}

		internal static int GetTableLength(ScriptExecutionContext executionContext, DynValue vlist)
		{
			DynValue __len = executionContext.GetMetamethod(vlist, "__len");

			if (__len != null)
			{
				DynValue lenv = executionContext.Call(__len, vlist, vlist);

				double? len = lenv.CastToNumber();

				if (len == null)
					throw new ScriptRuntimeException("object length is not a number");

				return Bit32Module.ToInt(len.Value);
			}
			else
			{
				return (int)vlist.Table.Length;
			}
		}
	}


	/// <summary>
	/// Class exposing table.unpack and table.pack in the global namespace (to work around the most common Lua 5.1 compatibility issue).
	/// </summary>
	[MoonSharpModule]
	public class TableModule_Globals
	{
		[MoonSharpModuleMethod]
		public static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return TableModule.unpack(executionContext, args);
		}

		[MoonSharpModuleMethod]
		public static DynValue pack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return TableModule.pack(executionContext, args);
		}
	}


}
