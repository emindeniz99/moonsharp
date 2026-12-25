using System;

namespace JsEngine
{
	// Iterator, its methods, and Iterator.from.
	sealed partial class Runtime
	{
		enum HelperKind : byte { Map, Filter, Take, Drop, FlatMap, Chunks, Windows }

		JsFunction m_Iterator;
		JsObject m_HelperProto, m_WrapProto;

		// An iterator that the library gives for others: what next() and return() do with it. A generator of the standard.
		static readonly Native s_NextOfHelper = NextOf<Helper>();

		abstract class Helper : LibraryIterator
		{
			public override Native Next { get { return s_NextOfHelper; } }

			bool m_Runs, m_Started, m_Done;

			// The next value into c + 2: 1, or 0 at the end, or -1 for an error. Six registers.
			protected abstract int Advance(Runtime r, int c);
			// Closes what is open, with four registers. It has ended before that.
			protected abstract bool CloseAll(Runtime r, int c);
			protected virtual void End() { m_Done = true; }

			public override int Step(Runtime r, int to)
			{
				int c, before, step = -1;

				if (m_Runs)
					return r.FailType("Generator is already running") ? 1 : -1;

				if (m_Done)
					return 0;

				// One helper of another of another: the loop asks them without a call that would count.
				if (r.IsTooDeep)
					return r.Fail("RangeError", "Maximum call stack size exceeded") ? 1 : -1;

				m_Runs = m_Started = true;
				r.m_NativeDepth++;

				if (r.Hold(6, out c, out before))
				{
					step = Advance(r, c);
					r.Stack[to].Set(ref r.Stack[c + 2]);
					r.m_NativeTop = before;
				}

				r.m_NativeDepth--;
				m_Runs = false;

				if (step <= 0)
					End();

				return step;
			}

			public bool Close(Runtime r)
			{
				int c, before;

				if (m_Runs)
					return r.FailType("Generator is already running");

				if (m_Done)
					return true;

				if (!r.Hold(4, out c, out before))
					return false;

				m_Done = true;
				m_Runs = m_Started;
				bool ok = CloseAll(r, c);
				m_Runs = false;
				r.m_NativeTop = before;
				return ok;
			}
		}

		// What map, filter, take, drop, flatMap, chunks and windows give.
		sealed class HelperIterator : Helper
		{
			public HelperKind Kind;
			public Value Source, SourceNext;
			public JsFunction Function;
			public double Left; // of take and drop; how many a chunk or a window has
			public bool TakesPart; // of windows: one that has less than that, if there is no other
			Value m_Inner = Value.Undefined, m_InnerNext = Value.Undefined; // of flatMap: what the last item gave
			JsArray m_Window; // the last one, or the chunk that grows
			double m_Count;

			protected override void End()
			{
				base.End();
				Source = SourceNext = m_Inner = m_InnerNext = Value.Undefined;
				Function = null;
				m_Window = null;
			}

			// The next value into c + 2. The source is in c and c + 1; a call has the three from c + 3 on and what comes after them.
			protected override int Advance(Runtime r, int c)
			{
				r.Stack[c].Set(ref Source);
				r.Stack[c + 1].Set(ref SourceNext);

				if (Kind >= HelperKind.Chunks)
					return Group(r, c);

				if (Kind == HelperKind.Take)
				{
					if (Left <= 0)
						return r.CloseIterator(c, false) ? 0 : -1;

					Left--;
				}

				while (true)
				{
					if (Kind == HelperKind.FlatMap && !m_Inner.IsUndefined)
					{
						r.Stack[c + 3].Set(ref m_Inner);
						r.Stack[c + 4].Set(ref m_InnerNext);
						int inner = r.StepIterator(c + 3, c + 2);
						m_Inner.Set(ref r.Stack[c + 3]);
						m_InnerNext.Set(ref r.Stack[c + 4]);

						if (inner != 0)
							return inner > 0 || r.CloseIterator(c, true) ? 1 : -1;
					}

					int step = r.StepIterator(c, c + 2, false, Kind == HelperKind.Drop && Left > 0);

					if (step <= 0)
						return step;

					if (!r.Work(1))
						return -1;

					if (Kind == HelperKind.Take || Kind == HelperKind.Drop && Left <= 0)
						return 1;

					if (Kind == HelperKind.Drop)
					{
						Left--;
						continue;
					}

					if (!r.CallWithCount(Function, c + 2, m_Count++))
						return r.CloseIterator(c, true) ? 1 : -1;

					if (Kind == HelperKind.Map)
					{
						r.Stack[c + 2].Set(ref r.Stack[c + 3]);
						return 1;
					}

					if (Kind == HelperKind.Filter)
					{
						if (r.Stack[c + 3].Truthy)
							return 1;

						continue;
					}

					if (!r.OpenFlat(c + 3, false, "Iterator.prototype.flatMap"))
						return r.CloseIterator(c, true) ? 1 : -1;

					m_Inner.Set(ref r.Stack[c + 3]);
					m_InnerNext.Set(ref r.Stack[c + 4]);
				}
			}

			// A chunk or a window as an array.
			int Group(Runtime r, int c)
			{
				if (Source.IsUndefined)
					return 0; // the last one was shorter

				if (m_Window == null)
				{
					r.Charge(JsArray.Bytes);
					m_Window = r.MakeArray(Array.Empty<Value>(), 0);
				}

				while (true)
				{
					int step = r.StepIterator(c, c + 2);

					if (step < 0)
						return -1;

					// An array counts its place here.
					SourceNext.Set(ref r.Stack[c + 1]);

					if (step == 0)
					{
						Source = Value.Undefined;

						if (m_Window.Length == 0 || Kind == HelperKind.Windows && (!TakesPart || m_Window.Length >= Left))
							return 0;

						r.Stack[c + 2] = Value.Of(m_Window);
						return 1;
					}

					if (m_Window.Length >= Left)
					{
						Array.Copy(m_Window.Items, 1, m_Window.Items, 0, m_Window.Length - 1);
						m_Window.Items[m_Window.Length - 1].Set(ref r.Stack[c + 2]);
					}
					else if (!r.SetItem(m_Window, m_Window.Length, ref r.Stack[c + 2]))
						return -1;

					if (!r.Work(1))
						return -1;

					if (m_Window.Length < Left)
						continue;

					r.Stack[c + 2] = Value.Of(m_Window);

					if (Kind == HelperKind.Chunks)
						m_Window = null;
					else
					{
						if (!r.Room(JsArray.Bytes + 16L * m_Window.Length) || !r.Work(m_Window.Length >> 3))
							return -1;

						var items = new Value[m_Window.Length];
						Array.Copy(m_Window.Items, items, items.Length);
						r.Stack[c + 2] = Value.Of(r.MakeArray(items, items.Length));
					}

					return 1;
				}
			}

			protected override bool CloseAll(Runtime r, int c)
			{
				r.Stack[c].Set(ref Source);
				r.Stack[c + 1].Set(ref SourceNext);
				r.Stack[c + 2].Set(ref m_Inner);
				r.Stack[c + 3].Set(ref m_InnerNext);
				End();
				bool ok = r.CloseIterator(c + 2, false);
				return r.CloseIterator(c, !ok);
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(160);
				meter.Add(Source.Object);
				meter.Add(SourceNext.Object);
				meter.Add(m_Inner.Object);
				meter.Add(m_InnerNext.Object);
				meter.Add(Function);
				meter.Add(m_Window);
			}
		}

		// Iterator.from makes one for an iterator that does not inherit from Iterator.prototype.
		sealed class WrappedIterator : IHeld
		{
			public Value Source;
			public Value Next;

			public void Visit(MemoryMeter meter)
			{
				meter.Count(56);
				meter.Add(Source.Object);
				meter.Add(Next.Object);
			}
		}

		// f(Stack[c], count) with this undefined. Stack[c] stays and the result is behind it.
		bool CallWithCount(JsFunction f, int c, double count)
		{
			Stack[c + 1].SetEmpty(Tag.Undefined);
			Stack[c + 2].Set(ref Stack[c]);
			Stack[c + 3].SetNumber(count);
			return Call(f, c + 1, 2, c + 1);
		}

		// Stack[at], something iterable or an iterator, becomes an iterator in Stack[at] and Stack[at + 1].
		bool OpenFlat(int at, bool texts, string method)
		{
			Value self = Stack[at];

			if (!self.HasProperties && !(texts && self.IsText))
				return FailType(method + " called on non-object");

			if (self.IsArray && IteratesPlainly((JsArray)self.Object))
				return OpenIterator(at);

			if (!Get(ref self, SymbolIterator, at + 1))
				return false;

			if (!Stack[at + 1].IsNullish)
			{
				if (!Stack[at + 1].IsFunction)
					return FailType("'" + TextOf(Stack[at + 1]) + "' returned for property 'Symbol(Symbol.iterator)' of object '" + ReceiverText(self) + "' is not a function");

				if (!CallWith((JsFunction)Stack[at + 1].Object, self, 0, default(Value), at))
					return false;

				if (!Stack[at].HasProperties)
					return FailType(ReceiverText(self) + " is not iterable");
			}

			return ReadNext(at);
		}

		void SetupIteratorHelpers()
		{
			m_Iterator = Method(Global, "Iterator", 0, (r, at, n, to) =>
			{
				if (r.NewTarget == null)
					return r.FailType("Constructor Iterator requires 'new'");

				if (r.NewTarget == r.m_Iterator)
					return r.FailType("Abstract class Iterator not directly constructable");

				r.Charge(PlainObject.Bytes);
				return r.Return(to, new PlainObject(r.RootOf(r.IteratorProto)));
			});
			m_Iterator.Constructs = true;
			Define(PropertiesOf(m_Iterator), NamePrototype, Flags.None, Value.Of(IteratorProto));
			OwnByAccessor(NameConstructor, "constructor", Value.Of(m_Iterator));
			OwnByAccessor(SymbolToStringTag, "[Symbol.toStringTag]", Value.Of("Iterator"));
			m_HelperProto = NewIteratorProto("Iterator Helper", s_NextOfHelper);
			Method(m_HelperProto, "return", 0, (r, at, n, to) =>
			{
				Helper h;

				if (!r.ThisData(at, "return of an iterator", out h) || !h.Close(r))
					return false;

				r.Stack[to].SetEmpty(Tag.Undefined);
				return r.IteratorResult(to, true);
			});
			m_WrapProto = new PlainObject(NewRoot(IteratorProto)) { IsProto = true };
			Method(m_WrapProto, "next", 0, (r, at, n, to) =>
			{
				WrappedIterator w;

				if (!r.ThisData(at, "next of an iterator", out w))
					return false;

				return w.Next.IsFunction ? r.CallWith((JsFunction)w.Next.Object, w.Source, 0, default(Value), to) : r.FailType(r.TextOf(w.Next) + " is not a function");
			});
			Method(m_WrapProto, "return", 0, (r, at, n, to) =>
			{
				WrappedIterator w;
				int c;

				if (!r.ThisData(at, "return of an iterator", out w) || !r.Reserve(1, out c) || !r.Get(ref w.Source, r.NameReturn, c))
					return false;

				if (!r.Stack[c].IsNullish)
					return r.Stack[c].IsFunction ? r.CallWith((JsFunction)r.Stack[c].Object, w.Source, 0, default(Value), to) : r.FailType(r.TextOf(r.Stack[c]) + " is not a function");

				r.Stack[to].SetEmpty(Tag.Undefined);
				return r.IteratorResult(to, true);
			});
			Method(m_Iterator, "from", 1, (r, at, n, to) =>
			{
				int c;

				if (!r.Reserve(2, out c))
					return false;

				r.Stack[c] = r.Argument(at, n, 0);

				// An array becomes an object here, and not the pair for the engine itself.
				if (r.Stack[c].IsArray && r.IteratesPlainly((JsArray)r.Stack[c].Object))
					return r.Return(to, r.MakeIterator(r.ArrayIteratorProto, new ArrayIterator { Of = r.Stack[c], Kind = IterationKind.Values }));

				if (!r.OpenFlat(c, true, "Iterator.from"))
					return false;

				for (JsObject o = r.ObjectOf(ref r.Stack[c]); ;)
				{
					if (!r.Work(1) || !r.PrototypeOf(o, out o))
						return false;

					if (o == null)
						break;

					if (o == r.IteratorProto)
						return r.Return(to, r.Stack[c]);
				}

				r.Charge(PlainObject.Bytes + 56);
				return r.Return(to, new PlainObject(r.RootOf(r.m_WrapProto)) { Data = new WrappedIterator { Source = r.Stack[c], Next = r.Stack[c + 1] } });
			});

			Lazy("map", HelperKind.Map);
			Lazy("filter", HelperKind.Filter);
			Lazy("take", HelperKind.Take);
			Lazy("drop", HelperKind.Drop);
			Lazy("flatMap", HelperKind.FlatMap);
			Method(IteratorProto, "chunks", 1, (r, at, n, to) => r.Grouped(at, n, to, HelperKind.Chunks));
			Method(IteratorProto, "windows", 1, (r, at, n, to) => r.Grouped(at, n, to, HelperKind.Windows));
			Method(IteratorProto, "includes", 1, (r, at, n, to) => r.IteratorIncludes(at, n, to));
			Method(IteratorProto, "join", 1, (r, at, n, to) => r.IteratorJoin(at, n, to));
			SetupIteratorZip();

			Eager("forEach");
			Eager("some");
			Eager("every");
			Eager("find");
			Method(IteratorProto, "reduce", 1, (r, at, n, to) =>
			{
				JsFunction f;
				int c, step;

				// The iterator, the sum, and the call with its four.
				if (!r.ThisIterator(at, n, "reduce", true, 7, out c, out f))
					return false;

				double count = 0;

				if (n > 1)
					r.Stack[c + 2] = r.Stack[at + 2];
				else
				{
					if ((step = r.StepIterator(c, c + 2)) <= 0)
						return step == 0 && r.FailType("Reduce of a done iterator with no initial value");

					count = 1;
				}

				while ((step = r.StepIterator(c, c + 5)) > 0)
				{
					r.Stack[c + 3].SetEmpty(Tag.Undefined);
					r.Stack[c + 4].Set(ref r.Stack[c + 2]);
					r.Stack[c + 6].SetNumber(count++);

					if (!r.Call(f, c + 3, 3, c + 2) || !r.Work(1))
						return r.CloseIterator(c, true);
				}

				return step == 0 && r.Return(to, r.Stack[c + 2]);
			});
			Method(IteratorProto, "toArray", 0, (r, at, n, to) =>
			{
				JsFunction f;
				int c;
				return r.ThisIterator(at, n, "toArray", false, 2, out c, out f) && r.RestOf(c, to);
			});
		}

		// A property of Iterator.prototype that reads as v. An object that inherits it gets one of its own when it is written, and the prototype itself says no.
		void OwnByAccessor(Name key, string name, Value v)
		{
			Getter(IteratorProto, key, name, (r, at, n, to) => r.Return(to, v), (r, at, n, to) =>
			{
				JsObject o = r.ObjectOf(ref r.Stack[at]);
				Value value = r.Argument(at, n, 0), self = r.Stack[at];
				Descriptor d;

				if (o == null || o == r.IteratorProto)
					return r.FailType("Cannot assign to this property of " + (o == null ? r.TextOf(self) : "Iterator.prototype"));

				Value name = key.Text != null ? Value.Of(key.Text) : Value.Of(Tag.Symbol, key);
				bool found;
				return r.FindOwn(o, -1, key, out d, out found) && (found ? r.PutKey(self, name, value) : r.CreateProperty(o, name, value)) && r.Return(to, Value.Undefined);
			});
		}

		// `this` and its next in the first two of so many registers. What is wrong with the argument closes it.
		bool ThisIterator(int at, int n, string method, bool wantsFunction, int registers, out int c, out JsFunction f)
		{
			f = null;
			c = 0;

			if (!Stack[at].HasProperties)
				return FailType("Iterator.prototype." + method + " called on non-object");

			if (!Reserve(registers, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (wantsFunction && (f = FunctionArgument(at, n, 0)) == null)
				return CloseIterator(c, true);

			return ReadNext(c);
		}

		void Lazy(string name, HelperKind kind)
		{
			Method(IteratorProto, name, 1, (r, at, n, to) =>
			{
				JsFunction f;
				int c;
				double left = 0;
				bool counts = kind == HelperKind.Take || kind == HelperKind.Drop;

				if (counts && r.Stack[at].HasProperties)
				{
					bool ok = r.NumberArgument(at, n, 0, out left);

					if (!ok || double.IsNaN(left) || Math.Truncate(left) < 0 || left > 9007199254740991 && !double.IsInfinity(left))
					{
						if (ok)
							r.Fail("RangeError", r.TextOf(r.Argument(at, n, 0)) + " must be positive");

						if (!r.Reserve(2, out c))
							return false;

						r.Stack[c].Set(ref r.Stack[at]);
						return r.CloseIterator(c, true);
					}
				}

				if (!r.ThisIterator(at, n, name, !counts, 2, out c, out f))
					return false;

				r.Charge(160);
				return r.Return(to, r.MakeIterator(r.m_HelperProto, new HelperIterator { Kind = kind, Source = r.Stack[c], SourceNext = r.Stack[c + 1], Function = f, Left = Math.Truncate(left) }));
			});
		}

		// What is wrong with an argument closes the iterator. False.
		bool RefuseArgument(int at, string error, string message)
		{
			int c;
			Fail(error, message);

			if (!Reserve(2, out c))
				return false;

			Stack[c].Set(ref Stack[at]);
			return CloseIterator(c, true);
		}

		bool Grouped(int at, int n, int to, HelperKind kind)
		{
			Value size = Argument(at, n, 0), rest = kind == HelperKind.Windows ? Argument(at, n, 1) : Value.Undefined;
			JsFunction f;
			int c;

			if (Stack[at].HasProperties)
			{
				if (!size.IsNumber || double.IsInfinity(size.Number) || size.Number != Math.Floor(size.Number))
					return RefuseArgument(at, "TypeError", ReceiverText(size) + " is not a whole number");

				if (size.Number < 1 || size.Number > uint.MaxValue)
					return RefuseArgument(at, "RangeError", ReceiverText(size) + " is not between 1 and 4294967295");

				if (!rest.IsUndefined && (!rest.IsText || Rope.TextOf(rest.Object) != "only-full" && Rope.TextOf(rest.Object) != "allow-partial"))
					return RefuseArgument(at, "TypeError", "The second argument is not one of: only-full, allow-partial");
			}

			if (!ThisIterator(at, n, kind == HelperKind.Chunks ? "chunks" : "windows", false, 2, out c, out f))
				return false;

			Charge(160);
			return Return(to, MakeIterator(m_HelperProto, new HelperIterator { Kind = kind, Source = Stack[c], SourceNext = Stack[c + 1], Left = size.Number, TakesPart = rest.IsText && Rope.TextOf(rest.Object) == "allow-partial" }));
		}

		bool IteratorIncludes(int at, int n, int to)
		{
			Value wanted = Argument(at, n, 0), skipped = Argument(at, n, 1);
			double left = skipped.IsNumber ? skipped.Number : 0;
			JsFunction f;
			int c, step;

			if (Stack[at].HasProperties && !skipped.IsUndefined)
			{
				if (!skipped.IsNumber || double.IsNaN(left) || left != Math.Floor(left))
					return RefuseArgument(at, "TypeError", ReceiverText(skipped) + " is not a whole number");

				if (left < 0 || left > 9007199254740991 && !double.IsInfinity(left))
					return RefuseArgument(at, "RangeError", ReceiverText(skipped) + " must be positive");
			}

			if (!ThisIterator(at, n, "includes", false, 3, out c, out f))
				return false;

			while ((step = StepIterator(c, c + 2)) > 0)
			{
				if (!Work(1))
					return false;

				if (left > 0)
					left--;
				else if (Value.Same(ref Stack[c + 2], ref wanted) || Stack[c + 2].IsNumber && wanted.IsNumber && Stack[c + 2].Number == wanted.Number)
					return CloseIterator(c, false) && Return(to, true);
			}

			return step == 0 && Return(to, false);
		}

		bool IteratorJoin(int at, int n, int to)
		{
			string separator = ",";
			JsFunction f;
			int c, own, step;

			if (Stack[at].HasProperties && n > 0 && !Stack[at + 1].IsUndefined && (separator = ToText(ref Stack[at + 1])) == null)
			{
				if (!Reserve(2, out own))
					return false;

				Stack[own].Set(ref Stack[at]);
				return CloseIterator(own, true);
			}

			if (!ThisIterator(at, n, "join", false, 3, out c, out f))
				return false;

			var b = new System.Text.StringBuilder();
			bool isFirst = true;
			long held = m_HeldBytes; // the meter does not see the text that grows

			while ((step = StepIterator(c, c + 2)) > 0)
			{
				string text = "";

				if (!Stack[c + 2].IsNullish && (text = ToText(ref Stack[c + 2])) == null)
				{
					m_HeldBytes = held;
					return CloseIterator(c, true);
				}

				long more = text.Length + (isFirst ? 0 : separator.Length);

				if (b.Length + more > MaxText && Fail("RangeError", "Invalid string length") || b.Length + more > MaxText)
				{
					m_HeldBytes = held;
					return CloseIterator(c, true);
				}

				m_HeldBytes += 2 * more;

				if (!Room(2 * more) || !Work(1))
				{
					m_HeldBytes = held;
					return false;
				}

				if (!isFirst)
					b.Append(separator);

				b.Append(text);
				isFirst = false;
			}

			m_HeldBytes = held;
			return step == 0 && RoomForText(b.Length) && Return(to, b.ToString());
		}

		void Eager(string name)
		{
			Method(IteratorProto, name, 1, (r, at, n, to) =>
			{
				JsFunction f;
				int c, step;

				if (!r.ThisIterator(at, n, name, true, 6, out c, out f))
					return false;

				double count = 0;

				while ((step = r.StepIterator(c, c + 2)) > 0)
				{
					if (!r.CallWithCount(f, c + 2, count++) || !r.Work(1))
						return r.CloseIterator(c, true);

					if (name != "forEach" && r.Stack[c + 3].Truthy != (name == "every"))
						return r.CloseIterator(c, false) && r.Return(to, name == "find" ? r.Stack[c + 2] : Value.Of(name == "some"));
				}

				return step == 0 && r.Return(to, name == "some" || name == "every" ? Value.Of(name == "every") : Value.Undefined);
			});
		}
	}
}
