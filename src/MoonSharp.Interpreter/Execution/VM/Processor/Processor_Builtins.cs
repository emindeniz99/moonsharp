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
			BuiltinCos = 6, BuiltinExp = 7, BuiltinMax = 8, BuiltinMin = 9, BuiltinSelect = 10;

		// These do the same in every version of the language; the ones before them have integers in Lua 5.5.
		internal const int BuiltinType = 11, BuiltinInsert = 12, BuiltinSetMetatable = 13;

		// next, the iterator of ipairs and that of a loop over a table in Luau: fast only as the call of a generic for (IteratorStep).
		internal const int BuiltinNext = 40, BuiltinNextIndex = 41, BuiltinInOrder = 42;

		// RegisterLibrary does these, for stack code the first three. The last one is an iterator of gmatch (RegisterForEach).
		internal const int BuiltinLen = 14, BuiltinSub = 15, BuiltinByte = 16, BuiltinFind = 17, BuiltinMatch = 18, BuiltinToNumber = 19,
			BuiltinToString = 20, BuiltinChar = 21, BuiltinUpper = 22, BuiltinLower = 23, BuiltinFormat = 24, BuiltinGMatch = 43;

		// pcall and xpcall are not fast calls: the VM gives a Lua function it protects a frame of its own
		// (ProtectedCallOfLuaFunction). They share the guard, the identity of the registered function.
		internal const int BuiltinProtectedCall = 46, BuiltinProtectedCallWithMessageHandler = 47;

		// pairs and ipairs of a table without a metatable, where a call names the registers for their results (RegisterLoopStart).
		internal const int BuiltinPairs = 44, BuiltinIndexPairs = 45;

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
			// The name first: every start asks for each function of the library, and typeof is a search on IL2CPP.
			switch (name)
			{
				case "abs": return module == typeof(MathModule) ? BuiltinAbs : 0;
				case "ceil": return module == typeof(MathModule) ? BuiltinCeil : 0;
				case "floor": return module == typeof(MathModule) ? BuiltinFloor : 0;
				case "sqrt": return module == typeof(MathModule) ? BuiltinSqrt : 0;
				case "sin": return module == typeof(MathModule) ? BuiltinSin : 0;
				case "cos": return module == typeof(MathModule) ? BuiltinCos : 0;
				case "exp": return module == typeof(MathModule) ? BuiltinExp : 0;
				case "max": return module == typeof(MathModule) ? BuiltinMax : 0;
				case "min": return module == typeof(MathModule) ? BuiltinMin : 0;
				case "len": return module == typeof(StringModule) ? BuiltinLen : 0;
				case "sub": return module == typeof(StringModule) ? BuiltinSub : 0;
				case "byte": return module == typeof(StringModule) ? BuiltinByte : 0;
				case "find": return module == typeof(StringModule) ? BuiltinFind : 0;
				case "match": return module == typeof(StringModule) ? BuiltinMatch : 0;
				case "char": return module == typeof(StringModule) ? BuiltinChar : 0;
				case "upper": return module == typeof(StringModule) ? BuiltinUpper : 0;
				case "lower": return module == typeof(StringModule) ? BuiltinLower : 0;
				case "format": return module == typeof(StringModule) ? BuiltinFormat : 0;
				case "tostring": return module == typeof(BasicModule) ? BuiltinToString : 0;
				case "type": return module == typeof(BasicModule) ? BuiltinType : 0;
				case "select": return module == typeof(BasicModule) ? BuiltinSelect : 0;
				case "tonumber": return module == typeof(BasicModule) ? BuiltinToNumber : 0;
				case "insert": return module == typeof(TableModule) ? BuiltinInsert : 0;
				case "setmetatable": return module == typeof(MetaTableModule) ? BuiltinSetMetatable : 0;
				case "next": return module == typeof(TableIteratorsModule) ? BuiltinNext : 0;
				case "pairs": return module == typeof(TableIteratorsModule) ? BuiltinPairs : 0;
				case "ipairs": return module == typeof(TableIteratorsModule) ? BuiltinIndexPairs : 0;
				case "pcall": return module == typeof(ErrorHandlingModule) ? BuiltinProtectedCall : 0;
				case "xpcall": return module == typeof(ErrorHandlingModule) ? BuiltinProtectedCallWithMessageHandler : 0;
				default: return 0;
			}
		}

		/// <summary>
		/// Runs builtin <paramref name="id"/> on the top <paramref name="argc"/> stack values and replaces them
		/// and the function with its result; false, with the stack unchanged, when the arguments are not the
		/// exact shape the fast path handles.
		/// </summary>
		private bool TryFastCall(int id, int argc)
		{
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
				case BuiltinSub:
				case BuiltinByte:
				case BuiltinToString:
				case BuiltinChar:
				case BuiltinUpper:
				case BuiltinLower:
				case BuiltinFormat:
					if (!RegisterLibrary(id, first, argc, first - 1, -1))
						return false;

					m_ValueStack.RemoveLast(argc);
					return true;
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

				if (!table.Next(st[first + 1], ref key, ref value, out steps, ref NextPosition))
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
				if (id != BuiltinNextIndex || st[first + 1].Type != DataType.Number)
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

			st[first].Set(ref key);
			st[first + 1].Set(ref value);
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

			if (!((Table)items[state + 1].Object).NextInOrder(items[state + 2], ref sequence, ref key, ref value, out steps, ref NextPosition))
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
