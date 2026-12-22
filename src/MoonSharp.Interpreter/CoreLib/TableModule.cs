// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing table Lua functions 
	/// </summary>
	[MoonSharpModule(Namespace = "table")]
	public class TableModule
	{
		const int MaxUnpackResults = 1000000;

		// A number as luaL_optint reads it: through a 64-bit integer, keeping the low 32 bits.
		static int ToInt(double d)
		{
			return unchecked((int)(long)d);
		}

		[MoonSharpModuleMethod]
		public static DynValue unpack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table t = args.TableAt(0) ?? args.AsType(0, "unpack", DataType.Table, false).Table;
			DynValue vi = args.AsType(1, "unpack", DataType.Number, true);
			DynValue vj = args.AsType(2, "unpack", DataType.Number, true);

			int ii = vi.IsNil() ? 1 : ToInt(vi.Number);
			int ij = vj.IsNil() ? GetTableLength(executionContext, t) : ToInt(vj.Number);

			if (ii > ij)
				return DynValue.Void;

			// Lua 5.2 fails when the results do not fit on its stack (LUAI_MAXSTACK slots).
			if ((long)ij - ii >= MaxUnpackResults)
				throw new ScriptRuntimeException("too many results to unpack");

			int count = ij - ii + 1;

			if (executionContext != null && executionContext.RunsLibraryFunction)
			{
				if (count == 1)
					return executionContext.Return(t.RawGetValue(ii));

				if (IsSmallerAsValues(t, ii, count))
				{
					// The values as a '...' tuple (ValueStack.VarArgs) over an array of their own.
					ValueStack values = new ValueStack(count, count);

					for (int i = 0; i < count; i++)
						values.Push(t.RawGetValue(ii + i));

					return executionContext.Return(values.VarArgs(0, count));
				}
			}

			DynValue[] v = new DynValue[count];

			for (int i = 0; i < count; i++)
				v[i] = t.Get(ii + i);

			return DynValue.NewTuple(v);
		}

		/// <summary>
		/// Whether an array of LuaValues (24 bytes each) holds the values in less memory than an array of
		/// DynValue references (8) and the DynValues (40): nil, booleans and small integers have a shared one.
		/// </summary>
		private static bool IsSmallerAsValues(Table t, int first, int count)
		{
			if (count > ValueStack.MaxVarArgs)
				return false;

			int unshared = 0;

			for (int i = 0; i < count; i++)
			{
				LuaValue v = t.RawGetValue(first + i);

				if (v.Type != DataType.Nil && v.Type != DataType.Boolean && !(v.Type == DataType.Number && DynValue.IsSharedNumber(v.Number)))
					unshared++;
			}

			return 40L * unshared > 16L * count;
		}

		[MoonSharpModuleMethod]
		public static DynValue pack(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Table t = new Table(executionContext.GetScript());
			DynValue v = DynValue.NewTable(t);

			for (int i = 0; i < args.Count; i++)
				t.Set(i + 1, args[i]);

			t.Set("n", DynValue.NewNumber(args.Count));

			return v;
		}

		[MoonSharpModuleMethod]
		public static DynValue sort(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "sort", DataType.Table, false);
			DynValue lt = args[1];

			if (lt.Type != DataType.Function && lt.Type != DataType.ClrFunction && lt.IsNotNil())
				args.AsType(1, "sort", DataType.Function, true); // this throws

			Table list = vlist.Table;
			int end = GetTableLength(executionContext, list);
			SortComparer comparer = new SortComparer(executionContext, lt);

			// Numbers and strings without a comparator sort as such: 8 bytes each and no metamethod to look up.
			DataType type = lt.IsNil() ? CommonType(executionContext, list, end) : DataType.Nil;

			if (type == DataType.Number)
				Sort(list, end, v => v.Number, LuaValue.FromNumber, comparer.Compare);
			else if (type == DataType.String)
				Sort(list, end, v => v.String, LuaValue.FromString, comparer.Compare);
			else if (lt.Type == DataType.ClrFunction)
				// A C# comparator takes DynValues: one per element, not one per comparison.
				Sort(list, end, v => v.ToDynValue(), v => v.ToLuaValue(), comparer.Compare);
			else
				Sort<LuaValue>(list, end, v => v, v => v, comparer.Compare);

			return vlist;
		}

		/// <summary>
		/// Number or String when all values are of that type and it has no __lt metamethod, otherwise Nil.
		/// </summary>
		private static DataType CommonType(ScriptExecutionContext executionContext, Table list, int end)
		{
			DataType type = list.RawGetValue(1).Type;

			if (type != DataType.Number && type != DataType.String)
				return DataType.Nil;

			Table metatable = executionContext.GetScript().GetTypeMetatable(type);

			if (metatable != null && metatable.RawGetValue("__lt").Type != DataType.Nil)
				return DataType.Nil;

			for (int i = 2; i <= end; i++)
				if (list.RawGetValue(i).Type != type)
					return DataType.Nil;

			return type;
		}

		private static void Sort<T>(Table list, int end, Func<LuaValue, T> read, Func<T, LuaValue> write, Comparison<T> compare)
		{
			List<T> values = new List<T>(Math.Max(0, Math.Min(end, list.Length)));

			for (int i = 1; i <= end; i++)
				values.Add(read(list.RawGetValue(i)));

			try
			{
				values.Sort(compare);
			}
			catch (InvalidOperationException ex)
			{
				// List.Sort wraps what the comparer throws. A script error and an interruption go on as
				// themselves; anything else as it came, rather than leaving the table half sorted.
				if (ex.InnerException is InterpreterException)
					throw ex.InnerException;

				throw;
			}

			for (int i = 0; i < values.Count; i++)
				list.SetValue(i + 1, write(values[i]));
		}

		private sealed class SortComparer
		{
			readonly ScriptExecutionContext m_Context;
			readonly DynValue m_LessThan;
			int m_Comparisons;

			public SortComparer(ScriptExecutionContext context, DynValue lessThan)
			{
				m_Context = context;
				m_LessThan = lessThan;
			}

			// Comparisons are counted for the host's interrupt handler, which can stop a long sort.
			void CountComparison()
			{
				if (++m_Comparisons == 1024)
				{
					m_Comparisons = 0;
					m_Context.LibraryWork(1024);
				}
			}

			public int Compare(double a, double b)
			{
				CountComparison();
				return a.CompareTo(b);
			}

			public int Compare(string a, string b)
			{
				CountComparison();
				return string.CompareOrdinal(a, b);
			}

			public int Compare(DynValue a, DynValue b)
			{
				CountComparison();
				return Call(m_LessThan, a, b);
			}

			public int Compare(LuaValue a, LuaValue b)
			{
				CountComparison();

				if (m_LessThan.Type == DataType.Function)
					return Call(m_LessThan.Function, a, b);

				LuaValue lt = m_Context.GetLessThanMetamethod(a, b);

				if (lt.Type == DataType.Function)
					return Call(lt.Function, a, b);

				if (lt.IsNotNil())
					return Call(lt.ToDynValue(), a.ToDynValue(), b.ToDynValue());

				if (a.Type == DataType.Number && b.Type == DataType.Number)
					return a.Number.CompareTo(b.Number);
				if (a.Type == DataType.String && b.Type == DataType.String)
					return string.CompareOrdinal(a.String, b.String);

				throw ScriptRuntimeException.CompareInvalidType(a.ToDynValue(), b.ToDynValue());
			}

			int Call(Closure lt, LuaValue a, LuaValue b)
			{
				return LuaComparerToClrComparer(
					m_Context.CallFunction(lt, 2, a, b).ToScalar().CastToBool(),
					m_Context.CallFunction(lt, 2, b, a).ToScalar().CastToBool());
			}

			int Call(DynValue lt, DynValue a, DynValue b)
			{
				Script script = m_Context.GetScript();
				return LuaComparerToClrComparer(script.Call(lt, a, b).CastToBool(), script.Call(lt, b, a).CastToBool());
			}
		}

		private static int LuaComparerToClrComparer(bool v1, bool v2)
		{
			if (v1 && !v2)
				return -1;
			if (v2 && !v1)
				return 1;

			if (v1 || v2)
				throw new ScriptRuntimeException("invalid order function for sorting");

			return 0;
		}

		[MoonSharpModuleMethod]
		public static DynValue insert(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "table.insert", DataType.Table, false);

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
				vpos = DynValue.NewNumber(len + 1);
			}

			if (vpos.Type != DataType.Number)
				throw ScriptRuntimeException.BadArgument(1, "table.insert", DataType.Number, vpos.Type, false);

			int pos = ToInt(vpos.Number);

			if (pos > len + 1 || pos < 1)
				throw new ScriptRuntimeException("bad argument #2 to 'insert' (position out of bounds)");

			for (int i = len; i >= pos; i--)
			{
				list.SetValue(i + 1, list.RawGetValue(i));
			}

			list.Set(pos, vvalue);

			return vlist;
		}


		[MoonSharpModuleMethod]
		public static DynValue remove(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "table.remove", DataType.Table, false);
			DynValue vpos = args.AsType(1, "table.remove", DataType.Number, true);

			int len = GetTableLength(executionContext, vlist);
			Table list = vlist.Table;

			int pos = vpos.IsNil() ? len : ToInt(vpos.Number);

			// Lua 5.2's tremove: a position other than #t must be in 1..#t + 1. It returns t[pos], moves
			// the elements after it down and clears the last one (t[0] for an empty table).
			if (pos != len && (pos < 1 || pos > len + 1))
				throw new ScriptRuntimeException("bad argument #1 to 'remove' (position out of bounds)");

			DynValue ret = list.Get(pos);

			for (; pos < len; pos++)
				list.SetValue(pos, list.RawGetValue(pos + 1));

			list.SetValue(pos, LuaValue.Nil);
			return ret;
		}


		//table.concat (list [, sep [, i [, j]]])
		//Given a list where all elements are strings or numbers, returns the string list[i]..sep..list[i+1] (...) sep..list[j]. 
		//The default value for sep is the empty string, the default for i is 1, and the default for j is #list. If i is greater 
		//than j, returns the empty string. 
		[MoonSharpModuleMethod]
		public static DynValue concat(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue vlist = args.AsType(0, "concat", DataType.Table, false);
			DynValue vsep = args.AsType(1, "concat", DataType.String, true);
			DynValue vstart = args.AsType(2, "concat", DataType.Number, true);
			DynValue vend = args.AsType(3, "concat", DataType.Number, true);

			Table list = vlist.Table;
			string sep = vsep.IsNil() ? "" : vsep.String;
			int start = vstart.IsNilOrNan() ? 1 : (int)vstart.Number;
			int end; 

			if (vend.IsNilOrNan())
			{
				end = GetTableLength(executionContext, vlist);
			}
			else 
			{
				end = (int)vend.Number;
			}

			if (end < start)
				return executionContext.Result(string.Empty);

			StringBuilder sb = new StringBuilder();

			for (int i = start; i <= end; i++)
			{
				LuaValue v = list.RawGetValue(i);

				if (v.Type != DataType.Number && v.Type != DataType.String)
					throw new ScriptRuntimeException("invalid value ({1}) at index {0} in table for 'concat'", i, v.Type.ToLuaTypeString());

				string s = v.CastToString();

				if (i != start)
					sb.Append(sep);
				
				sb.Append(s);

				// Lets the host's interrupt handler stop a concatenation of millions of values.
				if (((i - start) & 1023) == 1023)
					executionContext.LibraryWork(1024);

			}

			return executionContext.Result(sb.ToString());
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

		private static int GetTableLength(ScriptExecutionContext executionContext, DynValue vlist)
		{
			DynValue __len = executionContext.GetMetamethod(vlist, "__len");

			if (__len != null)
			{
				DynValue lenv = executionContext.GetScript().Call(__len, vlist);

				double? len = lenv.CastToNumber();

				if (len == null)
					throw new ScriptRuntimeException("object length is not a number");

				return (int)len;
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
