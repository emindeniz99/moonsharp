using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace JsOnRegisters
{
	sealed partial class Runtime
	{
		struct Frame
		{
			public JsFunction Function;
			public int Pc, Base, Result, Above;
			public bool FromHost, Constructs;
		}

		const int MaxDepth = 20000;

		public Value[] Stack = new Value[1024];
		Frame[] m_Frames = new Frame[64];
		int m_FrameCount;
		int m_Top, m_Used; // where a call from C# puts its values; how far registers were used, to let go of objects
		Value m_Result;
		public int Epoch;
		// Loops and calls count down to it: the place for time and instruction limits.
		int m_Countdown = 1 << 20;

		void Interrupt() { m_Countdown = 1 << 20; }

		void Grow(int size)
		{
			if (size > 4000000)
				throw new JsError("RangeError: Maximum call stack size exceeded");

			Array.Resize(ref Stack, Math.Max(size, 2 * Stack.Length));
		}

		public Value Call(JsFunction f, Value self, params Value[] arguments)
		{
			int at = m_Top, depth = m_FrameCount;

			if (at + arguments.Length + 2 > Stack.Length)
				Grow(at + arguments.Length + 2);

			Stack[at].Set(ref self);

			for (int k = 0; k < arguments.Length; k++)
				Stack[at + 1 + k].Set(ref arguments[k]);

			try
			{
				if (f.Native != null)
				{
					m_Top = at + 1 + arguments.Length;
					return f.Native(this, at, arguments.Length);
				}

				Enter(f, at, arguments.Length, 0, true, false);
				Run();
				return m_Result;
			}
			finally
			{
				m_FrameCount = depth;
				m_Top = at;

				if (depth == 0)
				{
					Array.Clear(Stack, 0, Math.Min(m_Used, Stack.Length));
					m_Used = 0;
				}
			}
		}

		// A frame for f, whose this is at `at` and whose arguments follow.
		void Enter(JsFunction f, int at, int count, int result, bool fromHost, bool constructs)
		{
			FunctionCode code = f.Code;
			int end = at + Math.Max(code.FrameSize, count + 1);

			if (end + 1 > Stack.Length)
				Grow(end + 1);

			if (end > m_Used)
				m_Used = end;

			if (m_FrameCount == m_Frames.Length)
			{
				if (m_FrameCount >= MaxDepth)
					throw new JsError("RangeError: Maximum call stack size exceeded");

				Array.Resize(ref m_Frames, 2 * m_FrameCount);
			}

			if (count < code.Parameters)
			{
				for (int k = count; k < code.Parameters; k++)
					Stack[at + 1 + k].SetEmpty(Tag.Undefined);
			}

			if (code.HasRest)
			{
				int rest = Math.Max(0, count - code.Parameters), first = at + 1 + code.Parameters;
				var items = new Value[rest];

				for (int k = 0; k < rest; k++)
					items[k].Set(ref Stack[first + k]);

				Stack[first].SetObject(Tag.Array, new JsObject(ArrayShape, items, rest));
			}

			ref Frame frame = ref m_Frames[m_FrameCount++];

			if (!ReferenceEquals(frame.Function, f))
				frame.Function = f;

			frame.Pc = 0;
			frame.Base = at;
			frame.Result = result;
			frame.FromHost = fromHost;
			frame.Constructs = constructs;
		}

		void Run()
		{
			Value[] stack;
			Value[] K;
			Instr[] code;
			PropertyCache[] caches;
			Cell[] cells;
			FunctionCode function;
			int bp, pc, open = 0;

			enter:
			{
				ref Frame frame = ref m_Frames[m_FrameCount - 1];
				JsFunction f = frame.Function;
				function = f.Code;
				cells = f.Cells;
				code = function.Code;
				caches = function.Caches;
				K = function.K;
				bp = frame.Base;
				pc = frame.Pc;
				stack = Stack;
			}

			while (true)
			{
				ref Instr i = ref code[pc++];

				switch (i.Op)
				{
					case Op.Move:
						stack[bp + i.A].Set(ref stack[bp + i.B]);
						continue;
					case Op.LoadK:
						stack[bp + i.A].Set(ref K[i.B]);
						continue;
					case Op.GetGlobal:
						{
							ref PropertyCache c = ref caches[i.C];

							if (Global.Shape == c.Shape && c.Slot >= 0)
								stack[bp + i.A].Set(ref Global.Slots[c.Slot]);
							else
								ReadGlobal(ref c, function.Names[i.C], ref stack[bp + i.A]);
						}
						continue;
					case Op.GetUp:
						{
							ref Value v = ref cells[i.B].Value;

							if (v.Type == Tag.Hole)
								throw NotYet();

							stack[bp + i.A].Set(ref v);
						}
						continue;
					case Op.SetUp:
						{
							ref Value v = ref cells[i.A].Value;

							if (v.Type == Tag.Hole)
								throw NotYet();

							v.Set(ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]));
						}
						continue;
					case Op.GetCell:
						{
							ref Value v = ref ((Cell)stack[bp + i.B].Object).Value;

							if (v.Type == Tag.Hole)
								throw NotYet();

							stack[bp + i.A].Set(ref v);
						}
						continue;
					case Op.SetCell:
						((Cell)stack[bp + i.A].Object).Value.Set(ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]));
						continue;
					case Op.NewCell:
						{
							var cell = new Cell();

							if (i.N != 0)
								cell.Value.Type = Tag.Hole;

							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;
					case Op.CellFrom:
						{
							var cell = new Cell();
							cell.Value.Set(ref stack[bp + i.A]);
							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;
					case Op.NextCell:
						{
							var cell = new Cell();
							cell.Value.Set(ref ((Cell)stack[bp + i.A].Object).Value);
							stack[bp + i.A].SetObject(Tag.Cell, cell);
						}
						continue;

					case Op.GetLength:
						{
							ref Value v = ref stack[bp + i.B];

							if (v.Type == Tag.Array)
							{
								stack[bp + i.A].SetNumber(((JsObject)v.Object).Length);
								continue;
							}

							if (v.Type == Tag.String)
							{
								stack[bp + i.A].SetNumber(((string)v.Object).Length);
								continue;
							}
						}
						goto case Op.GetField;
					case Op.GetField:
						{
							ref Value v = ref stack[bp + i.B];
							ref PropertyCache c = ref caches[i.C];

							if (v.Type == Tag.Object || v.Type == Tag.Array)
							{
								JsObject o = (JsObject)v.Object;

								if (o.Shape == c.Shape)
								{
									if (c.Holder == null && c.Slot >= 0)
									{
										stack[bp + i.A].Set(ref o.Slots[c.Slot]);
										continue;
									}

									if (c.Epoch == Epoch)
									{
										if (c.Slot >= 0)
											stack[bp + i.A].Set(ref c.Holder.Slots[c.Slot]);
										else
											stack[bp + i.A].SetEmpty(Tag.Undefined);

										continue;
									}
								}
							}

							ReadField(ref v, ref c, function.Names[i.C], ref stack[bp + i.A]);
						}
						continue;
					case Op.Self:
						{
							ref Value v = ref stack[bp + i.B];
							ref PropertyCache c = ref caches[i.C];

							if (v.Type == Tag.Object || v.Type == Tag.Array)
							{
								JsObject o = (JsObject)v.Object;

								if (o.Shape == c.Shape && c.Holder != null && c.Epoch == Epoch)
								{
									if (i.B != i.A + 1)
										stack[bp + i.A + 1].Set(ref v);

									stack[bp + i.A].Set(ref c.Holder.Slots[c.Slot]);
									continue;
								}
							}

							if (i.B != i.A + 1)
								stack[bp + i.A + 1].Set(ref v);

							ReadField(ref stack[bp + i.A + 1], ref c, function.Names[i.C], ref stack[bp + i.A]);
						}
						continue;
					case Op.SetField:
						{
							ref Value v = ref stack[bp + i.A];
							ref Value value = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							ref PropertyCache c = ref caches[i.B];

							if (v.Type == Tag.Object || v.Type == Tag.Array)
							{
								JsObject o = (JsObject)v.Object;

								if (o.Shape == c.Shape)
								{
									if (c.Next == null)
									{
										o.Slots[c.Slot].Set(ref value);
										continue;
									}

									if (c.Epoch == Epoch && c.Slot < o.Slots.Length && !o.IsProto)
									{
										o.Slots[c.Slot].Set(ref value);
										o.Shape = c.Next;
										continue;
									}
								}
							}

							WriteField(ref v, ref c, function.Names[i.B], ref value);
						}
						continue;
					case Op.GetElem:
						{
							ref Value v = ref stack[bp + i.B];
							ref Value key = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							if (key.Type == Tag.Number && (v.Type == Tag.Array || v.Type == Tag.Object))
							{
								JsObject o = (JsObject)v.Object;
								int at = (int)key.Number;
								Value[] items = o.Items;

								// A key past the length is a hole or an empty slot, never a value.
								if (at == key.Number && (uint)at < (uint)o.Length && (uint)at < (uint)items.Length)
								{
									ref Value item = ref items[at];

									if (item.Type != Tag.Hole)
									{
										stack[bp + i.A].Set(ref item);
										continue;
									}
								}
							}

							ReadElement(ref v, ref key, ref stack[bp + i.A]);
						}
						continue;
					case Op.SetElem:
						{
							ref Value v = ref stack[bp + i.A];
							ref Value key = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value value = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);

							if (key.Type == Tag.Number && (v.Type == Tag.Array || v.Type == Tag.Object))
							{
								JsObject o = (JsObject)v.Object;
								int at = (int)key.Number;

								if (at == key.Number && (uint)at < (uint)o.Length)
								{
									o.Items[at].Set(ref value);
									continue;
								}
							}

							WriteElement(ref v, ref key, ref value);
						}
						continue;

					case Op.AddRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.Type == Tag.Number && r.Type == Tag.Number)
								stack[bp + i.A].SetNumber(l.Number + r.Number);
							else
								Add(ref l, ref r, ref stack[bp + i.A]);
						}
						continue;
					case Op.SubRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.Type == Tag.Number && r.Type == Tag.Number)
								stack[bp + i.A].SetNumber(l.Number - r.Number);
							else
								stack[bp + i.A].SetNumber(ToNumber(ref l) - ToNumber(ref r));
						}
						continue;
					case Op.MulRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.Type == Tag.Number && r.Type == Tag.Number)
								stack[bp + i.A].SetNumber(l.Number * r.Number);
							else
								stack[bp + i.A].SetNumber(ToNumber(ref l) * ToNumber(ref r));
						}
						continue;
					case Op.DivRR:
						{
							ref Value l = ref stack[bp + i.B];
							ref Value r = ref stack[bp + i.C];

							if (l.Type == Tag.Number && r.Type == Tag.Number)
								stack[bp + i.A].SetNumber(l.Number / r.Number);
							else
								stack[bp + i.A].SetNumber(ToNumber(ref l) / ToNumber(ref r));
						}
						continue;
					case Op.ModRR:
						stack[bp + i.A].SetNumber(Remainder(ToNumber(ref stack[bp + i.B]), ToNumber(ref stack[bp + i.C])));
						continue;
					case Op.AddRK:
						{
							ref Value l = ref stack[bp + i.B];

							if (l.Type == Tag.Number)
								stack[bp + i.A].SetNumber(l.Number + K[i.C].Number);
							else
								Add(ref l, ref K[i.C], ref stack[bp + i.A]);
						}
						continue;
					case Op.SubRK:
						{
							ref Value l = ref stack[bp + i.B];
							stack[bp + i.A].SetNumber((l.Type == Tag.Number ? l.Number : ToNumber(ref l)) - K[i.C].Number);
						}
						continue;
					case Op.MulRK:
						{
							ref Value l = ref stack[bp + i.B];
							stack[bp + i.A].SetNumber((l.Type == Tag.Number ? l.Number : ToNumber(ref l)) * K[i.C].Number);
						}
						continue;
					case Op.DivRK:
						{
							ref Value l = ref stack[bp + i.B];
							stack[bp + i.A].SetNumber((l.Type == Tag.Number ? l.Number : ToNumber(ref l)) / K[i.C].Number);
						}
						continue;
					case Op.ModRK:
						{
							ref Value l = ref stack[bp + i.B];
							double x = l.Type == Tag.Number ? l.Number : ToNumber(ref l), y = K[i.C].Number;
							int a = (int)x, b = (int)y;
							stack[bp + i.A].SetNumber(a == x && b == y && a > 0 && b > 0 ? a % b : Remainder(x, y));
						}
						continue;
					case Op.Bits:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							double x = l.Type == Tag.Number ? l.Number : ToNumber(ref l), y = r.Type == Tag.Number ? r.Number : ToNumber(ref r);
							int a = (int)x, b = (int)y;

							// Whole numbers of 32 bits are the common case; the others wrap around.
							if (a != x) a = ToInt32(x);
							if (b != y) b = ToInt32(y);

							stack[bp + i.A].SetNumber(i.N == 0 ? a & b : i.N == 1 ? a | b : i.N == 2 ? a ^ b : i.N == 3 ? a << b : i.N == 4 ? a >> b : (uint)a >> b);
						}
						continue;
					case Op.Concat:
						Concat(bp + i.B, i.C, ref stack[bp + i.A]);
						continue;
					case Op.Neg:
						stack[bp + i.A].SetNumber(-ToNumber(ref stack[bp + i.B]));
						continue;
					case Op.Not:
						stack[bp + i.A].SetBoolean(!stack[bp + i.B].Truthy);
						continue;
					case Op.ToNumber:
						stack[bp + i.A].SetNumber(ToNumber(ref stack[bp + i.B]));
						continue;
					case Op.Inc:
						{
							ref Value v = ref stack[bp + i.A];

							if (v.Type == Tag.Number)
								v.Number += i.N;
							else
								v.SetNumber(ToNumber(ref v) + i.N);
						}
						continue;
					case Op.CmpLt:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							stack[bp + i.A].SetBoolean((l.Type == Tag.Number && r.Type == Tag.Number ? l.Number < r.Number : Less(ref l, ref r, false)) != (i.N != 0));
						}
						continue;
					case Op.CmpLe:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							stack[bp + i.A].SetBoolean((l.Type == Tag.Number && r.Type == Tag.Number ? l.Number <= r.Number : Less(ref l, ref r, true)) != (i.N != 0));
						}
						continue;
					case Op.CmpEq:
						{
							ref Value l = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							ref Value r = ref (i.C >= 0 ? ref stack[bp + i.C] : ref K[~i.C]);
							stack[bp + i.A].SetBoolean(Value.StrictEquals(ref l, ref r) != (i.N != 0));
						}
						continue;

					case Op.Jmp:
						if (i.C < pc && --m_Countdown <= 0)
							Interrupt();

						pc = i.C;
						continue;
					case Op.JmpT:
						if (stack[bp + i.A].Truthy)
							pc = i.C;
						continue;
					case Op.JmpF:
						if (!stack[bp + i.A].Truthy)
							pc = i.C;
						continue;
					case Op.OrJmp:
						if (stack[bp + i.B].Truthy == (i.N != 0))
						{
							stack[bp + i.A].Set(ref stack[bp + i.B]);
							pc = i.C;
						}
						continue;
					case Op.LtJf:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (!(l.Type == Tag.Number && r.Type == Tag.Number ? l.Number < r.Number : Less(ref l, ref r, false)))
								pc = i.C;
						}
						continue;
					case Op.LtJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.Type == Tag.Number && r.Type == Tag.Number ? l.Number < r.Number : Less(ref l, ref r, false))
								pc = i.C;
						}
						continue;
					case Op.LeJf:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (!(l.Type == Tag.Number && r.Type == Tag.Number ? l.Number <= r.Number : Less(ref l, ref r, true)))
								pc = i.C;
						}
						continue;
					case Op.LeJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.Type == Tag.Number && r.Type == Tag.Number ? l.Number <= r.Number : Less(ref l, ref r, true))
								pc = i.C;
						}
						continue;
					case Op.EqJf:
					case Op.EqJt:
						{
							ref Value l = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);
							bool equal = l.Type == r.Type && (l.Type == Tag.Number ? l.Number == r.Number : Value.StrictEquals(ref l, ref r));

							if (equal == (i.Op == Op.EqJt))
								pc = i.C;
						}
						continue;
					case Op.LooseJf:
					case Op.LooseJt:
						if (LooseEquals(ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]), ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B])) == (i.Op == Op.LooseJt))
							pc = i.C;
						continue;
					case Op.LoopLt:
						{
							ref Value l = ref stack[bp + i.A];
							ref Value r = ref (i.B >= 0 ? ref stack[bp + i.B] : ref K[~i.B]);

							if (l.Type == Tag.Number)
								l.Number += 1;
							else
								l.SetNumber(ToNumber(ref l) + 1);

							if (r.Type == Tag.Number ? l.Number < r.Number : Less(ref l, ref r, false))
							{
								if (--m_Countdown <= 0)
									Interrupt();

								pc = i.C;
							}
						}
						continue;

					case Op.Call:
						{
							int a = bp + i.A;
							int count = i.N >= 0 ? i.N : open - a - 2;
							ref Value callee = ref stack[a];

							if (callee.Type != Tag.Function)
								throw NotAFunction(function, pc - 1, ref callee);

							JsFunction f = (JsFunction)callee.Object;

							if (i.C != 0)
								stack[a + 1].SetEmpty(Tag.Undefined);

							if (f.Code != null)
							{
								if (f.IsClass)
									throw new JsError("TypeError: Class constructor " + f.Name + " cannot be invoked without 'new'");

								if (--m_Countdown <= 0)
									Interrupt();

								m_Frames[m_FrameCount - 1].Pc = pc;
								Enter(f, a + 1, count, i.B, false, false);
								goto enter;
							}

							m_Top = a + 2 + count;
							Value result = f.Native(this, a + 1, count);
							stack = Stack;
							stack[bp + i.B].Set(ref result);
						}
						continue;
					case Op.New:
						{
							int a = bp + i.A;
							int count = i.N >= 0 ? i.N : open - a - 2;
							ref Value callee = ref stack[a];

							if (callee.Type != Tag.Function || ((JsFunction)callee.Object).Code == null)
								throw NotAFunction(function, pc - 1, ref callee);

							JsFunction f = (JsFunction)callee.Object;
							var o = new JsObject(f.Instance ?? MakeInstance(f));

							if (f.InstanceSlots > 0)
								o.Slots = new Value[f.InstanceSlots];

							stack[a + 1].SetObject(Tag.Object, o);
							m_Frames[m_FrameCount - 1].Pc = pc;
							Enter(f, a + 1, count, i.B, false, true);
						}
						goto enter;
					case Op.Spread:
						{
							int a = bp + i.A;
							open = SpreadItems(a);
							stack = Stack;
						}
						continue;
					case Op.Ret:
						{
							ref Value v = ref (i.A >= 0 ? ref stack[bp + i.A] : ref K[~i.A]);
							ref Frame frame = ref m_Frames[--m_FrameCount];

							if (frame.Constructs)
							{
								ref Value self = ref stack[bp];
								JsFunction f = frame.Function;
								int slots = ((JsObject)self.Object).Shape.Count;

								if (slots > f.InstanceSlots)
									f.InstanceSlots = slots;

								if (v.Type < Tag.Object || v.Type > Tag.Function)
									v = ref self;
							}

							if (frame.FromHost)
							{
								m_Result = v;
								return;
							}

							ref Frame caller = ref m_Frames[m_FrameCount - 1];
							stack[caller.Base + frame.Result].Set(ref v);
							JsFunction back = caller.Function;
							function = back.Code;
							cells = back.Cells;
							code = function.Code;
							caches = function.Caches;
							K = function.K;
							bp = caller.Base;
							pc = caller.Pc;
						}
						continue;

					case Op.Closure:
						stack[bp + i.A].SetObject(Tag.Function, MakeClosure(function.Functions[i.B], bp, cells));
						continue;
					case Op.Class:
						stack[bp + i.A].SetObject(Tag.Function, MakeClass(function, function.Classes[i.B], bp, cells));
						continue;
					case Op.NewObject:
						{
							ObjectLiteral literal = function.Objects[i.C];
							var o = new JsObject(literal.Shape ?? MakeLiteral(literal));
							int count = literal.Keys.Length;

							if (count > 0)
							{
								var slots = new Value[count];

								for (int k = 0; k < slots.Length; k++)
									slots[k].Set(ref stack[bp + i.B + k]);

								o.Slots = slots;
							}

							stack[bp + i.A].SetObject(Tag.Object, o);
						}
						continue;
					case Op.NewArray:
						{
							var items = new Value[i.C];

							for (int k = 0; k < items.Length; k++)
								items[k].Set(ref stack[bp + i.B + k]);

							stack[bp + i.A].SetObject(Tag.Array, new JsObject(ArrayShape, items, items.Length));
						}
						continue;
					case Op.AddItems:
						{
							JsObject o = (JsObject)stack[bp + i.A].Object;

							for (int k = 0; k < i.C; k++)
								o.SetItem(o.Length, ref stack[bp + i.B + k]);
						}
						continue;
					case Op.RegExp:
						stack[bp + i.A].SetObject(Tag.Object, MakeRegExp((RegExpProgram)K[i.B].Object));
						continue;
					case Op.ForOfPrep:
						if (stack[bp + i.A].Type != Tag.Array)
							throw new JsError("this trial has for-of for arrays only");

						stack[bp + i.A + 1].SetNumber(0);
						continue;
					case Op.ForOf:
						{
							JsObject o = (JsObject)stack[bp + i.A].Object;
							ref Value at = ref stack[bp + i.A + 1];
							int k = (int)at.Number;

							if (k < o.Length)
							{
								at.Number = k + 1;
								ref Value item = ref o.Items[k];

								if (item.Type != Tag.Hole)
									stack[bp + i.B].Set(ref item);
								else
									stack[bp + i.B].SetEmpty(Tag.Undefined);

								if (--m_Countdown <= 0)
									Interrupt();
							}
							else
							{
								pc = i.C;
							}
						}
						continue;
				}
			}
		}

		static JsError NotYet() { return new JsError("ReferenceError: Cannot access a variable before initialization"); }

		static JsError NotAFunction(FunctionCode function, int pc, ref Value callee)
		{
			// The name of what was called, as the engine for Lua finds it: from the instruction that wrote the register.
			short a = function.Code[pc].A;

			for (int k = pc - 1; k >= 0; k--)
			{
				Instr w = function.Code[k];

				if (w.A == a && (w.Op == Op.Self || w.Op == Op.GetField || w.Op == Op.GetGlobal))
					return new JsError("TypeError: " + function.Names[w.C] + " is not a function");
			}

			return new JsError("TypeError: " + (callee.Type == Tag.Undefined ? "undefined" : "value") + " is not a function");
		}
	}
}
