using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// iterator.map(f) and the others that give an iterator: each step takes from the one they were called on.
		sealed class HelperIterator : LibraryIterator
		{
			public enum Helper : byte { Map, Filter, Take, Drop, FlatMap }

			public Helper Kind;
			public Value Source, Next; // the iterator and its next
			public Value Inner, InnerNext; // flatMap: the one that a call of the function gave; Inner is undefined between two
			public JsFunction Function;
			public double Left; // take and drop
			double m_Count;
			public bool IsRunning, IsDone;

			public override int Step(Runtime r, int to)
			{
				int at, before;

				if (IsRunning)
					return r.FailType("Generator is already running") ? 1 : -1;

				if (IsDone)
					return 0;

				// The iterator, its next, a value; then the function's this, its two arguments, and an iterator inside.
				if (!r.Hold(8, out at, out before))
					return -1;

				r.Stack[at] = Source;
				r.Stack[at + 1] = Next;
				IsRunning = true;
				int step = StepOn(r, at);
				IsRunning = false;

				if (step > 0)
					r.Stack[to].Set(ref r.Stack[at + 2]);
				else
					IsDone = true;

				r.m_NativeTop = before;
				return step;
			}

			int StepOn(Runtime r, int at)
			{
				if (Kind == Helper.Take && Left-- <= 0)
					return r.CloseIterator(at, false) ? 0 : -1;

				while (true)
				{
					if (!r.Work(4))
						return -1;

					int step;

					if (!Inner.IsUndefined)
					{
						r.Stack[at + 6] = Inner;
						r.Stack[at + 7] = InnerNext;
						step = r.StepIterator(at + 6, at + 2);

						if (step > 0)
							return 1;

						Inner = Value.Undefined;

						if (step < 0)
							return r.CloseIterator(at, true) ? 0 : -1;
					}

					step = r.StepIterator(at, at + 2);

					if (step <= 0 || Kind == Helper.Take)
						return step;

					if (Kind == Helper.Drop)
					{
						if (Left-- > 0)
							continue;

						return 1;
					}

					if (!r.Ask(Function, at, at + 3, ref m_Count))
						return -1;

					if (Kind == Helper.Map)
						r.Stack[at + 2].Set(ref r.Stack[at + 3]);
					else if (Kind == Helper.FlatMap)
					{
						if (!r.Flattenable(at + 3, false))
							return r.CloseIterator(at, true) ? 0 : -1;

						Inner = r.Stack[at + 3];
						InnerNext = r.Stack[at + 4];
						continue;
					}
					else if (!r.Stack[at + 3].Truthy)
						continue;

					return 1;
				}
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(120);
				meter.Add(Source.Object);
				meter.Add(Next.Object);
				meter.Add(Inner.Object);
				meter.Add(InnerNext.Object);
				meter.Add(Function);
			}
		}

		// What Iterator.from makes of an iterator that does not have the methods.
		sealed class WrappedIterator : IHeld
		{
			public Value Source, Next;

			public void Visit(MemoryMeter meter)
			{
				meter.Count(60);
				meter.Add(Source.Object);
				meter.Add(Next.Object);
			}
		}

		// Stack[to] = f(Stack[at + 2], count) for the iterator at `at`, which is closed after an error.
		bool Ask(JsFunction f, int at, int to, ref double count)
		{
			Stack[to].SetEmpty(Tag.Undefined);
			Stack[to + 1].Set(ref Stack[at + 2]);
			Stack[to + 2].SetNumber(count++);
			return Call(f, to, 2, to) || CloseIterator(at, true);
		}

		// Stack[at], something iterable or an iterator, becomes the iterator, and Stack[at + 1] its next.
		bool Flattenable(int at, bool texts)
		{
			Value v = Stack[at];

			if (!v.HasProperties && !(texts && v.IsText))
				return FailType(TextOf(v) + " is not an object");

			if (!Get(ref v, SymbolIterator, at + 1))
				return false;

			if (!Stack[at + 1].IsNullish)
			{
				if (!Stack[at + 1].IsFunction)
					return FailType(TextOf(Stack[at + 1]) + " is not a function");

				if (!CallWith((JsFunction)Stack[at + 1].Object, v, 0, default(Value), at))
					return false;
			}

			return Stack[at].HasProperties ? ReadNext(at) : FailType(TextOf(Stack[at]) + " is not an object");
		}

		// The iterator Stack[at] is not wanted: a bad argument was given.
		bool Unwanted(int at)
		{
			Value error = Error;
			bool isNew = m_IsNew;
			CallReturn(Stack[at]);

			if (!m_Stopped)
			{
				Error = error;
				m_IsNew = isNew;
			}

			return false;
		}

		// A method of Iterator.prototype with a function as its argument, or a number: registers from c on hold the iterator and its next, and more.
		bool HelperStart(int at, int n, string name, int registers, out int c, out JsFunction f)
		{
			Value given = Argument(at, n, 0);
			c = 0;
			f = given.IsFunction ? (JsFunction)given.Object : null;

			if (!Stack[at].HasProperties)
				return FailType("Iterator.prototype." + name + " called on non-object");

			if (f == null)
				return FailType(TextOf(given) + " is not a function") || Unwanted(at);

			return HelperIteratorAt(at, registers, out c);
		}

		bool HelperIteratorAt(int at, int registers, out int c)
		{
			if (!Reserve(registers, out c))
				return false;

			Stack[c].Set(ref Stack[at]);
			return ReadNext(c);
		}

		void SetupIteratorHelpers()
		{
			JsFunction iterator = null;
			iterator = Constructor("Iterator", 0, IteratorProto, (r, at, n, to) =>
			{
				if (r.NewTarget == null || r.NewTarget == iterator)
					return r.FailType(r.NewTarget == null ? "Constructor Iterator requires 'new'" : "Abstract class Iterator not directly constructable");

				return r.Room(PlainObject.Bytes) && r.Return(to, Value.Of(new PlainObject(r.RootOf(r.IteratorProto))));
			});
			AccessorLike(IteratorProto, NameConstructor, "constructor", Value.Of(iterator));
			AccessorLike(IteratorProto, SymbolToStringTag, "[Symbol.toStringTag]", Value.Of("Iterator"));

			var helperProto = new PlainObject(NewRoot(IteratorProto)) { IsProto = true };
			Method(helperProto, "next", 0, s_LibraryNext);
			Method(helperProto, "return", 0, (r, at, n, to) =>
			{
				HelperIterator i;
				int c;

				if (!r.ThisData(at, "Iterator Helper.prototype.return", out i))
					return false;

				if (i.IsRunning)
					return r.FailType("Generator is already running");

				if (!i.IsDone)
				{
					i.IsDone = true;

					if (!r.Reserve(2, out c))
						return false;

					bool ok = i.Inner.IsUndefined || r.CallReturn(i.Inner);
					r.Stack[c] = i.Source;
					r.Stack[c + 1] = i.Next;

					if (!r.CloseIterator(c, !ok))
						return false;
				}

				r.Stack[to].SetEmpty(Tag.Undefined);
				return r.IteratorResult(to, true);
			});
			Define(helperProto, SymbolToStringTag, Flags.Configurable, Value.Of("Iterator Helper"));

			foreach (HelperIterator.Helper one in new[] { HelperIterator.Helper.Map, HelperIterator.Helper.Filter, HelperIterator.Helper.FlatMap })
			{
				HelperIterator.Helper kind = one;
				string name = kind == HelperIterator.Helper.Map ? "map" : kind == HelperIterator.Helper.Filter ? "filter" : "flatMap";
				Method(IteratorProto, name, 1, (r, at, n, to) =>
				{
					int c;
					JsFunction f;
					return r.HelperStart(at, n, name, 2, out c, out f)
						&& r.Return(to, r.MakeIterator(helperProto, new HelperIterator { Kind = kind, Source = r.Stack[c], Next = r.Stack[c + 1], Inner = Value.Undefined, Function = f }));
				});
			}

			foreach (HelperIterator.Helper one in new[] { HelperIterator.Helper.Take, HelperIterator.Helper.Drop })
			{
				HelperIterator.Helper kind = one;
				string name = kind == HelperIterator.Helper.Take ? "take" : "drop";
				Method(IteratorProto, name, 1, (r, at, n, to) =>
				{
					int c;
					double count;
					Value given = r.Argument(at, n, 0);

					if (!r.Stack[at].HasProperties)
						return r.FailType("Iterator.prototype." + name + " called on non-object");

					if (!r.ToNumber(ref given, out count) || (double.IsNaN(count) || Math.Truncate(count) < 0 || count > 9007199254740991 && !double.IsInfinity(count)) && !r.Fail("RangeError", r.TextOf(given) + " must be positive"))
						return r.Unwanted(at);

					return r.HelperIteratorAt(at, 2, out c)
						&& r.Return(to, r.MakeIterator(helperProto, new HelperIterator { Kind = kind, Source = r.Stack[c], Next = r.Stack[c + 1], Inner = Value.Undefined, Left = Math.Truncate(count) }));
				});
			}

			// Those that go through all of it at once. what: 0 forEach, 1 some, 2 every, 3 find.
			for (int k = 0; k < 4; k++)
			{
				int what = k;
				string name = k == 0 ? "forEach" : k == 1 ? "some" : k == 2 ? "every" : "find";
				Method(IteratorProto, name, 1, (r, at, n, to) =>
				{
					int c, step;
					JsFunction f;
					double count = 0;

					if (!r.HelperStart(at, n, name, 6, out c, out f))
						return false;

					while ((step = r.StepIterator(c, c + 2)) > 0)
					{
						if (!r.Work(4) || !r.Ask(f, c, c + 3, ref count))
							return false;

						if (what > 0 && r.Stack[c + 3].Truthy != (what == 2))
						{
							r.Stack[c + 3] = what == 3 ? r.Stack[c + 2] : Value.Of(what == 1);
							return r.CloseIterator(c, false) && r.Return(to, r.Stack[c + 3]);
						}
					}

					return step == 0 && r.Return(to, what == 1 || what == 2 ? Value.Of(what == 2) : Value.Undefined);
				});
			}

			Method(IteratorProto, "reduce", 1, (r, at, n, to) =>
			{
				int c, step;
				JsFunction f;
				double count = 0;

				if (!r.HelperStart(at, n, "reduce", 8, out c, out f))
					return false;

				if (n > 1)
					r.Stack[c + 7].Set(ref r.Stack[at + 2]);
				else
				{
					step = r.StepIterator(c, c + 7);
					count = 1;

					if (step <= 0)
						return step == 0 && r.FailType("Reduce of a done iterator with no initial value");
				}

				while ((step = r.StepIterator(c, c + 2)) > 0)
				{
					r.Stack[c + 3].SetEmpty(Tag.Undefined);
					r.Stack[c + 4].Set(ref r.Stack[c + 7]);
					r.Stack[c + 5].Set(ref r.Stack[c + 2]);
					r.Stack[c + 6].SetNumber(count++);

					if (!r.Work(4) || !r.Call(f, c + 3, 3, c + 7) && !r.CloseIterator(c, true))
						return false;
				}

				return step == 0 && r.Return(to, r.Stack[c + 7]);
			});
			Method(IteratorProto, "toArray", 0, (r, at, n, to) =>
			{
				int c, step;

				if (!r.Stack[at].HasProperties)
					return r.FailType("Iterator.prototype.toArray called on non-object");

				if (!r.HelperIteratorAt(at, 4, out c))
					return false;

				JsArray items = r.MakeArray(new Value[0], 0);
				r.Stack[c + 3] = Value.Of(items);

				while ((step = r.StepIterator(c, c + 2)) > 0)
					if (!r.Work(4) || !r.SetItem(items, items.Length, ref r.Stack[c + 2]))
						return false;

				return step == 0 && r.Return(to, Value.Of(items));
			});

			var wrapProto = new PlainObject(NewRoot(IteratorProto)) { IsProto = true };
			Method(wrapProto, "next", 0, (r, at, n, to) =>
			{
				WrappedIterator w;

				if (!r.ThisData(at, "next of a wrapped iterator", out w))
					return false;

				return w.Next.IsFunction ? r.CallWith((JsFunction)w.Next.Object, w.Source, 0, default(Value), to) : r.FailType(r.TextOf(w.Next) + " is not a function");
			});
			Method(wrapProto, "return", 0, (r, at, n, to) =>
			{
				WrappedIterator w;
				int c;

				if (!r.ThisData(at, "return of a wrapped iterator", out w) || !r.Reserve(1, out c) || !r.Get(ref w.Source, r.NameReturn, c))
					return false;

				if (!r.Stack[c].IsNullish)
					return r.Stack[c].IsFunction ? r.CallWith((JsFunction)r.Stack[c].Object, w.Source, 0, default(Value), to) : r.FailType(r.TextOf(r.Stack[c]) + " is not a function");

				r.Stack[to].SetEmpty(Tag.Undefined);
				return r.IteratorResult(to, true);
			});
			Method(PropertiesOf(iterator), "from", 1, (r, at, n, to) =>
			{
				int c;
				Value given = r.Argument(at, n, 0);

				if (!r.Reserve(2, out c))
					return false;

				r.Stack[c] = given;

				if (!r.Flattenable(c, true))
					return false;

				JsObject proto = r.ObjectOf(ref r.Stack[c]);

				while (proto != null && proto != r.IteratorProto)
					if (!r.Work(1) || !r.PrototypeOf(proto, out proto))
						return false;

				if (proto != null)
					return r.Return(to, r.Stack[c]);

				return r.Room(PlainObject.Bytes + 60) && r.Return(to, Value.Of(new PlainObject(r.RootOf(wrapProto)) { Data = new WrappedIterator { Source = r.Stack[c], Next = r.Stack[c + 1] } }));
			});
		}

		// A property that looks like one with a value and lets objects below it have one of their own: a getter and a setter, since old programs assign to it.
		void AccessorLike(JsObject home, Name key, string name, Value value)
		{
			Getter(home, key, name, (r, at, n, to) => r.Return(to, value), (r, at, n, to) =>
			{
				Value self = r.Stack[at], given = r.Argument(at, n, 0);
				JsObject o = r.ObjectOf(ref self);
				Descriptor d;
				bool found;

				if (o == null || o == home)
					return r.FailType(o == null ? "Iterator.prototype." + name + " set on a non-object" : "Cannot assign to this property on Iterator.prototype");

				if (!r.FindOwn(o, -1, key, out d, out found))
					return false;

				return (found ? r.Put(ref self, key, ref given) : r.CreateProperty(o, r.KeyValue(key), given)) && r.Return(to, Value.Undefined);
			});
		}
	}
}
