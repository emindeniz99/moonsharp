using System;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.CoreLib.StringLib;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The number model of Lua 5.3 and later: what the instruction loop does when an operand is an integer, and
	// the instructions that only a Lua 5.5 script has. A Lua 5.2 script holds no integer, so its instructions
	// find floats, as before, and never come here.
	sealed partial class Processor
	{
		const string BitwiseOperation = "perform bitwise operation on";

		// Whether the script runs Lua 5.5 (Script.Lua55).
		readonly bool m_Lua55;

		/// <summary>
		/// Pushes a value from C# for this script (<see cref="DynValue.ToLuaValue(Script)"/>), a tuple too.
		/// </summary>
		private void PushFromHost(DynValue value)
		{
			m_ValueStack.Push(value);

			if (value.NeedsEntering)
				Enter(value, ref m_ValueStack.Peek());
		}

		private void Enter(DynValue value, ref LuaValue result)
		{
			result = value.Type == DataType.Tuple ? Enter(value).ToLuaValue() : value.ToLuaValue(m_Script);
		}

		/// <summary>
		/// The result of a C# function that <see cref="DynValue.NeedsEntering"/>, before the script gets it. Integers in a tuple
		/// go to the value stack as several results do (<see cref="ReserveResults"/>), which makes no garbage; the tuple is
		/// the host's, and stays.
		/// </summary>
		private void EnterResult(ref DynValue returned, ref LuaValue result, ref bool inContext)
		{
			if (returned.Type != DataType.Tuple)
			{
				result = returned.ToLuaValue(m_Script);
				inContext = true;
				return;
			}

			if (returned.Tuple.Length >= 64)
				LibraryWork(returned.Tuple.Length >> 2);

			if (!EnterItems(returned.Tuple))
				return;

			DynValue[] tuple = returned.Tuple;

			foreach (DynValue v in tuple)
			{
				if (v.Type == DataType.Tuple || v.Type == DataType.Void)
				{
					returned = Enter(returned);
					result = returned.ToLuaValue();
					return;
				}
			}

			int first;
			LuaValue[] items = ReserveResults(tuple.Length, out first);

			for (int k = 0; k < tuple.Length; k++)
				items[first + k].Set(tuple[k].ToLuaValue(m_Script));

			result = CallResult;
			CallResult.SetNil();
			inContext = true;
		}

		// Enters the tables. Whether there is an integer that this script does not get as it is.
		private bool EnterItems(DynValue[] tuple)
		{
			bool integers = false;

			for (int k = 0; k < tuple.Length; k++)
			{
				DynValue v = tuple[k];

				if (!v.NeedsEntering)
					continue;

				if (v.Type == DataType.Table)
					v.Table.EnterScript(m_Script);
				else
					integers |= v.Type == DataType.Tuple ? EnterItems(v.Tuple) : !m_Lua55;
			}

			return integers;
		}

		private DynValue Enter(DynValue value)
		{
			if (value.IsInteger)
				return m_Lua55 ? value : DynValue.FromNumber(value.Number);

			if (value.Type == DataType.Table)
				value.Table.EnterScript(m_Script);

			if (value.Type != DataType.Tuple || !EnterItems(value.Tuple))
				return value;

			var items = (DynValue[])value.Tuple.Clone();

			for (int k = 0; k < items.Length; k++)
				items[k] = Enter(items[k]);

			return DynValue.NewTuple(items);
		}

		internal bool Lua55
		{
			get { return m_Lua55; }
		}

		void LengthToInteger()
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			top.SetInteger((long)top.Number);
		}

		// The constant of a fused instruction (InstructionFusion.NoInteger, OtherConst).
		private LuaValue FusedConstant(int flags, int at)
		{
			if ((flags & InstructionFusion.NoInteger) != 0)
				return m_RunningChunk.Constants[at];

			return (flags & InstructionFusion.OtherConst) != 0 ? LuaValue.FromInteger(at) : LuaValue.FromNumber(at);
		}

		// The same when it is an integer.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private bool IntegerConstant(int flags, int at, out long value)
		{
			if ((flags & InstructionFusion.NoInteger) == 0)
			{
				value = at;
				return (flags & InstructionFusion.OtherConst) != 0;
			}

			ref LuaValue constant = ref m_RunningChunk.Constants[at];
			value = constant.Integer;
			return constant.Type == LuaValue.IntegerType;
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		internal static bool IsNumber(DataType type)
		{
			return (type | (DataType)16) == LuaValue.IntegerType;
		}

		internal static double ToFloat(ref LuaValue v)
		{
			return v.Type == LuaValue.IntegerType ? (double)v.Integer : v.Number;
		}

		/// <summary>
		/// The result of an arithmetic operator on two numbers of which at least one may be an integer. False
		/// for an integer division or modulo by zero.
		/// </summary>
		static bool NumberArithmetic(OpCode op, ref LuaValue l, ref LuaValue r, ref LuaValue result)
		{
			if (l.Type == LuaValue.IntegerType && r.Type == LuaValue.IntegerType)
			{
				long a = l.Integer, b = r.Integer;

				switch (op)
				{
					case OpCode.Add: result.SetInteger(unchecked(a + b)); return true;
					case OpCode.Sub: result.SetInteger(unchecked(a - b)); return true;
					case OpCode.Mul: result.SetInteger(unchecked(a * b)); return true;
					case OpCode.Mod:
					case OpCode.Mod55:
						if (b == 0) return false;
						result.SetInteger(LuaInteger.Modulo(a, b));
						return true;
					case OpCode.IDiv:
						if (b == 0) return false;
						result.SetInteger(LuaInteger.FloorDivide(a, b));
						return true;
				}
			}

			double x = ToFloat(ref l), y = ToFloat(ref r);

			switch (op)
			{
				case OpCode.Add: x += y; break;
				case OpCode.Sub: x -= y; break;
				case OpCode.Mul: x *= y; break;
				case OpCode.Div: x /= y; break;
				case OpCode.Mod: x = Modulo(x, y); break;
				case OpCode.Mod55: x = LuaInteger.Modulo(x, y); break;
				case OpCode.IDiv: x = Math.Floor(x / y); break;
				default: x = Math.Pow(x, y); break;
			}

			result.SetNumber(x);
			return true;
		}

		internal static bool NumberLess(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type == LuaValue.IntegerType)
				return r.Type == LuaValue.IntegerType ? l.Integer < r.Integer : LuaInteger.Less(l.Integer, r.Number);

			return r.Type == LuaValue.IntegerType ? LuaInteger.Less(l.Number, r.Integer) : l.Number < r.Number;
		}

		internal static bool NumberLessEq(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type == LuaValue.IntegerType)
				return r.Type == LuaValue.IntegerType ? l.Integer <= r.Integer : LuaInteger.LessEq(l.Integer, r.Number);

			return r.Type == LuaValue.IntegerType ? LuaInteger.LessEq(l.Number, r.Integer) : l.Number <= r.Number;
		}

		/// <summary>
		/// A fused comparison or arithmetic instruction of a Lua 5.5 chunk whose operands are not two integers
		/// and not two floats: the address of the next instruction, or -1 with nothing changed when an operand
		/// is no number or the operation fails, which the instructions it replaces then report.
		/// </summary>
		private int FusedNumberOp(ref CodeInstruction i, int basePointer)
		{
			if (i.FusedOpCode == OpCode.JEqI)
			{
				int equal = FusedEquals(ref i, basePointer);
				return equal < 0 ? -1 : equal != 0 ? i.Next : i.Target;
			}

			ValueStack stack = m_ValueStack;
			LuaValue[] items = stack.Items;
			int top = stack.Count;
			int flags = i.NumVal3;

			// One operand at most is a constant; then it is a number.
			bool leftConst = (flags & InstructionFusion.LeftConst) != 0, rightConst = (flags & InstructionFusion.RightConst) != 0;
			int leftAt = ((flags & InstructionFusion.LeftLocal) != 0 ? basePointer : top) + i.NumVal;
			int rightAt = ((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2;

			if ((!leftConst && !IsNumber(items[leftAt].Type)) || (!rightConst && !IsNumber(items[rightAt].Type)))
				return -1;

			LuaValue l = leftConst ? FusedConstant(flags, i.NumVal) : items[leftAt];
			LuaValue r = rightConst ? FusedConstant(flags, i.NumVal2) : items[rightAt];

			top -= flags >> InstructionFusion.PopShift;
			OpCode op;

			switch (i.FusedOpCode)
			{
				case OpCode.JLtI: stack.Count = top; return NumberLess(ref l, ref r) ? i.Next : i.Target;
				case OpCode.JLeI: stack.Count = top; return NumberLessEq(ref l, ref r) ? i.Next : i.Target;
				case OpCode.AddI: op = OpCode.Add; break;
				case OpCode.SubI: op = OpCode.Sub; break;
				case OpCode.MulI: op = OpCode.Mul; break;
				case OpCode.DivI: op = OpCode.Div; break;
				case OpCode.ModI: op = OpCode.Mod55; break;
				default: return -1;
			}

			LuaValue result = default(LuaValue);

			if (!NumberArithmetic(op, ref l, ref r, ref result))
				return -1;

			stack.Count = top;

			if (i.Target >= 0)
				items[basePointer + i.Target].Set(ref result);
			else
				stack.PushSlot().Set(ref result);

			return i.Next;
		}

		static string ArithmeticEvent55(OpCode op)
		{
			switch (op)
			{
				case OpCode.Mod55: return "__mod";
				case OpCode.IDiv: return "__idiv";
				case OpCode.BAnd: return "__band";
				case OpCode.BOr: return "__bor";
				case OpCode.BXor: return "__bxor";
				case OpCode.Shl: return "__shl";
				case OpCode.Shr: return "__shr";
				default: return ArithmeticEvent(op);
			}
		}

		// A string that reads as a numeral becomes that number, an integer where the numeral is one.
		void StringToNumber(ref LuaValue v)
		{
			if (v.Type == DataType.String)
			{
				LuaValue n;
				StringWork(ref v);

				if (LuaInteger.TryParseNumber((string)v.Object, out n))
					v = n;
			}
		}

		internal static bool ToInteger(ref LuaValue v, out long i)
		{
			if (v.Type == LuaValue.IntegerType)
			{
				i = v.Integer;
				return true;
			}

			i = 0;
			return v.Type == DataType.Number && LuaInteger.TryFromDouble(v.Number, out i);
		}

		/// <summary>
		/// The result of an arithmetic or bitwise operator of Lua 5.5 on two numbers. Returns the text of the error when
		/// there is none.
		/// </summary>
		internal static string NumberOperator55(OpCode op, ref LuaValue l, ref LuaValue r, ref LuaValue result)
		{
			if (op < OpCode.BAnd || op > OpCode.Shr)
				return NumberArithmetic(op, ref l, ref r, ref result) ? null
					: op == OpCode.IDiv ? "attempt to divide by zero" : "attempt to perform 'n%0'";

			long a, b;

			if (!ToInteger(ref l, out a) || !ToInteger(ref r, out b))
				return "number has no integer representation";

			switch (op)
			{
				case OpCode.BAnd: a &= b; break;
				case OpCode.BOr: a |= b; break;
				case OpCode.BXor: a ^= b; break;
				case OpCode.Shl: a = LuaInteger.ShiftLeft(a, b); break;
				default: a = LuaInteger.ShiftRight(a, b); break;
			}

			result.SetInteger(a);
			return null;
		}

		/// <summary>
		/// A binary arithmetic or bitwise operator on the two values on top of the stack where the short path
		/// of <see cref="ExecArithmetic"/> does not apply: integers, the strings of a Lua 5.5 script and the
		/// operators that only Lua 5.5 has.
		/// </summary>
		private int ExecArithmetic55(OpCode op, int instructionPtr)
		{
			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;

			// Two integers, in place, for the operators and operands that need no second look.
			if (items[top - 2].Type == LuaValue.IntegerType && items[top - 1].Type == LuaValue.IntegerType)
			{
				ref LuaValue left = ref items[top - 2];
				long a = left.Integer, b = items[top - 1].Integer;
				bool done = true;

				switch (op)
				{
					case OpCode.Add: left.SetInteger(unchecked(a + b)); break;
					case OpCode.Sub: left.SetInteger(unchecked(a - b)); break;
					case OpCode.Mul: left.SetInteger(unchecked(a * b)); break;
					case OpCode.Div: left.SetNumber((double)a / (double)b); break;
					case OpCode.BAnd: left.SetInteger(a & b); break;
					case OpCode.BOr: left.SetInteger(a | b); break;
					case OpCode.BXor: left.SetInteger(a ^ b); break;
					case OpCode.Mod55:
					case OpCode.IDiv:
						// Of two numbers that are not negative, C#'s quotient and remainder are Lua's.
						if (a >= 0 && b > 0)
							left.SetInteger(op == OpCode.IDiv ? a / b : a % b);
						else
							done = false;
						break;
					default:
						done = false;
						break;
				}

				if (done)
				{
					m_ValueStack.Count = top - 1;
					return instructionPtr;
				}
			}

			LuaValue ls = items[top - 2].ToScalar();
			LuaValue rs = items[top - 1].ToScalar();
			bool bitwise = op >= OpCode.BAnd && op <= OpCode.Shr;
			LuaValue ln = ls, rn = rs;

			if (!bitwise)
			{
				StringToNumber(ref ln);
				StringToNumber(ref rn);
			}

			if (IsNumber(ln.Type) && IsNumber(rn.Type))
			{
				LuaValue result = default(LuaValue);
				string error = NumberOperator55(op, ref ln, ref rn, ref result);

				if (error != null)
					return Raise(new ScriptRuntimeException(error));

				items[top - 1].SetNil();
				items[top - 2].Set(result);
				m_ValueStack.Count = top - 1;
				return instructionPtr;
			}

			m_ValueStack.RemoveLast(2);
			int ip = Internal_InvokeBinaryMetaMethod(ls, rs, ArithmeticEvent55(op), op <= OpCode.Power ? ArithmeticBit(op) : 0, instructionPtr);
			if (ip != -1) return ip;

			// The arithmetic metamethods of strings report a string that is no numeral.
			if (!bitwise && (ls.Type == DataType.String || rs.Type == DataType.String))
				return Raise(new ScriptRuntimeException("attempt to {0} a '{1}' with a '{2}'", ArithmeticEvent55(op).Substring(2), ls.Type.ToLuaTypeString(), rs.Type.ToLuaTypeString()));

			// Lua blames the first operand that is no number; for a bitwise operator, a string before others.
			bool leftWrong = !IsNumber(ln.Type);
			LuaValue wrong = leftWrong ? ls : rs;

			if (bitwise && !leftWrong && rs.Type != DataType.String && ls.Type == DataType.String)
			{
				wrong = ls;
				leftWrong = true;
			}

			return Raise(NamedTypeError(bitwise ? BitwiseOperation : ArithmeticOperation, wrong.Type, instructionPtr - 1, leftWrong ? 1 : 0)
				?? new ScriptRuntimeException("attempt to {0} a {1} value", bitwise ? BitwiseOperation : ArithmeticOperation, wrong.Type.ToLuaTypeString()));
		}

		/// <summary>
		/// Unary minus and bitwise not where the short path of <see cref="ExecNeg"/> does not apply.
		/// </summary>
		private int ExecUnary55(OpCode op, int instructionPtr)
		{
			ref LuaValue top = ref m_ValueStack.Peek();

			if (op == OpCode.Neg && top.Type == LuaValue.IntegerType)
			{
				top.Integer = unchecked(-top.Integer);
				return instructionPtr;
			}

			LuaValue v = m_ValueStack.Pop().ToScalar();
			LuaValue n = v;
			long i;

			if (op == OpCode.Neg)
			{
				StringToNumber(ref n);

				if (IsNumber(n.Type))
				{
					if (n.Type == LuaValue.IntegerType)
						n.SetInteger(unchecked(-n.Integer));
					else
						n.SetNumber(-n.Number);

					m_ValueStack.Push(n);
					return instructionPtr;
				}
			}
			else if (IsNumber(n.Type))
			{
				if (!ToInteger(ref n, out i))
					return Raise(new ScriptRuntimeException("number has no integer representation"));

				m_ValueStack.PushSlot().SetInteger(~i);
				return instructionPtr;
			}

			int ip = Internal_InvokeUnaryMetaMethod(v, op == OpCode.Neg ? "__unm" : "__bnot", op == OpCode.Neg ? MetaUnm : 0, instructionPtr);
			if (ip != -1) return ip;

			// As the binary operators: the metamethod of strings reports a string that is no numeral.
			if (op == OpCode.Neg && v.Type == DataType.String)
				return Raise(new ScriptRuntimeException("attempt to unm a 'string' with a 'string'"));

			string what = op == OpCode.Neg ? ArithmeticOperation : BitwiseOperation;
			return Raise(NamedTypeError(what, v.Type, instructionPtr - 1, 0)
				?? new ScriptRuntimeException("attempt to {0} a {1} value", what, v.Type.ToLuaTypeString()));
		}

		// The limit of a for loop over integers (forlimit in lvm.c). True when the loop does not run.
		static bool ForLimit(long init, ref LuaValue limit, long step, out long result)
		{
			if (limit.Type == LuaValue.IntegerType)
			{
				result = limit.Integer;
			}
			else
			{
				double f = limit.Number;
				double rounded = step < 0 ? Math.Ceiling(f) : Math.Floor(f);

				if (!LuaInteger.TryFromDouble(rounded, out result))
				{
					// Not a number: no loop. Lua 5.5.1 as released runs to the end of the integers; Lua's
					// repository has this since.
					if (double.IsNaN(f))
						return true;

					// Beyond every integer: the loop runs to the end of the integers or not at all.
					if (f > 0)
					{
						if (step < 0) return true;
						result = long.MaxValue;
					}
					else
					{
						if (step > 0) return true;
						result = long.MinValue;
					}
				}
			}

			return step > 0 ? init > result : init < result;
		}

		static ScriptRuntimeException ForError(string what, ref LuaValue value)
		{
			return new ScriptRuntimeException("bad 'for' {0} (number expected, got {1})", what, value.Type.ToLuaTypeString());
		}

		/// <summary>
		/// Starts a numeric for of Lua 5.5 (forprep in lvm.c). The stack holds the initial value, the limit and
		/// the step, as written; it leaves what <see cref="ExecForLoop55"/> works on: for a loop over
		/// integers the number of iterations left, the step and the counter; else the limit, the step and
		/// the counter as floats. Jumps to NumVal when the loop does not run.
		/// </summary>
		private int ExecForPrep(ref CodeInstruction i, int instructionPtr)
		{
			return ForPrep(m_ValueStack.Count - 3, instructionPtr, i.NumVal);
		}

		/// <summary>
		/// <see cref="ExecForPrep"/> for the three values from <paramref name="at"/> on: returns <paramref name="runs"/>, or
		/// <paramref name="skips"/> when the loop does not run.
		/// </summary>
		private int ForPrep(int at, int runs, int skips)
		{
			LuaValue[] items = m_ValueStack.Items;

			LuaValue init = items[at].ToScalar();
			LuaValue limit = items[at + 1].ToScalar();
			LuaValue step = items[at + 2].ToScalar();
			bool run;

			if (init.Type == LuaValue.IntegerType && step.Type == LuaValue.IntegerType)
			{
				long start = init.Integer, by = step.Integer, to;

				if (by == 0)
					return Raise(new ScriptRuntimeException("'for' step is zero"));

				StringToNumber(ref limit);

				if (!IsNumber(limit.Type))
					return Raise(ForError("limit", ref limit));

				run = !ForLimit(start, ref limit, by, out to);

				if (run)
					limit.SetInteger(unchecked((long)ForCount(start, to, by)));
			}
			else
			{
				StringToNumber(ref limit);
				StringToNumber(ref step);
				StringToNumber(ref init);

				if (!IsNumber(limit.Type)) return Raise(ForError("limit", ref limit));
				if (!IsNumber(step.Type)) return Raise(ForError("step", ref step));
				if (!IsNumber(init.Type)) return Raise(ForError("initial value", ref init));

				double to = ToFloat(ref limit), by = ToFloat(ref step), start = ToFloat(ref init);

				if (by == 0)
					return Raise(new ScriptRuntimeException("'for' step is zero"));

				// With a limit, a start or a step that is not a number the loop does not run (Lua 5.5.1 as
				// released ran it once).
				run = by > 0 ? start <= to : by < 0 && to <= start;
				limit.SetNumber(to);
				step.SetNumber(by);
				init.SetNumber(start);
			}

			items[at].Set(limit);
			items[at + 1].Set(step);
			items[at + 2].Set(init);
			return run ? runs : skips;
		}

		/// <summary>
		/// <see cref="ForPrep"/> for three integers: whether the loop runs, as 1 or 0. -1 with nothing changed for anything else.
		/// A method of its own, because .NET and Mono clear the three values of the other one at each entry.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		private static int ForIntegers(ref LuaValue init, ref LuaValue limit, ref LuaValue step)
		{
			if (init.Type != LuaValue.IntegerType || limit.Type != LuaValue.IntegerType || step.Type != LuaValue.IntegerType || step.Integer == 0)
				return -1;

			long start = init.Integer, to = limit.Integer, by = step.Integer;

			if (by > 0 ? start > to : start < to)
				return 0;

			init.Integer = unchecked((long)ForCount(start, to, by));
			limit.Integer = by;
			step.Integer = start;
			return 1;
		}

		// How often a loop that runs goes on after its first iteration.
		static ulong ForCount(long start, long to, long by)
		{
			ulong count = by > 0 ? unchecked((ulong)to - (ulong)start) : unchecked((ulong)start - (ulong)to);

			// -by of the smallest integer does not fit.
			return by == 1 ? count : count / (by > 0 ? (ulong)by : unchecked((ulong)(-(by + 1)) + 1UL));
		}

		/// <summary>
		/// Ends an iteration of a numeric for of Lua 5.5 over floats, as the ForLoop instruction does for Lua 5.2.
		/// The loop over integers is in the instruction loop.
		/// </summary>
		private int ExecForLoop55(ref CodeInstruction i, int instructionPtr, int basePointer)
		{
			LuaValue[] items = m_ValueStack.Items;
			int from = i.NumVal2;

			if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= basePointer + from)
				CloseUpvalues(basePointer + from);

			for (int k = from; k <= i.NumVal3; k++)
				items[basePointer + k].SetUndeclared();

			int top = m_ValueStack.Count;
			ref LuaValue counter = ref items[top - 1];
			double step = items[top - 2].Number;
			double value = counter.Number + step;

			if (step > 0 ? value <= items[top - 3].Number : items[top - 3].Number <= value)
			{
				counter.Number = value;
				items[basePointer + i.Slot].SetNumber(value);
				return i.NumVal;
			}

			return instructionPtr;
		}

		/// <summary>
		/// <see cref="TryFastCall"/> for a Lua 5.5 script: the same library functions, with integers where that
		/// version has them: the ones before <see cref="BuiltinType"/>. False, with the stack unchanged, for
		/// anything else; the library then does it.
		/// </summary>
		private bool TryFastCall55(int id, int argc)
		{
			LuaValue[] st = m_ValueStack.Items;
			int first = m_ValueStack.Count - argc;
			long n;

			if (id == BuiltinSelect)
			{
				if (argc == 0 || st[first].Type != DataType.String || (string)st[first].Object != "#")
					return false;

				return FastResult(argc, LuaValue.FromInteger(argc - 1));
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
					{
						if (argc != 1)
							return false;

						if (st[first].Type == LuaValue.IntegerType)
						{
							n = st[first].Integer;
							return FastResult(argc, LuaValue.FromInteger(id == BuiltinAbs && n < 0 ? unchecked(-n) : n));
						}

						if (st[first].Type != DataType.Number)
							return false;

						double d = st[first].Number;

						if (id == BuiltinAbs)
							return FastResult(argc, LuaValue.FromNumber(Math.Abs(d)));

						d = id == BuiltinCeil ? Math.Ceiling(d) : Math.Floor(d);

						// A whole number now, or an infinity or a nan, which fail both comparisons: an integer
						// when a long holds it, as LuaInteger.TryFromDouble says.
						if (d >= -9223372036854775808.0 && d < 9223372036854775808.0)
							return FastResult(argc, LuaValue.FromInteger((long)d));

						return FastResult(argc, LuaValue.FromNumber(d));
					}
				case BuiltinSqrt:
				case BuiltinSin:
				case BuiltinCos:
				case BuiltinExp:
					{
						if (argc != 1 || !IsNumber(st[first].Type))
							return false;

						double d = ToFloat(ref st[first]);

						switch (id)
						{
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
							if (!IsNumber(st[first + k].Type))
								return false;

						int best = first;

						for (int k = first + 1; k < first + argc; k++)
						{
							if (id == BuiltinMax ? NumberLess(ref st[best], ref st[k]) : NumberLess(ref st[k], ref st[best]))
								best = k;
						}

						return FastResult(argc, st[best]);
					}
				case BuiltinLen:
					if (argc != 1 || st[first].Type != DataType.String)
						return false;

					return FastResult(argc, LuaValue.FromInteger(((string)st[first].Object).Length));
				case BuiltinSub:
					{
						if (argc < 2 || argc > 3 || st[first].Type != DataType.String || st[first + 1].Type != LuaValue.IntegerType
							|| (argc == 3 && st[first + 2].Type != LuaValue.IntegerType))
							return false;

						// Positions far outside any string (math.mininteger) go the ordinary way, which
						// does not narrow them.
						if (FarPosition(st[first + 1].Integer) || (argc == 3 && FarPosition(st[first + 2].Integer)))
							return false;

						int i = StringRange.ToIndex(st[first + 1].Integer);
						int j = (argc == 3) ? StringRange.ToIndex(st[first + 2].Integer) : -1;
						string s = StringRange.Apply((string)st[first].Object, i, j);
						NewString(s.Length);
						return FastResult(argc, LuaValue.FromString(s));
					}
				case BuiltinByte:
					{
						if (argc < 1 || argc > 2 || st[first].Type != DataType.String
							|| (argc == 2 && st[first + 1].Type != LuaValue.IntegerType))
							return false;

						// One character, as StringRange.Apply places it; a range goes the ordinary way.
						string s = (string)st[first].Object;
						int i = (argc == 2) ? StringRange.ToIndex(st[first + 1].Integer) : 1;

						if (i < 0) i += s.Length + 1;

						if (i < 1 || i > s.Length)
							return false;

						return FastResult(argc, LuaValue.FromInteger(s[i - 1]));
					}
				default:
					return false;
			}
		}

		static bool FarPosition(long position)
		{
			return position < -(int.MaxValue / 2) || position > int.MaxValue / 2;
		}
	}
}
