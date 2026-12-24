﻿using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Execution.VM
{
	sealed partial class Processor
	{
		const int YIELD_SPECIAL_TRAP = -99;

		// Set when the loop must first return the value on top of the stack into the pending C# frame on
		// top of the call stack (see ClrCallWithHandlersReturned).
		bool m_ReturnToPending;

		internal long AutoYieldCounter = 0;

		private DynValue Processing_Loop(int instructionPtr)
		{
			return Processing_LoopValue(instructionPtr).ToDynValue();
		}

		// The loop itself. It returns the result as a VM value, so a typed call from C# reads it without a
		// DynValue (Processor_HostCall.cs).
		private LuaValue Processing_LoopValue(int instructionPtr)
		{
			// This is the main loop of the processor, has a weird control flow and needs to be as fast as possible.
			// This sentence is just a convoluted way to say "don't complain about gotos".

			long executedInstructions = 0;
			bool canAutoYield = (AutoYieldCounter > 0) && m_CanYield && (this.State != CoroutineState.Main);
			DebugContext debug = m_Debug;

			// Fetch from an array rather than through List<Instruction>. Code is only appended (load(),
			// string.dump), so this array stays valid; a null slot or an address past its end means code
			// was added after it was taken, and GetCodeArray returns one that holds it.
			Instruction[] code = m_RootChunk.GetCodeArray();
			InterpreterException unhandled = null;

			// Fused instructions take their unfused path while a debugger is attached, so it sees every
			// instruction of the sequences they replace (InstructionFusion).
			bool fuse = debug.ActiveDebugger == null;

			repeat_execution:

			// The running frame's base pointer, where its locals start. Ops that enter or leave a script
			// function refresh it.
			int basePointer = CurrentBasePointer();

			try
			{
				// A pending C# frame on top (after a resume, or after an error handler of the call it
				// waited for) takes the value on top of the stack as its result first.
				if (m_ReturnToPending)
				{
					m_ReturnToPending = false;
					ReturnToPendingFrames();
					basePointer = CurrentBasePointer();
				}

				if (debug.LibraryWork >= INTERRUPT_INTERVAL)
					LibraryWork(0);

				if (instructionPtr < 0)
					goto return_to_native_code;

				while (true)
				{
					Instruction i;

					if ((uint)instructionPtr >= (uint)code.Length || (i = code[instructionPtr]) == null)
					{
						code = m_RootChunk.GetCodeArray();
						i = code[instructionPtr];
					}

					// One countdown, shared by every loop of this Script, drives the slow path: the
					// interrupt handler every INTERRUPT_INTERVAL instructions, and the debugger on every
					// instruction while one is attached (attaching sets the countdown to zero, so it
					// stops at the next instruction). Auto-yield counts per loop, as before.
					if ((--debug.Countdown <= 0) | canAutoYield)
					{
						if (debug.Countdown <= 0)
							ExecutionCheckpoint();

						AttachedDebugger attached = debug.ActiveDebugger;
						fuse = attached == null;

						if (!fuse)
						{
							ListenDebugger(attached, i, instructionPtr);
						}

						if (canAutoYield && ++executedInstructions > AutoYieldCounter)
						{
							m_SavedInstructionPtr = instructionPtr;
							return DynValue.NewForcedYieldReq().ToLuaValue();
						}
					}

					++instructionPtr;

					switch (i.OpCode)
					{
						case OpCode.Nop:
						case OpCode.Debug:
						case OpCode.Meta:
							break;
						case OpCode.Pop:
							m_ValueStack.RemoveLast(i.NumVal);
							break;
						case OpCode.Copy:
							m_ValueStack.Push(m_ValueStack.Peek(i.NumVal));
							break;
						case OpCode.Swap:
							ExecSwap(i);
							break;
						case OpCode.Literal:
							m_ValueStack.PushSlot() = i.Value.ToLuaValue();
							break;
						case OpCode.Add:
						case OpCode.Sub:
						case OpCode.Mul:
						case OpCode.Div:
						case OpCode.Mod:
						case OpCode.Power:
							{
								int next = instructionPtr;
								instructionPtr = ExecArithmetic(i.OpCode, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Concat:
							{
								int next = instructionPtr;
								instructionPtr = ExecConcat(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Neg:
							{
								int next = instructionPtr;
								instructionPtr = ExecNeg(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Eq:
							{
								int next = instructionPtr;
								instructionPtr = ExecEq(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.LessEq:
							{
								int next = instructionPtr;
								instructionPtr = ExecLessEq(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Less:
							{
								int next = instructionPtr;
								instructionPtr = ExecLess(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Len:
							{
								int next = instructionPtr;
								instructionPtr = ExecLen(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Call:
						case OpCode.ThisCall:
							instructionPtr = Internal_ExecCall(i.NumVal, instructionPtr, null, null, i.OpCode == OpCode.ThisCall, i);
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							basePointer = CurrentBasePointer();
							break;
						case OpCode.Scalar:
							{
								ref LuaValue top = ref m_ValueStack.Peek();

								if (top.Type == DataType.Tuple)
									top = top.ToScalar();

								// (f()) is one value even when f returns none: nil.
								if (top.Type == DataType.Void)
									top = LuaValue.Nil;
							}
							break;
						case OpCode.Not:
							ExecNot(i);
							break;
						case OpCode.CNot:
							ExecCNot(i);
							break;
						case OpCode.JfOrPop:
						case OpCode.JtOrPop:
							instructionPtr = ExecShortCircuitingOperator(i, instructionPtr);
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							break;
						case OpCode.JNil:
							{
								LuaValue v = m_ValueStack.Pop().ToScalar();

								if (v.Type == DataType.Nil || v.Type == DataType.Void)
									instructionPtr = i.NumVal;
							}
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							break;
						case OpCode.Jf:
							instructionPtr = JumpBool(i, false, instructionPtr);
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							break;
						case OpCode.Jump:
							instructionPtr = i.NumVal;
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							break;
						case OpCode.MkTuple:
							ExecMkTuple(i);
							break;
						case OpCode.Clean:
							ClearBlockData(i, basePointer);
							break;
						case OpCode.Closure:
							ExecClosure(i);
							break;
						case OpCode.BeginFn:
							ExecBeginFn(i);
							break;
						case OpCode.ToBool:
							{
								ref LuaValue top = ref m_ValueStack.Peek();
								top = LuaValue.FromBoolean(top.ToScalar().CastToBool());
							}
							break;
						case OpCode.Args:
							ExecArgs(i);
							break;
						case OpCode.Ret:
							instructionPtr = ExecRet(i);
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							if (instructionPtr < 0)
								goto return_to_native_code;
							basePointer = CurrentBasePointer();
							break;
						case OpCode.Incr:
							ExecIncr(i);
							break;
						case OpCode.ToNum:
							ExecToNum(i);
							break;
						case OpCode.JFor:
							instructionPtr = ExecJFor(i, instructionPtr);
							if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
							break;
						case OpCode.JLt:
						case OpCode.JLe:
						case OpCode.JGt:
						case OpCode.JGe:
						case OpCode.JEq:
						case OpCode.JNe:
							{
								LuaValue[] items = m_ValueStack.Items;
								int top = m_ValueStack.Count;
								int mode = i.NumVal2;
								LuaValue l, r;
								int pop;

								switch (mode)
								{
									case InstructionFusion.RightOnStack: l = items[top - 2]; r = items[top - 1]; pop = 2; break;
									case InstructionFusion.RightConst: l = items[top - 1]; r = i.Value.ToLuaValue(); pop = 1; break;
									case InstructionFusion.RightLocal: l = items[top - 1]; r = items[basePointer + i.Symbol.i_Index]; pop = 1; break;
									case InstructionFusion.LeftLocalConst: l = items[basePointer + i.Symbol.i_Index]; r = i.Value.ToLuaValue(); pop = 0; break;
									default: l = items[basePointer + i.Symbol.i_Index]; r = items[basePointer + i.NumVal3]; pop = 0; break;
								}

								int result = fuse ? FusedCompare(i.OpCode, ref l, ref r) : -1;

								if (result >= 0)
								{
									for (int k = 0; k < pop; k++)
										items[--top] = default(LuaValue);

									m_ValueStack.Count = top;

									// Branch as the Jf at the end of the sequence would.
									int jf = instructionPtr - 1 + i.NumVal;
									instructionPtr = result != 0 ? jf + 1 : code[jf].NumVal;
								}
								else if (mode == InstructionFusion.RightOnStack)
								{
									int next = instructionPtr;

									if (i.OpCode == OpCode.JGt || i.OpCode == OpCode.JGe)
									{
										items[top - 2] = r;
										items[top - 1] = l;
									}
									else if (i.OpCode == OpCode.JLt)
										instructionPtr = ExecLess(i, instructionPtr);
									else if (i.OpCode == OpCode.JLe)
										instructionPtr = ExecLessEq(i, instructionPtr);
									else
										instructionPtr = ExecEq(i, instructionPtr);

									// A metamethod written in Lua runs in a new frame: start it with its base pointer.
									if (instructionPtr != next)
									{
										if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
										basePointer = CurrentBasePointer();
									}
								}
								else
								{
									// Run the replaced Literal or Local: push the operand it pushed.
									m_ValueStack.Push(mode <= InstructionFusion.RightLocal ? r : l);
								}
							}
							break;
						case OpCode.AddF:
						case OpCode.SubF:
						case OpCode.MulF:
						case OpCode.DivF:
						case OpCode.ModF:
						case OpCode.PowF:
							{
								LuaValue[] items = m_ValueStack.Items;
								int top = m_ValueStack.Count;
								int mode = i.NumVal2;
								bool numbers;
								double l, r;
								int pop;

								switch (mode & InstructionFusion.ModeMask)
								{
									case InstructionFusion.RightOnStack:
										numbers = items[top - 2].Type == DataType.Number && items[top - 1].Type == DataType.Number;
										l = items[top - 2].Number; r = items[top - 1].Number; pop = 2;
										break;
									case InstructionFusion.RightConst:
										numbers = items[top - 1].Type == DataType.Number;
										l = items[top - 1].Number; r = i.Value.Number; pop = 1;
										break;
									case InstructionFusion.RightLocal:
										{
											ref LuaValue b = ref items[basePointer + i.Symbol.i_Index];
											numbers = items[top - 1].Type == DataType.Number && b.Type == DataType.Number;
											l = items[top - 1].Number; r = b.Number; pop = 1;
										}
										break;
									case InstructionFusion.LeftLocalConst:
										{
											ref LuaValue a = ref items[basePointer + i.Symbol.i_Index];
											numbers = a.Type == DataType.Number;
											l = a.Number; r = i.Value.Number; pop = 0;
										}
										break;
									default:
										{
											ref LuaValue a = ref items[basePointer + i.Symbol.i_Index];
											ref LuaValue b = ref items[basePointer + i.NumVal];
											numbers = a.Type == DataType.Number && b.Type == DataType.Number;
											l = a.Number; r = b.Number; pop = 0;
										}
										break;
								}

								if (numbers && fuse)
								{
									double result = FusedArithmetic(i.OpCode, l, r);
									int store = i.NumVal3;

									// The popped operands are numbers: their slots hold no object to clear.
									if (store >= 0)
									{
										m_ValueStack.Count = top - pop;
										items[basePointer + store].SetNumber(result);
									}
									else if (pop > 0)
									{
										items[top - pop].SetNumber(result);
										m_ValueStack.Count = top - pop + 1;
									}
									else
									{
										m_ValueStack.PushSlot().SetNumber(result);
									}

									instructionPtr += InstructionFusion.ArithmeticLength(mode, store >= 0) - 1;
								}
								else if ((mode & InstructionFusion.ModeMask) == InstructionFusion.RightOnStack)
								{
									int next = instructionPtr;
									instructionPtr = ExecArithmetic(UnfusedArithmetic(i.OpCode), instructionPtr);

									// A metamethod written in Lua runs in a new frame: start it with its base pointer.
									if (instructionPtr != next)
									{
										if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
										basePointer = CurrentBasePointer();
									}
								}
								else
								{
									// Run the replaced Literal or Local: push the operand it pushed.
									m_ValueStack.Push((mode & InstructionFusion.ModeMask) == InstructionFusion.RightConst ? i.Value.ToLuaValue() : items[basePointer + i.Symbol.i_Index]);
								}
							}
							break;
						case OpCode.ForLoop:
							{
								// stack: limit, step, counter (numbers, checked by ToNum before the loop)
								LuaValue[] items = m_ValueStack.Items;
								int from = i.NumVal2;

								// Leave the iteration's block, as Clean does: closures that captured its
								// locals keep this iteration's values.
								if (m_OpenUpvalues != null)
									CloseUpvalues(basePointer + from);

								for (int k = from; k <= i.NumVal3; k++)
									items[basePointer + k].SetUndeclared();

								int top = m_ValueStack.Count;
								double step = items[top - 2].Number;
								double counter = items[top - 1].Number + step;
								items[top - 1].Number = counter;

								if (step > 0 ? counter <= items[top - 3].Number : counter >= items[top - 3].Number)
								{
									items[basePointer + i.Symbol.i_Index].SetNumber(counter);
									instructionPtr = i.NumVal;
								}
							}
							break;
						case OpCode.NewTable:
							m_ValueStack.Push(LuaValue.FromObject(DataType.Table, new Table(i.NumVal == 0 || m_Script.MemoryLimit != 0 ? this.m_Script : null)));
							break;
						case OpCode.IterPrep:
							ExecIterPrep(i);
							break;
						case OpCode.IterUpd:
							ExecIterUpd(i);
							break;
						case OpCode.ExpTuple:
							ExecExpTuple(i);
							break;
						case OpCode.Local:
							{
								ref LuaValue slot = ref m_ValueStack.PushSlot();
								ref LuaValue local = ref m_ValueStack.Items[basePointer + i.Symbol.i_Index];
								slot = local;
							}
							break;
						case OpCode.Upvalue:
							{
								ref LuaValue slot = ref m_ValueStack.PushSlot();
								ref LuaValue variable = ref m_ExecutionStack.Peek().Upvalues[i.Symbol.i_Index].Slot;
								slot = variable;
							}
							break;
						case OpCode.StoreUpv:
							ExecStoreUpv(i);
							break;
						case OpCode.StoreLcl:
							{
								ref LuaValue v = ref m_ValueStack.Peek(i.NumVal);
								ref LuaValue local = ref m_ValueStack.Items[basePointer + i.Symbol.i_Index];

								if (i.NumVal2 == 0 && v.IsSingle)
									local = v;
								else
									local = GetStoreValue(i);
							}
							break;
						case OpCode.TblInitN:
							ExecTblInitN(i);
							break;
						case OpCode.TblInitI:
							ExecTblInitI(i);
							break;
						case OpCode.Index:
						case OpCode.IndexN:
						case OpCode.IndexL:
							{
								int next = instructionPtr;
								instructionPtr = ExecIndex(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.IndexSet:
						case OpCode.IndexSetN:
						case OpCode.IndexSetL:
							{
								int next = instructionPtr;
								instructionPtr = ExecIndexSet(i, instructionPtr);

								// A metamethod written in Lua runs in a new frame: start it with its base pointer.
								if (instructionPtr != next)
								{
									if (instructionPtr == YIELD_SPECIAL_TRAP) goto yield_to_calling_coroutine;
									basePointer = CurrentBasePointer();
								}
							}
							break;
						case OpCode.Invalid:
							throw new NotImplementedException(string.Format("Invalid opcode : {0}", i.Name));
						default:
							throw new NotImplementedException(string.Format("Execution for {0} not implented yet!", i.OpCode));
					}
				}

			yield_to_calling_coroutine:

				LuaValue yieldRequest = m_ValueStack.Pop().ToScalar();

				if (m_CanYield)
					return yieldRequest;

				ScriptRuntimeException cannotYield = this.State == CoroutineState.Main
					? ScriptRuntimeException.CannotYieldMain() : ScriptRuntimeException.CannotYield();

				// Lua raises it in coroutine.yield, a C function, without a position.
				cannotYield.DoNotDecorateMessage = m_Script.Options.UseLuaErrorLocations;
				throw cannotYield;

			}
			catch (InterpreterException ex)
			{
				bool isNew = ex.CallStack == null; // not from a nested loop, which has shown it to the debugger
				FillDebugData(ex, instructionPtr);
				unhandled = ex;

				// Script error handlers (pcall, xpcall) see runtime errors and compile errors raised while
				// running (require of a broken module), as in Lua; an interrupt passes them by.
				if (ex is ScriptRuntimeException || ex is SyntaxErrorException)
				{
					AttachedDebugger attached = m_Debug.ActiveDebugger;

					if (attached != null && isNew && ex is ScriptRuntimeException
						&& ex.InstructionPtr >= 0 && ex.InstructionPtr < m_RootChunk.Code.Count
						&& attached.Debugger.SignalRuntimeException((ScriptRuntimeException)ex))
					{
						BreakInDebugger(attached, m_RootChunk.Code[ex.InstructionPtr], ex.InstructionPtr);
					}

					// Message handlers (xpcall) of the frames this error unwinds: down to the frame that
					// handles it or to this loop's entry point, not past them.
					for (int i = 0; i < m_ExecutionStack.Count; i++)
					{
						// Copies, not a ref: the message handler runs script code, which can move the frames.
						CallStackItemHandlers handlers = m_ExecutionStack.Peek(i).Handlers;
						CallStackItemFlags flags = m_ExecutionStack.Peek(i).Flags;

						if (handlers != null && handlers.ErrorHandlerBeforeUnwind != null)
							ex.SetErrorValue(PerformMessageDecorationBeforeUnwind(handlers.ErrorHandlerBeforeUnwind, ex.ErrorValue, GetCurrentSourceRef(ex.InstructionPtr)));

						if ((handlers != null && handlers.ErrorHandler != null) || (flags & CallStackItemFlags.EntryPoint) != 0)
							break;
					}

					while (m_ExecutionStack.Count > 0)
					{
						// Each frame takes its function and arguments with it (a pending C# frame has none
						// left), so the value stack ends where the handling frame's result goes.
						CallStackItem csi = PopToBasePointer();
						m_ValueStack.RemoveLast(csi.ArgCount + 1);

						if (csi.ErrorHandler != null)
						{
							instructionPtr = csi.ReturnAddress;

							var cbargs = new DynValue[] { ex.ErrorValue };

							DynValue handled = csi.ErrorHandler.Invoke(new ScriptExecutionContext(this, csi.ErrorHandler, GetCurrentSourceRef(instructionPtr)), cbargs);

							m_ValueStack.Push(handled);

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
			}

			// Rethrow after the catch block, not inside it. A throw inside it starts a nested dispatch while
			// the frames it would unwind are still on the stack; through N nested loops (C# callbacks that
			// call back into Lua) CoreCLR then spends O(N^2) unwinding, minutes for a few thousand levels.
			// Capture the stack trace once, at the innermost loop: capturing it again at every level copies
			// a trace that grows with the depth, which is O(N^2) as well.
			unhandled.Rethrow();

			if (unhandled.DispatchInfo == null)
				unhandled.DispatchInfo = ExceptionDispatchInfo.Capture(unhandled);

			unhandled.DispatchInfo.Throw();
			return default(LuaValue);

		return_to_native_code:
			return m_ValueStack.Pop();


		}


		// Instructions between two calls of ScriptOptions.InterruptHandler (QuickJS polls as often).
		const int INTERRUPT_INTERVAL = 10000;

		private void ExecutionCheckpoint()
		{
			DebugContext debug = m_Debug;
			debug.Rearm(debug.ActiveDebugger != null ? 1 : INTERRUPT_INTERVAL);

			if (debug.Executed >= debug.NextInterruptCheck)
			{
				debug.NextInterruptCheck = debug.Executed + INTERRUPT_INTERVAL;

				Func<long, bool> handler = m_Script.Options.InterruptHandler;

				if (handler != null && handler(debug.Executed))
					throw new ScriptInterruptedException(debug.Executed);
			}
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

			if ((debug.LibraryWork += units) < INTERRUPT_INTERVAL)
				return;

			debug.LibraryWork = 0;

			Func<long, bool> handler = m_Script.Options.InterruptHandler;
			long executed = debug.Executed + debug.Armed - debug.Countdown;

			if (handler != null && handler(executed))
				throw new ScriptInterruptedException(executed);
		}

		/// <summary>
		/// Counts <paramref name="steps"/> steps of a memory measurement as instructions, so that an instruction limit
		/// stops a script that causes one after the other.
		/// </summary>
		internal void CountInstructions(int steps)
		{
			m_Debug.Executed += steps;
			LibraryWork(steps);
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
		/// <see cref="LibraryWork"/> for what a host can also call while no script runs, the compiler and JSON:
		/// the limits of the last call do not apply to that.
		/// </summary>
		internal void WorkInCall(int units)
		{
			if (m_Debug.EntryDepth > 0)
				LibraryWork(units);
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
		/// Calls a message handler with an error value and returns the error value it gives, its first result.
		/// <paramref name="sourceRef"/> is where the error was raised, which is the location of the frame below
		/// the handler unless that frame is a C# function's.
		/// </summary>
		internal DynValue PerformMessageDecorationBeforeUnwind(DynValue messageHandler, DynValue errorValue, SourceRef sourceRef)
		{
			if (sourceRef == null || (m_ExecutionStack.Count > 0 && m_ExecutionStack.Peek().ClrFunction != null))
				sourceRef = s_HostCallLocation;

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
			catch (InterpreterException ex) when (ex is ScriptRuntimeException || ex is SyntaxErrorException)
			{
				// Lua 5.2's LUA_ERRERR: the message handler raised an error itself.
				return DynValue.NewString("error in error handling");
			}
		}



		/// <summary>
		/// Stores a value in a local of the running function. The local's slot holds a copy, so a value read
		/// from the variable earlier does not change when the variable is assigned again.
		/// </summary>
		private void AssignLocal(SymbolRef symref, LuaValue value)
		{
			m_ValueStack[m_ExecutionStack.Peek().BasePointer + symref.i_Index] = value;
		}

		private void ExecStoreUpv(Instruction i)
		{
			LuaValue value = GetStoreValue(i);
			m_ExecutionStack.Peek().Upvalues[i.Symbol.i_Index].Set(value);
		}

		private void ExecSwap(Instruction i)
		{
			ref LuaValue v1 = ref m_ValueStack.Peek(i.NumVal);
			ref LuaValue v2 = ref m_ValueStack.Peek(i.NumVal2);

			LuaValue tmp = v1;
			v1 = v2;
			v2 = tmp;
		}


		private LuaValue GetStoreValue(Instruction i)
		{
			int stackofs = i.NumVal;
			int tupleidx = i.NumVal2;

			ref LuaValue v = ref m_ValueStack.Peek(stackofs);

			if (v.Type == DataType.Tuple)
			{
				ValueStack varArgs = v.Object as ValueStack;

				if (varArgs != null)
					return ParameterValue(varArgs.VarArg(v.Number, tupleidx));

				LuaValue[] iteratorState = v.Object as LuaValue[];

				if (iteratorState != null)
					return tupleidx < 2 ? iteratorState[IteratorKey + tupleidx] : LuaValue.Nil;

				DynValue[] tuple = v.TupleValue.Tuple;
				DynValue e = (tupleidx < tuple.Length) ? tuple[tupleidx] : null;

				// A call that returns nothing leaves void; a variable takes nil, as in Lua.
				return (e == null || e.Type == DataType.Void) ? LuaValue.Nil : e.ToLuaValue();
			}

			if (tupleidx != 0 || v.Type == DataType.Void)
				return LuaValue.Nil;

			return v;
		}

		private void ExecClosure(Instruction i)
		{
			// Fill the upvalue list directly: no LINQ iterator, no intermediate list, no per-closure name array.
			SymbolRef[] symbols = i.SymbolList;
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

			m_ValueStack.Push(LuaValue.FromObject(DataType.Function, new Closure(this.m_Script, i.NumVal, symbols, upvalues)));
		}

		private void ExecMkTuple(Instruction i)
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
					m_ValueStack.Peek() = ParameterValue(m_ValueStack.Peek());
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
		}

		private void ExecToNum(Instruction i)
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			StringWork(ref top);
			double? v = top.ToScalar().CastToNumber();

			if (v.HasValue)
				top = LuaValue.FromNumber(v.Value);
			else
				throw ScriptRuntimeException.ConvertToNumberFailed(i.NumVal);
		}


		private void ExecIterUpd(Instruction i)
		{
			// stack: iterator state (PushIteratorState), new value of var
			LuaValue v = m_ValueStack.Peek(0);
			LuaValue[] state = (LuaValue[])m_ValueStack.Peek(1).Object;
			state[IteratorKey] = v;
		}

		private void ExecExpTuple(Instruction i)
		{
			LuaValue t = m_ValueStack.Peek(i.NumVal);

			if (t.Type == DataType.Tuple)
			{
				LuaValue[] state = t.Object as LuaValue[];
				ValueStack varArgs = t.Object as ValueStack;

				if (state != null)
				{
					for (int idx = 0; idx < IteratorValue; idx++)
						m_ValueStack.Push(state[idx]);
				}
				else if (varArgs != null)
				{
					for (int idx = 0; idx < ValueStack.VarArgsCount(t.Number); idx++)
						m_ValueStack.Push(varArgs.VarArg(t.Number, idx));
				}
				else
				{
					DynValue[] tuple = t.TupleValue.Tuple;

					for (int idx = 0; idx < tuple.Length; idx++)
						m_ValueStack.Push(tuple[idx].ToLuaValue());
				}
			}
			else
			{
				m_ValueStack.Push(t);
			}

		}

		private void ExecIterPrep(Instruction i)
		{
			DynValue v = m_ValueStack.Pop().ToDynValue();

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

			if (f.Type != DataType.Function && f.Type != DataType.ClrFunction)
			{
				DynValue meta = this.GetMetamethod(f, "__iterator");

				if (meta != null && !meta.IsNil())
				{
					if (meta.Type != DataType.Tuple)
						v = new ScriptExecutionContext(this, null, s_HostCallLocation).Call(meta, f, s, var);
					else
						v = meta;

					if (v.Type != DataType.Tuple)
						v = DynValue.NewTuple(v, DynValue.Nil, DynValue.Nil);

					f = v.Tuple.Length >= 1 ? v.Tuple[0] : DynValue.Nil;
					s = v.Tuple.Length >= 2 ? v.Tuple[1] : DynValue.Nil;
					var = v.Tuple.Length >= 3 ? v.Tuple[2] : DynValue.Nil;

					PushIteratorState(f, s, var);
					return;
				}
				else if (f.Type == DataType.Table)
				{
					DynValue callmeta = this.GetMetamethod(f, "__call");

					if (callmeta == null || callmeta.IsNil())
					{
						DynValue[] wrapper = EnumerableWrapper.ConvertTable(f.Table).Tuple;
						PushIteratorState(wrapper[0], wrapper[1], wrapper[2]);
						return;
					}
				}
			}

			PushIteratorState(f, s, var);
		}

		/// <summary>
		/// Pushes the generic for's state: a LuaValue[4] with f, s and the control variable, which the loop
		/// updates in place every iteration (IterUpd) without creating a DynValue for it, and room for the
		/// second value of a step that runs without a call (<see cref="IteratorStep"/>).
		/// </summary>
		private void PushIteratorState(DynValue f, DynValue s, DynValue var)
		{
			LuaValue[] state = new LuaValue[] { f.ToLuaValue(), s.ToLuaValue(), var.ToLuaValue(), LuaValue.Nil };
			m_ValueStack.Push(LuaValue.FromObject(DataType.Tuple, state));
		}

		// Positions in the iterator state.
		private const int IteratorKey = 2, IteratorValue = 3;


		/// <summary>
		/// The result of a fused compare (1 true, 0 false) for operands that need no conversion or
		/// metamethod; -1 otherwise. Follows ExecLess, ExecLessEq and ExecEq: numbers compare as doubles
		/// (false with NaN), strings by ordinal; == is raw equality unless a table, a userdata or a tuple
		/// is involved.
		/// </summary>
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private int FusedCompare(OpCode op, ref LuaValue l, ref LuaValue r)
		{
			if (op == OpCode.JEq || op == OpCode.JNe)
			{
				bool eq;

				if (l.Type == r.Type)
				{
					if (l.Type == DataType.Table || l.Type == DataType.UserData || l.Type == DataType.Tuple)
						return -1;

					eq = l.Type == DataType.String
						? StringEquals((string)l.Object, (string)r.Object)
						: LuaValue.RawEquals(ref l, ref r);
				}
				else
				{
					if (l.Type == DataType.UserData || r.Type == DataType.UserData || l.Type == DataType.Tuple || r.Type == DataType.Tuple)
						return -1;

					eq = (l.Type == DataType.Nil && r.Type == DataType.Void) || (l.Type == DataType.Void && r.Type == DataType.Nil);
				}

				return (eq == (op == OpCode.JEq)) ? 1 : 0;
			}

			int c;

			if (l.Type == DataType.Number && r.Type == DataType.Number)
			{
				double a = l.Number, b = r.Number;

				switch (op)
				{
					case OpCode.JLt: return a < b ? 1 : 0;
					case OpCode.JLe: return a <= b ? 1 : 0;
					case OpCode.JGt: return b < a ? 1 : 0;
					default: return b <= a ? 1 : 0;
				}
			}
			else if (l.Type == DataType.String && r.Type == DataType.String)
			{
				string a = (string)l.Object, b = (string)r.Object;
				CompareWork(a, b);
				c = string.CompareOrdinal(a, b);
			}
			else
			{
				return -1;
			}

			switch (op)
			{
				case OpCode.JLt: return c < 0 ? 1 : 0;
				case OpCode.JLe: return c <= 0 ? 1 : 0;
				case OpCode.JGt: return c > 0 ? 1 : 0;
				default: return c >= 0 ? 1 : 0;
			}
		}

		private int CurrentBasePointer()
		{
			return m_ExecutionStack.Count > 0 ? m_ExecutionStack.Peek().BasePointer : -1;
		}

		private int ExecJFor(Instruction i, int instructionPtr)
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



		private void ExecIncr(Instruction i)
		{
			// The counter is a stack slot of its own (the loop variable gets a copy), so it changes in place.
			m_ValueStack.Peek(0).Number += m_ValueStack.Peek(i.NumVal).Number;
		}


		private void ExecCNot(Instruction i)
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

		private void ExecNot(Instruction i)
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			top.SetBoolean(!top.ToScalar().CastToBool());
		}

		private void ExecBeginFn(Instruction i)
		{
			ref CallStackItem cur = ref m_ExecutionStack.Peek();

			cur.Debug_Symbols = i.SymbolList;

			// The locals live on the value stack at the base pointer, one slot per local symbol, each
			// undeclared until its declaration runs.
			m_ValueStack.PushUndeclared(i.NumVal);

			// Here rather than where the stack grows, which does not know the script.
			if (m_ValueStack.Items.Length != m_ChargedStack)
			{
				m_ChargedStack = m_ValueStack.Items.Length;
				m_Script.Charge((long)MemoryMeter.ValueBytes * m_ChargedStack);
			}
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
		/// locals, temporaries, arguments and the function value. Returns the return address.
		/// </summary>
		private int PopScriptFrame(out CallStackItemHandlers handlers)
		{
			ref CallStackItem csi = ref m_ExecutionStack.Peek();
			int retpoint = csi.ReturnAddress;
			int basePointer = csi.BasePointer;
			int argCount = csi.ArgCount;
			handlers = csi.Handlers;
			m_ExecutionStack.RemoveLast();

			if (m_OpenUpvalues != null)
				CloseUpvalues(basePointer);

			m_ValueStack.CropAtCount(basePointer - argCount - 1);
			return retpoint;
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


		private void ExecArgs(Instruction I)
		{
			// The arguments sit right below the frame's base pointer; the count is in the frame. The caller
			// expanded a last argument holding several values (Internal_ExecCall, PushHostArguments), so only
			// a call that returned nothing can be left at the end, and it passes no value.
			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			int numargs = frame.ArgCount;
			int basePointer = frame.BasePointer;
			int argsBase = basePointer - numargs;
			SymbolRef[] symbols = I.SymbolList;
			int fixedCount = symbols.Length;
			bool hasVarArgs = fixedCount > 0 && symbols[fixedCount - 1].i_Name == WellKnownSymbols.VARARGS;

			if (hasVarArgs)
				fixedCount--;

			// Copy the arguments, read in place, into the parameters' slots.
			for (int i = 0; i < fixedCount; i++)
			{
				ref LuaValue parameter = ref m_ValueStack[basePointer + symbols[i].i_Index];

				if (i >= numargs)
				{
					parameter = LuaValue.Nil;
					continue;
				}

				ref LuaValue argument = ref m_ValueStack[argsBase + i];

				if (argument.IsSingle)
					parameter = argument;
				else
					parameter = ParameterValue(argument);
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

				if (v.Type == DataType.Tuple)
					v = v.ToScalar();
			}

			m_ValueStack[basePointer + symbols[fixedCount].i_Index] = m_ValueStack.VarArgs(first, count);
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
		/// Calls the function below the top <paramref name="argsCount"/> values. A Lua function gets a frame
		/// and the returned address is its entry point; a C# function runs here. <paramref name="metamethod"/>
		/// counts the call against the nesting limit and adjusts its result to one value;
		/// <paramref name="call"/> is the call instruction, null for a call that is not one of the script's;
		/// <paramref name="returnsToPending"/> says that the frame below is a pending C# frame that takes the
		/// result (see <see cref="ClrCallWithHandlersReturned"/>).
		/// </summary>
		private int Internal_ExecCall(int argsCount, int instructionPtr, CallbackFunction handler = null,
			CallbackFunction continuation = null, bool thisCall = false, Instruction call = null, DynValue unwindHandler = null,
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
				// and the "will-be" return address is valid (we don't want to crash here)
				if (instructionPtr >= 0 && instructionPtr < this.m_RootChunk.Code.Count)
				{
					Instruction I = this.m_RootChunk.Code[instructionPtr];

					// and we are followed *exactly* by a RET 1
					if (I.OpCode == OpCode.Ret && I.NumVal == 1)
					{
						ref CallStackItem csi = ref m_ExecutionStack.Peek();

						// if the current stack item has no "odd" things pending and neither has the new coming one..
						// An entry frame stays: the loop that runs it returns to C# when it returns, and errors
						// unwind down to it. A call of anything but a function keeps the frame for its error.
						if ((fn.Type == DataType.Function || fn.Type == DataType.ClrFunction)
							&& csi.ClrFunction == null && csi.Handlers == null && (csi.Flags & CallStackItemFlags.EntryPoint) == 0
							&& continuation == null && unwindHandler == null && handler == null)
						{
							ScalarizeArguments(argsCount);
							instructionPtr = PerformTCO(instructionPtr, argsCount);
							flags |= CallStackItemFlags.TailCall;
						}
					}
				}
			}



			if (fn.Type == DataType.ClrFunction)
			{
				CallbackFunction callback = (CallbackFunction)fn.Object;
				CallStackItemHandlers handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);

				if (callback.BuiltinId >= BuiltinProtectedCall && handlers == null)
				{
					int entryPoint = ProtectedCallOfLuaFunction(argsCount, instructionPtr, cCalls,
						callback.BuiltinId == BuiltinProtectedCallWithMessageHandler);

					if (entryPoint >= 0)
						return entryPoint;
				}
				else if (callback.BuiltinId != 0 && handlers == null
					&& (callback.BuiltinId < BuiltinNext
						? TryFastCall(callback.BuiltinId, argsCount)
						: call != null && call.Name == IteratorCallName && IteratorStep(callback.BuiltinId, argsCount)))
					return instructionPtr;

				// Most functions over a string go over their first argument or the result once.
				if (argsCount > 0)
					StringWork(ref m_ValueStack.Peek(argsCount - 1));

				DynValue[] args = callback.ReadsArgumentsInPlace ? null : CreateArgsListForFunctionCall(argsCount);

				// instructionPtr - 1: instructionPtr already points to the next instruction at this moment
				// but we need the current instruction here
				SourceRef sref = GetCurrentSourceRef(instructionPtr - 1);

				int depth = m_ExecutionStack.Count;
				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.ClrFunction = callback;
				frame.ReturnAddress = instructionPtr;
				frame.CallingSourceRef = sref;
				frame.BasePointer = -1;
				frame.ArgCount = argsCount;
				frame.Handlers = handlers;
				frame.Flags = flags;
				frame.CCalls = cCalls;

				ScriptExecutionContext ctx = CallContext(depth, callback, sref);
				var ret = args == null
					? callback.InvokeOnStack(ctx, CallArguments(depth), m_ValueStack, m_ValueStack.Count - argsCount, argsCount, thisCall)
					: callback.InvokeFromProcessor(ctx, args, thisCall);

				if (m_Script.MemoryLimit != 0)
					ChargeResult(ReferenceEquals(ret, ScriptExecutionContext.ResultInContext) ? CallResult : ret.ToLuaValue());

				m_ValueStack.RemoveLast(argsCount + 1);

				if (ReferenceEquals(ret, ScriptExecutionContext.ResultInContext))
					m_ValueStack.Push(ctx.TakeResult());
				else
					m_ValueStack.Push(ret);

				StringWork(ref m_ValueStack.Peek());

				if (handlers != null)
					return ClrCallWithHandlersReturned(instructionPtr);

				m_ExecutionStack.RemoveLast();

				return Internal_CheckForTailRequests(null, instructionPtr);
			}
			else if (fn.Type == DataType.Function)
			{
				Closure closure = (Closure)fn.Object;
				ref CallStackItem frame = ref m_ExecutionStack.Push();
				frame.BasePointer = m_ValueStack.Count;
				frame.ArgCount = argsCount;
				frame.ReturnAddress = instructionPtr;
				frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
				frame.CallingSourceRef = GetCurrentSourceRef(instructionPtr - 1); // See right above in GetCurrentSourceRef(instructionPtr - 1)
				frame.Function = closure;
				frame.Upvalues = closure.Upvalues;
				frame.Handlers = CallStackItemHandlers.Create(continuation, handler, unwindHandler, metamethod, returnsToPending);
				frame.Flags = flags;
				frame.CCalls = cCalls;
				return closure.EntryPointByteCodeLocation;
			}

			// fallback to __call metamethod
			var m = GetMetamethod(fn, "__call", MetaCall);

			if (m != null && m.IsNotNil() && !IsCallLoop(m))
			{
				LuaValue[] tmp = new LuaValue[argsCount + 1];
				for (int i = 0; i < argsCount + 1; i++)
					tmp[i] = m_ValueStack.Pop();

				m_ValueStack.Push(m);

				for (int i = argsCount; i >= 0; i--)
					m_ValueStack.Push(tmp[i]);

				return Internal_ExecCall(argsCount + 1, instructionPtr, handler, continuation, false, null, unwindHandler, metamethod, returnsToPending);
			}

			// f()(): the function is the first value f returned, nil when it returned none.
			if (fn.Type == DataType.Tuple || fn.Type == DataType.Void)
			{
				m_ValueStack.Peek(argsCount) = ParameterValue(fn);
				return Internal_ExecCall(argsCount, instructionPtr, handler, continuation, thisCall, call, unwindHandler, metamethod, returnsToPending);
			}

			if (call == null)
				throw ScriptRuntimeException.AttemptToCallNonFunc(fn.Type);

			throw NamedTypeError("call", fn.Type, instructionPtr - 1, call.NumVal)
				?? ScriptRuntimeException.AttemptToCallNonFunc(fn.Type, string.IsNullOrEmpty(call.Name) ? null : call.Name);
		}

		/// <summary>
		/// Counts the strings and tuples that a C# function returned (<see cref="Script.MemoryLimit"/>).
		/// </summary>
		private void ChargeResult(LuaValue result)
		{
			if (result.Type == DataType.String)
				m_Script.Charge(MemoryMeter.StringBytes(((string)result.Object).Length));
			else if (result.Object is ValueStack)
				m_Script.Charge((long)MemoryMeter.ValueBytes * ValueStack.VarArgsCount(result.Number));
			else if (result.Type == DataType.Tuple)
			{
				DynValue[] values = result.TupleValue.Tuple;
				m_Script.Charge((long)MemoryMeter.TupleItemBytes * values.Length);

				foreach (DynValue v in values)
					if (v.Type == DataType.String)
						m_Script.Charge(MemoryMeter.StringBytes(v.String.Length));
			}
		}

		/// <summary>
		/// Whether a __call metamethod leads to no function because the __call of its tables is a loop.
		/// </summary>
		private bool IsCallLoop(DynValue metamethod)
		{
			for (int i = 0; i < MaxIndexLoop; i++)
			{
				if (metamethod == null || metamethod.Type == DataType.Function || metamethod.Type == DataType.ClrFunction)
					return false;

				metamethod = GetMetamethod(metamethod, "__call");
			}

			return true;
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
		/// or handlers. Returns f's entry point, or -1 with the stack unchanged when the first argument is
		/// not a Lua function (a C# function, a value with __call, nothing) or xpcall's second is not a
		/// function: the library's function handles those.
		/// </summary>
		private int ProtectedCallOfLuaFunction(int argsCount, int instructionPtr, int cCalls, bool messageHandler)
		{
			// The values in front of the arguments: f, and xpcall's message handler.
			int skip = messageHandler ? 2 : 1;

			if (argsCount < skip)
				return -1;

			LuaValue[] items = m_ValueStack.Items;
			int top = m_ValueStack.Count;
			int callee = top - argsCount;

			if (items[callee].Type != DataType.Function)
				return -1;

			CallStackItemHandlers handlers = CallStackItemHandlers.ProtectedCall;

			if (messageHandler)
			{
				DataType type = items[callee + 1].Type;

				if (type != DataType.Function && type != DataType.ClrFunction)
					return -1;

				if (!ReferenceEquals(items[callee + 1].Object, m_MessageHandler))
				{
					m_MessageHandlerHandlers = CallStackItemHandlers.ProtectedCallWithMessageHandler(items[callee + 1].ToDynValue());
					m_MessageHandler = items[callee + 1].Object;
				}

				handlers = m_MessageHandlerHandlers;
			}

			Closure closure = (Closure)items[callee].Object;
			items[callee - 1] = items[callee];

			// Each argument is one value, as the library's function reads it (CallbackArguments.RawGet).
			for (int k = callee + skip; k < top; k++)
				items[k - skip] = ParameterValue(items[k]);

			m_ValueStack.RemoveLast(skip);

			ref CallStackItem frame = ref m_ExecutionStack.Push();
			frame.BasePointer = m_ValueStack.Count;
			frame.ArgCount = argsCount - skip;
			frame.ReturnAddress = instructionPtr;
			frame.Debug_EntryPoint = closure.EntryPointByteCodeLocation;
			frame.CallingSourceRef = GetCurrentSourceRef(instructionPtr - 1);
			frame.Function = closure;
			frame.Upvalues = closure.Upvalues;
			frame.Handlers = handlers;
			frame.Flags = CallStackItemFlags.None;
			frame.CCalls = cCalls;
			return closure.EntryPointByteCodeLocation;
		}

		/// <summary>
		/// The function of <see cref="ProtectedCallOfLuaFunction"/> returned: its result on top of the value
		/// stack becomes (true, results), the tuple the continuation of pcall and xpcall builds
		/// (ErrorHandlingModule.pcall_continuation), without the continuation's context, argument list and
		/// status value: the status is the shared read-only one (docs/MIGRATING.md).
		/// </summary>
		private void ProtectedCallReturned()
		{
			ref LuaValue top = ref m_ValueStack.Peek();
			DynValue result = top.ToDynValue();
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
				top = LuaValue.True;
				return;
			}
			else
			{
				values = new DynValue[2];
				values[1] = result;
			}

			values[0] = DynValue.True;
			top = DynValue.NewTuple(values).ToLuaValue();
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
				return Internal_CheckForTailRequests(null, instructionPtr, true);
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
				ApplyReturnHandlers(handlers, csi.CallingSourceRef);
			}
			while (handlers.ReturnsToPending);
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
				m_ValueStack.Push(handlers.Continuation.Invoke(new ScriptExecutionContext(this, handlers.Continuation, sourceRef),
					new DynValue[1] { m_ValueStack.Pop().ToDynValue() }));

			if (handlers.Metamethod)
			{
				ref LuaValue top = ref m_ValueStack.Peek();
				top = ParameterValue(top);
			}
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

			// Re-push all cur args and func ptr
			for (int i = argsCount; i >= 0; i--)
				m_ValueStack.Push(args[i]);

			return retpoint;
		}




		private int ExecRet(Instruction i)
		{
			CallStackItemHandlers handlers;
			int retpoint = 0;

			if (i.NumVal == 0)
			{
				retpoint = PopScriptFrame(out handlers);
				m_ValueStack.Push(LuaValue.Void);
			}
			else if (i.NumVal == 1)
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

				retpoint = PopScriptFrame(out handlers);
				m_ValueStack.Push(retval);
				retpoint = Internal_CheckForTailRequests(i, retpoint);
			}
			else
			{
				throw new InternalErrorException("RET supports only 0 and 1 ret val scenarios");
			}

			if (handlers != null)
			{
				ApplyReturnHandlers(handlers, i.SourceCodeRef);

				if (handlers.ReturnsToPending)
					ReturnToPendingFrames();
			}

			return retpoint;
		}



		private int Internal_CheckForTailRequests(Instruction i, int instructionPtr, bool returnsToPending = false)
		{
			ref LuaValue tail = ref m_ValueStack.Peek(0);

			if (tail.Type == DataType.TailCallRequest)
			{
				TailCallData tcd = tail.TupleValue.TailCallData;

				m_ValueStack.RemoveLast(); // discard tail call request

				m_ValueStack.Push(tcd.Function);

				for (int ii = 0; ii < tcd.Args.Length; ii++)
					m_ValueStack.Push(tcd.Args[ii]);

				int depth = m_ExecutionStack.Count;
				int next;

				// A C# function that ends in a tail call of a C# function recurses here.
				EnterNative();

				try
				{
					next = Internal_ExecCall(tcd.Args.Length, instructionPtr, tcd.ErrorHandler, tcd.Continuation, false, null, tcd.ErrorHandlerBeforeUnwind,
						false, returnsToPending);
				}
				finally
				{
					LeaveNative();
				}

				// The C# function is gone, so the call instruction does not name this callee (debug.getinfo).
				if (tcd.Continuation == null && m_ExecutionStack.Count > depth)
					m_ExecutionStack.Peek().Flags |= CallStackItemFlags.TailCall;

				return next;
			}
			else if (tail.Type == DataType.YieldRequest)
			{
				m_SavedInstructionPtr = instructionPtr;
				return YIELD_SPECIAL_TRAP;
			}


			return instructionPtr;
		}



		private int JumpBool(Instruction i, bool expectedValueForJump, int instructionPtr)
		{
			ref LuaValue op = ref m_ValueStack.Peek();
			bool value = op.IsSingle ? op.CastToBool() : op.ToScalar().CastToBool();
			m_ValueStack.RemoveLast();

			if (value == expectedValueForJump)
				return i.NumVal;

			return instructionPtr;
		}

		private int ExecShortCircuitingOperator(Instruction i, int instructionPtr)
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
					throw NamedTypeError(ArithmeticOperation, wrong.Type, instructionPtr - 1, lc.HasValue ? 0 : 1)
						?? ScriptRuntimeException.ArithmeticOnNonNumber(wrong.ToDynValue());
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
				default: result = Math.Pow(ln, rn); break;
			}

			l.SetNumber(result);
			m_ValueStack.Count = top - 1;
			return instructionPtr;
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		private static double FusedArithmetic(OpCode op, double a, double b)
		{
			switch (op)
			{
				case OpCode.AddF: return a + b;
				case OpCode.SubF: return a - b;
				case OpCode.MulF: return a * b;
				case OpCode.DivF: return a / b;
				case OpCode.ModF: return Modulo(a, b);
				default: return Math.Pow(a, b);
			}
		}

		private static OpCode UnfusedArithmetic(OpCode op)
		{
			switch (op)
			{
				case OpCode.AddF: return OpCode.Add;
				case OpCode.SubF: return OpCode.Sub;
				case OpCode.MulF: return OpCode.Mul;
				case OpCode.DivF: return OpCode.Div;
				case OpCode.ModF: return OpCode.Mod;
				default: return OpCode.Power;
			}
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
				default: return MetaPow;
			}
		}

		/// <summary>
		/// Lua 5.2 modulo (manual 3.4.1): a - floor(a/b)*b, so the result has the sign of the divisor.
		/// </summary>
		internal static double Modulo(double a, double b)
		{
			return a - Math.Floor(a / b) * b;
		}

		private int ExecNeg(Instruction i, int instructionPtr)
		{
			ref LuaValue top = ref m_ValueStack.Peek();

			if (top.Type == DataType.Number)
			{
				top.Number = -top.Number;
				return instructionPtr;
			}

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
				else throw NamedTypeError(ArithmeticOperation, r.Type, instructionPtr - 1, 0)
					?? ScriptRuntimeException.ArithmeticOnNonNumber(r.ToDynValue());
			}
		}


		private int ExecEq(Instruction i, int instructionPtr)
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
				int ip = Internal_InvokeBinaryMetaMethod(l, r, "__eq", MetaEq, instructionPtr);
				if (ip != -1) return ip;
			}

			// then if types are different, ret false
			if (r.Type != l.Type)
			{
				if ((l.Type == DataType.Nil && r.Type == DataType.Void) || (l.Type == DataType.Void && r.Type == DataType.Nil))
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

				if (mr != null && (ml == mr || SameEqHandler(ml, mr)))
				{
					int ip = Internal_InvokeBinaryMetaMethod(l, r, "__eq", MetaEq, instructionPtr);
					if (ip != -1) return ip;
				}
			}

			// else perform standard comparison
			m_ValueStack.Push(LuaValue.FromBoolean(LuaValue.RawEquals(ref r, ref l)));
			return instructionPtr;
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

		private int ExecLess(Instruction i, int instructionPtr)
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
			else if (ls.Type == DataType.String && rs.Type == DataType.String)
			{
				CompareWork((string)ls.Object, (string)rs.Object);
				m_ValueStack.Push(LuaValue.FromBoolean(string.CompareOrdinal((string)ls.Object, (string)rs.Object) < 0));
			}
			else
			{
				int ip = Internal_InvokeBinaryMetaMethod(ls, rs, "__lt", MetaLt, instructionPtr);
				if (ip == -1)
					throw ScriptRuntimeException.CompareInvalidType(ls.ToDynValue(), rs.ToDynValue());
				else
					return ip;
			}

			return instructionPtr;
		}

		private int ExecLessEq(Instruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();
			LuaValue l = m_ValueStack.Pop().ToScalar();

			if (l.Type == DataType.Number && r.Type == DataType.Number)
			{
				m_ValueStack.Push(LuaValue.False);
				m_ValueStack.Push(LuaValue.FromBoolean(l.Number <= r.Number));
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
					ip = Internal_InvokeBinaryMetaMethod(r, l, "__lt", MetaLt, instructionPtr, LuaValue.True);

					if (ip == -1)
						throw ScriptRuntimeException.CompareInvalidType(l.ToDynValue(), r.ToDynValue());
					else
						return ip;
				}
				else
					return ip;
			}

			return instructionPtr;
		}

		private int ExecLen(Instruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();

			if (r.Type == DataType.String)
				m_ValueStack.Push(LuaValue.FromNumber(((string)r.Object).Length));
			else
			{
				int ip = Internal_InvokeUnaryMetaMethod(r, "__len", MetaLen, instructionPtr);
				if (ip != -1)
					return ip;
				else if (r.Type == DataType.Table)
					m_ValueStack.Push(LuaValue.FromNumber(((Table)r.Object).Length));

				else throw NamedTypeError("get length of", r.Type, instructionPtr - 1, 0)
					?? ScriptRuntimeException.LenOnInvalidType(r.ToDynValue());
			}

			return instructionPtr;
		}


		private int ExecConcat(Instruction i, int instructionPtr)
		{
			LuaValue r = m_ValueStack.Pop().ToScalar();
			LuaValue l = m_ValueStack.Pop().ToScalar();

			string rs = r.CastToString();
			string ls = l.CastToString();

			if (rs != null && ls != null)
			{
				NewString(ls.Length + rs.Length);
				m_ValueStack.Push(LuaValue.FromString(CoreLib.StringLib.LongText.Concat(ls, rs)));
				return instructionPtr;
			}
			else
			{
				int ip = Internal_InvokeBinaryMetaMethod(l, r, "__concat", MetaConcat, instructionPtr);
				if (ip != -1) return ip;
				else throw NamedTypeError("concatenate", ls == null ? l.Type : r.Type, instructionPtr - 1, ls == null ? 1 : 0)
					?? ScriptRuntimeException.ConcatOnNonString(l.ToDynValue(), r.ToDynValue());
			}

		}


		private void ExecTblInitI(Instruction i)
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
				LibraryWork(ValueStack.VarArgsCount(val.Number) >> 2);

				for (int k = 0; k < ValueStack.VarArgsCount(val.Number); k++)
					((Table)tbl.Object).InitNextArrayKeys(varArgs.VarArg(val.Number, k), true);
			}
			else if (i.NumVal == 0 || val.Type != DataType.Void) // a last f() that returned nothing adds nothing
			{
				((Table)tbl.Object).InitNextArrayKeys(val, i.NumVal != 0);
			}

			if (i.NumVal != 0)
				((Table)tbl.Object).EndArrayKeys();
		}

		private void ExecTblInitN(Instruction i)
		{
			// stack: tbl - key - val
			LuaValue val = m_ValueStack.Pop();
			LuaValue key = m_ValueStack.Pop().ToScalar(); // [f()] is the first value f returned
			LuaValue tbl = m_ValueStack.Peek();

			if (tbl.Type != DataType.Table)
				throw new InternalErrorException("Unexpected type in table ctor : {0}", tbl);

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

		private int ExecIndexSet(Instruction i, int instructionPtr)
		{
			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here

			// stack: vals.. - base - index
			// One value for a field or an array element that has a value already: it is replaced in place.
			FieldCache fieldCache = i.Cache;

			if (i.NumVal2 == 0 && (fieldCache != null || (i.Value == null && i.OpCode != OpCode.IndexSetL)))
			{
				int popped = (fieldCache != null) ? 1 : 2;
				ref LuaValue stored = ref m_ValueStack.Peek(i.NumVal + popped);
				ref LuaValue table = ref m_ValueStack.Peek(popped - 1);

				if (table.Type == DataType.Table && stored.IsSingle && stored.Type != DataType.Nil)
				{
					if (fieldCache != null)
					{
						if (fieldCache.TrySetCached((Table)table.Object, ref stored))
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
					}
				}
			}

			bool isNameIndex = i.OpCode == OpCode.IndexSetN;
			bool isMultiIndex = (i.OpCode == OpCode.IndexSetL);

			LuaValue originalIdx = i.Value != null ? i.Value.ToLuaValue() : m_ValueStack.Pop();
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = m_ValueStack.Pop().ToScalar();
			LuaValue value = GetStoreValue(i);
			LuaValue h;

			if (i.Value == null)
				StringWork(ref idx);

			// A constant string key stored into a table: write the cached entry in place, or find it and
			// cache it. A new key goes straight in when there is no metatable, else the general path runs.
			if (obj.Type == DataType.Table && idx.Type == DataType.String && i.Value != null && !isMultiIndex && value.IsNotNil())
			{
				Table table = (Table)obj.Object;
				FieldCache cache = i.Cache ?? (i.Cache = new FieldCache((string)idx.Object));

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

					if (!ud.Descriptor.SetIndex(this.GetScript(), ud.Object, i.Value ?? originalIdx.ToDynValue(), value.ToDynValue(), isNameIndex))
					{
						throw ScriptRuntimeException.UserDataMissingField(ud.Descriptor.Name, idx.String);
					}

					return instructionPtr;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__newindex", MetaNewIndex, out h))
						throw IndexError(i, obj, instructionPtr - 1, nestedMetaOps);
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.RemoveLast(); // burn extra value ?

					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					m_ValueStack.Push(value);
					return Internal_ExecCall(3, instructionPtr, metamethod: true);
				}
				else
				{
					obj = h;
				}
			}
			throw ScriptRuntimeException.LoopInNewIndex();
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
			var code = m_RootChunk.Code;
			return address > 0 && code[address - 1].OpCode == OpCode.Copy && code[address + 1].OpCode == OpCode.Swap;
		}

		private int ExecIndex(Instruction i, int instructionPtr)
		{
			// A field read whose cache hits replaces the table on top of the stack with the value.
			FieldCache fieldCache = i.Cache;

			if (fieldCache != null)
			{
				ref LuaValue top = ref m_ValueStack.Peek();

				if (top.Type == DataType.Table && fieldCache.TryGet((Table)top.Object, ref top))
					return instructionPtr;

				// A method of a string (s:sub()): the same cached path, from the table the string metatable's
				// __index names.
				if (top.Type == DataType.String)
				{
					Table strings = StringIndexTable();

					if (strings != null && fieldCache.TryGet(strings, ref top))
						return instructionPtr;
				}

				// A method called on a userdata (obj:Method()).
				if (top.Type == DataType.UserData)
				{
					CallbackFunction method = fieldCache.MethodOf((UserData)top.Object);

					if (method != null)
					{
						top = LuaValue.FromObject(DataType.ClrFunction, method);
						return instructionPtr;
					}
				}
			}
			else if (i.Value == null && i.OpCode != OpCode.IndexL)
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
			}

			int nestedMetaOps = MaxIndexLoop; // sanity check, to avoid potential infinite loop here

			// stack: base - index
			bool isNameIndex = i.OpCode == OpCode.IndexN;

			bool isMultiIndex = (i.OpCode == OpCode.IndexL);

			LuaValue originalIdx = i.Value != null ? i.Value.ToLuaValue() : m_ValueStack.Pop();
			LuaValue idx = originalIdx.ToScalar();
			LuaValue obj = m_ValueStack.Pop().ToScalar();

			LuaValue h;

			if (i.Value == null)
				StringWork(ref idx); // the table hashes the key

			// A constant string key read from a table: the cached path, or a lookup through __index tables
			// that caches it. A string is read as the table its metatable's __index names, when it names one.
			if ((obj.Type == DataType.Table || obj.Type == DataType.String) && idx.Type == DataType.String && i.Value != null && !isMultiIndex)
			{
				Table table = (obj.Type == DataType.Table) ? (Table)obj.Object : StringIndexTable();
				FieldCache cache = (table == null) ? null : i.Cache ?? (i.Cache = new FieldCache((string)idx.Object));

				if (cache != null && !cache.Disabled)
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
			if (obj.Type == DataType.UserData && isNameIndex && IsMethodCall(instructionPtr - 1))
			{
				var descriptor = ((UserData)obj.Object).Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
				FieldCache cache = i.Cache ?? (i.Cache = new FieldCache((string)idx.Object));
				CallbackFunction method = descriptor != null ? cache.LookupMethod(descriptor) : null;

				if (method != null)
				{
					m_ValueStack.Push(LuaValue.FromObject(DataType.ClrFunction, method));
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
					DynValue index = i.Value ?? originalIdx.ToDynValue();

					var dispatching = ud.Descriptor as Interop.BasicDescriptors.DispatchingUserDataDescriptor;
					LuaValue v = default(LuaValue);
					bool found;

					if (dispatching != null)
					{
						found = dispatching.IndexUserData(this.GetScript(), ud, index, isNameIndex, out v);
					}
					else
					{
						DynValue d = ud.Descriptor.Index(this.GetScript(), ud.Object, index, isNameIndex);
						found = d != null;

						if (found)
							v = d.ToLuaValue();
					}

					if (!found)
					{
						throw ScriptRuntimeException.UserDataMissingField(ud.Descriptor.Name, idx.String);
					}

					m_ValueStack.Push(v);
					return instructionPtr;
				}
				else
				{
					if (!GetMetamethodRaw(obj, "__index", MetaIndex, out h))
						throw IndexError(i, obj, instructionPtr - 1, nestedMetaOps);
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
				{
					if (isMultiIndex) throw new ScriptRuntimeException("cannot multi-index through metamethods. userdata expected");
					m_ValueStack.Push(h);
					m_ValueStack.Push(obj);
					m_ValueStack.Push(idx);
					return Internal_ExecCall(2, instructionPtr, metamethod: true);
				}
				else
				{
					obj = h;
				}
			}

			throw ScriptRuntimeException.LoopInIndex();
		}
	}
}
