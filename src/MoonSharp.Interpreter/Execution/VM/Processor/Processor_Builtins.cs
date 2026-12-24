using System;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Builtin fast calls (Luau's FASTCALL, PLAN A18). A few library functions, when called with arguments of
	/// exactly the types they expect, run here on the value stack without a call frame, an execution context
	/// or an argument list. Anything else (other types, other argument counts, results of calls as
	/// arguments) takes the ordinary call, so results and error messages stay the library's own. The guard is
	/// the identity of the CallbackFunction: only the instance the library registered carries an id, so a
	/// script that replaces math.floor calls its own function. A fast-called function does not appear in a
	/// traceback (owner-approved, see docs/MIGRATING.md).
	/// </summary>
	sealed partial class Processor
	{
		internal const int BuiltinAbs = 1, BuiltinCeil = 2, BuiltinFloor = 3, BuiltinSqrt = 4, BuiltinSin = 5,
			BuiltinCos = 6, BuiltinExp = 7, BuiltinMax = 8, BuiltinMin = 9, BuiltinLen = 10, BuiltinSub = 11,
			BuiltinByte = 12, BuiltinType = 13, BuiltinSelect = 14, BuiltinInsert = 15,
			BuiltinSetMetatable = 16;

		// next, the iterator of ipairs and that of a loop over a table in Luau: fast only as the call of a generic for (IteratorStep).
		internal const int BuiltinNext = 17, BuiltinNextIndex = 18, BuiltinInOrder = 19;

		/// <summary>
		/// The name of a generic for's call of its iterator, in its Call instruction and in messages. No
		/// expression of a script has it, so it tells this call from every other call of next.
		/// </summary>
		internal const string IteratorCallName = "for..in";

		// pcall and xpcall are not fast calls: the VM gives a Lua function it protects a frame of its own
		// (ProtectedCallOfLuaFunction). They share the guard, the identity of the registered function.
		internal const int BuiltinProtectedCall = 20, BuiltinProtectedCallWithMessageHandler = 21;

		/// <summary>
		/// <see cref="CallbackFunction.MovesValues"/> of library function <paramref name="name"/> of module
		/// <paramref name="module"/>.
		/// </summary>
		internal static bool MovesValues(Type module, string name)
		{
			switch (name)
			{
				case "next":
				case "pairs": // the table it was given and an iterator that every loop shares
				case "ipairs": return module == typeof(TableIteratorsModule);
				case "unpack":
				case "remove": return module == typeof(TableModule);
				case "assert":
				case "select": return module == typeof(BasicModule);
				case "rawget":
				case "rawset":
				case "getmetatable":
				case "setmetatable": return module == typeof(MetaTableModule);
				default: return false;
			}
		}

		/// <summary>
		/// The fast-call id of library function <paramref name="name"/> of module <paramref name="module"/>,
		/// or 0.
		/// </summary>
		internal static int BuiltinId(Type module, string name)
		{
			if (module == typeof(MathModule))
			{
				switch (name)
				{
					case "abs": return BuiltinAbs;
					case "ceil": return BuiltinCeil;
					case "floor": return BuiltinFloor;
					case "sqrt": return BuiltinSqrt;
					case "sin": return BuiltinSin;
					case "cos": return BuiltinCos;
					case "exp": return BuiltinExp;
					case "max": return BuiltinMax;
					case "min": return BuiltinMin;
				}
			}
			else if (module == typeof(StringModule))
			{
				switch (name)
				{
					case "len": return BuiltinLen;
					case "sub": return BuiltinSub;
					case "byte": return BuiltinByte;
				}
			}
			else if (module == typeof(BasicModule))
			{
				switch (name)
				{
					case "type": return BuiltinType;
					case "select": return BuiltinSelect;
				}
			}
			else if (module == typeof(TableModule) && name == "insert")
			{
				return BuiltinInsert;
			}
			else if (module == typeof(MetaTableModule) && name == "setmetatable")
			{
				return BuiltinSetMetatable;
			}
			else if (module == typeof(TableIteratorsModule) && name == "next")
			{
				return BuiltinNext;
			}
			else if (module == typeof(ErrorHandlingModule))
			{
				switch (name)
				{
					case "pcall": return BuiltinProtectedCall;
					case "xpcall": return BuiltinProtectedCallWithMessageHandler;
				}
			}

			return 0;
		}

		/// <summary>
		/// Runs builtin <paramref name="id"/> on the top <paramref name="argc"/> stack values and replaces them
		/// and the function with its result; false, with the stack unchanged, when the arguments are not the
		/// exact shape the fast path handles.
		/// </summary>
		private bool TryFastCall(int id, int argc)
		{
			// The other fast calls give floats where Lua 5.5 has integers (Processor_Integers.cs).
			if (m_Lua55 && id != BuiltinType && id != BuiltinInsert && id != BuiltinSetMetatable)
				return TryFastCall55(id, argc);

			LuaValue[] st = m_ValueStack.Items;
			int first = m_ValueStack.Count - argc;

			// select('#', ...): the call expanded a trailing call result or '...', so every slot is a value.
			if (id == BuiltinSelect)
			{
				if (argc == 0 || st[first].Type != DataType.String || (string)st[first].Object != "#")
					return false;

				return FastResult(argc, LuaValue.FromNumber(argc - 1));
			}

			for (int k = 0; k < argc; k++)
			{
				DataType t = st[first + k].Type;

				if (t == DataType.Tuple || t == DataType.Void)
					return false;
			}

			switch (id)
			{
				case BuiltinAbs:
				case BuiltinCeil:
				case BuiltinFloor:
				case BuiltinSqrt:
				case BuiltinSin:
				case BuiltinCos:
				case BuiltinExp:
					{
						if (argc != 1 || st[first].Type != DataType.Number)
							return false;

						double d = st[first].Number;

						switch (id)
						{
							case BuiltinAbs: d = Math.Abs(d); break;
							case BuiltinCeil: d = Math.Ceiling(d); break;
							case BuiltinFloor: d = Math.Floor(d); break;
							case BuiltinSqrt: d = Math.Sqrt(d); break;
							case BuiltinSin: d = Math.Sin(d); break;
							case BuiltinCos: d = Math.Cos(d); break;
							default: d = Math.Exp(d); break;
						}

						return FastResult(argc, LuaValue.FromNumber(d));
					}
				case BuiltinMax:
				case BuiltinMin:
					{
						if (argc == 0)
							return false;

						for (int k = 0; k < argc; k++)
							if (st[first + k].Type != DataType.Number)
								return false;

						double acc = st[first].Number;

						for (int k = 1; k < argc; k++)
						{
							// As MathModule.max/min: Lua 5.2's '>' and '<', so a nan after the first value is skipped.
							double v = st[first + k].Number;

							if (id == BuiltinMax ? v > acc : v < acc)
								acc = v;
						}

						return FastResult(argc, LuaValue.FromNumber(acc));
					}
				case BuiltinLen:
					if (argc != 1 || st[first].Type != DataType.String)
						return false;

					return FastResult(argc, LuaValue.FromNumber(((string)st[first].Object).Length));
				case BuiltinSub:
					{
						if (argc < 2 || argc > 3 || st[first].Type != DataType.String || st[first + 1].Type != DataType.Number
							|| (argc == 3 && st[first + 2].Type != DataType.Number))
							return false;

						int i = StringRange.ToIndex(st[first + 1].Number);
						int j = (argc == 3) ? StringRange.ToIndex(st[first + 2].Number) : -1;
						string whole = (string)st[first].Object;
						string s = StringRange.Apply(whole, i, j);

						if (ReferenceEquals(s, whole))
							StringWork(s.Length);
						else
							NewString(s.Length);

						return FastResult(argc, LuaValue.FromString(s));
					}
				case BuiltinByte:
					{
						if (argc < 1 || argc > 3 || st[first].Type != DataType.String
							|| (argc >= 2 && st[first + 1].Type != DataType.Number)
							|| (argc == 3 && st[first + 2].Type != DataType.Number))
							return false;

						// StringRange.Apply's rules, without the substring
						string s = (string)st[first].Object;
						int i = (argc >= 2) ? StringRange.ToIndex(st[first + 1].Number) : 1;
						int j = (argc == 3) ? StringRange.ToIndex(st[first + 2].Number) : i;

						if (i < 0) i += s.Length + 1;
						if (j < 0) j += s.Length + 1;
						if (i < 1) i = 1;
						if (j > s.Length) j = s.Length;

						// one character gives one value; any other count goes the ordinary way
						if (i != j)
							return false;

						return FastResult(argc, LuaValue.FromNumber(StringModule.Unicode2Ascii(s[i - 1])));
					}
				case BuiltinType:
					if (argc != 1)
						return false;

					return FastResult(argc, LuaValue.FromString(st[first].Type.ToLuaTypeString()));
				case BuiltinInsert:
					{
						// table.insert(t, v): v goes after the border; the library returns nothing.
						if (argc != 2 || st[first].Type != DataType.Table || st[first + 1].Type == DataType.Nil)
							return false;

						Table t = (Table)st[first].Object;

						if (t.MetaTable != null)
							return false;

						t.SetValue(t.Length + 1, st[first + 1]);
						return FastResult(argc, LuaValue.Void);
					}
				case BuiltinSetMetatable:
					{
						if (argc != 2 || st[first].Type != DataType.Table || st[first + 1].Type != DataType.Table)
							return false;

						Table t = (Table)st[first].Object;

						// Its errors are the library's.
						LuaValue protection;

						if (t.ReadOnly || (t.MetaTable != null && RawGetMetamethod(t.MetaTable, "__metatable", 0, out protection)))
							return false;

						t.MetaTable = (Table)st[first + 1].Object;
						return FastResult(argc, st[first]);
					}
				default:
					return false;
			}
		}

		/// <summary>
		/// One step of a generic for over next (<c>pairs</c>), over the iterator of <c>ipairs</c> or over Luau's,
		/// where the loop calls it: with more than two variables, or under a debugger. The key and the value are left
		/// as the results of the call (RESULTS_TRAP), so a step allocates nothing. NOT_FUSED, with nothing changed, for
		/// what the library reports: not a table, or a key that is not in it.
		/// </summary>
		private int IteratorStep(int id, int argc, int instructionPtr)
		{
			if (argc != 2)
				return NOT_FUSED;

			// stack: f, s, var, the function, s, var
			LuaValue[] st = m_ValueStack.Items;
			int first = m_ValueStack.Count - argc;

			if (st[first].Type != DataType.Table)
				return NOT_FUSED;

			Table table = (Table)st[first].Object;
			LuaValue key = default(LuaValue), value = default(LuaValue);

			if (id == BuiltinNext)
			{
				int steps;

				if (!table.Next(st[first + 1], ref key, ref value, out steps))
					return NOT_FUSED;

				if (steps >= 64)
					LibraryWork(steps);

				if (m_Lua55)
					Table.ToIntegerKey(ref key);
			}
			else if (id == BuiltinInOrder)
			{
				// The loop's own slot of the iterator holds where the walk stands: three below the copy that is called.
				// Code from a damaged binary chunk can call it from anywhere.
				if (first < 4 || st[first - 4].Object != st[first - 1].Object || !StepInOrder(st, first - 4, ref key, ref value))
					return NOT_FUSED;
			}
			else
			{
				if (st[first + 1].Type != DataType.Number)
					return NOT_FUSED;

				int index = (int)st[first + 1].Number + 1;

				// From the second value on the index is 2 or more, and the plain cast is exact. Below that it can be
				// a number of the script's own (f(t, 0/0), "for i, v in f, t, 2^31"), which each processor casts its way.
				if (index <= 1)
					index = Interop.Converters.NumericConversions.TruncateToInt32(st[first + 1].Number) + 1;

				value = table.RawGetValue(index);
				key = value.Type == DataType.Nil ? LuaValue.Nil : LuaValue.FromNumber(index);
			}

			if (key.Type == DataType.Nil)
			{
				FastResult(argc, LuaValue.Nil);
				return instructionPtr;
			}

			st[first] = key;
			st[first + 1] = value;
			m_FirstResult = first;
			m_ResultsFunction = first - 1;
			m_ResultsAddress = instructionPtr;
			return RESULTS_TRAP;
		}

		/// <summary>
		/// A step of Luau's loop over a table, whose iterator, table and key are at <paramref name="state"/>; false
		/// when the key of the last step is gone.
		/// </summary>
		private bool StepInOrder(LuaValue[] items, int state, ref LuaValue key, ref LuaValue value)
		{
			int steps;
			int sequence = (int)items[state].Number;

			if (!((Table)items[state + 1].Object).NextInOrder(items[state + 2], ref sequence, ref key, ref value, out steps))
				return false;

			// Once the keys 1, 2, ... are done the rest is next's, which needs no number.
			if (sequence == ~0)
				items[state].Set(CoreLib.TableIteratorsModule.Next.ToLuaValue());
			else
				items[state].Number = sequence;

			if (steps >= 64)
				LibraryWork(steps);

			if (m_Lua55)
				Table.ToIntegerKey(ref key);

			return true;
		}

		/// <summary>
		/// select(n, ...) with a number or '#' and the '...' of the running function, the top two values: the result is a
		/// part of '...', where it is. False with nothing changed for any other function, and for what the library
		/// reports or gives no value for.
		/// </summary>
		private bool SelectVarArgs()
		{
			if (((CallbackFunction)m_ValueStack.Peek(2).Object).BuiltinId != BuiltinSelect)
				return false;

			ref LuaValue selector = ref m_ValueStack.Peek(1);
			double packed = m_ValueStack.Peek().Number;
			int count = ValueStack.VarArgsCount(packed);

			if (selector.Type == DataType.String && (string)selector.Object == "#")
				return FastResult(2, m_Lua55 ? LuaValue.FromInteger(count) : LuaValue.FromNumber(count));

			int n;

			if (selector.Type == DataType.Number && !m_Lua55)
				n = Interop.Converters.NumericConversions.TruncateToInt32(selector.Number);
			else if (selector.Type == LuaValue.IntegerType && selector.Integer >= -count && selector.Integer <= count)
				n = (int)selector.Integer; // a float is for the library of Lua 5.5, which wants a whole one
			else
				return false;

			if (n < 0)
				n += count + 1;

			if (n < 1 || n > count)
				return false;

			int first = ValueStack.VarArgsStart(packed) + n - 1;
			return FastResult(2, n == count ? m_ValueStack[first] : m_ValueStack.VarArgs(first, count - n + 1));
		}

		private bool FastResult(int argc, LuaValue result)
		{
			m_ValueStack.RemoveLast(argc);
			m_ValueStack.Peek().Set(result);
			return true;
		}
	}
}
