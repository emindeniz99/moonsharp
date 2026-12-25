﻿using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		// What an instruction returns instead of the next address: the function it called yields, or the
		// instruction raised m_RaisedError.
		const int YIELD_SPECIAL_TRAP = -99;
		const int ERROR_TRAP = -100;
		const int RESULTS_TRAP = -101; // several results of a C# function are on the value stack: UseResults
		const int OPERATOR_TRAP = -102; // a metamethod was called, the loop goes on at m_AfterOperator
		const int NOT_FUSED = int.MinValue;
		const int NO_CALL = -1;

		// The error an instruction raised, on its way from there to Processing_LoopValue. It is thrown only
		// when no pcall of that loop catches it: an exception costs .NET about 10 µs.
		InterpreterException m_RaisedError;

		int m_AfterOperator;

		/// <summary>
		/// Calls the metamethod of an operator. It never gives the address after the operator, also when that is where the
		/// loop goes on: a function of another chunk can begin at the same address, and a tail call can have taken the
		/// frame away. So an operator that gives <paramref name="instructionPtr"/> has called nothing.
		/// </summary>
		private int CallMetamethod(int argsCount, int instructionPtr)
		{
			int address = Internal_ExecCall(argsCount, instructionPtr, metamethod: true);

			if (address < 0)
				return address;

			m_AfterOperator = address;
			return OPERATOR_TRAP;
		}

		internal int Raise(InterpreterException error)
		{
			m_RaisedError = error;
			return ERROR_TRAP;
		}

		internal InterpreterException TakeRaisedError()
		{
			InterpreterException error = m_RaisedError;
			m_RaisedError = null;
			return error;
		}

		// Set when the loop must first return the value on top of the stack into the pending C# frame on
		// top of the call stack (see ClrCallWithHandlersReturned).
		bool m_ReturnToPending;

		internal long AutoYieldCounter = 0;

		// Whether this resume of the coroutine ends after AutoYieldCounter instructions, and how many ran.
		bool m_AutoYields;
		long m_AutoYieldExecuted;

		private DynValue Processing_Loop(int instructionPtr)
		{
			return Processing_LoopValue(instructionPtr).ToDynValue();
		}

		// The loop itself, without a try block: Mono keeps every variable of a method that is live in a try
		// block in memory, never in a register. errorPtr is where Processing_LoopValue reads the address of
		// a failure, the one after the failing instruction or YIELD_SPECIAL_TRAP: every instruction that can
		// throw writes it first, and one that pushes a value can (stack overflow).
		private LuaValue ExecuteInstructions(int instructionPtr, ref int errorPtr)
		{
			// This is the main loop of the processor, has a weird control flow and needs to be as fast as possible.
			// This sentence is just a convoluted way to say "don't complain about gotos".

			int basePointer;
			CodeInstruction[] code;
			ValueStack stack = m_ValueStack;
			DebugContext debug = m_Debug;
			CodeInstruction plain = default(CodeInstruction);

			// Instructions that enter or leave a script function, or that end in a trap, come back here.
			frame_changed:

			if (instructionPtr <= YIELD_SPECIAL_TRAP)
				goto trap;

			// The running frame's base pointer, where its locals start.
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			basePointer = frame.BasePointer;

			// The chunk of the running function. Comparing first saves the write of a reference.
			ByteCode chunk = frame.Function.Chunk;

			if (chunk != m_RunningChunk)
				m_RunningChunk = chunk;

			code = chunk.Code;

			// A reference that starts at a local variable may point to one later; the loop sets it before each use.
			ref CodeInstruction i = ref plain;

			while (true)
			{
				// One countdown, shared by every loop of this Script, drives the slow path: the interrupt
				// handler every INTERRUPT_INTERVAL instructions, and on every instruction the debugger while
				// one is attached (attaching sets the countdown to zero, so it stops at the next instruction)
				// and the count of a coroutine that yields by itself.
				if (--debug.Countdown <= 0)
				{
					errorPtr = instructionPtr;

					if (ExecutionCheckpoint(instructionPtr))
						return DynValue.NewForcedYieldReq().ToLuaValue();

					// The debugger sees every instruction that a fused one replaces. One that it has seen does not run its
					// trap as well, also when the debugger rests from here on.
					if (debug.Listened)
					{
						// A copy with the instruction's own opcode, in a local variable: an array for each instruction was
						// a third to two thirds of the time of a debugged script.
						plain = code[instructionPtr];

						// Register code listens for itself, where its statements start (RegisterCheckpoint).
						if (plain.FusedOpCode != OpCode.RegEnter)
							plain.FusedOpCode = plain.OpCode;

						i = ref plain;
						goto dispatch;
					}
				}

				// Not before the calls above: the JIT would write it to the stack for them, for every instruction.
				i = ref code[instructionPtr];

				dispatch:
				++instructionPtr;

				switch (i.FusedOpCode)
				{
					case OpCode.Trap:
						--instructionPtr;
						errorPtr = instructionPtr;
						StackTrap(instructionPtr);
						plain = code[instructionPtr];
						plain.FusedOpCode = plain.OpCode;
						i = ref plain;
						goto dispatch;
					case OpCode.Nop:
					case OpCode.Debug:
					case OpCode.Meta:
						break;
					case OpCode.Pop:
						stack.RemoveLast(i.NumVal);
						break;
					case OpCode.Copy:
					copy:
						errorPtr = instructionPtr;
						stack.Push(stack.Peek(i.NumVal));
						break;
					case OpCode.Swap:
						ExecSwap(ref i);
						break;
					case OpCode.Literal:
					literal:
						errorPtr = instructionPtr;
						stack.PushSlot().Set(m_RunningChunk.Constants[i.Ref]);
						break;
					case OpCode.Add:
					case OpCode.Sub:
					case OpCode.Mul:
					case OpCode.Div:
					case OpCode.Mod:
					case OpCode.Power:
					case OpCode.FloorDiv:
					arithmetic:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecArithmetic(i.OpCode, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Concat:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecConcat(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Neg:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecNeg(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Eq:
					eq:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecEq(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.LessEq:
					less_eq:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecLessEq(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Less:
					less:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecLess(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Len:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecLen(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Call:
					case OpCode.IterCall:
					case OpCode.ThisCall:
						errorPtr = instructionPtr;
						instructionPtr = ExecCall(ref i, i.NumVal, instructionPtr, code);
						goto frame_changed;
					case OpCode.Scalar:
						{
							ref LuaValue top = ref stack.Peek();

							if (top.Type == DataType.Tuple)
								top.Set(top.ToScalar());

							// (f()) is one value even when f returns none: nil.
							if (top.Type == DataType.Void)
								top.SetNil();
						}
						break;
					case OpCode.Not:
						ExecNot(ref i);
						break;
					case OpCode.CNot:
						ExecCNot(ref i);
						break;
					case OpCode.JfOrPop:
					case OpCode.JtOrPop:
						instructionPtr = ExecShortCircuitingOperator(ref i, instructionPtr);
						break;
					case OpCode.JNil:
						{
							LuaValue v = stack.Pop().ToScalar();

							if (v.Type == DataType.Nil || v.Type == DataType.Void)
								instructionPtr = i.NumVal;
						}
						break;
					case OpCode.Jf:
						instructionPtr = JumpBool(ref i, false, instructionPtr);
						break;
					case OpCode.Jump:
						instructionPtr = i.NumVal;
						break;
					case OpCode.MkTuple:
					make_tuple:
						errorPtr = instructionPtr;
						ExecMkTuple(ref i);
						break;
					case OpCode.Clean:
						ClearBlockData(ref i, basePointer);
						break;
					case OpCode.Closure:
						errorPtr = instructionPtr;
						ExecClosure(ref i);
						break;
					case OpCode.FunctionF:
						errorPtr = instructionPtr;
						basePointer = StartFunction(ref i, code[instructionPtr].Ref, ref m_ExecutionStack.Peek());
						instructionPtr = i.Next;
						break;
					case OpCode.RegEnter:
						errorPtr = instructionPtr; // an error has the position of the function
						RegisterStart(chunk.Registers[i.NumVal3]);
						instructionPtr = RegisterLoop(ref errorPtr, false);
						goto register_returned;
					case OpCode.RegResume:
						instructionPtr = RegisterLoop(ref errorPtr, true);
						goto register_returned;
					case OpCode.RegCont:
						m_AutoYieldExecuted--; // or a coroutine that may run one instruction would never go on
						instructionPtr = RegisterLoop(ref errorPtr, false);
					register_returned:
						if (instructionPtr < 0 && instructionPtr > YIELD_SPECIAL_TRAP)
							goto return_to_native_code;
						goto frame_changed;
					case OpCode.BeginFn:
						errorPtr = instructionPtr;
						ExecBeginFn(ref i);
						break;
					case OpCode.ToBool:
						{
							ref LuaValue top = ref stack.Peek();
							top.SetBoolean(top.ToScalar().CastToBool());
						}
						break;
					case OpCode.Args:
						errorPtr = instructionPtr;
						ExecArgs(ref i);
						break;
					case OpCode.Ret:
						errorPtr = instructionPtr;
						instructionPtr = ExecRet(i.NumVal, instructionPtr - 1, ref errorPtr);
						if (instructionPtr < 0 && instructionPtr > YIELD_SPECIAL_TRAP)
							goto return_to_native_code;
						goto frame_changed;
					case OpCode.ToNum:
						errorPtr = instructionPtr;
						ExecToNum(ref i);
						break;
					case OpCode.ToStr:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecToStr(i.NumVal, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.JFor:
						instructionPtr = ExecJFor(ref i, instructionPtr);
						break;
					case OpCode.JLt:
					case OpCode.JLe:
					case OpCode.JEq:
					case OpCode.AddF:
					case OpCode.SubF:
					case OpCode.MulF:
					case OpCode.DivF:
					case OpCode.ModF:
					case OpCode.PowF:
						{
							LuaValue[] items = stack.Items;
							int top = stack.Count;
							int flags = i.NumVal3;
							double l, r;

							if ((flags & InstructionFusion.OtherConst) != 0)
								goto not_numbers;

							if ((flags & InstructionFusion.LeftConst) != 0)
							{
								l = (flags & InstructionFusion.NoInteger) == 0 ? i.NumVal : m_RunningChunk.Constants[i.NumVal].Number;
							}
							else
							{
								ref LuaValue a = ref items[((flags & InstructionFusion.LeftLocal) != 0 ? basePointer : top) + i.NumVal];

								if (a.Type != DataType.Number)
									goto not_numbers;

								l = a.Number;
							}

							if ((flags & InstructionFusion.RightConst) != 0)
							{
								r = (flags & InstructionFusion.NoInteger) == 0 ? i.NumVal2 : m_RunningChunk.Constants[i.NumVal2].Number;
							}
							else
							{
								ref LuaValue b = ref items[((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2];

								if (b.Type != DataType.Number)
									goto not_numbers;

								r = b.Number;
							}

							// The operands on the stack are numbers: their slots hold no object to clear.
							top -= flags >> InstructionFusion.PopShift;

							switch (i.FusedOpCode)
							{
								case OpCode.JLt: stack.Count = top; instructionPtr = l < r ? i.Next : i.Target; continue;
								case OpCode.JLe: stack.Count = top; instructionPtr = l <= r ? i.Next : i.Target; continue;
								case OpCode.JEq: stack.Count = top; instructionPtr = l == r ? i.Next : i.Target; continue;
								case OpCode.AddF: l += r; break;
								case OpCode.SubF: l -= r; break;
								case OpCode.MulF: l *= r; break;
								case OpCode.DivF: l /= r; break;
								case OpCode.ModF: l = Modulo(l, r); break;
								default: l = Power(l, r); break;
							}

							if (i.Target >= 0)
							{
								stack.Count = top;
								items[basePointer + i.Target].SetNumber(l);
							}
							else
							{
								errorPtr = instructionPtr;
								stack.Count = top;
								stack.PushSlot().SetNumber(l);
							}

							instructionPtr = i.Next;
							break;

						not_numbers:

							if (i.FusedOpCode == OpCode.JEq)
							{
								errorPtr = instructionPtr;
								int equal = FusedEquals(ref i, basePointer);

								if (equal >= 0)
								{
									instructionPtr = equal != 0 ? i.Next : i.Target;
									break;
								}
							}
							else if (m_Lua55)
							{
								// A float instruction of a Lua 5.5 chunk was an integer one that met two floats
								// (see there). It met something else: it is the integer one again.
								if (i.FusedOpCode < OpCode.JLtI && i.FusedOpCode != OpCode.ModF)
								{
									i.FusedOpCode += OpCode.JLtI - OpCode.JLt;
									goto case OpCode.JLtI;
								}

								// Numbers that are not two floats: integers (Processor_Integers.cs). An integer that
								// a host gave to a Lua 5.2 script takes the instructions that are not fused.
								errorPtr = instructionPtr;
								int next = FusedNumberOp(ref i, basePointer);

								if (next >= 0)
								{
									instructionPtr = next;
									break;
								}
							}

							goto unfused;
						}

					case OpCode.MoveF:
						{
							ref LuaValue value = ref stack.Items[(i.NumVal3 & InstructionFusion.TableLocal) != 0 ? basePointer + i.NumVal : stack.Count - 1];
							ref LuaValue local = ref stack.Items[basePointer + i.Target];

							if ((i.NumVal3 & InstructionFusion.TableLocal) != 0)
							{
								local.Set(ref value);
							}
							else
							{
								if (value.IsSingle)
									local.Set(ref value);
								else
									local.Set(GetStoreValue(ref i));

								value.StoreObject(null);
								stack.Count--;
							}

							instructionPtr = i.Next;
						}
						break;
					case OpCode.ConstF:
						stack.Items[basePointer + i.Target].Set(ref m_RunningChunk.Constants[i.Ref]);
						instructionPtr = i.Next;
						break;
					case OpCode.JumpF:
						instructionPtr = i.Next;
						break;
					case OpCode.CleanF:
						ClearBlockData(ref i, basePointer);
						instructionPtr = i.Next;
						break;
					case OpCode.TestF:
						{
							bool value;

							if ((i.NumVal3 & InstructionFusion.TableLocal) != 0)
							{
								value = stack.Items[basePointer + i.NumVal].CastToBool();
							}
							else
							{
								value = stack.Peek().ToScalar().CastToBool();
								stack.RemoveLast();
							}

							instructionPtr = value ? i.Next : i.Target;
						}
						break;
					case OpCode.AndOrF:
						{
							ref LuaValue value = ref stack.Items[basePointer + i.NumVal];

							if (value.CastToBool() == (i.NumVal2 != 0))
							{
								errorPtr = instructionPtr;
								stack.Push(value);
								instructionPtr = i.Target;
							}
							else
							{
								instructionPtr = i.Next;
							}
						}
						break;
					case OpCode.GetFieldF:
					case OpCode.GetIndexF:
					case OpCode.SelfF:
						{
							errorPtr = instructionPtr;
							int next;

							if (i.FusedOpCode == OpCode.SelfF)
								next = FusedSelf(ref i, basePointer);
							else if ((i.NumVal3 & InstructionFusion.ToBranch) != 0)
								next = FusedTest(ref i, basePointer);
							else if (i.FusedOpCode == OpCode.GetFieldF)
								next = FusedGetField(ref i, basePointer);
							else
								next = FusedGetElement(ref i, basePointer);

							if (next < 0)
								goto unfused;

							instructionPtr = next;
						}
						break;
					case OpCode.SetFieldF:
					case OpCode.SetIndexF:
						errorPtr = i.Next - 1;

						if (!FusedSet(ref i, basePointer))
							goto unfused;

						instructionPtr = i.Next;
						break;
					case OpCode.SetPopF:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecIndexSet(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;

							stack.RemoveLast(2);
							instructionPtr = i.Next;
						}
						break;
					case OpCode.InitFieldF:
						{
							// Its two loads cannot fail: the value that belongs to another script fails at TblInitN.
							errorPtr = instructionPtr + 2;
							object key = m_RunningChunk.Constants[i.Ref].Object;
							FieldCache cache = InitCache(i.NumVal2, key);

							// The cache is the one of the TblInitN, which code of a dump can reach with another key.
							if (!cache.IsFor(key))
								goto unfused;

							cache.Add((Table)stack.Peek().Object,
								i.NumVal3 == InstructionFusion.ValueConst ? m_RunningChunk.Constants[i.Target] : stack.Items[basePointer + i.Target]);
							instructionPtr = i.Next;
						}
						break;
					case OpCode.StoreManyF:
						if (stack.Peek().Object == stack)
						{
							StoreVarArgs(ref i, instructionPtr - 1, code, basePointer);
							instructionPtr = i.Next;
							break;
						}

						for (int k = 0; k < i.NumVal3; k++)
						{
							ref CodeInstruction store = ref code[instructionPtr - 1 + k];
							stack.Items[basePointer + store.Slot].Set(GetStoreValue(ref store));
						}

						stack.RemoveLast();
						instructionPtr = i.Next;
						break;
					case OpCode.ReturnManyF:
						{
							errorPtr = instructionPtr;
							int next = FusedReturnMany(i.NumVal, -1, ref errorPtr);

							if (next == NOT_FUSED)
								goto unfused;

							instructionPtr = next;
						}
						goto frame_changed;
					case OpCode.ReturnF:
						{
							if (m_ExecutionStack.Peek().Handlers != null)
								goto unfused;

							LuaValue constant = default(LuaValue);

							if (i.NumVal3 == InstructionFusion.ValueConst)
								constant = m_RunningChunk.Constants[i.Ref];

							instructionPtr = ReturnValue(ref (i.NumVal3 == InstructionFusion.ValueConst ? ref constant : ref stack.Items[basePointer + i.NumVal]));

							if (instructionPtr < 0)
								goto return_to_native_code;
						}
						goto frame_changed;
					case OpCode.ForEachF:
						{
							errorPtr = instructionPtr;
							int next = FusedIteratorStep(ref i, basePointer);

							if (next < 0)
								goto unfused;

							instructionPtr = next;
						}
						break;

					// A fused opcode whose operands are not what it handles changed nothing: the opcode it replaces runs.
					unfused:
						switch (i.OpCode)
						{
							case OpCode.Local: goto local;
							case OpCode.Literal: goto literal;
							case OpCode.Eq: goto eq;
							case OpCode.Less: goto less;
							case OpCode.LessEq: goto less_eq;
							case OpCode.Upvalue: goto upvalue;
							case OpCode.Copy: goto copy;
							case OpCode.MkTuple: goto make_tuple;
							case OpCode.Index:
							case OpCode.IndexN: goto index;
							default: goto arithmetic;
						}
					case OpCode.ForLoop:
						{
							// stack: limit, step, counter (numbers, checked by ToNum before the loop)
							LuaValue[] items = stack.Items;
							int from = i.NumVal2;

							// Leave the iteration's block, as Clean does: closures that captured its
							// locals keep this iteration's values.
							if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= basePointer + from)
								CloseUpvalues(basePointer + from);

							for (int k = from; k <= i.NumVal3; k++)
								items[basePointer + k].SetUndeclared();

							int top = stack.Count;
							double step = items[top - 2].Number;
							double counter = items[top - 1].Number + step;
							items[top - 1].Number = counter;

							if (step > 0 ? counter <= items[top - 3].Number : counter >= items[top - 3].Number)
							{
								items[basePointer + i.Slot].SetNumber(counter);
								instructionPtr = i.NumVal;
							}
						}
						break;
					case OpCode.Mod55:
					case OpCode.IDiv:
					case OpCode.BAnd:
					case OpCode.BOr:
					case OpCode.BXor:
					case OpCode.Shl:
					case OpCode.Shr:
					case OpCode.BNot:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = i.OpCode == OpCode.BNot ? ExecUnary55(OpCode.BNot, instructionPtr) : ExecArithmetic55(i.OpCode, instructionPtr);

							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.ForPrep:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecForPrep(ref i, instructionPtr);

							// The loop does not run, or an error went to its handler.
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.StackI:
						{
							LuaValue[] items = stack.Items;
							int top = stack.Count;
							ref LuaValue l = ref items[top - 2];

							if (l.Type != LuaValue.IntegerType || items[top - 1].Type != LuaValue.IntegerType)
							{
								if (i.OpCode == OpCode.Less)
									goto less;

								goto arithmetic;
							}

							// In place, as ExecArithmetic and ExecLess do it: an integer holds no object to clear.
							long r = items[top - 1].Integer;

							if (i.OpCode == OpCode.Add)
								l.Integer = unchecked(l.Integer + r);
							else if (i.OpCode == OpCode.Sub)
								l.Integer = unchecked(l.Integer - r);
							else if (i.OpCode == OpCode.Mul)
								l.Integer = unchecked(l.Integer * r);
							else
							{
								// Not SetBoolean: it clears the object, which as IL2CPP code with the incremental
								// collector is a write barrier, and an integer has none.
								l.Number = l.Integer < r ? 1 : 0;
								l.Type = DataType.Boolean;
							}

							stack.Count = top - 1;
						}
						break;
					case OpCode.ForLoop55:
						{
							// stack: the iterations left, step, counter (integers), or limit, step, counter (floats)
							LuaValue[] items = stack.Items;
							int top = stack.Count;

							if (items[top - 1].Type != LuaValue.IntegerType)
							{
								instructionPtr = ExecForLoop55(ref i, instructionPtr, basePointer);
								break;
							}

							int from = i.NumVal2;

							if (m_OpenUpvalues != null && m_OpenUpvalues.Index >= basePointer + from)
								CloseUpvalues(basePointer + from);

							for (int k = from; k <= i.NumVal3; k++)
								items[basePointer + k].SetUndeclared();

							// The loop counts its iterations down, so the counter never wraps around.
							long left = items[top - 3].Integer;

							if (left != 0)
							{
								long counter = unchecked(items[top - 1].Integer + items[top - 2].Integer);
								items[top - 3].Integer = unchecked(left - 1);
								items[top - 1].Integer = counter;
								items[basePointer + i.Slot].SetInteger(counter);
								instructionPtr = i.NumVal;
							}
						}
						break;
					case OpCode.JLtI:
					case OpCode.JLeI:
					case OpCode.JEqI:
					case OpCode.AddI:
					case OpCode.SubI:
					case OpCode.MulI:
					case OpCode.DivI:
					case OpCode.ModI:
					case OpCode.PowI:
						{
							// A fused comparison or arithmetic instruction of a Lua 5.5 chunk on two numbers: two
							// integers first, then floats, with an integer among them as the float it converts to.
							// Processor_Integers.cs has the rest, by way of the case above.
							LuaValue[] items = stack.Items;
							int top = stack.Count;
							int flags = i.NumVal3;
							long l, r;
							double lf, rf;

							if ((flags & InstructionFusion.LeftConst) != 0)
							{
								// OtherConst: the constant is no float, and what else these instructions have is an integer.
								if ((flags & InstructionFusion.OtherConst) == 0)
									goto floats;

								l = (flags & InstructionFusion.NoInteger) == 0 ? i.NumVal : m_RunningChunk.Constants[i.NumVal].Integer;
							}
							else
							{
								ref LuaValue a = ref items[((flags & InstructionFusion.LeftLocal) != 0 ? basePointer : top) + i.NumVal];

								if (a.Type != LuaValue.IntegerType)
									goto floats;

								l = a.Integer;
							}

							if ((flags & InstructionFusion.RightConst) != 0)
							{
								// OtherConst: the constant is no float, and what else these instructions have is an integer.
								if ((flags & InstructionFusion.OtherConst) == 0)
									goto floats;

								r = (flags & InstructionFusion.NoInteger) == 0 ? i.NumVal2 : m_RunningChunk.Constants[i.NumVal2].Integer;
							}
							else
							{
								ref LuaValue b = ref items[((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2];

								if (b.Type != LuaValue.IntegerType)
									goto floats;

								r = b.Integer;
							}

							top -= flags >> InstructionFusion.PopShift;

							switch (i.FusedOpCode)
							{
								case OpCode.JLtI: stack.Count = top; instructionPtr = l < r ? i.Next : i.Target; continue;
								case OpCode.JLeI: stack.Count = top; instructionPtr = l <= r ? i.Next : i.Target; continue;
								case OpCode.JEqI: stack.Count = top; instructionPtr = l == r ? i.Next : i.Target; continue;
								case OpCode.AddI: l = unchecked(l + r); break;
								case OpCode.SubI: l = unchecked(l - r); break;
								case OpCode.MulI: l = unchecked(l * r); break;
								case OpCode.ModI:
									// The remainder the processor computes is the one of Lua for these.
									if (l < 0 || r <= 0)
										goto other;

									l %= r;
									break;
								case OpCode.DivI:
									// The quotient of two integers is a float.
									if (i.Target >= 0)
									{
										stack.Count = top;
										items[basePointer + i.Target].SetNumber((double)l / (double)r);
									}
									else
									{
										errorPtr = instructionPtr;
										stack.Count = top;
										stack.PushSlot().SetNumber((double)l / (double)r);
									}

									instructionPtr = i.Next;
									continue;
								default:
									// And so is the power.
									lf = l;
									rf = r;
									goto float_result;
							}

							if (i.Target >= 0)
							{
								stack.Count = top;
								items[basePointer + i.Target].SetInteger(l);
							}
							else
							{
								errorPtr = instructionPtr;
								stack.Count = top;
								stack.PushSlot().SetInteger(l);
							}

							instructionPtr = i.Next;
							break;

						floats:
							{
								// One operand at least is no integer. A constant is a number.
								int integer = 0; // 1: the left operand is an integer, 2: the right one

								if ((flags & InstructionFusion.LeftConst) != 0)
								{
									if (IntegerConstant(flags, i.NumVal, out l))
										integer = 1;

									lf = integer != 0 || (flags & InstructionFusion.NoInteger) == 0 ? l : m_RunningChunk.Constants[i.NumVal].Number;
								}
								else
								{
									ref LuaValue a = ref items[((flags & InstructionFusion.LeftLocal) != 0 ? basePointer : top) + i.NumVal];

									if (a.Type == DataType.Number)
										lf = a.Number;
									else if (a.Type == LuaValue.IntegerType)
									{
										lf = a.Integer;
										integer = 1;
									}
									else
										goto no_number;
								}

								if ((flags & InstructionFusion.RightConst) != 0)
								{
									if (IntegerConstant(flags, i.NumVal2, out r))
										integer = 2;

									rf = integer == 2 || (flags & InstructionFusion.NoInteger) == 0 ? r : m_RunningChunk.Constants[i.NumVal2].Number;
								}
								else
								{
									ref LuaValue b = ref items[((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2];

									if (b.Type == DataType.Number)
										rf = b.Number;
									else if (b.Type == LuaValue.IntegerType)
									{
										rf = b.Integer;
										integer = 2;
									}
									else
										goto no_number;
								}

								// An integer and a float compare as the numbers they are. Below 2^53 the float
								// that the integer became is that number.
								if (integer != 0 && i.FusedOpCode <= OpCode.JEqI)
								{
									double converted = integer == 1 ? lf : rf;

									if (!(converted < 9007199254740992.0 && converted > -9007199254740992.0))
										goto other;
								}

								// Where two floats were, two floats come again as a rule: the float instruction
								// takes this place, and gives it back when it meets anything else. It knows no
								// integer constant and not the remainder of Lua 5.5.
								if (integer == 0 && (flags & InstructionFusion.OtherConst) == 0 && i.FusedOpCode != OpCode.ModI)
								{
									i.FusedOpCode -= OpCode.JLtI - OpCode.JLt;
									goto case OpCode.JLt;
								}

								top -= flags >> InstructionFusion.PopShift;
							}

						float_result:
							switch (i.FusedOpCode)
							{
								case OpCode.JLtI: stack.Count = top; instructionPtr = lf < rf ? i.Next : i.Target; continue;
								case OpCode.JLeI: stack.Count = top; instructionPtr = lf <= rf ? i.Next : i.Target; continue;
								case OpCode.JEqI: stack.Count = top; instructionPtr = lf == rf ? i.Next : i.Target; continue;
								case OpCode.AddI: lf += rf; break;
								case OpCode.SubI: lf -= rf; break;
								case OpCode.MulI: lf *= rf; break;
								case OpCode.DivI: lf /= rf; break;
								case OpCode.ModI: lf = LuaInteger.Modulo(lf, rf); break;
								default: lf = Power(lf, rf); break;
							}

							if (i.Target >= 0)
							{
								stack.Count = top;
								items[basePointer + i.Target].SetNumber(lf);
							}
							else
							{
								errorPtr = instructionPtr;
								stack.Count = top;
								stack.PushSlot().SetNumber(lf);
							}

							instructionPtr = i.Next;
							break;

						no_number:
							// What the fused instruction replaces knows strings and metamethods; FusedEquals knows
							// which values are equal without one.
							if (i.FusedOpCode != OpCode.JEqI)
								goto unfused;

						other:
							goto case OpCode.JLt;
						}
					case OpCode.NewTable:
						errorPtr = instructionPtr;
						{
							Table table = new Table((i.NumVal & 1) == 0 || m_Script.MemoryLimit != 0 ? this.m_Script : null);

							if (i.NumVal > 1)
								table.ReserveFields((i.NumVal >> 1) & 4095, (i.NumVal >> 13) & 4095);

							if ((i.NumVal & 1) != 0)
								table.EnterScript(m_Script); // a table without a script: this one may put integers into it

							stack.PushObject(DataType.Table, table);
						}
						break;
					case OpCode.IterPrep:
					case OpCode.IterPrepLuau:
						errorPtr = instructionPtr;
						ExecIterPrep(i.OpCode == OpCode.IterPrepLuau, i.NumVal, m_Lua55 ? code[instructionPtr - 2].NumVal : 0);
						break;
					case OpCode.ToClose:
						errorPtr = instructionPtr;
						ExecToClose(ref i, basePointer);
						break;
					case OpCode.Close:
						errorPtr = instructionPtr;

						if (m_PendingCloseCount > 0)
							ExecClose(i.NumVal, instructionPtr - 1);

						break;
					case OpCode.VarArgTbl:
						errorPtr = instructionPtr;
						ExecVarArgTable(i.NumVal != 0);
						break;
					case OpCode.GlobalDef:
						errorPtr = instructionPtr;
						CheckNewGlobal(ref stack.Peek(), m_RunningChunk.NameOf(ref i));
						stack.RemoveLast();
						break;
					case OpCode.IterUpd:
						ExecIterUpd(ref i);
						break;
					case OpCode.Local:
					local:
						{
							errorPtr = instructionPtr;
							ref LuaValue slot = ref stack.PushSlot();
							ref LuaValue local = ref stack.Items[basePointer + i.Slot];
							slot.Set(ref local);
						}
						break;
					case OpCode.Upvalue:
					upvalue:
						{
							errorPtr = instructionPtr;
							ref LuaValue slot = ref stack.PushSlot();
							ref LuaValue variable = ref m_ExecutionStack.Peek().Upvalues[i.Slot].Slot;
							slot.Set(ref variable);
						}
						break;
					case OpCode.StoreUpv:
						ExecStoreUpv(ref i);
						break;
					case OpCode.StoreLcl:
						{
							ref LuaValue v = ref stack.Peek(i.NumVal);
							ref LuaValue local = ref stack.Items[basePointer + i.Slot];

							if (i.NumVal2 == 0 && v.IsSingle)
								local.Set(ref v);
							else
								local.Set(GetStoreValue(ref i));
						}
						break;
					case OpCode.TblInitN:
						errorPtr = instructionPtr;
						ExecTblInitN(ref i);
						break;
					case OpCode.TblInitI:
						errorPtr = instructionPtr;
						ExecTblInitI(ref i);
						break;
					case OpCode.Index:
					case OpCode.IndexN:
					case OpCode.IndexL:
					index:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecIndex(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.IndexSet:
					case OpCode.IndexSetN:
					case OpCode.IndexSetL:
						{
							errorPtr = instructionPtr;
							int next = instructionPtr;
							instructionPtr = ExecIndexSet(ref i, instructionPtr);

							// It called a metamethod, or raised an error (CallMetamethod).
							if (instructionPtr != next)
								goto frame_changed;
						}
						break;
					case OpCode.Invalid:
						throw new NotImplementedException(string.Format("Invalid opcode : {0}", m_RunningChunk.NameOf(ref i)));
					default:
						throw new NotImplementedException(string.Format("Execution for {0} not implented yet!", i.OpCode));
				}
			}

		trap:

			if (instructionPtr == ERROR_TRAP)
				return default(LuaValue);

			if (instructionPtr == OPERATOR_TRAP)
			{
				instructionPtr = m_AfterOperator;
				goto frame_changed;
			}

			if (instructionPtr == RESULTS_TRAP)
			{
				instructionPtr = UseResults(ref errorPtr);
				goto frame_changed;
			}

			LuaValue yieldRequest = m_ValueStack.Pop().ToScalar();

			// A coroutine can always yield to the script that resumed it, but that script may be unable to wait.
			if (m_CanYield && !(ResumerCannotWait && yieldRequest.ToDynValue().YieldRequest.Awaited != null))
				return yieldRequest;

			ScriptRuntimeException cannotYield = yieldRequest.ToDynValue().YieldRequest.Awaited != null
				? (m_CanYield ? ScriptRuntimeException.CannotWaitResumed() : ScriptRuntimeException.CannotWait(this.State == CoroutineState.Main))
				: this.State == CoroutineState.Main
				? ScriptRuntimeException.CannotYieldMain() : ScriptRuntimeException.CannotYield();

			// Lua raises it in coroutine.yield, a C function, without a position.
			cannotYield.DoNotDecorateMessage = m_Script.Options.UseLuaErrorLocations;
			errorPtr = YIELD_SPECIAL_TRAP;
			Raise(cannotYield);
			return default(LuaValue);

		return_to_native_code:
			return m_ValueStack.Pop();
		}

		// Runs the code at instructionPtr and handles its errors. It returns the result as a VM value, so a
		// typed call from C# reads it without a DynValue (Processor_HostCall.cs).
		private LuaValue Processing_LoopValue(int instructionPtr)
		{
			InterpreterException ex;

			repeat_execution:

			try
			{
				// A pending C# frame on top (after a resume, or after an error handler of the call it
				// waited for) takes the value on top of the stack as its result first.
				if (m_ReturnToPending)
				{
					m_ReturnToPending = false;
					EnterTopChunk(); // for the position of an error: the loop has not begun

					if (m_AwaitRequest == null)
					{
						ReturnToPendingFrames();
					}
					else
					{
						// The coroutine waited for C# work (Coroutine_ResumeValue): its result is the result of
						// the call that waited, and its exception an error of that call, raised in this try block.
						DynValue awaited = TakeAwaited();

						// coroutine.resume of a coroutine that waits once more
						if (awaited.Type == DataType.YieldRequest)
							return awaited.ToLuaValue();

						PushFromHost(awaited);

						if (PendingFrameOnTop())
							ReturnToPendingFrames();
					}
				}

				int address = instructionPtr;

				// An error before the first instruction of a function has the position of the function.
				if (address >= ByteCode.RegisterReturns)
					instructionPtr = address + 1;

				if (m_Debug.LibraryWork >= INTERRUPT_INTERVAL)
				{
					EnterTopChunk(); // the same
					LibraryWork(0);
				}

				if (address < 0)
					return m_ValueStack.Pop();

				Closure called = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().Function : null;

				if (called != null)
					EnterChunk(called);
				else
					EnterTopChunk();

				ByteCode chunk = m_RunningChunk;

				// Register code: straight into register code, without the instruction loop around it. Nearly every call from C# is
				// one of a function that has run before. The function of the frame says whether it has register code, nothing
				// of its stack code is read; a function of another script has none here (RegisterCodeOf).
				RegisterProto start = called != null && address == called.EntryPointByteCodeLocation ? RegisterCodeOf(called) : null;

				if (start != null)
				{
					RegisterStart(start);
					address = RegisterLoop(ref instructionPtr, false);
				}
				else if (address == ByteCode.RegisterResume && chunk.Registers.Length != 0)
				{
					address = RegisterLoop(ref instructionPtr, true);
				}

				if (address < 0 && address > YIELD_SPECIAL_TRAP)
				{
					// Without a copy in between: every call from C# ends here.
					if (m_RaisedError == null && m_Debug.StoppedAt < 0)
						return m_ValueStack.Pop();

					m_ValueStack.Pop();
				}
				else
				{
					LuaValue result = ExecuteInstructions(address, ref instructionPtr);

					if (m_RaisedError == null && m_Debug.StoppedAt < 0)
						return result;
				}

				// A C# function that caught the stop came last, or asks to wait.
				if (m_Debug.StoppedAt >= 0)
				{
					m_RaisedError = null;
					throw Stop(m_Debug.StoppedAt);
				}

				ex = TakeRaisedError();
			}
			catch (InterpreterException thrown)
			{
				ex = thrown;
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			// This il2cpp raises an exception anew where a filter says no, and its stack trace begins there, without the C#
			// method that threw. A captured trace outlasts the filters of the callers. Here a filter runs no earlier than this block.
			catch (Exception thrown)
			{
				bool captured = thrown.Data.Contains(InterpreterException.ScriptStackKey); // by an inner loop
				ShowClrException(thrown, instructionPtr);

				if (!captured)
					ExceptionDispatchInfo.Capture(thrown).Throw();

				throw;
			}
#else
			catch (Exception thrown) when (ShowClrException(thrown, instructionPtr))
			{
				throw; // not reached: the filter only looks
			}
#endif

			bool isNew = ex.CallStack == null; // not from a nested loop, which has shown it to the debugger
			FillDebugData(ex, instructionPtr);

			// Script error handlers (pcall, xpcall) see runtime errors and compile errors raised while
			// running (require of a broken module), as in Lua; an interrupt passes them by.
			if (ex is ScriptRuntimeException || ex is SyntaxErrorException)
			{
				AttachedDebugger attached = m_Debug.ActiveDebugger;

				if (attached != null && isNew && ex is ScriptRuntimeException
					&& m_RunningChunk.IsAddress(ex.Address)
					&& attached.Debugger.SignalRuntimeException((ScriptRuntimeException)ex))
				{
					BreakInDebugger(attached, ex.Address);
				}

				if (!RunMessageHandlers(ex, GetCurrentSourceRef(ex.Address)))
					KeepStack(ex, ex.Address);

				while (m_ExecutionStack.Count > 0)
				{
					if (m_PendingCloseCount > 0)
						ex = CloseForError(ex);

					// Each frame takes its function and arguments with it (a pending C# frame has none
					// left), so the value stack ends where the handling frame's result goes.
					CallStackItem csi = PopToBasePointer();
					m_ValueStack.RemoveLast(csi.ArgCount + 1);

					if (csi.ErrorHandler != null)
					{
						instructionPtr = csi.ReturnAddress;
						EnterTopChunk();
						m_Kept = default(KeptStack);

						// A handler of a memory error runs on a reserve (BeginRecovery), which goes back to the length before it.
						if (m_Script.MemoryLimit != 0 && !m_Debug.Recovering)
							ShrinkStacksAfterError();

						var cbargs = new DynValue[] { m_Script.ChargeErrorValue(ex.ErrorValue) };

						var context = new ScriptExecutionContext(this, csi.ErrorHandler, GetCurrentSourceRef(instructionPtr));
						DynValue handled = csi.ErrorHandler.Invoke(context, cbargs);

						// A handler that asks to wait or to yield, or whose tail call fails: an error of its own, for the next handler.
						ScriptRuntimeException refused = FinishRequest(context, ref handled);

						if (refused != null)
						{
							ex = refused;
							FillDebugData(ex, instructionPtr);
							KeepStack(ex, ex.Address);
							continue;
						}

						PushFromHost(handled);

						// The handled frame returned into a pending C# frame: that frame returns next,
						// inside the try block, so its own handlers see errors of its continuation.
						m_ReturnToPending = csi.Handlers.ReturnsToPending;

						goto repeat_execution;
					}
					else if ((csi.Flags & CallStackItemFlags.EntryPoint) != 0)
					{
						break;
					}
				}

				if (ex.ErrorObject != null)
					DescribeErrorObject(ex);
			}
			else
			{
				KeepStack(ex, ex.Address);
			}

			// The code above runs after the catch block, not inside it. A throw inside it starts a nested
			// dispatch while the frames it would unwind are still on the stack; through N nested loops (C#
			// callbacks that call back into Lua) CoreCLR then spends O(N^2) unwinding, minutes for a few
			// thousand levels. Capture the stack trace once, at the innermost loop: capturing it again at every
			// level copies a trace that grows with the depth, which is O(N^2) as well.
			ex.Rethrow();

			if (ex.DispatchInfo == null)
				ex.DispatchInfo = ExceptionDispatchInfo.Capture(ex);

			m_Debug.LibraryWork += 1000; // an exception again, see FillDebugData
			ex.DispatchInfo.Throw();
			return default(LuaValue);
		}

		// Message handlers (xpcall) of the frames this error unwinds: down to the frame that
		// handles it or to this loop's entry point, not past them. True when there is a frame that handles it.
		private bool RunMessageHandlers(InterpreterException ex, SourceRef location)
		{
			for (int i = 0; i < m_ExecutionStack.Count; i++)
			{
				// Copies, not a ref: the message handler runs script code, which can move the frames.
				CallStackItemHandlers handlers = m_ExecutionStack.Peek(i).Handlers;
				CallStackItemFlags flags = m_ExecutionStack.Peek(i).Flags;

				if (handlers != null && handlers.ErrorHandlerBeforeUnwind != null)
					ex.SetErrorValue(PerformMessageDecorationBeforeUnwind(handlers.ErrorHandlerBeforeUnwind, ex.ErrorValue, location, ex.Kind == ScriptErrorKind.Memory));

				if (handlers != null && handlers.ErrorHandler != null)
					return true;

				if ((flags & CallStackItemFlags.EntryPoint) != 0)
					break;
			}

			return false;
		}

		// Instructions between two calls of ScriptOptions.InterruptHandler (QuickJS polls as often).
		const int INTERRUPT_INTERVAL = 10000;

		/// <summary>
		/// The slow path of the instruction loop, before the instruction at <paramref name="instructionPtr"/> runs.
		/// True when the coroutine yields here because it ran <see cref="AutoYieldCounter"/> instructions.
		/// </summary>
		private bool ExecutionCheckpoint(int instructionPtr)
		{
			DebugContext debug = m_Debug;
			debug.Rearm(1);

			if (debug.StoppedAt >= 0)
				throw Stop(debug.StoppedAt);

			if (debug.AfterTrap)
			{
				debug.AfterTrap = false;

				if (debug.Executed < debug.NextInterruptCheck && !debug.TrapsStale && debug.AutoYielding == 0 && debug.Watcher == null)
				{
					debug.Listened = false;
					debug.Rearm((int)(debug.NextInterruptCheck - debug.Executed));
					return false;
				}
			}

			if (debug.LibraryWork >= INTERRUPT_INTERVAL)
				LibraryWork(0);

			// The objects that calls of register code have left: a script that never returns to C# lets go of them here.
			if (m_RegisterTop > m_ValueStack.Count)
				ClearRegisters();

			bool interval = debug.Executed >= debug.NextInterruptCheck;

			if (interval)
			{
				debug.NextInterruptCheck = debug.Executed + INTERRUPT_INTERVAL;

				if (m_RegisterTop != 0)
				{
					ForgetDeadLocals(LET_GO_LEVELS);

					if (instructionPtr == ByteCode.RegisterContinue)
						ForgetDeadTemporaries();
				}

				AskToStop(debug.Executed, debug);
			}
			else if (debug.AskSoon)
			{
				AskToStop(LastCount(debug), debug);
			}

			if (debug.Profiler != null && debug.Executed >= debug.Profiler.Due)
				debug.Profiler.Look(this, debug.Executed);

			if (debug.TrapsStale)
				ApplyTraps();

			AttachedDebugger attached = debug.ActiveDebugger;
			debug.Listened = false;

			// One that rests asks here whether a breakpoint or a pause has come; one that looks, now and then, whether
			// the last breakpoint has gone.
			if (attached != null && (interval || !attached.Watching))
				LookOrRest(attached);

			if (attached != null && attached.Watching)
			{
				// Register code comes with the address after its RegCont, which is no statement (RegisterCheckpoint).
				if (instructionPtr != ByteCode.RegisterContinue)
				{
					debug.Listened = true;
					ListenDebugger(attached, instructionPtr, instructionPtr);
				}
			}

			// Breakpoints that were set during a stop.
			if (debug.TrapsStale)
				ApplyTraps();

			// Also after a stop whose answer was to run, with no breakpoint left.
			if ((attached == null || !attached.Watching) && debug.AutoYielding == 0)
			{
				debug.Rearm((int)(debug.NextInterruptCheck - debug.Executed));
				debug.ArmProfiler();
			}

			if (m_AutoYields && m_CanYield && ++m_AutoYieldExecuted > AutoYieldCounter)
			{
				m_SavedInstructionPtr = instructionPtr;
				return true;
			}

			return false;
		}

		static bool s_CallHadMore, s_LoadHadMore;

		// While the first script of a process runs, .NET and Mono compile the loop and the parser: 0.1 to 0.2 s that are not the
		// script's. So the first call of a process that comes to its time limit gets it once more, and so does the first load.
		private bool IsOver(ref long deadline, ref bool hadMore)
		{
			if (deadline == 0 || Stopwatch.GetTimestamp() < deadline)
				return false;

			if (hadMore)
				return true;

			hadMore = true;
			deadline = DeadlineFromNow(m_Debug.TimeLimitMs);
			return false;
		}

		// The time limit first: a handler that the host set for something else does not end it.
		private bool MustStop(long executed)
		{
			if (IsOver(ref m_Debug.Deadline, ref s_CallHadMore))
				return true;

			Func<long, bool> handler = m_Script.Options.InterruptHandler;

			return handler != null && handler(executed);
		}

		/// <summary>
		/// The exception for a stop of the interrupt handler or the time limit. A stop holds until the host's outermost call returns: a C#
		/// function in between can catch the exception, then the next instruction, library step or call throws it again.
		/// </summary>
		private ScriptInterruptedException Stop(long executed)
		{
			// Outside of any call (a load by the host) nothing goes on after it.
			if (m_Debug.EntryDepth > 0)
			{
				m_Debug.StoppedAt = executed;
				m_Debug.LibraryWork = INTERRUPT_INTERVAL;
				m_Debug.Rearm(0);
			}

			return new ScriptInterruptedException(executed);
		}

		private void AskToStop(long executed, DebugContext debug)
		{
			debug.AskSoon = false;

			if (MustStop(executed))
				throw Stop(executed);
		}

		// Milliseconds after which C# functions have taken so long that the interrupt handler is asked, and the most calls
		// between two looks at the clock: Environment.TickCount takes 8 ns on .NET, a call of a C# function 60 to 200.
		const int LONG_CALLS = 10, MAX_CALLS_PER_CLOCK = 4;

		/// <summary>
		/// The time that a script spends in C# functions is not in its instructions: ten calls of a function that takes 100 ms
		/// are 50 of them. So after each such call, or after every fourth while they are fast, the clock says whether the
		/// interrupt handler has to be asked before its next turn. It gets the count of its last turn again, so that a
		/// budget of instructions stops a script at the same instruction on every machine.
		/// </summary>
		private void LookAtClock()
		{
			DebugContext debug = m_Debug;

			if (m_Script.Options.InterruptHandler == null && debug.Deadline == 0)
			{
				debug.CallsUntilClock = 100;
				return;
			}

			int now = Environment.TickCount;
			bool isLong = unchecked(now - debug.Clock) >= LONG_CALLS;
			debug.Clock = now;
			debug.CallsPerClock = isLong ? 1 : Math.Min(2 * debug.CallsPerClock, MAX_CALLS_PER_CLOCK);
			debug.CallsUntilClock = debug.CallsPerClock;

			// Before the next instruction, where the handler can call Lua.
			if (isLong)
			{
				debug.AskSoon = true;
				debug.Rearm(1);
			}
		}

		/// <summary>
		/// For a C# function that another C# function called, as a comparer that table.sort gets. The next instruction can be
		/// 100,000 comparisons away, and nothing holds the stack here: the handler is asked at once.
		/// </summary>
		internal void CountClrCall()
		{
			if (--m_Debug.CallsUntilClock > 0)
				return;

			LookAtClock();

			if (m_Debug.AskSoon)
				LibraryWork(0);
		}

		/// <summary>
		/// The count that the interrupt handler got at its last turn, 1 before the first.
		/// </summary>
		private static long LastCount(DebugContext debug)
		{
			return debug.NextInterruptCheck - INTERRUPT_INTERVAL;
		}

		/// <summary>
		/// Called by library loops that can run long inside one instruction (string.gsub over a long
		/// subject, table.sort, table.concat, string.rep) with the steps they did: every INTERRUPT_INTERVAL
		/// steps the interrupt handler runs, as between instructions, so a time limit or a cancellation
		/// stops them too. The steps do not add to the instruction count the handler gets, which stays
		/// deterministic.
		/// </summary>
		internal void LibraryWork(int units)
		{
			DebugContext debug = m_Debug;

			bool isDue = (debug.LibraryWork += units) >= INTERRUPT_INTERVAL;

			if (!isDue && !debug.AskSoon)
				return;

			if (debug.StoppedAt >= 0)
			{
				// The C# __close functions of what a stopped script leaves run to their end.
				if (m_Script.Stopping != null)
					return;

				throw Stop(debug.StoppedAt);
			}

			if (isDue)
				debug.LibraryWork = 0;

			LuaValue[] items = m_ValueStack.Items;
			AskToStop(isDue ? debug.Executed + debug.Armed - debug.Countdown : LastCount(debug), debug);

			// The handler can call Lua, and the stack moves when it grows. The instruction that runs may hold the array
			// or a ref into it.
			if (m_ValueStack.Items != items)
				m_ValueStack.MoveBack(items);
		}

		internal void AddLibraryWork(int units)
		{
			m_Debug.LibraryWork += units;
		}

		/// <summary>
		/// Counts <paramref name="steps"/> steps of a memory measurement as instructions, so that an instruction limit
		/// stops a script that causes one after the other. The interrupt handler waits for the next look at it: it can
		/// call Lua, and register code measures in the middle of an instruction.
		/// </summary>
		internal void CountMeasurement(int steps)
		{
			m_Debug.Executed += steps;

			if ((m_Debug.LibraryWork += steps) >= INTERRUPT_INTERVAL)
				m_Debug.Rearm(1);
		}

		/// <summary>
		/// Stops the script when its time is over, without the interrupt handler, which can call Lua.
		/// </summary>
		internal void CheckTime()
		{
			if (m_Debug.EntryDepth > 0 && IsOver(ref m_Debug.Deadline, ref s_CallHadMore))
				throw Stop(LastCount(m_Debug));
		}

		/// <summary>
		/// Reports an operation that goes over a string once: a step for 16 characters. Without it a script
		/// could copy a string of a million characters 10,000 times, seconds of work, between two looks at the
		/// interrupt handler.
		/// </summary>
		internal void StringWork(int length)
		{
			if (length < 1024)
				return;

			// Longer than a CLR string can be ('..' of two long strings): not an OutOfMemoryException.
			if (length > CoreLib.StringModule.MaxStringLength)
				throw new ScriptRuntimeException("string length overflow");

			LibraryWork(length >> 4);
		}

		/// <summary>
		/// Counts the values of a list that an instruction copies, '...' or the results of a call: a step for four, as for the
		/// arguments of a call. One value costs nothing.
		/// </summary>
		private void ListWork(ref LuaValue v)
		{
			if (v.Type == DataType.Tuple)
			{
				int count = ListLength(ref v);

				if (count >= 64)
					LibraryWork(count >> 2);
			}
		}

		/// <summary>
		/// Whether a call from the host runs.
		/// </summary>
		internal bool IsInCall
		{
			get { return m_Debug.EntryDepth > 0; }
		}

		/// <summary>
		/// <see cref="LibraryWork"/> for what a host can also call while no script runs, the compiler and JSON:
		/// the limits of the last call do not apply to that.
		/// </summary>
		internal void WorkInCall(int units)
		{
			if (m_Debug.EntryDepth > 0)
				LibraryWork(units);
		}

		/// <summary>
		/// Starts the clock for a load that no script asked for: compiling a stranger's text has a time limit of its own.
		/// </summary>
		internal void BeginLoad()
		{
			if (m_Debug.EntryDepth == 0)
			{
				m_Debug.LoadWork = 0;
				m_Debug.LoadDeadline = DeadlineFromNow();
			}
		}

		private long DeadlineFromNow()
		{
			return DeadlineFromNow(m_Debug.TimeLimitMs = m_Script.TimeLimitMs); // read once: another thread may set it
		}

		private static long DeadlineFromNow(int limit)
		{
			return limit == 0 ? 0 : Stopwatch.GetTimestamp() + Stopwatch.Frequency * limit / 1000;
		}

		/// <summary>
		/// Counts <paramref name="steps"/> steps of the compiler as instructions, inside a call from the host. Outside one
		/// only the time limit looks at them.
		/// </summary>
		/// <summary>
		/// <see cref="LibraryWork"/> for the check of a dump that a running script loads.
		/// </summary>
		internal void CheckWork(int units)
		{
			if (m_Debug.EntryDepth > 0)
				LibraryWork(units);
		}

		internal void CountLoadWork(int steps)
		{
			if (m_Debug.EntryDepth > 0)
			{
				m_Debug.Executed += steps;
				LibraryWork(steps);
			}
			else if (m_Debug.LoadDeadline != 0 && (m_Debug.LoadWork += steps) >= INTERRUPT_INTERVAL)
			{
				m_Debug.LoadWork = 0;

				if (IsOver(ref m_Debug.LoadDeadline, ref s_LoadHadMore))
					throw new ScriptInterruptedException(0);
			}
		}

		/// <summary>
		/// <see cref="StringWork(int)"/> for a comparison of two strings.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private void CompareWork(string a, string b)
		{
			// The string of a value can be null (DynValue.NewString).
			if (a != null && a.Length >= 1024 && b != null && b.Length >= 1024)
				StringWork(Math.Min(a.Length, b.Length));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private bool StringEquals(string a, string b)
		{
			if (ReferenceEquals(a, b))
				return true;

			CompareWork(a, b);
			return a == b;
		}

		/// <summary>
		/// Counts the long strings among the top <paramref name="count"/> values, the arguments of a C# function: most
		/// functions over a string go over it once. Not only the first: math.max(1, s) reads a number.
		/// </summary>
		private void ArgumentWork(int count)
		{
			LuaValue[] items = m_ValueStack.Items;
			int end = m_ValueStack.Count;

			for (int k = end - count; k < end; k++)
			{
				string s = items[k].Object as string;

				if (s != null && s.Length >= 1024)
					StringWork(s.Length);
			}
		}

		private void StringWork(ref LuaValue value)
		{
			string s = value.Object as string;

			if (s != null)
				StringWork(s.Length);
		}

		/// <summary>
		/// Counts a string of <paramref name="length"/> characters that the VM is about to make, for the memory limit
		/// and as work.
		/// </summary>
		private void NewString(int length)
		{
			m_Script.Charge(MemoryMeter.StringBytes(length));
			StringWork(length);
		}

		/// <summary>
		/// Under a memory limit: gives the stacks room for a message handler or a __close, which an error for the lack of memory
		/// can leave full. It is not counted, comes back with <see cref="EndRecovery"/>, and there is one at a time for the whole
		/// Script, so a script cannot collect it. False when there is none to give.
		/// </summary>
		private bool BeginRecovery()
		{
			if (m_Script.MemoryLimit == 0 || m_Debug.Recovering)
				return false;

			m_Debug.Recovering = true;
			m_ValueStack.BeginReserve(HANDLER_VALUE_RESERVE);
			m_ExecutionStack.BeginReserve(HANDLER_FRAME_RESERVE);
			return true;
		}

		private void EndRecovery()
		{
			m_ValueStack.EndReserve();
			m_ExecutionStack.EndReserve();
			m_Debug.Recovering = false;
		}

		/// <summary>
		/// Calls a message handler with an error value and returns the error value it gives, its first result.
		/// <paramref name="sourceRef"/> is where the error was raised, which is the location of the frame below
		/// the handler unless that frame is a C# function's. When the handler runs out of memory, <paramref name="keepsError"/>
		/// says whether the result is <paramref name="errorValue"/>, or "not enough memory" as in Lua.
		/// </summary>
		internal DynValue PerformMessageDecorationBeforeUnwind(DynValue messageHandler, DynValue errorValue, SourceRef sourceRef, bool keepsError)
		{
			if (sourceRef == null || (m_ExecutionStack.Count > 0 && m_ExecutionStack.Peek().ClrFunction != null))
				sourceRef = s_HostCallLocation;

			// The handler runs on top of the frames of the error. When the error is a stack overflow there is
			// no room left for it, so it gets some of its own, as in Lua (LUAI_MAXSTACK + 200 in ldo.c).
			int valueLimit = m_ValueStack.Limit, frameLimit = m_ExecutionStack.Limit;
			m_ValueStack.Limit = valueLimit + HANDLER_VALUE_RESERVE;
			m_ExecutionStack.Limit = frameLimit + HANDLER_FRAME_RESERVE;
			bool recovers = BeginRecovery();

			try
			{
				DynValue ret;

				if (messageHandler.Type == DataType.Function)
				{
					ret = this.Call(messageHandler, new DynValue[] { errorValue }, sourceRef);
				}
				else if (messageHandler.Type == DataType.ClrFunction)
				{
					// Call, not Callback.Invoke: tostring as the handler returns a tail call to __tostring.
					ret = new ScriptExecutionContext(this, messageHandler.Callback, sourceRef).Call(messageHandler, errorValue);
				}
				else
				{
					throw new ScriptRuntimeException("error handler not set to a function");
				}

				ret = ret.ToScalar();
				return ret.Type == DataType.Void ? DynValue.Nil : ret;
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (InterpreterException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
			{
				if (!(ex is ScriptRuntimeException || ex is SyntaxErrorException))
					throw;

#else
			catch (InterpreterException ex) when (ex is ScriptRuntimeException || ex is SyntaxErrorException)
			{
#endif
				// Lua 5.2's LUA_ERRERR: the message handler raised an error itself. LUA_ERRMEM goes through as it is.
				if (ex.Kind != ScriptErrorKind.Memory)
					return DynValue.NewString("error in error handling");

				return keepsError ? errorValue : ex.ErrorValue;
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (Exception thrown) // no loop is outside that would capture it
			{
				ExceptionDispatchInfo.Capture(thrown).Throw();
				throw;
			}
#endif
			finally
			{
				if (recovers)
					EndRecovery();

				// Those of a handler that this one runs inside, or the usual ones.
				m_ValueStack.Limit = valueLimit;
				m_ExecutionStack.Limit = frameLimit;
			}
		}



		/// <summary>
		/// Stores a value in a local of the running function. The local's slot holds a copy, so a value read
		/// from the variable earlier does not change when the variable is assigned again.
		/// </summary>
		private void AssignLocal(SymbolRef symref, LuaValue value)
		{
			m_ValueStack[m_ExecutionStack.Peek().BasePointer + symref.i_Index].Set(value);
		}

		private void ExecStoreUpv(ref CodeInstruction i)
		{
			LuaValue value = GetStoreValue(ref i);
			m_ExecutionStack.Peek().Upvalues[i.Slot].Set(value);
		}

		private void ExecSwap(ref CodeInstruction i)
		{
			ref LuaValue v1 = ref m_ValueStack.Peek(i.NumVal);
			ref LuaValue v2 = ref m_ValueStack.Peek(i.NumVal2);

			LuaValue tmp = v1;
			v1.Set(ref v2);
			v2.Set(ref tmp);
		}


		private LuaValue GetStoreValue(ref CodeInstruction i)
		{
			return GetStoreValue(i.NumVal, i.NumVal2);
		}

		private LuaValue GetStoreValue(int stackofs, int tupleidx)
		{
			ref LuaValue v = ref m_ValueStack.Peek(stackofs);

			if (v.Type == DataType.Tuple)
			{
				ValueStack varArgs = v.Object as ValueStack;

				if (varArgs != null)
					return ParameterValue(varArgs.VarArg(v.Number, tupleidx));

				DynValue[] tuple = v.TupleValue.Tuple;
				DynValue e = (tupleidx < tuple.Length) ? tuple[tupleidx] : null;

				// A call that returns nothing leaves void; a variable takes nil, as in Lua.
				return (e == null || e.Type == DataType.Void) ? LuaValue.Nil : e.ToLuaValue();
			}

			if (tupleidx != 0 || v.Type == DataType.Void)
				return LuaValue.Nil;

			return v;
		}

		private void ExecClosure(ref CodeInstruction i)
		{
			// Fill the upvalue list directly: no LINQ iterator, no intermediate list, no per-closure name array.
			SymbolRef[] symbols = m_RunningChunk.SymbolLists[i.Ref];
			Upvalue[] upvalues = null;
			m_Script.Charge(MemoryMeter.ClosureBytes + (MemoryMeter.UpvalueBytes + 8) * symbols.Length);

			if (symbols.Length > 0)
			{
				int basePointer = m_ExecutionStack.Peek().BasePointer;
				Upvalue[] enclosing = m_ExecutionStack.Peek().Upvalues;
				upvalues = new Upvalue[symbols.Length];

				for (int k = 0; k < symbols.Length; k++)
				{
					SymbolRef s = symbols[k];

					// A local of the running function: share its open upvalue. An upvalue of the running
					// function: share the same upvalue.
					if (s.Type == SymbolRefType.Local)
						upvalues[k] = FindUpvalue(basePointer + s.i_Index);
					else if (s.Type == SymbolRefType.Upvalue)
						upvalues[k] = enclosing[s.i_Index];
					else
						throw new Exception("unsupported symbol type");
				}
			}

			m_ValueStack.PushObject(DataType.Function, new Closure(m_RunningChunk, i.NumVal, symbols, upvalues) { Register = m_RunningChunk.RegisterCodeAt(i.NumVal) });
		}

		private void ExecMkTuple(ref CodeInstruction i)
		{
			int count = i.NumVal;
			int first = m_ValueStack.Count - count;
			DynValue[] values;

			// The last expression is a call that returned nothing (return 1, f()): it adds no value, and the
			// expression before it still gives one (return g(), f()).
			if (count > 0 && m_ValueStack[first + count - 1].Type == DataType.Void)
			{
				m_ValueStack.RemoveLast();
				count--;

				if (count > 0)
					m_ValueStack.Peek().Set(ParameterValue(m_ValueStack.Peek()));
			}

			LuaValue last = count > 0 ? m_ValueStack.Peek() : LuaValue.Nil;
			ValueStack varArgs = last.Object as ValueStack;

			if (varArgs != null)
			{
				// The last expression is '...' or table.unpack: its values extend the list, read in place.
				int extra = ValueStack.VarArgsCount(last.Number);
				values = new DynValue[count - 1 + extra];

				for (int k = 0; k < count - 1; k++)
					values[k] = ParameterValue(m_ValueStack[first + k]).ToDynValue();

				for (int k = 0; k < extra; k++)
					values[count - 1 + k] = varArgs.VarArg(last.Number, k).ToDynValue();
			}
			else if (last.Type == DataType.Tuple)
			{
				// The last expression is a call: its values extend the list.
				DynValue[] items = new DynValue[count];

				for (int k = 0; k < count; k++)
					items[k] = (k < count - 1 ? ParameterValue(m_ValueStack[first + k]) : last).ToDynValue();

				values = Internal_AdjustTuple(items);
			}
			else
			{
				values = new DynValue[count];

				for (int k = 0; k < count; k++)
					values[k] = ParameterValue(m_ValueStack[first + k]).ToDynValue();
			}

			m_ValueStack.RemoveLast(count);
			m_ValueStack.Push(DynValue.NewTuple(values).ToLuaValue());

			// Each value was copied, as in GiveResults: return n, f(n - 1) copies them all again at every level.
			if (values.Length >= 64)
				LibraryWork(values.Length >> 2);
		}

		private void ExecToNum(ref CodeInstruction i)
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			StringWork(ref top);
			double? v = top.ToScalar().CastToNumber();

			if (v.HasValue)
				top.SetNumber(v.Value);
			else
				throw ScriptRuntimeException.ConvertToNumberFailed(i.NumVal);
		}


		private int ExecToStr(int parts, int instructionPtr)
		{
			if (parts == 0)
			{
				LuaValue value = m_ValueStack.Peek();

				if (value.Type == DataType.String || value.Type == DataType.Number)
					return instructionPtr;

				DynValue toString = GetMetamethod(value, "__tostring");
				m_ValueStack.RemoveLast();

				if (toString == null || toString.IsNil())
				{
					string printed = value.ToDynValue().ToPrintStringPlain(m_Script);
					NewString(printed.Length);
					m_ValueStack.PushObject(DataType.String, printed);
					return instructionPtr;
				}

				m_ValueStack.Push(toString.ToLuaValue());
				m_ValueStack.Push(value);
				return CallMetamethod(1, instructionPtr);
			}

			long length = 0;
			bool isNew = parts > 1 || m_ValueStack.Peek().Type != DataType.String; // `{s}` is s

			for (int below = parts - 1; below >= 0; below--)
			{
				ref LuaValue value = ref m_ValueStack.Peek(below);
				string text = m_Lua55 && value.Type == DataType.Number ? NumberFormatting.ToLua55String(value.Number) : value.ToScalar().CastToString();

				if (text == null)
					throw new ScriptRuntimeException("'__tostring' must return a string");

				value.SetObject(DataType.String, text);
				length += text.Length;
			}

			if (isNew)
				NewString((int)Math.Min(length, int.MaxValue));

			if (parts > 1)
			{
				string[] texts = new string[parts];

				for (int k = 0; k < parts; k++)
					texts[k] = (string)m_ValueStack.Peek(parts - 1 - k).Object;

				m_ValueStack.RemoveLast(parts);
				m_ValueStack.PushObject(DataType.String, CoreLib.StringLib.LongText.Concat(texts, length));
			}

			return instructionPtr;
		}


		private void ExecIterUpd(ref CodeInstruction i)
		{
			// stack: f, s, var and the new value of var
			m_ValueStack.Peek(1).Set(m_ValueStack.Peek(0));
		}

		/// <summary>
		/// A step of a generic for whose iterator is next or the one of ipairs, with no call and no tuple. Returns
		/// the address of the body or of the loop's end, or -1 with nothing changed for any other iterator and for
		/// what the library reports: not a table, or a key that is not in it.
		/// </summary>
		private int FusedIteratorStep(ref CodeInstruction i, int basePointer)
		{
			// stack: f, s, var
			LuaValue[] items = m_ValueStack.Items;
			int state = m_ValueStack.Count - 3;

			if (items[state].Type != DataType.ClrFunction || items[state + 1].Type != DataType.Table)
				return -1;

			int id = ((CallbackFunction)items[state].Object).BuiltinId;
			Table table = (Table)items[state + 1].Object;
			ref LuaValue key = ref items[state + 2];
			LuaValue value = default(LuaValue);

			if (id == BuiltinNext)
			{
				LuaValue next = default(LuaValue);
				int steps;

				if (!table.Next(key, ref next, ref value, out steps, ref NextPosition))
					return -1;

				if (steps >= 64)
					LibraryWork(steps);

				if (next.Type == DataType.Nil)
					return EndOfIteration(ref i, basePointer, ref key);

				if (m_Lua55)
					Table.ToIntegerKey(ref next);

				key.Set(ref next);
				items[basePointer + i.NumVal2].Set(ref next);
			}
			else if (id == BuiltinNextIndex && key.Type == DataType.Number)
			{
				int index = (int)key.Number + 1;

				// From the second value on the index is 2 or more, and the plain cast is exact. Below that it can be
				// a number of the script's own (f(t, 0/0), "for i, v in f, t, 2^31"), which each processor casts its way.
				if (index <= 1)
					index = Interop.Converters.NumericConversions.TruncateToInt32(key.Number) + 1;

				value = table.RawGetValue(index);

				if (value.Type == DataType.Nil)
					return EndOfIteration(ref i, basePointer, ref key);

				key.SetNumber(index);
				items[basePointer + i.NumVal2].SetNumber(index);
			}
			else if (id == BuiltinNextIndex)
			{
				if (key.Type != LuaValue.IntegerType)
					return -1;

				// The index of ipairs in a Lua 5.5 script, which looks for a missing element with __index.
				int index = (int)key.Integer + 1;
				value = table.RawGetValue(index);

				if (value.Type == DataType.Nil)
				{
					if (table.MetaTable != null)
						return -1;

					return EndOfIteration(ref i, basePointer, ref key);
				}

				key.SetInteger(index);
				items[basePointer + i.NumVal2].SetInteger(index);
			}
			else
			{
				LuaValue next = default(LuaValue);

				if (id != BuiltinInOrder || !StepInOrder(items, state, ref next, ref value))
					return -1;

				if (next.Type == DataType.Nil)
					return EndOfIteration(ref i, basePointer, ref key);

				key.Set(ref next);
				items[basePointer + i.NumVal2].Set(ref next);
			}

			if (i.NumVal3 >= 0)
				items[basePointer + i.NumVal3].Set(ref value);

			return i.Next;
		}

		/// <summary>
		/// The last step of <see cref="FusedIteratorStep"/>: the variables and the control variable are nil, as the
		/// instructions it stands for leave them. Code of the compiler clears them right after; a dump can jump elsewhere.
		/// </summary>
		private int EndOfIteration(ref CodeInstruction i, int basePointer, ref LuaValue key)
		{
			LuaValue[] items = m_ValueStack.Items;
			key = LuaValue.Nil;
			items[basePointer + i.NumVal2] = LuaValue.Nil;

			if (i.NumVal3 >= 0)
				items[basePointer + i.NumVal3] = LuaValue.Nil;

			return i.Target;
		}

		// instructionPtr: the address after the instruction.
		private void ExecIterPrep(bool luau, int values, int closeKey)
		{
			ValueStack stack = m_ValueStack;
			DynValue v;

			if (values == 3)
			{
				// f, s and var as the loop wants them: the usual 'for k, v in next, t'
				if (stack.Peek(2).Type == DataType.Function || stack.Peek(2).Type == DataType.ClrFunction)
					return;

				DynValue third = stack.Pop().ToDynValue(), second = stack.Pop().ToDynValue();
				v = DynValue.NewTuple(stack.Pop().ToDynValue(), second, third);
			}
			else
			{
				DataType type = stack.Peek().Type;

				if (type == DataType.Function || type == DataType.ClrFunction)
				{
					stack.Push(LuaValue.Nil);
					stack.Push(LuaValue.Nil);
					return;
				}

				if (luau && type == DataType.Table && ((Table)stack.Peek().Object).MetaTable == null)
				{
					PushTableInOrder(stack.Pop());
					return;
				}

				v = stack.Pop().ToDynValue();
			}

			if (v.Type != DataType.Tuple)
			{
				v = DynValue.NewTuple(v, DynValue.Nil, DynValue.Nil);
			}

			DynValue f = v.Tuple.Length >= 1 ? v.Tuple[0] : DynValue.Nil;
			DynValue s = v.Tuple.Length >= 2 ? v.Tuple[1] : DynValue.Nil;
			DynValue var = v.Tuple.Length >= 3 ? v.Tuple[2] : DynValue.Nil;

			// MoonSharp additions - given f, s, var
			// 1) if f is not a function and has a __iterator metamethod, call __iterator to get the triplet
			// 2) if f is a table with no __call metamethod, use a default table iterator

			// 3) as Luau, for code that uses its syntax: __iter gives the triplet, and such a table its keys and values

			if (f.Type != DataType.Function && f.Type != DataType.ClrFunction)
			{
				DynValue meta = luau ? this.GetMetamethod(f, "__iter") : null;

				if (meta != null && !meta.IsNil())
				{
					v = new ScriptExecutionContext(this, null, s_HostCallLocation).Call(meta, f);
					DynValue[] results = v.Type == DataType.Tuple ? v.Tuple : new DynValue[] { v };
					PushIteratorState(results.Length > 0 ? results[0].ToScalar() : DynValue.Nil, results.Length > 1 ? results[1] : DynValue.Nil, results.Length > 2 ? results[2] : DynValue.Nil);

					// A fourth value waits to be closed, as one that is written in the loop.
					if (m_Lua55 && results.Length > 3)
					{
						LuaValue fourth = results[3].ToLuaValue();
						AddPendingClose(closeKey, ref fourth);
					}

					return;
				}

				meta = this.GetMetamethod(f, "__iterator");

				if (meta != null && !meta.IsNil())
				{
					if (meta.Type != DataType.Tuple)
						v = new ScriptExecutionContext(this, null, s_HostCallLocation).Call(meta, f, s, var);
					else
						v = Enter(meta);

					if (v.Type != DataType.Tuple)
						v = DynValue.NewTuple(v, DynValue.Nil, DynValue.Nil);

					f = v.Tuple.Length >= 1 ? v.Tuple[0] : DynValue.Nil;
					s = v.Tuple.Length >= 2 ? v.Tuple[1] : DynValue.Nil;
					var = v.Tuple.Length >= 3 ? v.Tuple[2] : DynValue.Nil;

					PushIteratorState(f, s, var);
					return;
				}
				else if (f.Type == DataType.Table || luau)
				{
					DynValue callmeta = this.GetMetamethod(f, "__call");

					if (callmeta == null || callmeta.IsNil())
					{
						if (luau && f.Type != DataType.Table)
							throw new ScriptRuntimeException("attempt to iterate over a {0} value", f.Type.ToLuaTypeString());

						if (luau)
						{
							PushTableInOrder(f.ToLuaValue());
							return;
						}

						DynValue[] wrapper = EnumerableWrapper.ConvertTable(f.Table).Tuple;
						PushIteratorState(wrapper[0], wrapper[1], wrapper[2]);
						return;
					}
				}
			}

			PushIteratorState(f, s, var);
		}

		/// <summary>
		/// Pushes what a generic for keeps on the stack while it runs: the iterator, its state and the control
		/// variable, which the loop writes in place every iteration (IterUpd).
		/// </summary>
		private void PushIteratorState(DynValue f, DynValue s, DynValue var)
		{
			m_ValueStack.Push(f.ToLuaValue());
			m_ValueStack.Push(s.ToLuaValue());
			m_ValueStack.Push(var.ToLuaValue());
		}

		// Luau's loop over a table. The number of its iterator, which nothing else reads in a function, is where the
		// walk stands (Table.NextInOrder): 0 at the start.
		private void PushTableInOrder(LuaValue table)
		{
			m_ValueStack.Push(CoreLib.TableIteratorsModule.InOrder.ToLuaValue());
			m_ValueStack.Push(table);
			m_ValueStack.Push(LuaValue.Nil);
		}



		/// <summary>
		/// The result of a fused == (1 true, 0 false), with its operands popped, or -1 with nothing changed when
		/// a metamethod could decide it: when a table, a userdata or several values are involved.
		/// </summary>
		private int FusedEquals(ref CodeInstruction i, int basePointer)
		{
			ValueStack stack = m_ValueStack;
			LuaValue[] items = stack.Items;
			int top = stack.Count;
			int flags = i.NumVal3;
			bool constant = (flags & (InstructionFusion.LeftConst | InstructionFusion.RightConst)) != 0;

			// One operand is a constant (its slot number is not used) or none.
			ref LuaValue l = ref items[(flags & InstructionFusion.LeftConst) != 0
				? ((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2
				: ((flags & InstructionFusion.LeftLocal) != 0 ? basePointer : top) + i.NumVal];

			bool equal;

			if (constant && (flags & InstructionFusion.NoInteger) == 0)
			{
				// The number is in the instruction itself.
				int number = (flags & InstructionFusion.LeftConst) != 0 ? i.NumVal : i.NumVal2;

				if (l.Type == DataType.Tuple || l.Type == DataType.UserData)
					return -1;

				equal = l.Type == LuaValue.IntegerType ? l.Integer == number : l.Type == DataType.Number && l.Number == number;
			}
			else if (constant)
			{
				ref LuaValue c = ref m_RunningChunk.Constants[(flags & InstructionFusion.LeftConst) != 0 ? i.NumVal : i.NumVal2];
				DataType type = c.Type;

				if (l.Type == DataType.Tuple || l.Type == DataType.UserData)
					return -1;
				else if (l.Type != type)
					equal = (type == DataType.Nil && l.Type == DataType.Void) || (IsNumber(type) && IsNumber(l.Type) && LuaValue.RawEquals(ref l, ref c));
				else if (type == DataType.String)
					equal = StringEquals((string)l.Object, (string)c.Object);
				else
					equal = type == DataType.Nil || (type == LuaValue.IntegerType ? l.Integer == c.Integer : l.Number == c.Number);
			}
			else
			{
				ref LuaValue r = ref items[((flags & InstructionFusion.RightLocal) != 0 ? basePointer : top) + i.NumVal2];

				if (l.Type == DataType.Tuple || r.Type == DataType.Tuple || l.Type == DataType.UserData || r.Type == DataType.UserData
					|| (l.Type == DataType.Table && r.Type == DataType.Table))
					return -1;

				equal = l.Type == DataType.String && r.Type == DataType.String
					? StringEquals((string)l.Object, (string)r.Object)
					: LuaValue.RawEquals(ref l, ref r);
			}

			stack.RemoveLast(flags >> InstructionFusion.PopShift);
			return equal ? 1 : 0;
		}

		private int CurrentBasePointer()
		{
			return m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().BasePointer : -1;
		}

		private int ExecJFor(ref CodeInstruction i, int instructionPtr)
		{
			double val = m_ValueStack.Peek(0).Number;
			double step = m_ValueStack.Peek(1).Number;
			double stop = m_ValueStack.Peek(2).Number;

			bool whileCond = (step > 0) ? val <= stop : val >= stop;

			if (!whileCond)
				return i.NumVal;
			else
				return instructionPtr;
		}



		private void ExecCNot(ref CodeInstruction i)
		{
			LuaValue v = m_ValueStack.Pop().ToScalar();
			LuaValue not = m_ValueStack.Pop().ToScalar();

			if (not.Type != DataType.Boolean)
				throw new InternalErrorException("CNOT had non-bool arg");

			if (not.CastToBool())
				m_ValueStack.Push(LuaValue.FromBoolean(!(v.CastToBool())));
			else
				m_ValueStack.Push(LuaValue.FromBoolean(v.CastToBool()));
		}

		private void ExecNot(ref CodeInstruction i)
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			top.SetBoolean(!top.ToScalar().CastToBool());
		}

		/// <summary>
		/// Gives the function of <paramref name="frame"/>, which a call has just entered, its locals: Meta, BeginFn and
		/// Args in one step. The parameters are the first locals, so the arguments stay where the caller pushed
		/// them and the frame begins there. <paramref name="symbols"/> is the Ref of BeginFn. Returns its base pointer.
		/// </summary>
		private int StartFunction(ref CodeInstruction i, int symbols, ref CallStackItem frame)
		{
			ValueStack stack = m_ValueStack;
			int args = frame.ArgCount;
			int basePointer = frame.BasePointer - args;
			int parameters = i.NumVal3;
			int locals = i.Target;

			if (parameters < 0)
				return StartVarArgsFunction(ref i, symbols, ref frame, ~parameters);

			// Arguments without a parameter go, those a parameter has no argument for are nil.
			stack.Resize(basePointer + locals);
			LuaValue[] items = stack.Items;
			int k = 0;

			for (; k < parameters; k++)
			{
				ref LuaValue parameter = ref items[basePointer + k];

				if (k >= args)
					parameter.SetNil();
				else if (!parameter.IsSingle)
					parameter.Set(ParameterValue(parameter));
			}

			for (; k < locals; k++)
				items[basePointer + k].SetUndeclared();

			frame.Debug_Symbols = symbols + 1;
			frame.BasePointer = basePointer;
			frame.ArgCount = 0;

			return basePointer;
		}

		/// <summary>
		/// <see cref="StartFunction"/> for a function with '...': its arguments stay below the locals, and those that have
		/// a parameter are copied. '...' is the others, where they are: no array, no DynValue.
		/// </summary>
		private int StartVarArgsFunction(ref CodeInstruction i, int symbols, ref CallStackItem frame, int parameters)
		{
			ValueStack stack = m_ValueStack;
			int args = frame.ArgCount;
			int basePointer = frame.BasePointer;
			int first = basePointer - args;
			int locals = i.Target;

			// A call that returned nothing passes no value at the end.
			if (args > 0 && stack.Items[basePointer - 1].Type == DataType.Void)
				args--;

			stack.Resize(basePointer + locals);
			LuaValue[] items = stack.Items;

			for (int k = 0; k < parameters; k++)
			{
				if (k >= args)
					items[basePointer + k].SetNil();
				else if (items[first + k].IsSingle)
					items[basePointer + k].Set(ref items[first + k]);
				else
					items[basePointer + k].Set(ParameterValue(items[first + k]));
			}

			for (int k = first + parameters; k < first + args; k++)
			{
				if (!items[k].IsSingle)
					items[k].Set(ParameterValue(items[k]));
			}

			items[basePointer + parameters].Set(stack.VarArgs(first + parameters, Math.Max(0, args - parameters)));

			for (int k = basePointer + parameters + 1; k < basePointer + locals; k++)
				items[k].SetUndeclared();

			frame.Debug_Symbols = symbols + 1;

			return basePointer;
		}

		/// <summary>
		/// local a, b = ...: the stores from <paramref name="address"/> on, and the pop after them.
		/// </summary>
		private void StoreVarArgs(ref CodeInstruction i, int address, CodeInstruction[] code, int basePointer)
		{
			LuaValue[] items = m_ValueStack.Items;
			double packed = m_ValueStack.Peek().Number;
			int first = ValueStack.VarArgsStart(packed);
			int count = ValueStack.VarArgsCount(packed);

			for (int k = 0; k < i.NumVal3; k++)
			{
				ref CodeInstruction store = ref code[address + k];

				if (store.NumVal2 < count)
					items[basePointer + store.Slot].Set(ref items[first + store.NumVal2]);
				else
					items[basePointer + store.Slot].SetNil();
			}

			m_ValueStack.RemoveLast();
		}

		private void ExecBeginFn(ref CodeInstruction i)
		{
			ref CallStackItem cur = ref m_ExecutionStack.Peek();

			cur.Debug_Symbols = i.Ref + 1;

			// The locals live on the value stack at the base pointer, one slot per local symbol, each
			// undeclared until its declaration runs.
			m_ValueStack.PushUndeclared(i.NumVal);
		}

		private CallStackItem PopToBasePointer()
		{
			var csi = m_ExecutionStack.Pop();
			if (csi.BasePointer >= 0)
			{
				CloseUpvalues(csi.BasePointer);
				m_ValueStack.CropAtCount(csi.BasePointer);
			}
			else if (csi.BasePointer < -1)
			{
				// A pending C# frame. An error before the call it asked for had a frame, such as "attempt to
				// call a table value", leaves the function and arguments of that call here.
				m_ValueStack.CropAtCount(-2 - csi.BasePointer);
			}
			return csi;
		}

		/// <summary>
		/// Leaves the running script function: closes the upvalues of its locals and removes its frame,
		/// locals, temporaries, arguments and the function value. Returns the handlers of the frame.
		/// </summary>
		private CallStackItemHandlers PopScriptFrame(out int returnAddress)
		{
			ref CallStackItem csi = ref m_ExecutionStack.Peek();
			returnAddress = csi.ReturnAddress;
			int basePointer = csi.BasePointer;
			int argCount = csi.ArgCount;
			CallStackItemHandlers handlers = csi.Handlers;
			m_ExecutionStack.RemoveLast();

			if (m_OpenUpvalues != null)
				CloseUpvalues(basePointer);

			m_ValueStack.CropAtCount(basePointer - argCount - 1);
			return handlers;
		}

		private int PopExecStackAndCheckVStack(int vstackguard)
		{
			ref CallStackItem xs = ref m_ExecutionStack.Peek();
			int returnAddress = xs.ReturnAddress;
			int basePointer = xs.BasePointer;
			m_ExecutionStack.RemoveLast();

			if (vstackguard != basePointer)
				throw new InternalErrorException("StackGuard violation");

			return returnAddress;
		}

		static readonly DynValue[] s_NoArgs = new DynValue[0];

		/// <summary>
		/// The arguments of a call to a C# function, the top <paramref name="numargs"/> stack values, as
		/// DynValues (Internal_ExecCall expanded a last argument holding several values).
		/// </summary>
		private DynValue[] CreateArgsListForFunctionCall(int numargs)
		{
			if (numargs == 0) return s_NoArgs;

			int first = m_ValueStack.Count - numargs;
			DynValue[] values = new DynValue[numargs];

			for (int idx = 0; idx < numargs; idx++)
				values[idx] = m_ValueStack[first + idx].ToDynValue();

			return values;
		}


		private void ExecArgs(ref CodeInstruction I)
		{
			// The arguments sit right below the frame's base pointer; the count is in the frame. The caller
			// expanded a last argument holding several values (Internal_ExecCall, PushHostArguments), so only
			// a call that returned nothing can be left at the end, and it passes no value.
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			int numargs = frame.ArgCount;
			int basePointer = frame.BasePointer;
			int argsBase = basePointer - numargs;
			SymbolRef[] symbols = m_RunningChunk.SymbolLists[I.Ref];
			int fixedCount = symbols.Length;
			bool hasVarArgs = fixedCount > 0 && symbols[fixedCount - 1].i_VarArgs;

			if (hasVarArgs)
				fixedCount--;

			// Copy the arguments, read in place, into the parameters' slots.
			for (int i = 0; i < fixedCount; i++)
			{
				ref LuaValue parameter = ref m_ValueStack[basePointer + symbols[i].i_Index];

				if (i >= numargs)
				{
					parameter.SetNil();
					continue;
				}

				ref LuaValue argument = ref m_ValueStack[argsBase + i];

				if (argument.IsSingle)
					parameter.Set(ref argument);
				else
					parameter.Set(ParameterValue(argument));
			}

			if (!hasVarArgs)
				return;

			if (numargs > 0 && m_ValueStack[argsBase + numargs - 1].Type == DataType.Void)
				numargs--;

			// '...' is the arguments after the parameters, where they are: no array, no DynValue. Each of
			// them is one value ('...' or a call in the middle of an argument list gives its first one).
			int first = argsBase + fixedCount;
			int count = Math.Max(0, numargs - fixedCount);

			for (int k = first; k < first + count; k++)
			{
				ref LuaValue v = ref m_ValueStack[k];

				if (!v.IsSingle)
					v.Set(ParameterValue(v));
			}

			m_ValueStack[basePointer + symbols[fixedCount].i_Index].Set(m_ValueStack.VarArgs(first, count));
		}

		/// <summary>
		/// The value a parameter takes from an argument: the first value of a tuple, and nil for no value
		/// (an argument f() where f returns nothing), since a parameter is a variable.
		/// </summary>
		private static LuaValue ParameterValue(LuaValue argument)
		{
			LuaValue v = argument.ToScalar();
			return v.Type == DataType.Void ? LuaValue.Nil : v;
		}




		/// <summary>
		/// Runs a Call or ThisCall. The usual one, of a Lua function with one value per argument, needs none of what
		/// <see cref="Internal_ExecCall"/> looks at.
		/// </summary>
		private int ExecCall(ref CodeInstruction i, int argCount, int instructionPtr, CodeInstruction[] code)
		{
			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			int depth = m_ExecutionStack.Count;
			ref LuaValue function = ref items[top - argCount - 1];
			int threshold = m_Script.Options.TailCallOptimizationThreshold;

			if (function.Type != DataType.Function || (argCount > 0 && !items[top - 1].IsSingle) || depth > threshold || top > threshold)
			{
				// f(...): the values, or for select what it takes of them.
				if (argCount > 0 && items[top - 1].Object == m_ValueStack)
				{
					if (function.Type == DataType.Function && ValueStack.VarArgsCount(items[top - 1].Number) < 32)
						return ExecCall(ref i, ExpandLastArgument(argCount), instructionPtr, code);

					if (argCount == 2 && function.Type == DataType.ClrFunction && SelectVarArgs())
						return instructionPtr;
				}

				return Internal_ExecCall(argCount, instructionPtr, null, null, i.OpCode == OpCode.ThisCall, instructionPtr - 1);
			}

			Closure closure = (Closure)function.Object;

			ByteCode chunk = closure.Chunk;

			// Another chunk can belong to another script.
			if (chunk != m_RunningChunk)
			{
				if (chunk.Script != m_Script)
					throw FunctionOfAnotherScript();

				code = chunk.Code;
			}

			int entryPoint = closure.EntryPointByteCodeLocation;
			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.BasePointer = top;
			frame.ArgCount = argCount;
			frame.ReturnAddress = instructionPtr;
			frame.Debug_EntryPoint = entryPoint;
			frame.SetFunction(closure);
			frame.Flags = i.OpCode == OpCode.ThisCall ? CallStackItemFlags.MethodCall : CallStackItemFlags.None;
			frame.CCalls = m_ExecutionStack.Peek(1).CCalls;

			// Start it here too, unless a debugger has to see it.
			if (code[entryPoint].FusedOpCode == OpCode.FunctionF
				&& m_Debug.Watcher == null)
			{
				StartFunction(ref code[entryPoint], code[entryPoint + 1].Ref, ref frame);
				return code[entryPoint].Next;
			}

			return entryPoint;
		}

		/// <summary>
		/// Calls the function below the top <paramref name="argsCount"/> values. A Lua function gets a frame
		/// and the returned address is its entry point; a C# function runs here. <paramref name="metamethod"/>
		/// counts the call against the nesting limit and adjusts its result to one value;
		/// <paramref name="call"/> is the address of the call instruction, NO_CALL for a call that is not one of the script's;
		/// <paramref name="returnsToPending"/> says that the frame below is a pending C# frame that takes the
		/// result (see <see cref="ClrCallWithHandlersReturned"/>).
		/// </summary>
		private int Internal_ExecCall(int argsCount, int instructionPtr, CallbackFunction handler = null,
			CallbackFunction continuation = null, bool thisCall = false, int call = NO_CALL, DynValue unwindHandler = null,
			bool metamethod = false, bool returnsToPending = false)
		{
			// A last argument holding several values (a call's results, '...') passes them all, and a call
			// that returned nothing passes none: the callee gets one value per stack slot.
			if (argsCount > 0)
			{
				DataType lastType = m_ValueStack.Peek().Type;

				if (lastType == DataType.Tuple || lastType == DataType.Void)
					argsCount = ExpandLastArgument(argsCount);
			}

			// Every callee goes over its arguments.
			if (argsCount >= 64)
				LibraryWork(argsCount >> 2);

			LuaValue fn = m_ValueStack.Peek(argsCount);
			CallStackItemFlags flags = (thisCall ? CallStackItemFlags.MethodCall : CallStackItemFlags.None);

			// Lua raises "C stack overflow" when metamethod calls nest LUAI_MAXCCALLS (200) deep: an __index
			// function that indexes its own table recursed until then, here it ran without end, since the
			// tail call optimisation below kept the stacks from growing.
			int cCalls = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().CCalls : 0;

			if (metamethod && ++cCalls >= MAX_NATIVE_NESTING)
				throw new ScriptRuntimeException("C stack overflow");

			// if TCO threshold reached
			if ((m_ExecutionStack.Count > this.m_Script.Options.TailCallOptimizationThreshold && m_ExecutionStack.Count > 1)
				|| (m_ValueStack.Count > this.m_Script.Options.TailCallOptimizationThreshold && m_ValueStack.Count > 1))
			{
				// if the current stack item has no "odd" things pending and neither has the new coming one..
				// A call of anything but a function keeps the frame for its error.
				if ((fn.Type == DataType.Function || fn.Type == DataType.ClrFunction)
					&& continuation == null && unwindHandler == null && handler == null && IsTailCall(instructionPtr))
				{
					ScalarizeArguments(argsCount);
					instructionPtr = PerformTCO(instructionPtr, argsCount);
					flags |= CallStackItemFlags.TailCall;
				}
			}

			if (fn.Type == DataType.ClrFunction)
			{
				CallbackFunction callback = (CallbackFunction)fn.Object;
				CallStackItemHandlers handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);

				if (callback.BuiltinId >= BuiltinProtectedCall && handlers == null)
				{
					bool withMessageHandler = callback.BuiltinId == BuiltinProtectedCallWithMessageHandler;
					int next = ProtectedCallOfLuaFunction(argsCount, instructionPtr, cCalls, withMessageHandler);

					if (next < 0 && call != NO_CALL)
						next = ProtectedCallOfClrFunction(callback, argsCount, instructionPtr, cCalls, withMessageHandler, flags);

					if (next != NOT_FUSED)
						return next;
				}
				else if (callback.BuiltinId != 0 && handlers == null)
				{
					if (callback.BuiltinId < BuiltinNext)
					{
						// Lua 5.5 has integers where the fast calls of Lua 5.2 give floats (Processor_Integers.cs).
						if (m_Lua55 && callback.BuiltinId < BuiltinType ? TryFastCall55(callback.BuiltinId, argsCount) : TryFastCall(callback.BuiltinId, argsCount))
							return instructionPtr;
					}
					else if (call != NO_CALL && m_RunningChunk.Code[call].OpCode == OpCode.IterCall)
					{
						int next = IteratorStep(callback.BuiltinId, argsCount, instructionPtr);

						if (next != NOT_FUSED)
							return next;
					}
				}

				ArgumentWork(argsCount);

				DynValue[] args = callback.ReadsArgumentsInPlace ? null : CreateArgsListForFunctionCall(argsCount);

				// instructionPtr - 1: instructionPtr already points to the next instruction at this moment
				// but we need the current instruction here
				SourceRef sref = CallSource(instructionPtr);

				int depth = m_ExecutionStack.Count;
				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.ClrFunction = callback;
				frame.ReturnAddress = instructionPtr;
				frame.CallingSourceRef = sref;
				frame.BasePointer = -1;
				frame.ArgCount = argsCount;

				if (WriteBarrier.IsFree || handlers != null)
					frame.Handlers = handlers;

				frame.Flags = flags;
				frame.CCalls = cCalls;

				if (handler != null)
					CountNativeCall(ref frame);

				ScriptExecutionContext ctx = CallContext(depth, callback, sref);
				int top = m_ValueStack.Count;
				var ret = m_Debug.Profiler != null && --callback.ProfilerSkip < 0
					? InvokeTimed(callback, ctx, args, args == null ? CallArguments(depth) : null, m_ValueStack.Count - argsCount, argsCount, thisCall)
					: args == null
					? callback.InvokeOnStack(ctx, CallArguments(depth), m_ValueStack, m_ValueStack.Count - argsCount, argsCount, thisCall)
					: callback.InvokeFromProcessor(ctx, args, thisCall);

				if (--m_Debug.CallsUntilClock <= 0)
					LookAtClock();

				// One plain result, which nearly every library function gives. ClrCallReturned does the same for it, and the rest.
				if (ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) && IsOneResult(CallResult.Type)
					&& handlers == null && m_ValueStack.Count == top && m_Script.MemoryLimit == 0)
				{
					if (CallResult.Type == DataType.String)
						StringWork(ref CallResult);

					m_ValueStack.RemoveLast(argsCount + 1);
					m_ValueStack.PushCopy(ref CallResult);
					CallResult.SetNil();
					m_ExecutionStack.RemoveLast();
					return instructionPtr;
				}

				return ClrCallReturned(callback, ctx, ret, top, argsCount, instructionPtr, call, handlers);
			}
			else if (fn.Type == DataType.Function)
			{
				Closure closure = (Closure)fn.Object;

				if (closure.OwnerScript != m_Script)
					throw FunctionOfAnotherScript();

				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.BasePointer = m_ValueStack.Count;
				frame.ArgCount = argsCount;
				frame.ReturnAddress = instructionPtr;
				frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
				frame.SetFunction(closure);
				frame.Handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);
				frame.Flags = flags;
				frame.CCalls = cCalls;

				if (handler != null)
					CountNativeCall(ref frame);

				return closure.EntryPointByteCodeLocation;
			}

			// fallback to __call metamethod
			var m = GetMetamethod(fn, "__call", MetaCall);

			if (m != null && m.IsNotNil() && LeadsToFunction(m))
			{
				LuaValue[] tmp = new LuaValue[argsCount + 1];
				for (int i = 0; i < argsCount + 1; i++)
					tmp[i] = m_ValueStack.Pop();

				m_ValueStack.Push(m);

				for (int i = argsCount; i >= 0; i--)
					m_ValueStack.Push(tmp[i]);

				return Internal_ExecCall(argsCount + 1, instructionPtr, handler, continuation, false, NO_CALL, unwindHandler, metamethod, returnsToPending);
			}

			// f()(): the function is the first value f returned, nil when it returned none.
			if (fn.Type == DataType.Tuple || fn.Type == DataType.Void)
			{
				m_ValueStack.Peek(argsCount).Set(ParameterValue(fn));
				return Internal_ExecCall(argsCount, instructionPtr, handler, continuation, thisCall, call, unwindHandler, metamethod, returnsToPending);
			}

			if (call == NO_CALL)
			{
				ScriptRuntimeException error = (metamethod ? MetamethodIsNoFunction(fn.Type, instructionPtr) : null)
					?? ScriptRuntimeException.AttemptToCallNonFunc(fn.Type);
				throw metamethod ? error : error.WithoutLuaPosition(); // a C# function asked for the call
			}

			string name = m_RunningChunk.NameOf(ref m_RunningChunk.Code[call]);

			return Raise(NamedTypeError("call", fn.Type, instructionPtr - 1, m_RunningChunk.Code[call].NumVal, TypeName(ref fn))
				?? ScriptRuntimeException.AttemptToCallNonFunc(fn.Type, string.IsNullOrEmpty(name) ? null : name));
		}

		/// <summary>
		/// Counts the string, the list, the function or the userdata that <paramref name="callback"/> returned
		/// (<see cref="Script.MemoryLimit"/>), while its arguments are still the top <paramref name="argsCount"/> values.
		/// A library function has counted the strings it wrote to the value stack (LibraryResults.Results).
		/// </summary>
		private void ChargeResult(CallbackFunction callback, LuaValue result, int argsCount)
		{
			if (result.Type == DataType.String)
			{
				if (callback.MovesValues || (argsCount > 0 && ReferenceEquals(result.Object, m_ValueStack.Peek(argsCount - 1).Object)))
					return;

				m_Script.ChargeString((string)result.Object);
			}
			else if (result.Object is ValueStack)
				m_Script.Charge((long)MemoryMeter.ValueBytes * ValueStack.VarArgsCount(result.Number));
			else if (result.Type == DataType.Tuple)
			{
				DynValue[] values = result.TupleValue.Tuple;
				m_Script.Charge((long)MemoryMeter.TupleItemBytes * values.Length);

				foreach (DynValue v in values)
				{
					if (v.Type == DataType.String && !callback.MovesValues)
						m_Script.ChargeString(v.String);
					else if (v.Type == DataType.ClrFunction || v.Type == DataType.UserData)
						m_Script.Charge(MemoryMeter.ObjectBytes(v.Type, v.ToLuaValue().Object));
				}
			}
			else if (result.Type == DataType.ClrFunction || result.Type == DataType.UserData)
				m_Script.Charge(MemoryMeter.ObjectBytes(result.Type, result.Object));
		}

		/// <summary>
		/// Whether a __call metamethod is a function, or a value whose own __call leads to one. If not, the error
		/// is about the value that the script calls.
		/// </summary>
		private bool LeadsToFunction(DynValue metamethod)
		{
			for (int i = 0; i < MaxIndexLoop && metamethod != null; i++)
			{
				if (metamethod.Type == DataType.Function || metamethod.Type == DataType.ClrFunction)
					return true;

				metamethod = GetMetamethod(metamethod, "__call");
			}

			return false;
		}

		// The handlers of the frame that xpcall last protected on this processor, and the message handler
		// (a Closure or a CallbackFunction) they carry: a script that passes the same handler again, as a
		// loop does, gets the same object.
		object m_MessageHandler;
		CallStackItemHandlers m_MessageHandlerHandlers;

		/// <summary>
		/// pcall(f, ...) or, with <paramref name="messageHandler"/>, xpcall(f, msgh, ...) with a Lua function
		/// f: the top <paramref name="argsCount"/> values, with pcall or xpcall below them. f takes that
		/// place on the value stack and gets the frame that the tail call request of the library's function
		/// would give it, with the same handlers (<see cref="CallStackItemHandlers.ProtectedCall"/>, or
		/// xpcall's with the message handler), so the call allocates no request, argument array, callbacks
		/// or handlers. Returns f's entry point, or NOT_FUSED with the stack unchanged when the first argument is
		/// not a Lua function (a C# function, a value with __call, nothing) or xpcall's second is not a
		/// function: the library's function handles those.
		/// </summary>
		private int ProtectedCallOfLuaFunction(int argsCount, int instructionPtr, int cCalls, bool messageHandler)
		{
			// The values in front of the arguments: f, and xpcall's message handler.
			int skip = messageHandler ? 2 : 1;

			if (argsCount < skip)
				return NOT_FUSED;

			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			int callee = top - argsCount;

			// The general call refuses a function of another script, inside the protected call.
			if (items[callee].Type != DataType.Function || ((Closure)items[callee].Object).OwnerScript != m_Script)
				return NOT_FUSED;

			CallStackItemHandlers handlers = CallStackItemHandlers.ProtectedCall;

			if (messageHandler)
			{
				DataType type = items[callee + 1].Type;

				if (type != DataType.Function && type != DataType.ClrFunction)
					return NOT_FUSED;

				if (!ReferenceEquals(items[callee + 1].Object, m_MessageHandler))
				{
					m_MessageHandlerHandlers = CallStackItemHandlers.ProtectedCallWithMessageHandler(items[callee + 1].ToDynValue());
					m_MessageHandler = items[callee + 1].Object;
				}

				handlers = m_MessageHandlerHandlers;
			}

			Closure closure = (Closure)items[callee].Object;
			items[callee - 1].Set(ref items[callee]);

			// Each argument is one value, as the library's function reads it (CallbackArguments.RawGet).
			for (int k = callee + skip; k < top; k++)
				items[k - skip].Set(ParameterValue(items[k]));

			m_ValueStack.RemoveLast(skip);

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.BasePointer = m_ValueStack.Count;
			frame.ArgCount = argsCount - skip;
			frame.ReturnAddress = instructionPtr;
			frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
			frame.SetFunction(closure);

			if (WriteBarrier.IsFree || handlers != null)
				frame.Handlers = handlers;

			frame.Flags = CallStackItemFlags.None;
			frame.CCalls = cCalls;
			CountNativeCall(ref frame);
			return closure.EntryPointByteCodeLocation;
		}

		/// <summary>
		/// Counts a call that Lua makes from C (pcall's or xpcall's function, the chunk of dofile, require) against
		/// the same limit as the metamethods. Without it "local function f() return pcall(f) end" filled the
		/// stack, and then each of its 65,000 pcalls copied a result one value longer than the last. The new
		/// frame is on the stack, so that pcall catches the error, as in Lua.
		/// </summary>
		private void CountNativeCall(ref CallStackItem frame)
		{
			if (++frame.CCalls >= MAX_NATIVE_NESTING)
				throw new ScriptRuntimeException("C stack overflow").WithoutLuaPosition();
		}

		// The context for library functions that ProtectedCallOfClrFunction runs; null while one is running.
		ScriptExecutionContext m_ProtectedContext;

		/// <summary>
		/// pcall and xpcall of a C# function, as the library's pcall runs it, in the frame of pcall. The arguments are read
		/// where they are, the results go to the instruction after the call, and an error that a library function
		/// raises needs no C# exception. Returns NOT_FUSED with nothing changed when the first argument is something else,
		/// or xpcall's second is not a function.
		/// </summary>
		private int ProtectedCallOfClrFunction(CallbackFunction protector, int argsCount, int instructionPtr, int cCalls,
			bool withMessageHandler, CallStackItemFlags flags)
		{
			int skip = withMessageHandler ? 2 : 1;
			int callee = m_ValueStack.Count - argsCount;

			if (argsCount < skip || m_ValueStack[callee].Type != DataType.ClrFunction)
				return NOT_FUSED;

			DynValue messageHandler = null;

			if (withMessageHandler)
			{
				if (m_ValueStack[callee + 1].Type != DataType.Function && m_ValueStack[callee + 1].Type != DataType.ClrFunction)
					return NOT_FUSED;

				messageHandler = m_ValueStack[callee + 1].ToDynValue();
			}

			ArgumentWork(argsCount - skip);

			CallbackFunction callback = (CallbackFunction)m_ValueStack[callee].Object;
			SourceRef sref = CallSource(instructionPtr);
			int depth = m_ExecutionStack.Count;
			int top = m_ValueStack.Count;

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.ClrFunction = protector;
			frame.ReturnAddress = instructionPtr;
			frame.CallingSourceRef = sref;
			frame.BasePointer = -1;
			frame.ArgCount = argsCount;
			frame.Flags = flags;
			frame.CCalls = cCalls;

			// Each argument is one value, as the library's pcall reads it (CallbackArguments.RawGet).
			for (int k = callee + skip; k < top; k++)
			{
				if (!m_ValueStack[k].IsSingle)
					m_ValueStack[k].Set(ParameterValue(m_ValueStack[k]));
			}

			ScriptExecutionContext ctx = callback.ReusesContext ? m_ProtectedContext : null;

			if (ctx == null)
				ctx = new ScriptExecutionContext(this, callback, sref) { LentForProtectedCall = callback.ReusesContext };
			else
				ctx.Reuse(callback, sref);

			m_ProtectedContext = null;
			DynValue ret = null;
			LuaValue result = LuaValue.Nil;
			ScriptRuntimeException error = null;

			try
			{
				EnterNative();

				try
				{
					ret = m_Debug.Profiler != null && --callback.ProfilerSkip < 0
						? InvokeTimed(callback, ctx, callback.ReadsArgumentsInPlace ? null : CreateArgsListForFunctionCall(argsCount - skip), CallArguments(depth), callee + skip, argsCount - skip, false)
						: callback.ReadsArgumentsInPlace
						? callback.InvokeOnStack(ctx, CallArguments(depth), m_ValueStack, callee + skip, argsCount - skip, false)
						: callback.InvokeFromProcessor(ctx, CreateArgsListForFunctionCall(argsCount - skip), false);
				}
				finally
				{
					LeaveNative();
				}

				if (--m_Debug.CallsUntilClock <= 0)
					LookAtClock();

				if (ReferenceEquals(ret, ScriptExecutionContext.ErrorInContext))
					error = (ScriptRuntimeException)TakeRaisedError();
				else
				{
					bool inContext = ReferenceEquals(ret, ScriptExecutionContext.ResultInContext);
					result = inContext ? ctx.TakeResult() : ret.ToLuaValue();

					if (m_Script.MemoryLimit != 0)
						ChargeResult(callback, result, argsCount - skip);

					if (!inContext && ret.NeedsEntering)
						EnterResult(ref ret, ref result, ref inContext);
				}
			}
			catch (ScriptRuntimeException ex)
			{
				error = ex;
				CoreLib.ErrorHandlingModule.NameTheLibrary(m_Script, callback, ex);
			}
			catch (SyntaxErrorException ex)
			{
				// A compile error raised while running (require of a broken module) is an error like any other.
				error = new ScriptRuntimeException(ex.DecoratedMessage ?? ex.Message) { ChunkName = ex.ChunkName, Line = ex.Line };
			}

			if (callback.ReusesContext)
				m_ProtectedContext = ctx;

			if (error != null)
			{
				m_Kept = default(KeptStack);
				ctx.PerformMessageDecorationBeforeUnwind(messageHandler, error);
				LibraryWork(1000); // as FillDebugData counts an error
				result = m_Script.ChargeErrorValue(error.ErrorValue).ToLuaValue();
			}

			int first = callee;

			if (error == null && (result.Type == DataType.TailCallRequest || result.Type == DataType.YieldRequest))
			{
				m_ValueStack.CropAtCount(callee - 1);
				m_ValueStack.Push(CoreLib.ErrorHandlingModule.ProtectRequest(m_Script, ret, protector.Name, messageHandler));
				m_ExecutionStack.RemoveLast();
				return Internal_CheckForTailRequests(instructionPtr);
			}
			else if (result.Object == m_ValueStack)
			{
				// Several results, above the arguments: the status takes the slot below them.
				first = ValueStack.VarArgsStart(result.Number) - 1;
			}
			else if (result.Type == DataType.Tuple)
			{
				m_ValueStack.CropAtCount(callee - 1);
				m_ValueStack.Push(DynValue.NewTupleNested(DynValue.FromBoolean(error == null), result.ToDynValue()));
				m_ExecutionStack.RemoveLast();
				return instructionPtr;
			}
			else
			{
				m_ValueStack.Resize(result.Type == DataType.Void ? callee + 1 : callee + 2);

				if (result.Type != DataType.Void)
					m_ValueStack[callee + 1].Set(result);

				StringWork(ref result);
			}

			m_ValueStack[first].Set(LuaValue.FromBoolean(error == null));
			m_ExecutionStack.RemoveLast();
			m_FirstResult = first;
			m_ResultsFunction = callee - 1;
			m_ResultsAddress = instructionPtr;
			return RESULTS_TRAP;
		}

		/// <summary>
		/// The function of <see cref="ProtectedCallOfLuaFunction"/> returned: its result on top of the value
		/// stack becomes (true, results), the tuple the continuation of pcall and xpcall builds
		/// (ErrorHandlingModule.pcall_continuation), without the continuation's context, argument list and
		/// status value: the status is the shared read-only one (docs/MIGRATING.md).
		/// </summary>
		private void ProtectedCallReturned()
		{
			DynValue result = m_ValueStack.Peek().ToDynValue();
			DynValue[] values;

			if (result.Type == DataType.Tuple)
			{
				// Each result is one value, as the continuation reads it (CallbackArguments.RawGet).
				DynValue[] results = result.Tuple;
				LibraryWork(results.Length >> 2);
				values = new DynValue[results.Length + 1];

				for (int k = 0; k < results.Length; k++)
				{
					DynValue v = results[k];

					if (v.Type == DataType.Tuple)
						v = v.Tuple.Length > 0 ? v.Tuple[0] : DynValue.Nil;

					values[k + 1] = v.Type == DataType.Void ? DynValue.Nil : v;
				}
			}
			else if (result.Type == DataType.Void)
			{
				// No result: true alone, which is one value and no tuple.
				m_ValueStack.Peek().Set(LuaValue.True);
				return;
			}
			else
			{
				values = new DynValue[2];
				values[1] = result;
			}

			values[0] = DynValue.True;
			m_ValueStack.Peek().Set(DynValue.NewTuple(values).ToLuaValue());
		}

		/// <summary>
		/// A C# function called with handlers (a continuation, pcall's error handlers, a metamethod's
		/// adjustment, or a pending frame below) returned; its frame is on top and its result on the value
		/// stack. A plain result goes through the handlers now. A tail call or a yield leaves the frame on
		/// the stack as a pending frame, without its function and arguments: the call its result asks for
		/// returns into it (<see cref="ReturnToPendingFrames"/>), and the frame's error handler catches
		/// errors raised before that, as a Lua frame's does.
		/// </summary>
		private int ClrCallWithHandlersReturned(int instructionPtr)
		{
			DataType type = m_ValueStack.Peek().Type;

			if (type == DataType.TailCallRequest || type == DataType.YieldRequest)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				frame.ArgCount = -1;
				frame.BasePointer = -1 - m_ValueStack.Count; // the request is still on the stack
				return Internal_CheckForTailRequests(instructionPtr, true);
			}

			ReturnToPendingFrames();
			return instructionPtr;
		}

		/// <summary>
		/// Pops the top frame, whose call has returned the value on top of the value stack, and passes that
		/// value through its handlers; then the same for the pending frame below, while the popped frame
		/// returns into one.
		/// </summary>
		private void ReturnToPendingFrames()
		{
			CallStackItemHandlers handlers;

			do
			{
				CallStackItem csi = m_ExecutionStack.Pop();
				handlers = csi.Handlers;
				ApplyReturnHandlers(handlers, CallLocation(ref csi, 0));
			}
			while (handlers.ReturnsToPending);
		}

		/// <summary>
		/// What the continuation or the error handler of a callback's tail call returns is a value of the script:
		/// the frame of that callback is gone. A request for a tail call is carried out here, as a call from C#, and
		/// <paramref name="result"/> becomes what it returns. One to wait or to yield cannot be. The error, or null.
		/// </summary>
		private static ScriptRuntimeException FinishRequest(ScriptExecutionContext context, ref DynValue result)
		{
			if (result != null && result.Type == DataType.TailCallRequest)
			{
				try
				{
					result = context.Finish(result);
				}
				catch (ScriptRuntimeException ex)
				{
					return ex;
				}
			}

			if (result == null || result.Type != DataType.YieldRequest)
				return null;

			return result.YieldRequest.Awaited != null ? ScriptRuntimeException.CannotWait(false) : ScriptRuntimeException.CannotYield();
		}

		/// <summary>
		/// Passes the result on top of the value stack through the handlers of the frame that returned it:
		/// its continuation, and the one-value adjustment of a metamethod call.
		/// </summary>
		private void ApplyReturnHandlers(CallStackItemHandlers handlers, SourceRef sourceRef)
		{
			if (handlers.ProtectedLuaCall)
				ProtectedCallReturned();
			else if (handlers.Continuation != null)
			{
				var context = new ScriptExecutionContext(this, handlers.Continuation, sourceRef);
				DynValue continued = handlers.Continuation.Invoke(context, new DynValue[1] { m_ValueStack.Pop().ToDynValue() });
				ScriptRuntimeException refused = FinishRequest(context, ref continued);

				if (refused != null)
					throw refused;

				PushFromHost(continued);
			}

			if (handlers.Metamethod)
			{
				ref LuaValue top = ref m_ValueStack.Peek();
				top.Set(ParameterValue(top));
			}
		}

		/// <summary>
		/// After frames were left: addresses mean the code of the innermost Lua function again.
		/// </summary>
		private void EnterTopChunk()
		{
			ByteCode chunk = ChunkAt(0);

			if (chunk != null && chunk != m_RunningChunk)
				m_RunningChunk = chunk;
		}

		/// <summary>
		/// <see cref="EnterTopChunk"/> for a return to <paramref name="returnAddress"/>: when that is in another chunk,
		/// the address for the next error moves there with it, to the call.
		/// </summary>
		private void EnterCallerChunk(int returnAddress, ref int errorPtr)
		{
			ByteCode returning = m_RunningChunk;
			Closure caller = m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().Function : null;

			// The usual case, also after a C# function.
			if (caller != null && caller.Chunk == returning)
				return;

			EnterTopChunk();

			if (m_RunningChunk != returning)
				errorPtr = returnAddress - 1;
		}

		/// <summary>
		/// Whether a call that returns to <paramref name="returnAddress"/> can take the frame of its function: a RET 1
		/// follows *exactly*, and the frame has nothing pending. An entry frame stays: the loop that runs it returns to C#
		/// when it returns, and errors unwind down to it.
		/// </summary>
		private bool IsTailCall(int returnAddress)
		{
			CodeAddress next = ReturnPoint(returnAddress);

			// the "will-be" return address is valid (we don't want to crash here)
			if (!next.Exists || next.Chunk.Code[next.Address].OpCode != OpCode.Ret || next.Chunk.Code[next.Address].NumVal != 1)
				return false;

			ref CallStackItem csi = ref m_ExecutionStack.Peek();
			return csi.ClrFunction == null && csi.Handlers == null && (csi.Flags & CallStackItemFlags.EntryPoint) == 0;
		}

		private int PerformTCO(int instructionPtr, int argsCount)
		{
			LuaValue[] args = new LuaValue[argsCount + 1];

			// Remove all cur args and func ptr
			for (int i = 0; i <= argsCount; i++)
				args[i] = m_ValueStack.Pop();

			// perform a fake RET
			CallStackItem csi = PopToBasePointer();
			int retpoint = csi.ReturnAddress;
			m_ValueStack.RemoveLast(csi.ArgCount + 1);

			// The function that left is still the one that runs, for the call instruction and the position of an error.
			// The address it returned to is in the chunk of the frame that is on top now (ReturnPoint).

			// Re-push all cur args and func ptr
			for (int i = argsCount; i >= 0; i--)
				m_ValueStack.Push(args[i]);

			return retpoint;
		}




		/// <summary>
		/// Leaves a function whose frame has no handlers: <paramref name="result"/>, one value or void, replaces the
		/// function on the value stack. Returns the address the caller goes on at.
		/// </summary>
		private int ReturnValue(ref LuaValue result)
		{
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			int basePointer = frame.BasePointer;
			int function = basePointer - frame.ArgCount - 1;
			int returnAddress = frame.ReturnAddress;

			if (m_OpenUpvalues != null)
				CloseUpvalues(basePointer);

			m_ExecutionStack.RemoveLast();
			m_ValueStack.Items[function].Set(ref result);
			m_ValueStack.RemoveLast(m_ValueStack.Count - function - 1);
			return returnAddress;
		}

		/// <summary>
		/// return a, b: leaves the function, and every caller that returns this call's results, and gives the values
		/// to the instruction that takes them. Returns the address after it, or NOT_FUSED with nothing changed when the
		/// results go to C#, to a frame with handlers or to an instruction that needs them as a tuple. The values are the
		/// top <paramref name="count"/> ones as return lists them when <paramref name="first"/> is negative, else the
		/// results of a C# function, or '...', from that slot on.
		/// </summary>
		private int FusedReturnMany(int count, int first, ref int errorPtr)
		{
			int depth = 0;

			while (true)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek(depth);

				if (frame.Handlers != null || frame.ReturnAddress < 0)
					return NOT_FUSED;

				Closure caller = m_ExecutionStack.Peek(depth + 1).Function;

				if (caller == null)
					return NOT_FUSED;

				ref CodeInstruction user = ref caller.Chunk.Code[frame.ReturnAddress];

				if (user.OpCode != OpCode.Ret)
				{
					if (!TakesResults(ref user))
						return NOT_FUSED;

					break;
				}

				depth++;
			}

			ValueStack stack = m_ValueStack;

			if (first < 0)
			{
				if (IsLongList(ref stack.Peek()))
					return NOT_FUSED;

				if (!stack.Peek().IsSingle)
					count = ExpandLastArgument(count);

				first = stack.Count - count;
			}

			int function = 0;
			int returnAddress = 0;

			for (; depth >= 0; depth--)
			{
				ref CallStackItem frame = ref m_ExecutionStack.Peek();
				function = frame.BasePointer - frame.ArgCount - 1;
				returnAddress = frame.ReturnAddress;

				if (m_OpenUpvalues != null)
					CloseUpvalues(frame.BasePointer);

				m_ExecutionStack.RemoveLast();
			}

			EnterCallerChunk(returnAddress, ref errorPtr);
			return GiveResults(function, first, count, returnAddress, m_RunningChunk.Code, ref errorPtr);
		}

		// What RESULTS_TRAP is about: the first of the results, which end at the top of the stack, the slot of the
		// function that was called and the address after the call.
		int m_FirstResult, m_ResultsFunction, m_ResultsAddress;

		/// <summary>
		/// Room on the value stack for <paramref name="count"/> results of the running library function, from
		/// <paramref name="first"/> in the array it returns. The function writes all of them and then returns
		/// ResultInContext.
		/// </summary>
		internal LuaValue[] ReserveResults(int count, out int first)
		{
			first = m_ValueStack.Count;
			m_ValueStack.Resize(first + count);
			CallResult.Set(m_ValueStack.VarArgs(first, count));
			return m_ValueStack.Items;
		}

		/// <summary>
		/// Takes away what a callback reserved above <paramref name="top"/> with ScriptExecutionContext.Return(x, y)
		/// and did not return: it returned another value, or called Return again. The results it did return, if they
		/// are on the stack, move down to <paramref name="top"/>.
		/// </summary>
		private LuaValue DropAbandonedResults(int top, bool inContext, LuaValue result)
		{
			if (inContext && result.Object == m_ValueStack)
			{
				int first = ValueStack.VarArgsStart(result.Number);
				int count = m_ValueStack.Count - first;
				Array.Copy(m_ValueStack.Items, first, m_ValueStack.Items, top, count);
				m_ValueStack.CropAtCount(top + count);
				return m_ValueStack.VarArgs(top, count);
			}

			m_ValueStack.CropAtCount(top);
			CallResult.SetNil();
			return result;
		}

		/// <summary>
		/// Takes the values from <paramref name="first"/> on off the value stack, as one value with an array of its own.
		/// </summary>
		internal LuaValue TakeResultList(int first)
		{
			int count = m_ValueStack.Count - first;
			ValueStack list = new ValueStack(count, count);
			Array.Copy(m_ValueStack.Items, first, list.Items, 0, count);
			list.Count = count;
			m_ValueStack.CropAtCount(first);
			return list.VarArgs(0, count);
		}

		/// <summary>
		/// The result a library function left with Return or ReserveResults, for another C# function.
		/// </summary>
		internal LuaValue TakeResultOffStack()
		{
			LuaValue result = CallResult;
			CallResult.SetNil();
			return result.Object == m_ValueStack ? TakeResultList(ValueStack.VarArgsStart(result.Number)) : result;
		}

		/// <summary>
		/// Gives the results of a C# function to the instruction after its call, or to the one after the calls of
		/// the functions that return them, as <see cref="FusedReturnMany"/> does. Any other instruction gets one
		/// value that stands for them all.
		/// </summary>
		private int UseResults(ref int errorPtr)
		{
			EnterCallerChunk(m_ResultsAddress, ref errorPtr);
			CodeInstruction[] code = m_RunningChunk.Code;

			if (m_Debug.Watcher == null)
			{
				ref CodeInstruction user = ref code[m_ResultsAddress];
				int count = m_ValueStack.Count - m_FirstResult;

				if (TakesResults(ref user))
					return GiveResults(m_ResultsFunction, m_FirstResult, count, m_ResultsAddress, code, ref errorPtr);

				if (user.OpCode == OpCode.Ret)
				{
					int next = FusedReturnMany(count, m_FirstResult, ref errorPtr);

					if (next != NOT_FUSED)
						return next;
				}
			}

			LuaValue list = TakeResultList(m_FirstResult);
			m_ValueStack.CropAtCount(m_ResultsFunction);
			m_ValueStack.Push(list);
			return m_ResultsAddress;
		}

		/// <summary>
		/// Whether a value stands for so many values, of table.unpack for example, that they stay off the value stack.
		/// </summary>
		private static bool IsLongList(ref LuaValue v)
		{
			return v.Type == DataType.Tuple && ListLength(ref v) > 250;
		}

		private static int ListLength(ref LuaValue tuple)
		{
			return tuple.Object is ValueStack ? ValueStack.VarArgsCount(tuple.Number) : tuple.TupleValue.Tuple.Length;
		}

		/// <summary>
		/// Whether <see cref="GiveResults"/> knows what an instruction does with the results of a call.
		/// </summary>
		private static bool TakesResults(ref CodeInstruction user)
		{
			switch (user.FusedOpCode)
			{
				case OpCode.StoreManyF:
				case OpCode.RegResume:
					return true;
				case OpCode.Call:
				case OpCode.IterCall:
				case OpCode.ThisCall:
					return user.NumVal > 0; // f()() calls the first result
				case OpCode.MoveF:
					return (user.NumVal3 & InstructionFusion.TableLocal) == 0;
				case OpCode.Pop:
				case OpCode.TblInitI:
					return user.NumVal == 1;
				case OpCode.ToClose:
					return user.NumVal2 == -1; // the one of a generic for in Lua 5.5, before its IterPrep

				// These use the value on top of the stack, one value: the first result.
				case OpCode.JLt:
				case OpCode.JLe:
				case OpCode.JEq:
				case OpCode.AddF:
				case OpCode.SubF:
				case OpCode.MulF:
				case OpCode.DivF:
				case OpCode.ModF:
				case OpCode.PowF:
				case OpCode.JLtI:
				case OpCode.JLeI:
				case OpCode.JEqI:
				case OpCode.AddI:
				case OpCode.SubI:
				case OpCode.MulI:
				case OpCode.DivI:
				case OpCode.ModI:
				case OpCode.PowI:
					return user.NumVal3 >> InstructionFusion.PopShift > 0;
				case OpCode.TestF:
				case OpCode.GetFieldF:
				case OpCode.GetIndexF:
				case OpCode.SelfF:
					return (user.NumVal3 & (InstructionFusion.TableLocal | InstructionFusion.TableUpvalue)) == 0;
				case OpCode.Scalar:
				case OpCode.Not:
				case OpCode.Jf:
				case OpCode.JfOrPop:
				case OpCode.JtOrPop:
				case OpCode.Concat:
				case OpCode.Less:
				case OpCode.LessEq:
				case OpCode.Eq:
				case OpCode.Add:
				case OpCode.Sub:
				case OpCode.Mul:
				case OpCode.Div:
				case OpCode.Mod:
				case OpCode.Power:
				case OpCode.StackI:
				case OpCode.IndexN:
				case OpCode.IterPrep:
				case OpCode.IterPrepLuau:
					return true;
				default: // Index too: userdata[f()] passes every result to the indexer
					return false;
			}
		}

		/// <summary>
		/// Runs the instruction at <paramref name="address"/>, which takes the results of a call that has returned:
		/// <paramref name="count"/> values on the value stack from <paramref name="first"/>, above the slot of the
		/// function that was called; at least one. Each counts as one value. Returns the address after it. For an
		/// instruction that uses one value, it leaves the first one and returns its address.
		/// </summary>
		private int GiveResults(int function, int first, int count, int address, CodeInstruction[] code, ref int errorPtr)
		{
			// Every result is copied, as the arguments of a call are. The host's interrupt handler can call Lua, which can
			// move the stack.
			if (count >= 64)
				LibraryWork(count >> 2);

			ValueStack stack = m_ValueStack;
			LuaValue[] items = stack.Items;
			int basePointer = CurrentBasePointer();
			ref CodeInstruction user = ref code[address];

			for (int k = first; k < first + count; k++)
			{
				if (!items[k].IsSingle)
					items[k].Set(ParameterValue(items[k]));
			}

			switch (user.FusedOpCode)
			{
				case OpCode.RegResume:
					// Register code: the values take the place of the function in the frame of register code.
					for (int k = 0; k < count; k++)
						items[function + k] = items[first + k];

					stack.CropAtCount(function + count);
					m_ExecutionStack.Peek().Results = count + 1;
					return address;
				case OpCode.StoreManyF:
					for (int p = address; p < address + user.NumVal3; p++)
						items[basePointer + code[p].Slot].Set(code[p].NumVal2 < count ? items[first + code[p].NumVal2] : LuaValue.Nil);

					stack.CropAtCount(function);
					return user.Next;
				case OpCode.MoveF:
					items[basePointer + user.Target].Set(count > 0 ? items[first] : LuaValue.Nil);
					stack.CropAtCount(function);
					return user.Next;
				case OpCode.Pop:
					stack.CropAtCount(function);
					return address + 1;
				case OpCode.ToClose:
				case OpCode.IterPrep:
				case OpCode.IterPrepLuau:
					// for ... in pairs(t): the first three results are what the loop keeps on the stack. In Lua 5.5 a
					// ToClose stands before the IterPrep, and the fourth result waits to be closed. DumpCheck holds a
					// dump to that pair.
					bool closing = user.OpCode == OpCode.ToClose;

					if ((closing ? code[address + 1].NumVal : user.NumVal) == 1 && (items[first].Type == DataType.Function || items[first].Type == DataType.ClrFunction))
					{
						if (closing)
						{
							if (count > 3)
								AddPendingClose(user.NumVal, ref items[first + 3]);

							address++;
						}

						LuaValue s = count > 1 ? items[first + 1] : LuaValue.Nil, var = count > 2 ? items[first + 2] : LuaValue.Nil;
						items[function].Set(ref items[first]);
						stack.Resize(function + 3);
						items = stack.Items;
						items[function + 1].Set(s);
						items[function + 2].Set(var);
						return address + 1;
					}

					// anything else, as one value for IterPrep
					LuaValue list = TakeResultList(first);
					stack.CropAtCount(function);
					stack.Push(list);
					return address;
				case OpCode.TblInitI:
				case OpCode.Call:
				case OpCode.IterCall:
				case OpCode.ThisCall:
					break;
				default:
					items[function].Set(ref items[first]);
					stack.CropAtCount(function + 1);
					return address;
			}

			errorPtr = address + 1;

			if (user.OpCode == OpCode.TblInitI)
			{
				// {f()}: the table is below the function.
				Table table = (Table)items[function - 1].Object;
				table.InitLastArrayKeys(items, first, count);
				table.EndArrayKeys();
				stack.CropAtCount(function);
				return address + 1;
			}

			// g(x, f()): the results are the last arguments. Without any, the argument before them is the last one,
			// and still passes one value.
			for (int k = 0; k < count; k++)
				items[function + k].Set(ref items[first + k]);

			stack.CropAtCount(function + count);
			int argCount = user.NumVal - 1 + count;

			if (count == 0 && argCount > 0)
				stack.Peek().Set(ParameterValue(stack.Peek()));

			return Internal_ExecCall(argCount, address + 1, null, null, user.OpCode == OpCode.ThisCall, address);
		}

		private int ExecRet(int values, int address, ref int errorPtr)
		{
			CallStackItemHandlers handlers;
			SourceRef returned = null;
			int retpoint = 0;
			ref LuaValue result = ref m_ValueStack.Peek();

			// The usual return of one value or none.
			if (m_ExecutionStack.Peek().Handlers == null)
			{
				LuaValue none = LuaValue.Void;

				if (values == 0)
					return ReturnValue(ref none);
				else if ((result.IsSingle && result.Type <= DataType.ClrFunction) || result.Type == LuaValue.IntegerType)
					return ReturnValue(ref result);
				else if (result.Object == m_ValueStack)
				{
					// return ...: the values are in this frame, below its locals.
					int first = ValueStack.VarArgsStart(result.Number);
					int count = ValueStack.VarArgsCount(result.Number);

					if (count == 1)
						return ReturnValue(ref m_ValueStack[first]);

					if (count > 0 && count <= 250 && m_Debug.Watcher == null)
					{
						int next = FusedReturnMany(count, first, ref errorPtr);

						if (next != NOT_FUSED)
							return next;
					}
				}
			}

			if (values == 0)
			{
				handlers = PopScriptFrame(out retpoint);
				m_ValueStack.Push(LuaValue.Void);
			}
			else if (values == 1)
			{
				var retval = m_ValueStack.Pop();

				// return ...: the values live in this frame. One value is returned as it is; none or several
				// as the DynValue the '...' local used to hold. (The values of table.unpack do not: see there.)
				if (retval.Object == m_ValueStack)
				{
					retval = ValueStack.VarArgsCount(retval.Number) == 1
						? m_ValueStack.Items[ValueStack.VarArgsStart(retval.Number)]
						: retval.ToDynValue().ToLuaValue();
				}

				handlers = PopScriptFrame(out retpoint);
				m_ValueStack.Push(retval);

				if (retval.Type == DataType.TailCallRequest || retval.Type == DataType.YieldRequest)
				{
					returned = GetCurrentSourceRef(address);
					EnterCallerChunk(retpoint, ref errorPtr);
					retpoint = Internal_CheckForTailRequests(retpoint);
				}
			}
			else
			{
				throw new InternalErrorException("RET supports only 0 and 1 ret val scenarios");
			}

			if (handlers != null)
			{
				if (handlers.ProtectedLuaCall && retpoint >= 0 && TakesResults(ref ChunkAt(0).Code[retpoint]) && !IsLongList(ref m_ValueStack.Peek()))
				{
					// pcall: true and the results.
					LuaValue results = m_ValueStack.Pop();
					int count = 2;
					m_ValueStack.Push(LuaValue.True);
					m_ValueStack.Push(results);
					EnterCallerChunk(retpoint, ref errorPtr);

					if (!results.IsSingle)
						count = ExpandLastArgument(count);

					int function = m_ValueStack.Count - count;
					return GiveResults(function, function, count, retpoint, m_RunningChunk.Code, ref errorPtr);
				}

				// The function is still the one that runs, for the position of an error of its handlers.
				ApplyReturnHandlers(handlers, returned ?? GetCurrentSourceRef(address));

				if (handlers.ReturnsToPending)
					ReturnToPendingFrames();
			}

			return retpoint;
		}



		/// <summary>Marks an error that a C# function raised which another one asked for (__tostring = math.sin). False.</summary>
		/// <remarks>
		/// A filter and not a catch block that throws again: since .NET 9 such a block keeps about 15 KB of the stack until
		/// the exception is finally caught. C# functions that call each other 200 levels deep then need 3 MB, HasStackLeft
		/// leaves 128 KB, and the process ends. So no code that can be on the stack once per level may throw inside a catch
		/// block. NativeStackGuardTests.NativeStack_OnASmallStack has them all.
		/// </remarks>
		internal static bool HasNoLuaPosition(ScriptRuntimeException ex)
		{
			if (ex.Decoration == null)
				ex.NoLuaPosition = true;

			return false;
		}

		private int Internal_CheckForTailRequests(int instructionPtr, bool returnsToPending = false)
		{
			ref LuaValue tail = ref m_ValueStack.Peek(0);

			if (tail.Type == DataType.TailCallRequest)
			{
				TailCallData tcd = tail.TupleValue.TailCallData;

				m_ValueStack.RemoveLast(); // discard tail call request

				m_ValueStack.Push(tcd.Function);

				for (int ii = 0; ii < tcd.Args.Length; ii++)
					m_ValueStack.Push(tcd.Args[ii].ToLuaValue(m_Script));

				int depth = m_ExecutionStack.Count;
				int next;

				// A C# function that ends in a tail call of a C# function recurses here.
				EnterNative();

				try
				{
					next = Internal_ExecCall(tcd.Args.Length, instructionPtr, tcd.ErrorHandler, tcd.Continuation, false, NO_CALL, tcd.ErrorHandlerBeforeUnwind,
						false, returnsToPending);
				}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
				catch (ScriptRuntimeException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
				{
					HasNoLuaPosition(ex);
					throw;
				}
#else
				catch (ScriptRuntimeException ex) when (HasNoLuaPosition(ex))
				{
					throw; // not reached: the filter only looks
				}
#endif
				finally
				{
					LeaveNative();
				}

				// The C# function is gone, so the call instruction does not name this callee (debug.getinfo).
				if (tcd.Continuation == null && m_ExecutionStack.Count > depth)
					m_ExecutionStack.Peek().Flags |= CallStackItemFlags.TailCall;

				if (tcd.CountsAsNativeCall)
					CountNativeCall(ref m_ExecutionStack.Peek());

				return next;
			}
			else if (tail.Type == DataType.YieldRequest)
			{
				m_SavedInstructionPtr = instructionPtr;
				return YIELD_SPECIAL_TRAP;
			}


			return instructionPtr;
		}



		private int JumpBool(ref CodeInstruction i, bool expectedValueForJump, int instructionPtr)
		{
			ref LuaValue op = ref m_ValueStack.Peek();
			bool value = op.IsSingle ? op.CastToBool() : op.ToScalar().CastToBool();
			m_ValueStack.RemoveLast();

			if (value == expectedValueForJump)
				return i.NumVal;

			return instructionPtr;
		}

		private int ExecShortCircuitingOperator(ref CodeInstruction i, int instructionPtr)
		{
			bool expectedValToShortCircuit = i.OpCode == OpCode.JtOrPop;

			LuaValue op = m_ValueStack.Peek().ToScalar();

			if (op.CastToBool() == expectedValToShortCircuit)
			{
				return i.NumVal;
			}
			else
			{
				m_ValueStack.RemoveLast();
				return instructionPtr;
			}
		}


		private int ExecArithmetic(OpCode op, int instructionPtr)
		{
			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			ref LuaValue l = ref items[top - 2];
			ref LuaValue r = ref items[top - 1];
			double ln, rn;

			// Numbers first, in place: the result replaces the left operand, and the right operand's slot
			// holds no object, so it needs no clearing. Strings that convert to numbers next; then metamethods.
			if (l.Type == DataType.Number && r.Type == DataType.Number)
			{
				ln = l.Number;
				rn = r.Number;
			}
			else
			{
				if (m_Lua55 || l.Type == LuaValue.IntegerType || r.Type == LuaValue.IntegerType)
					return ExecArithmetic55(op, instructionPtr);

				LuaValue ls = l.ToScalar();
				LuaValue rs = r.ToScalar();
				StringWork(ref ls);
				StringWork(ref rs);
				double? lc = ls.CastToNumber();
				double? rc = rs.CastToNumber();

				if (!lc.HasValue || !rc.HasValue)
				{
					m_ValueStack.RemoveLast(2);
					int ip = Internal_InvokeBinaryMetaMethod(ls, rs, ArithmeticEvent(op), ArithmeticBit(op), instructionPtr);
					if (ip != -1) return ip;

					// Lua blames the first operand that does not convert to a number.
					LuaValue wrong = lc.HasValue ? rs : ls;
					return Raise(NamedTypeError(ArithmeticOperation, wrong.Type, instructionPtr - 1, lc.HasValue ? 0 : 1)
						?? ScriptRuntimeException.ArithmeticOnNonNumber(wrong.ToDynValue()));
				}

				ln = lc.Value;
				rn = rc.Value;
				r = LuaValue.Nil;
			}

			double result;

			switch (op)
			{
				case OpCode.Add: result = ln + rn; break;
				case OpCode.Sub: result = ln - rn; break;
				case OpCode.Mul: result = ln * rn; break;
				case OpCode.Div: result = ln / rn; break;
				case OpCode.Mod: result = Modulo(ln, rn); break;
				case OpCode.FloorDiv: result = Math.Floor(ln / rn); break;
				default: result = Power(ln, rn); break;
			}

			l.SetNumber(result);
			m_ValueStack.Count = top - 1;
			return instructionPtr;
		}

		private static string ArithmeticEvent(OpCode op)
		{
			switch (op)
			{
				case OpCode.Add: return "__add";
				case OpCode.Sub: return "__sub";
				case OpCode.Mul: return "__mul";
				case OpCode.Div: return "__div";
				case OpCode.Mod: return "__mod";
				case OpCode.FloorDiv: return "__idiv";
				default: return "__pow";
			}
		}

		private static int ArithmeticBit(OpCode op)
		{
			switch (op)
			{
				case OpCode.Add: return MetaAdd;
				case OpCode.Sub: return MetaSub;
				case OpCode.Mul: return MetaMul;
				case OpCode.Div: return MetaDiv;
				case OpCode.Mod: return MetaMod;
				case OpCode.FloorDiv: return MetaIDiv;
				default: return MetaPow;
			}
		}

		/// <summary>
		/// a ^ b as C computes it. Unity's Mono and IL2CPP give nan for 1 ^ nan, nan ^ 0 and -1 ^ inf, and 0 for a -0:
		/// always 0 or nan, so only those are looked at again. A call of its own, for the inlining of the loops.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static double Power(double a, double b)
		{
			if (b == 2) // as real Lua does since 5.4: the square is what scripts ask for most
				return a * a;

			double p = Math.Pow(a, b);

			if (p == 0)
				return Math.Abs(b % 2) == 1 && (a < 0 || a == 0 && 1 / a < 0) ? -0.0 : p;

			return double.IsNaN(p) && (b == 0 || a == 1 || a == -1 && double.IsInfinity(b)) ? 1 : p;
		}

		/// <summary>
		/// Lua 5.2 modulo (manual 3.4.1): a - floor(a/b)*b, so the result has the sign of the divisor.
		/// </summary>
		internal static double Modulo(double a, double b)
		{
			return a - Math.Floor(a / b) * b;
		}

		private int ExecNeg(ref CodeInstruction i, int instructionPtr)
		{
			ref LuaValue top = ref m_ValueStack.Peek();

			if (top.Type == DataType.Number)
			{
				top.Number = -top.Number;
				return instructionPtr;
			}

			if (m_Lua55 || top.Type == LuaValue.IntegerType)
				return ExecUnary55(OpCode.Neg, instructionPtr);

			LuaValue r = m_ValueStack.Pop().ToScalar();
			StringWork(ref r);
			double? rn = r.CastToNumber();

			if (rn.HasValue)
			{
				m_ValueStack.Push(LuaValue.FromNumber(-rn.Value));
				return instructionPtr;
			}
			else
			{
				int ip = Internal_InvokeUnaryMetaMethod(r, "__unm", MetaUnm, instructionPtr);
				if (ip != -1) return ip;
				else return Raise(NamedTypeError(ArithmeticOperation, r.Type, instructionPtr - 1, 0)
					?? ScriptRuntimeException.ArithmeticOnNonNumber(r.ToDynValue()));
			}
		}


		private int ExecEq(ref CodeInstruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();
			LuaValue l = m_ValueStack.Pop().ToScalar();

			// Same type, not a table or userdata: no metamethod can apply.
			if (r.Type == l.Type && r.Type != DataType.Table && r.Type != DataType.UserData)
			{
				m_ValueStack.Push(LuaValue.FromBoolean(r.Type == DataType.String
					? StringEquals((string)l.Object, (string)r.Object)
					: LuaValue.RawEquals(ref l, ref r)));
				return instructionPtr;
			}

			// first we do a brute force equals over the references
			if (r.Type == l.Type && ReferenceEquals(r.Object, l.Object))
			{
				m_ValueStack.Push(LuaValue.True);
				return instructionPtr;
			}

			// then if they are userdatas, attempt meta
			if (l.Type == DataType.UserData || r.Type == DataType.UserData)
			{
				int equal = ObjectsEqual(ref l, ref r);

				if (equal >= 0)
				{
					m_ValueStack.Push(LuaValue.FromBoolean(equal != 0));
					return instructionPtr;
				}

				int ip = Internal_InvokeBinaryMetaMethod(l, r, "__eq", MetaEq, instructionPtr);
				if (ip != -1) return ip;
			}

			// then if types are different, ret false
			if (r.Type != l.Type)
			{
				if (l.Type == LuaValue.IntegerType || r.Type == LuaValue.IntegerType)
					m_ValueStack.Push(LuaValue.FromBoolean(LuaValue.RawEquals(ref l, ref r)));
				else if ((l.Type == DataType.Nil && r.Type == DataType.Void) || (l.Type == DataType.Void && r.Type == DataType.Nil))
					m_ValueStack.Push(LuaValue.True);
				else
					m_ValueStack.Push(LuaValue.False);

				return instructionPtr;
			}

			// then attempt metatables for tables: Lua 5.2's get_equalTM takes __eq from the same metatable, or from
			// two whose __eq fields are the same value (classes that copy one __eq into each metatable).
			if (l.Type == DataType.Table)
			{
				Table ml = GetMetatable(l);
				Table mr = ml != null ? GetMetatable(r) : null;

				// Since Lua 5.3 the __eq of either operand is called, the first operand's first.
				if (m_Lua55 || (mr != null && (ml == mr || SameEqHandler(ml, mr))))
				{
					int ip = Internal_InvokeBinaryMetaMethod(l, r, "__eq", MetaEq, instructionPtr);
					if (ip != -1) return ip;
				}
			}

			// else perform standard comparison
			m_ValueStack.Push(LuaValue.FromBoolean(LuaValue.RawEquals(ref r, ref l)));
			return instructionPtr;
		}

		/// <summary>
		/// Two objects are equal, by Equals of the first: 1, or not: 0. -1 when a metamethod has to say it.
		/// </summary>
		private static int ObjectsEqual(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type != DataType.UserData || r.Type != DataType.UserData)
				return -1;

			UserData first = (UserData)l.Object;
			var descriptor = first.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
			bool equal;

			if (descriptor == null || !descriptor.TryEquals(first, (UserData)r.Object, out equal))
				return -1;

			return equal ? 1 : 0;
		}

		private static bool SameEqHandler(Table ml, Table mr)
		{
			DynValue a = ml.RawGet("__eq");
			DynValue b = mr.RawGet("__eq");

			if (a == null || b == null || a.IsNil())
				return false;

			LuaValue la = a.ToLuaValue(), lb = b.ToLuaValue();
			return LuaValue.RawEquals(ref la, ref lb);
		}

		private int ExecLess(ref CodeInstruction i, int instructionPtr)
		{
			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			ref LuaValue l = ref items[top - 2];
			ref LuaValue r = ref items[top - 1];

			if (l.Type == DataType.Number && r.Type == DataType.Number)
			{
				l.SetBoolean(l.Number < r.Number);
				m_ValueStack.Count = top - 1;
				return instructionPtr;
			}

			LuaValue rs = m_ValueStack.Pop().ToScalar();
			LuaValue ls = m_ValueStack.Pop().ToScalar();

			if (ls.Type == DataType.Number && rs.Type == DataType.Number)
			{
				m_ValueStack.Push(LuaValue.FromBoolean(ls.Number < rs.Number));
			}
			else if (IsNumber(ls.Type) && IsNumber(rs.Type))
			{
				m_ValueStack.Push(LuaValue.FromBoolean(NumberLess(ref ls, ref rs)));
			}
			else if (ls.Type == DataType.String && rs.Type == DataType.String)
			{
				CompareWork((string)ls.Object, (string)rs.Object);
				m_ValueStack.Push(LuaValue.FromBoolean(string.CompareOrdinal((string)ls.Object, (string)rs.Object) < 0));
			}
			else
			{
				int ip = Internal_InvokeBinaryMetaMethod(ls, rs, "__lt", MetaLt, instructionPtr);
				if (ip == -1)
					return Raise(ScriptRuntimeException.CompareInvalidType(ls.ToDynValue(), rs.ToDynValue(), m_Lua55));
				else
					return ip;
			}

			return instructionPtr;
		}

		private int ExecLessEq(ref CodeInstruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();
			LuaValue l = m_ValueStack.Pop().ToScalar();

			if (l.Type == DataType.Number && r.Type == DataType.Number)
			{
				m_ValueStack.Push(LuaValue.False);
				m_ValueStack.Push(LuaValue.FromBoolean(l.Number <= r.Number));
			}
			else if (IsNumber(l.Type) && IsNumber(r.Type))
			{
				m_ValueStack.Push(LuaValue.False);
				m_ValueStack.Push(LuaValue.FromBoolean(NumberLessEq(ref l, ref r)));
			}
			else if (l.Type == DataType.String && r.Type == DataType.String)
			{
				CompareWork((string)l.Object, (string)r.Object);
				m_ValueStack.Push(LuaValue.False);
				m_ValueStack.Push(LuaValue.FromBoolean(string.CompareOrdinal((string)l.Object, (string)r.Object) <= 0));
			}
			else
			{
				int ip = Internal_InvokeBinaryMetaMethod(l, r, "__le", MetaLe, instructionPtr, LuaValue.False);
				if (ip == -1)
				{
					// Lua 5.4 dropped "a <= b is not (b < a)".
					if (!m_Lua55)
						ip = Internal_InvokeBinaryMetaMethod(r, l, "__lt", MetaLt, instructionPtr, LuaValue.True);

					if (ip == -1)
						return Raise(ScriptRuntimeException.CompareInvalidType(l.ToDynValue(), r.ToDynValue(), m_Lua55));
					else
						return ip;
				}
				else
					return ip;
			}

			return instructionPtr;
		}

		private int ExecLen(ref CodeInstruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();

			if (r.Type == DataType.String)
			{
				m_ValueStack.Push(LuaValue.FromNumber(((string)r.Object).Length));

				if (m_Lua55)
					LengthToInteger();
			}
			else
			{
				int ip = Internal_InvokeUnaryMetaMethod(r, "__len", MetaLen, instructionPtr);
				if (ip != -1)
					return ip;
				else if (r.Type == DataType.Table)
				{
					m_ValueStack.Push(LuaValue.FromNumber(((Table)r.Object).Length));

					if (m_Lua55)
						LengthToInteger();
				}

				else return Raise(NamedTypeError("get length of", r.Type, instructionPtr - 1, 0, TypeName(ref r))
					?? ScriptRuntimeException.LenOnInvalidType(r.ToDynValue()));
			}

			return instructionPtr;
		}


		// 'score ' .. n: the characters of both in one buffer, so that the text of the number is no garbage. Null for what is not that.
		private string JoinNumber(ref LuaValue l, ref LuaValue r)
		{
			if (l.Type == DataType.String && l.Object != null)
				return r.Type != DataType.String ? NumberFormatting.Concat(m_Script.JoinBuffer(), (string)l.Object, ref r, false, m_Lua55) : null;

			return r.Type == DataType.String && r.Object != null ? NumberFormatting.Concat(m_Script.JoinBuffer(), (string)r.Object, ref l, true, m_Lua55) : null;
		}

		private int ExecConcat(ref CodeInstruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();
			LuaValue l = m_ValueStack.Pop().ToScalar();

			string joined = JoinNumber(ref l, ref r);

			if (joined != null)
			{
				NewString(joined.Length);
				m_ValueStack.PushObject(DataType.String, joined);
				return instructionPtr;
			}

			string rs = r.CastToString();
			string ls = l.CastToString();

			if (m_Lua55)
			{
				if (r.Type == DataType.Number) rs = NumberFormatting.ToLua55String(r.Number);
				if (l.Type == DataType.Number) ls = NumberFormatting.ToLua55String(l.Number);
			}

			if (rs != null && ls != null)
			{
				// '' .. s is s itself.
				if (m_Script.MemoryLimit != 0 && (ls.Length == 0 || rs.Length == 0))
					StringWork(ls.Length + rs.Length);
				else
					NewString(ls.Length + rs.Length);

				m_ValueStack.PushObject(DataType.String, CoreLib.StringLib.LongText.Concat(ls, rs));
				return instructionPtr;
			}
			else
			{
				int ip = Internal_InvokeBinaryMetaMethod(l, r, "__concat", MetaConcat, instructionPtr);
				if (ip != -1) return ip;
				else return Raise(NamedTypeError("concatenate", ls == null ? l.Type : r.Type, instructionPtr - 1, ls == null ? 1 : 0, ls == null ? TypeName(ref l) : TypeName(ref r))
					?? ScriptRuntimeException.ConcatOnNonString(l.ToDynValue(), r.ToDynValue()));
			}

		}


		private void ExecTblInitI(ref CodeInstruction i)
		{
			// stack: tbl - val
			LuaValue val = m_ValueStack.Pop();
			LuaValue tbl = m_ValueStack.Peek();

			if (tbl.Type != DataType.Table)
				throw new InternalErrorException("Unexpected type in table ctor : {0}", tbl);

			ValueStack varArgs = val.Object as ValueStack;

			if (varArgs != null && val.Type == DataType.Tuple && i.NumVal != 0)
			{
				// {...}: the values in place, without a tuple.
				((Table)tbl.Object).InitLastArrayKeys(varArgs.Items, ValueStack.VarArgsStart(val.Number), ValueStack.VarArgsCount(val.Number));
			}
			else if (i.NumVal == 0 || val.Type != DataType.Void) // a last f() that returned nothing adds nothing
			{
				((Table)tbl.Object).InitNextArrayKeys(val, i.NumVal != 0);
			}

			if (i.NumVal != 0)
			{
				((Table)tbl.Object).EndArrayKeys();
				ListWork(ref val);
			}
		}

		private void ExecTblInitN(ref CodeInstruction i)
		{
			// stack: tbl - key - val
			LuaValue val = m_ValueStack.Pop();
			LuaValue key = m_ValueStack.Pop().ToScalar(); // [f()] is the first value f returned
			LuaValue tbl = m_ValueStack.Peek();

			if (tbl.Type != DataType.Table)
				throw new InternalErrorException("Unexpected type in table ctor : {0}", tbl);

			// { x = v } has the same key object every time. The cache keeps it, so not { [s] = v } with a long s.
			if (key.Type == DataType.String && (m_RunningChunk.Fields[i.Ref].Cache != null || ((string)key.Object).Length < 64))
			{
				FieldCache cache = InitCache(i.Ref, key.Object);

				if (cache.IsFor(key.Object))
				{
					cache.Add((Table)tbl.Object, val.ToScalar());
					return;
				}
			}

			StringWork(ref key); // the table hashes the key
			TableSet((Table)tbl.Object, ref key, val.ToScalar());
		}

		/// <summary>
		/// t[key] without metamethods.
		/// </summary>
		private static LuaValue TableGet(Table t, ref LuaValue key)
		{
			return t.RawGetValue(ref key);
		}

		/// <summary>
		/// t[key] = value without metamethods.
		/// </summary>
		private static void TableSet(Table t, ref LuaValue key, LuaValue value)
		{
			t.SetValue(ref key, value);
		}

		/// <summary>
		/// The inline cache of the field site <paramref name="site"/>, whose key is a string.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private FieldCache CacheOf(int site)
		{
			ref FieldSite field = ref m_RunningChunk.Fields[site];
			return field.Cache ?? NewCache(ref field);
		}

		/// <summary>
		/// The inline cache of a TblInitN, whose key is the string <paramref name="key"/> now.
		/// </summary>
		private FieldCache InitCache(int site, object key)
		{
			ref FieldSite field = ref m_RunningChunk.Fields[site];
			return field.Cache ?? (field.Cache = new FieldCache((string)key));
		}

		private static FieldCache NewCache(ref FieldSite field)
		{
			return field.Cache = new FieldCache(field.Key.String);
		}

		// The key of the stack instruction and its cache, null for one that is on the stack. Only a string has a cache.
		private DynValue ConstantKey(ref CodeInstruction i, out FieldCache cache)
		{
			cache = null;

			if (i.Ref < 0)
				return null;

			ref FieldSite field = ref m_RunningChunk.Fields[i.Ref];
			cache = field.Cache ?? (field.Key.Type == DataType.String ? NewCache(ref field) : null);
			return field.Key;
		}

		private int ExecIndexSet(ref CodeInstruction i, int instructionPtr)
		{
			FieldCache cache;
			DynValue key = ConstantKey(ref i, out cache);
			return IndexSet(i.OpCode == OpCode.IndexSetN ? IndexKind.Name : i.OpCode == OpCode.IndexSetL ? IndexKind.Several : IndexKind.Value,
				key, cache, i.NumVal, i.NumVal2, instructionPtr);
		}

		/// <summary>
		/// t[k] = v: the table is on top of the stack, the key above it when <paramref name="constantKey"/> is null, the value (or
		/// the tuple with it at <paramref name="tupleidx"/>) <paramref name="stackofs"/> values below them.
		/// </summary>
		private int IndexSet(IndexKind kind, DynValue constantKey, FieldCache cache, int stackofs, int tupleidx, int instructionPtr)
		{
			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here

			// One value for a field or an array element that has a value already: it is replaced in place.
			if (tupleidx == 0 && (cache != null || (constantKey == null && kind != IndexKind.Several)))
			{
				int popped = (cache != null) ? 1 : 2;
				ref LuaValue stored = ref m_ValueStack.Peek(stackofs + popped);
				ref LuaValue table = ref m_ValueStack.Peek(popped - 1);

				if (table.Type == DataType.Table && stored.IsSingle && stored.Type != DataType.Nil)
				{
					if (cache != null)
					{
						if (cache.TrySetCached((Table)table.Object, ref stored))
						{
							m_ValueStack.RemoveLast();
							return instructionPtr;
						}
					}
					else
					{
						ref LuaValue key = ref m_ValueStack.Peek();
						Table array = (Table)table.Object;

						if (key.Type == DataType.Number)
						{
							bool done = array.TrySetArrayValue(key.Number, ref stored);

							// Without a metatable there is no __newindex to find for a key without a value.
							if (!done && array.MetaTable == null)
							{
								array.SetValue(ref key, stored);
								done = true;
							}

							if (done)
							{
								m_ValueStack.RemoveLast(2);
								return instructionPtr;
							}
						}
						else if (key.Type == LuaValue.IntegerType)
						{
							bool done = array.TrySetArrayValue(key.Integer, ref stored);

							if (!done && array.MetaTable == null)
							{
								array.SetValue(ref key, stored);
								done = true;
							}

							if (done)
							{
								m_ValueStack.RemoveLast(2);
								return instructionPtr;
							}
						}
					}
				}
			}

			bool isNameIndex = kind == IndexKind.Name;
			bool isMultiIndex = kind == IndexKind.Several;
			LuaValue originalIdx = constantKey != null ? constantKey.ToLuaValue() : m_ValueStack.Pop();
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = m_ValueStack.Pop().ToScalar();
			LuaValue value = GetStoreValue(stackofs, tupleidx);
			LuaValue h;

			if (constantKey == null)
				StringWork(ref idx);

			// A constant string key stored into a table: write the cached entry in place, or find it and
			// cache it. A new key goes straight in when there is no metatable, else the general path runs.
			if (obj.Type == DataType.Table && cache != null && value.IsNotNil())
			{
				Table table = (Table)obj.Object;

				if (cache.TrySet(table, ref value))
					return instructionPtr;

				if (table.MetaTable == null)
				{
					cache.Add(table, value);
					return instructionPtr;
				}
			}

			while (nestedMetaOps > 0)
			{
				--nestedMetaOps;

				if (obj.Type == DataType.Table)
				{
					Table table = (Table)obj.Object;

					if (!isMultiIndex)
					{
						// Without a metatable there is no __newindex to find, so skip the lookup of the old value.
						if (table.MetaTable == null || !TableGet(table, ref idx).IsNil())
						{
							TableSet(table, ref idx, value);
							return instructionPtr;
						}
					}

					if (!GetMetamethodRaw(obj, "__newindex", MetaNewIndex, out h))
					{
						if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index a table. userdata expected");

						TableSet(table, ref idx, value);
						return instructionPtr;
					}
				}
				else if (obj.Type == DataType.UserData)
				{
					UserData ud = (UserData)obj.Object;
					var dispatching = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					ListWork(ref originalIdx); // an indexer gets all the values of u[...]

					if (!(dispatching != null
						? dispatching.SetUserData(this.GetScript(), ud, constantKey, originalIdx, value, isNameIndex)
						: ud.Descriptor.SetIndex(this.GetScript(), ud.Object, constantKey ?? originalIdx.ToDynValue(), value.ToDynValue(), isNameIndex)))
					{
						return Raise(ScriptRuntimeException.UserDataMissingField(ud.Descriptor, idx.String ?? idx.ToDynValue().ToPrintStringPlain()));
					}

					if (--m_Debug.CallsUntilClock <= 0)
						LookAtClock();

					return instructionPtr;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__newindex", MetaNewIndex, out h))
						return Raise(IndexError(constantKey != null, obj, instructionPtr - 1, nestedMetaOps));
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.RemoveLast(); // burn extra value ?

					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					m_ValueStack.Push(value);
					return CallMetamethod(3, instructionPtr);
				}
				else
				{
					obj = h;
				}
			}
			return Raise(ScriptRuntimeException.LoopInNewIndex());
		}

		/// <summary>
		/// The table a read of a string's field goes on in: the "__index" of the string metatable when that
		/// is a table, else null. The entry of "__index" there is a hint kept on the script; every use checks
		/// its key, so a replaced or edited metatable is seen.
		/// </summary>
		Table StringIndexTable()
		{
			Table m = m_Script.GetTypeMetatable(DataType.String);
			LuaValue h = default(LuaValue);

			if (m == null)
				return null;

			if (!m.TryGetEntry(m_Script.StringIndexEntry, "__index", ref h))
			{
				int e = m.FindStringEntry("__index");

				if (e < 0)
					return null;

				m_Script.StringIndexEntry = e;
				h = m.EntryValue(e);
			}

			return (h.Type == DataType.Table) ? (Table)h.Object : null;
		}

		/// <summary>
		/// Whether the field read at <paramref name="address"/> is that of a method call, which
		/// FunctionCallExpression compiles to Copy, IndexN, Swap, the arguments and ThisCall.
		/// </summary>
		private bool IsMethodCall(int address)
		{
			var code = m_RunningChunk.Code;
			return address > 0 && code[address - 1].OpCode == OpCode.Copy && code[address + 1].OpCode == OpCode.Swap;
		}

		/// <summary>
		/// The table (or object) of a fused access: a local, an upvalue or the top of the stack.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private ref LuaValue FusedTable(ref CodeInstruction i, int flags, int basePointer)
		{
			if ((flags & InstructionFusion.TableLocal) != 0)
				return ref m_ValueStack.Items[basePointer + i.NumVal];

			if ((flags & InstructionFusion.TableUpvalue) != 0)
				return ref m_ExecutionStack.Peek().Upvalues[i.NumVal].Slot;

			return ref m_ValueStack.Peek();
		}

		/// <summary>
		/// t.x with the load of t, and the store into a local when that takes the value. Returns the next address, or
		/// -1 with nothing changed when t is no table or a metamethod is involved.
		/// </summary>
		private int FusedGetField(ref CodeInstruction i, int basePointer)
		{
			ValueStack stack = m_ValueStack;
			ref LuaValue source = ref FusedTable(ref i, i.NumVal3, basePointer);

			if (source.Type != DataType.Table)
				return -1;

			Table table = (Table)source.Object;
			FieldCache cache = CacheOf(i.NumVal2);

			if (i.Target >= 0)
			{
				if (!cache.TryGet(table, ref stack.Items[basePointer + i.Target]))
					return -1;

				if ((i.NumVal3 & (InstructionFusion.TableLocal | InstructionFusion.TableUpvalue)) == 0)
					stack.RemoveLast();
			}
			else if (!cache.TryGet(table, ref stack.PushSlot()))
			{
				stack.Count--;
				return -1;
			}

			return i.Next;
		}

		/// <summary>
		/// t[k] as <see cref="FusedGetField"/> runs t.x; t can also be on the stack, and the element then takes its
		/// place.
		/// </summary>
		private int FusedGetElement(ref CodeInstruction i, int basePointer)
		{
			ValueStack stack = m_ValueStack;
			ref LuaValue source = ref FusedTable(ref i, i.NumVal3, basePointer);

			if (source.Type != DataType.Table)
				return -1;

			Table table = (Table)source.Object;
			bool popsTable = (i.NumVal3 & (InstructionFusion.TableLocal | InstructionFusion.TableUpvalue)) == 0;

			if (i.Target >= 0)
			{
				if (!FusedReadElement(ref i, table, basePointer, ref stack.Items[basePointer + i.Target]))
					return -1;

				if (popsTable)
					stack.RemoveLast();
			}
			else if (popsTable)
			{
				if (!FusedReadElement(ref i, table, basePointer, ref source))
					return -1;
			}
			else if (!FusedReadElement(ref i, table, basePointer, ref stack.PushSlot()))
			{
				stack.Count--;
				return -1;
			}

			return i.Next;
		}

		/// <summary>
		/// t.x or t[k] in a condition, with its operands. Returns the address it goes on at, or -1 as
		/// <see cref="FusedGetField"/> does.
		/// </summary>
		private int FusedTest(ref CodeInstruction i, int basePointer)
		{
			ref LuaValue source = ref FusedTable(ref i, i.NumVal3, basePointer);

			if (source.Type != DataType.Table)
				return -1;

			Table table = (Table)source.Object;
			LuaValue condition = default(LuaValue);

			if (!(i.FusedOpCode == OpCode.GetFieldF ? CacheOf(i.NumVal2).TryGet(table, ref condition)
				: FusedReadElement(ref i, table, basePointer, ref condition)))
				return -1;

			if ((i.NumVal3 & (InstructionFusion.TableLocal | InstructionFusion.TableUpvalue)) == 0)
				m_ValueStack.RemoveLast();

			return condition.CastToBool() ? i.Next : i.Target;
		}

		/// <summary>
		/// Reads the element of a fused access into <paramref name="value"/>; false, with it unchanged, when a
		/// metamethod could give the value.
		/// </summary>
		private bool FusedReadElement(ref CodeInstruction i, Table table, int basePointer, ref LuaValue value)
		{
			LuaValue element;

			if ((i.NumVal3 & InstructionFusion.KeyConst) != 0)
			{
				if (table.TryGetArrayValue(i.NumVal2, ref value))
					return true;

				element = table.RawGetValue(i.NumVal2);
			}
			else
			{
				ref LuaValue key = ref m_ValueStack.Items[basePointer + i.NumVal2];

				if (key.Type == DataType.Number && table.TryGetArrayValue(key.Number, ref value))
					return true;

				if (key.Type == LuaValue.IntegerType && table.TryGetArrayValue(key.Integer, ref value))
					return true;

				StringWork(ref key);
				element = table.RawGetValue(ref key);
			}

			if (element.Type == DataType.Nil)
			{
				if (table.MetaTable != null)
					return false;

				element = LuaValue.Nil;
			}

			value.Set(ref element);
			return true;
		}

		/// <summary>
		/// o:m: pushes the method and the object. Returns the next address, or -1 with nothing changed when the
		/// field caches do not cover the lookup.
		/// </summary>
		private int FusedSelf(ref CodeInstruction i, int basePointer)
		{
			ref LuaValue source = ref FusedTable(ref i, i.NumVal3, basePointer);
			FieldCache cache = CacheOf(i.NumVal2);
			ValueStack stack = m_ValueStack;
			LuaValue self = source;
			// The method takes the object's place, or the next one.
			bool isPushed = (i.NumVal3 & (InstructionFusion.TableLocal | InstructionFusion.TableUpvalue)) != 0;

			if (self.Type == DataType.UserData)
			{
				UserData ud = (UserData)self.Object;
				CallbackFunction callback = cache.MethodOf(ud);

				if (callback == null)
				{
					var descriptor = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					callback = descriptor != null ? cache.LookupMethod(descriptor) : null;
				}

				if (callback == null)
					return -1;

				if (!isPushed)
					stack.RemoveLast();

				stack.PushObject(DataType.ClrFunction, callback);
			}
			else
			{
				Table table = self.Type == DataType.Table ? (Table)self.Object
					: self.Type == DataType.String ? StringIndexTable() : null;

				if (table == null || cache.Disabled)
					return -1;

				if (!cache.TryGet(table, ref (isPushed ? ref stack.PushSlot() : ref stack.Peek())))
				{
					if (isPushed)
						stack.Count--;

					return -1;
				}
			}

			stack.Push(self);
			return i.Next;
		}

		/// <summary>
		/// The assignment t.x = v or t[k] = v with its operands; false, with nothing changed, when t is no table, v is
		/// not one value or a metamethod could take the assignment.
		/// </summary>
		private bool FusedSet(ref CodeInstruction i, int basePointer)
		{
			ValueStack stack = m_ValueStack;
			int flags = i.NumVal3;
			ref LuaValue source = ref FusedTable(ref i, flags, basePointer);

			if (source.Type != DataType.Table)
				return false;

			Table table = (Table)source.Object;
			LuaValue constant = (flags & InstructionFusion.ValueConst) != 0 ? m_RunningChunk.Constants[i.Target] : default(LuaValue);
			ref LuaValue value = ref constant;

			if ((flags & InstructionFusion.ValueConst) == 0)
				value = ref stack.Items[(flags & InstructionFusion.ValueLocal) != 0 ? basePointer + i.Target : stack.Count - 1];

			if (!value.IsSingle)
				return false;

			bool noMetatable = table.MetaTable == null;

			if (i.FusedOpCode == OpCode.SetFieldF)
			{
				FieldCache cache = CacheOf(i.NumVal2);

				if (value.Type == DataType.Nil)
				{
					if (!noMetatable)
						return false;

					cache.Add(table, LuaValue.Nil);
				}
				else if (!cache.TrySetCached(table, ref value) && !cache.TrySet(table, ref value))
				{
					if (!noMetatable)
						return false;

					cache.Add(table, value);
				}
			}
			else
			{
				LuaValue number = LuaValue.FromNumber(i.NumVal2);
				ref LuaValue key = ref number;

				if ((flags & InstructionFusion.KeyConst) == 0)
					key = ref stack.Items[basePointer + i.NumVal2];

				if ((key.Type != DataType.Number || value.Type == DataType.Nil || !table.TrySetArrayValue(key.Number, ref value))
					&& (key.Type != LuaValue.IntegerType || value.Type == DataType.Nil || !table.TrySetArrayValue(key.Integer, ref value)))
				{
					// Without a metatable there is no __newindex to find for a key without a value.
					if (!noMetatable)
						return false;

					StringWork(ref key);
					table.SetValue(ref key, value);
				}
			}

			if ((flags & (InstructionFusion.ValueLocal | InstructionFusion.ValueConst)) == 0)
				stack.RemoveLast();

			return true;
		}

		private int ExecIndex(ref CodeInstruction i, int instructionPtr)
		{
			FieldCache cache;
			DynValue key = ConstantKey(ref i, out cache);
			return Index(i.OpCode == OpCode.IndexN ? IndexKind.Name : i.OpCode == OpCode.IndexL ? IndexKind.Several : IndexKind.Value,
				key, cache, i.OpCode == OpCode.IndexN && IsMethodCall(instructionPtr - 1), instructionPtr);
		}

		/// <summary>
		/// t[k]: the table is on top of the stack, the key above it when <paramref name="constantKey"/> is null.
		/// <paramref name="method"/>: t:k().
		/// </summary>
		private int Index(IndexKind kind, DynValue constantKey, FieldCache cache, bool method, int instructionPtr)
		{
			// A field read whose cache hits replaces the table on top of the stack with the value.
			if (cache != null)
			{
				ref LuaValue top = ref m_ValueStack.Peek();

				if (top.Type == DataType.Table && cache.TryGet((Table)top.Object, ref top))
					return instructionPtr;

				// A method of a string (s:sub()): the same cached path, from the table the string metatable's
				// __index names.
				if (top.Type == DataType.String)
				{
					Table strings = StringIndexTable();

					if (strings != null && cache.TryGet(strings, ref top))
						return instructionPtr;
				}

				// A method called on a userdata (obj:Method()).
				if (top.Type == DataType.UserData)
				{
					CallbackFunction callback = cache.MethodOf((UserData)top.Object);

					if (callback != null)
					{
						top.SetObject(DataType.ClrFunction, callback);
						return instructionPtr;
					}
				}
			}
			else if (constantKey == null && kind != IndexKind.Several)
			{
				// An array element read replaces the table below the index.
				ref LuaValue key = ref m_ValueStack.Peek();
				ref LuaValue table = ref m_ValueStack.Peek(1);

				if (key.Type == DataType.Number && table.Type == DataType.Table
					&& ((Table)table.Object).TryGetArrayValue(key.Number, ref table))
				{
					m_ValueStack.Count--;
					return instructionPtr;
				}

				if (key.Type == LuaValue.IntegerType && table.Type == DataType.Table
					&& ((Table)table.Object).TryGetArrayValue(key.Integer, ref table))
				{
					m_ValueStack.Count--;
					return instructionPtr;
				}
			}

			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here

			// stack: base - index
			bool isNameIndex = kind == IndexKind.Name;
			bool isMultiIndex = kind == IndexKind.Several;
			LuaValue originalIdx = constantKey != null ? constantKey.ToLuaValue() : m_ValueStack.Pop();
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = m_ValueStack.Pop().ToScalar();

			LuaValue h;

			if (constantKey == null)
				StringWork(ref idx); // the table hashes the key

			// A constant string key read from a table: the cached path, or a lookup through __index tables
			// that caches it. A string is read as the table its metatable's __index names, when it names one.
			if ((obj.Type == DataType.Table || obj.Type == DataType.String) && cache != null)
			{
				Table table = (obj.Type == DataType.Table) ? (Table)obj.Object : StringIndexTable();

				if (table != null && !cache.Disabled)
				{
					LuaValue v = default(LuaValue);

					if (cache.TryGet(table, ref v))
					{
						m_ValueStack.Push(v);
						return instructionPtr;
					}
				}
			}

			// obj:Method() on a userdata itself, not on a table whose __index is one: the call gets obj as its
			// first argument, so a callback bound to obj is not needed.
			if (obj.Type == DataType.UserData && method && cache != null)
			{
				var descriptor = ((UserData)obj.Object).Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
				CallbackFunction callback = descriptor != null ? cache.LookupMethod(descriptor) : null;

				if (callback != null)
				{
					m_ValueStack.PushObject(DataType.ClrFunction, callback);
					return instructionPtr;
				}
			}

			while (nestedMetaOps > 0)
			{
				--nestedMetaOps;

				if (obj.Type == DataType.Table)
				{
					if (!isMultiIndex)
					{
						var v = TableGet((Table)obj.Object, ref idx);

						if (!v.IsNil())
						{
							m_ValueStack.Push(v);
							return instructionPtr;
						}
					}

					if (!GetMetamethodRaw(obj, "__index", MetaIndex, out h))
					{
						if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index a table. userdata expected");

						m_ValueStack.Push(LuaValue.Nil);
						return instructionPtr;
					}
				}
				else if (obj.Type == DataType.UserData)
				{
					UserData ud = (UserData)obj.Object;

					var dispatching = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					LuaValue v = default(LuaValue);
					bool found;
					ListWork(ref originalIdx);

					if (dispatching != null)
					{
						found = isNameIndex
							? dispatching.IndexUserData(this.GetScript(), ud, constantKey ?? originalIdx.ToDynValue(), out v)
							: dispatching.IndexUserData(this.GetScript(), ud, constantKey, originalIdx, out v);
					}
					else
					{
						DynValue d = ud.Descriptor.Index(this.GetScript(), ud.Object, constantKey ?? originalIdx.ToDynValue(), isNameIndex);
						found = d != null;

						if (found)
							v = d.ToLuaValue(m_Script);
					}

					if (!found)
					{
						return Raise(ScriptRuntimeException.UserDataMissingField(ud.Descriptor, idx.String ?? idx.ToDynValue().ToPrintStringPlain()));
					}

					if (m_Script.MemoryLimit != 0)
						m_Script.ChargeValue(ref v);

					if (--m_Debug.CallsUntilClock <= 0)
						LookAtClock();

					// One value, whatever the getter gives: none is nil, and of several it is the first.
					if (!v.IsSingle)
						v = v.ToScalar();

					m_ValueStack.Push(v.Type == DataType.Void ? LuaValue.Nil : v);
					return instructionPtr;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__index", MetaIndex, out h))
						return Raise(IndexError(constantKey != null, obj, instructionPtr - 1, nestedMetaOps));
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					return CallMetamethod(2, instructionPtr);
				}
				else
				{
					obj = h;
				}
			}

			return Raise(ScriptRuntimeException.LoopInIndex());
		}
	}
}
