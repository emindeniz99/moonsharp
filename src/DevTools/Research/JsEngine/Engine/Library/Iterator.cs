using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The iterator objects of the library: of arrays here, of Map and Set in their file. for-of, spread and patterns call Step without an object for each result.
	abstract class LibraryIterator : IHeld
	{
		public abstract int Step(Runtime r, int to); // 1: a value in r.Stack[to], 0: the end, -1: an error
		// The same for one that gives pairs, without the pair: its two items in r.Stack[key] and r.Stack[value]. NoPair: it gives something else.
		public virtual int StepPair(Runtime r, int key, int value) { return Runtime.NoPair; }
		public abstract void Visit(MemoryMeter meter);
		public abstract Native Next { get; } // what `next` of its prototype is in the library
	}

	enum IterationKind : byte { Values, Keys, Entries }

	sealed partial class Runtime
	{
		static readonly Native s_NextItem = NextOf<ArrayIterator>(), s_NextCharacter = NextOf<TextIterator>(), s_NextKey = NextOf<KeyIterator>();

		sealed class ArrayIterator : LibraryIterator
		{
			public override Native Next { get { return s_NextItem; } }

			public Value Of; // undefined after the end
			public IterationKind Kind;
			public double At;

			public override int Step(Runtime r, int to) { return Step(r, to, Kind == IterationKind.Entries); }

			public override int StepPair(Runtime r, int key, int value)
			{
				if (Kind != IterationKind.Entries)
					return NoPair;

				int step = Step(r, value, false);

				if (step > 0)
					r.Stack[key].SetNumber(At - 1);

				return step;
			}

			int Step(Runtime r, int to, bool asPair)
			{
				if (Of.IsUndefined)
					return 0;

				double length;
				var array = Of.IsArray ? (JsArray)Of.Object : null;
				var view = Of.IsObject && ((JsObject)Of.Object).Kind == ObjectKind.View ? (ElementView)((JsObject)Of.Object).Data : null;

				if (view != null && view.IsOut)
					return r.FailType("the buffer of the typed array is detached or too short") ? 1 : -1;

				if (view != null)
					length = view.Length;
				else if (array != null)
					length = array.Size;
				else if (!r.Get(ref Of, r.NameLength, to) || !r.ToNumber(ref r.Stack[to], out length))
					return -1;

				if (!(At < Math.Floor(length)))
				{
					Of = Value.Undefined;
					return 0;
				}

				Value key = Value.Of(At++);

				if (Kind == IterationKind.Keys)
				{
					r.Stack[to].Set(ref key);
					return 1;
				}

				if (!r.ReadElement(ref Of, ref key, to))
					return -1;

				if (asPair)
				{
					r.Charge(JsArray.Bytes + 32);
					var pair = new Value[2];
					pair[0].Set(ref key);
					pair[1].Set(ref r.Stack[to]);
					r.Stack[to].SetObject(Tag.Array, r.MakeArray(pair, 2));
				}

				return 1;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(64);
				meter.Add(Of.Object);
			}
		}

		// The characters of a text, by code points.
		sealed class TextIterator : LibraryIterator
		{
			public override Native Next { get { return s_NextCharacter; } }

			public string Text;
			int m_At;

			public override int Step(Runtime r, int to)
			{
				if (m_At >= Text.Length)
					return 0;

				int length = char.IsHighSurrogate(Text[m_At]) && m_At + 1 < Text.Length && char.IsLowSurrogate(Text[m_At + 1]) ? 2 : 1;
				r.Stack[to].SetObject(Tag.String, length == 1 ? r.Character(Text[m_At]) : Text.Substring(m_At, 2));
				m_At += length;
				return 1;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(40);
				meter.Add(Text);
			}
		}

		readonly JsFunction m_StepLibrary = new JsFunction { Name = "next", Native = s_NextKey };

		internal static Native NextOf<T>() where T : LibraryIterator { return (r, at, n, to) =>
		{
			T i;

			if (!r.ThisData(at, "next of an iterator", out i))
				return false;

			int step = i.Step(r, to);

			if (step == 0)
				r.Stack[to].SetEmpty(Tag.Undefined);

			return step >= 0 && r.IteratorResult(to, step == 0);
		}; }

		public JsObject IteratorProto, ArrayIteratorProto, TextIteratorProto, GeneratorProto, AsyncIteratorProto, AsyncGeneratorProto;
		Shape ResultShape;
		Name NameNext, NameDone, NameValue, NameReturn, NameThrow;
		JsFunction m_ArrayValues, m_ArrayNext, m_TextIterate;

		// A prototype for the iterators of one kind of collection.
		internal JsObject NewIteratorProto(string tag, Native next)
		{
			var proto = new PlainObject(NewRoot(IteratorProto)) { IsProto = true };
			Method(proto, "next", 0, next);
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(tag));
			return proto;
		}

		Dictionary<JsObject, Shape> m_IteratorShapes;

		internal Value MakeIterator(JsObject proto, LibraryIterator state)
		{
			Shape shape;

			m_IteratorShapes = m_IteratorShapes ?? new Dictionary<JsObject, Shape>();

			if (!m_IteratorShapes.TryGetValue(proto, out shape))
				m_IteratorShapes[proto] = shape = NewRoot(proto);

			Charge(PlainObject.Bytes + 64);
			return Value.Of(new PlainObject(shape) { Data = state });
		}

		void SetupIterator()
		{
			NameNext = NameOf("next", true);
			NameDone = NameOf("done", true);
			NameReturn = NameOf("return", true);
			NameThrow = NameOf("throw", true);
			ResultShape = ObjectShape.With(NameValue).With(NameDone);

			IteratorProto = NewProto();
			Method(IteratorProto, SymbolIterator, "[Symbol.iterator]", 0, (r, at, n, to) => r.Return(to, r.Stack[at]));
			AsyncIteratorProto = NewProto();
			Method(AsyncIteratorProto, SymbolAsyncIterator, "[Symbol.asyncIterator]", 0, (r, at, n, to) => r.Return(to, r.Stack[at]));

			ArrayIteratorProto = NewIteratorProto("Array Iterator", s_NextItem);
			m_ArrayNext = (JsFunction)ArrayIteratorProto.Slot(ArrayIteratorProto.Shape.Find(NameNext)).Object;
			m_ArrayValues = Method(ArrayProto, "values", 0, (r, at, n, to) => r.IterateArray(at, to, IterationKind.Values));
			Define(ArrayProto, SymbolIterator, Flags.Writable | Flags.Configurable, Value.Of(m_ArrayValues));
			Method(ArrayProto, "keys", 0, (r, at, n, to) => r.IterateArray(at, to, IterationKind.Keys));
			Method(ArrayProto, "entries", 0, (r, at, n, to) => r.IterateArray(at, to, IterationKind.Entries));

			TextIteratorProto = NewIteratorProto("String Iterator", s_NextCharacter);
			m_TextIterate = Method(StringProto, SymbolIterator, "[Symbol.iterator]", 0, (r, at, n, to) =>
			{
				string s;
				return (s = r.ThisText(at)) != null && r.Return(to, r.MakeIterator(r.TextIteratorProto, new TextIterator { Text = s }));
			});

			m_ArgumentsIterator = Value.Of(m_ArrayValues);
			GeneratorProto = new PlainObject(NewRoot(IteratorProto)) { IsProto = true };
			Method(GeneratorProto, "next", 1, s_GeneratorNext);
			Method(GeneratorProto, "return", 1, (r, at, n, to) => r.GeneratorStep(at, n, to, ResumeMode.Return));
			Method(GeneratorProto, "throw", 1, (r, at, n, to) => r.GeneratorStep(at, n, to, ResumeMode.Throw));
			Define(GeneratorProto, SymbolToStringTag, Flags.Configurable, Value.Of("Generator"));

			AsyncGeneratorProto = new PlainObject(NewRoot(AsyncIteratorProto)) { IsProto = true };
			Method(AsyncGeneratorProto, "next", 1, (r, at, n, to) => r.AsyncGeneratorStep(at, n, to, ResumeMode.Next));
			Method(AsyncGeneratorProto, "return", 1, (r, at, n, to) => r.AsyncGeneratorStep(at, n, to, ResumeMode.Return));
			Method(AsyncGeneratorProto, "throw", 1, (r, at, n, to) => r.AsyncGeneratorStep(at, n, to, ResumeMode.Throw));
			Define(AsyncGeneratorProto, SymbolToStringTag, Flags.Configurable, Value.Of("AsyncGenerator"));
			SetupSpecial(1, "GeneratorFunction", "function*", GeneratorProto);
			SetupSpecial(2, "AsyncFunction", "async function", null);
			SetupSpecial(3, "AsyncGeneratorFunction", "async function*", AsyncGeneratorProto);
		}

		bool IterateArray(int at, int to, IterationKind kind)
		{
			if (Stack[at].IsNullish)
				return FailType("an iterator of an array was asked of undefined or null");

			return Return(to, MakeIterator(ArrayIteratorProto, new ArrayIterator { Of = Stack[at], Kind = kind }));
		}

		// ---- the protocol: an iterator is in two registers ----
		//
		// An array that nobody changed the iteration of: the array and the next place, a number. Everything else: the iterator object and its next. After the end or
		// an error the first one is undefined.

		// Registers for the engine itself, which has no Reserve: nested calls stay above them until m_NativeTop is `before` again.
		internal bool Hold(int count, out int at, out int before)
		{
			before = m_NativeTop;

			if (!Spare(count, out at))
				return false;

			for (int k = 0; k < count; k++)
				Stack[at + k].SetEmpty(Tag.Undefined);

			m_NativeTop = at + count;
			m_Used = Math.Max(m_Used, m_NativeTop);
			return true;
		}

		Shape m_PlainArrays, m_PlainIterators; // the shapes for which the two slots are right
		int m_IterateSlot, m_NextSlot;

		bool IteratesPlainly(JsArray o)
		{
			if (o.Shape != ArrayShape && (o.Shape.Proto != ArrayProto || o.Shape.Find(SymbolIterator) >= 0))
				return false;

			return ArraysIteratePlainly();
		}

		bool ArraysIteratePlainly()
		{
			if (ArrayProto.Shape != m_PlainArrays || ArrayIteratorProto.Shape != m_PlainIterators)
			{
				m_PlainArrays = ArrayProto.Shape;
				m_PlainIterators = ArrayIteratorProto.Shape;
				m_IterateSlot = m_PlainArrays.Find(SymbolIterator);
				m_NextSlot = m_PlainIterators.Find(NameNext);
			}

			return m_IterateSlot >= 0 && m_NextSlot >= 0 && ArrayProto.Slot(m_IterateSlot).Object == m_ArrayValues && ArrayIteratorProto.Slot(m_NextSlot).Object == m_ArrayNext;
		}

		// Stack[at], anything iterable, becomes an iterator in Stack[at] and Stack[at + 1].
		internal bool OpenIterator(int at, bool hasMethod = false) // hasMethod: Stack[at + 1] is its Symbol.iterator, which is read once
		{
			if (Stack[at].IsArray && IteratesPlainly((JsArray)Stack[at].Object))
			{
				Stack[at + 1].SetNumber(0);
				return true;
			}

			Value self = Stack[at];

			if (self.IsNullish || !hasMethod && !Get(ref self, SymbolIterator, at + 1))
				return self.IsNullish && NotIterable(ref self);

			if (!Stack[at + 1].IsFunction)
				return NotIterable(ref self);

			if (!CallWith((JsFunction)Stack[at + 1].Object, self, 0, default(Value), at))
				return false;

			if (!Stack[at].HasProperties)
				return FailType("Result of the Symbol.iterator method is not an object");

			return ReadNext(at);
		}

		bool ReadNext(int at)
		{
			Value self = Stack[at];

			if (!Get(ref self, NameNext, at + 1))
				return false;

			// A number there would mean an array.
			if (Stack[at + 1].IsNumber)
				Stack[at + 1].SetEmpty(Tag.Null);

			return true;
		}

		void ForgetIterator(int at)
		{
			Stack[at].SetEmpty(Tag.Undefined);
			Stack[at + 1].SetEmpty(Tag.Undefined);
		}

		// 1: the next value is in Stack[to], 0: there is none, -1: an error. After the last two nothing has to be closed. At the end Stack[to] is the value that a
		// generator returned.
		internal int StepIterator(int at, int to, bool ofEnd = false, bool isDropped = false)
		{
			int step = StepOnce(at, to, ofEnd, isDropped);

			if (step <= 0)
				ForgetIterator(at);

			return step;
		}

		public const int NoPair = -2;

		// A round of for (const [key, value] of map): the two go to their registers, and nobody makes the array of them.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		int StepPair(ref Instr i, PatternCode pattern, int bp)
		{
			int at = bp + i.A;

			if (!Stack[at].IsObject || !Stack[at + 1].IsFunction)
				return NoPair;

			var iterator = ((PlainObject)Stack[at].Object).Data as LibraryIterator;

			if (iterator == null || !ReferenceEquals(((JsFunction)Stack[at + 1].Object).Native, iterator.Next) || !ArraysIteratePlainly()
				|| pattern.Registers.Length <= 2 && HasReturn())
				return NoPair;

			// What the pattern has no name for goes where the pair would be.
			int[] registers = pattern.Registers;
			int none = bp + i.B, key = registers[0] >= 0 ? bp + registers[0] : none, value = registers.Length > 1 && registers[1] >= 0 ? bp + registers[1] : none;
			int step = iterator.StepPair(this, key, value);

			if (step == 0 || step == -1)
				ForgetIterator(at);

			for (int k = 2; step > 0 && k < registers.Length; k++)
				if (registers[k] >= 0)
					Stack[bp + registers[k]].SetEmpty(Tag.Undefined);

			return step;
		}

		// An element of the array Stack[at] that is not among its items: an accessor, one of a prototype, or none.
		bool ReadHole(int at, int k, int to)
		{
			Value self = Stack[at], key = Value.Of((double)k);
			return ReadElement(ref self, ref key, to);
		}

		int StepOnce(int at, int to, bool ofEnd, bool isDropped = false)
		{
			if (Stack[at + 1].IsNumber)
			{
				var o = (JsArray)Stack[at].Object;
				int k = (int)Stack[at + 1].Number;

				if (k >= o.Size)
				{
					Stack[to].SetEmpty(Tag.Undefined);
					return 0;
				}

				Stack[at + 1].SetNumber(k + 1);

				if (k >= o.Near || o.Items[k].IsHole)
					return ReadHole(at, k, to) ? 1 : -1;

				Stack[to].Set(ref o.Items[k]);
				return 1;
			}

			if (Stack[at].IsUndefined)
			{
				Stack[to].SetEmpty(Tag.Undefined);
				return 0;
			}

			if (!Stack[at + 1].IsFunction)
				return FailType(TextOf(Stack[at + 1]) + " is not a function") ? 1 : -1;

			var next = (JsFunction)Stack[at + 1].Object;
			object data = Stack[at].IsObject ? ((PlainObject)Stack[at].Object).Data : null;

			var known = data as LibraryIterator;

			if (known != null && ReferenceEquals(next.Native, known.Next))
			{
				int step = known.Step(this, to);

				if (step == 0)
					Stack[to].SetEmpty(Tag.Undefined);

				return step;
			}

			bool done;

			if (ReferenceEquals(next.Native, s_GeneratorNext) && data is Generator && ((Generator)data).Requests == null)
				return Resume((Generator)data, ResumeMode.Next, Value.Undefined, to, out done) && (done || !((Generator)data).IsResult || ReadResult(to, out done, ofEnd)) ? done ? 0 : 1 : -1;

			if (!CallWith(next, Stack[at], 0, default(Value), to))
				return -1;

			return ReadResult(to, out done, ofEnd, isDropped) ? done ? 0 : 1 : -1;
		}

		// Stack[to], the result object of a next, becomes its value. A loop does not ask for that of the end.
		bool ReadResult(int to, out bool done, bool ofEnd = true, bool isDropped = false)
		{
			done = false;

			if (!Stack[to].HasProperties)
				return FailType("Iterator result " + TextOf(Stack[to]) + " is not an object");

			Value result = Stack[to];

			if (!Get(ref result, NameDone, to))
				return false;

			done = Stack[to].Truthy;

			if (done ? !ofEnd : isDropped)
				return Return(to, Value.Undefined);

			return Get(ref result, NameValue, to);
		}

		// When nobody wants the rest. failed: because of an error, which stays the error.
		internal bool CloseIterator(int at, bool failed)
		{
			Value self = Stack[at], error = Error;
			bool plain = self.IsUndefined || Stack[at + 1].IsNumber, isNew = m_IsNew;

			// Nobody asks an iterator of an array to return, unless a script gave it something for that.
			if (plain && !self.IsUndefined && HasReturn())
			{
				plain = false;
				self = MakeIterator(ArrayIteratorProto, new ArrayIterator { Of = self, At = Stack[at + 1].Number });
			}

			ForgetIterator(at);

			if (plain || failed && m_Stopped)
				return !failed;

			bool ok = CallReturn(self);

			if (failed && !m_Stopped)
			{
				Error = error;
				m_IsNew = isNew;
			}

			return ok && !failed;
		}

		Shape m_NoReturn, m_NoReturnAbove, m_NoReturnAtEnd; // of the three prototypes of such an iterator, when none had it

		bool HasReturn()
		{
			JsObject o = ArrayIteratorProto;

			if (o.Shape == m_NoReturn && IteratorProto.Shape == m_NoReturnAbove && ObjectProto.Shape == m_NoReturnAtEnd)
				return false;

			if (Above(o) == IteratorProto && Above(IteratorProto) == ObjectProto && Above(ObjectProto) == null && IteratorProto.Shape.Find(NameReturn) < 0
				&& ObjectProto.Shape.Find(NameReturn) < 0 && o.Shape.Find(NameReturn) < 0)
			{
				m_NoReturn = o.Shape;
				m_NoReturnAbove = IteratorProto.Shape;
				m_NoReturnAtEnd = ObjectProto.Shape;
				return false;
			}

			while (o != null && o.Shape.Find(NameReturn) < 0)
				o = Above(o);

			return o != null || m_HasProxy && EndsAtProxy(ArrayIteratorProto);
		}

		bool CallReturn(Value self)
		{
			int own, before;

			if (!Hold(1, out own, out before))
				return false;

			bool ok = Get(ref self, NameReturn, own);

			if (ok && !Stack[own].IsNullish)
			{
				ok = Stack[own].IsFunction ? CallWith((JsFunction)Stack[own].Object, self, 0, default(Value), own) : FailType(TextOf(Stack[own]) + " is not a function");
				ok = ok && (Stack[own].HasProperties || FailType(TextOf(Stack[own]) + " is not an object"));
			}

			m_NativeTop = before;
			return ok;
		}

		// Stack[at] as an array of what it gives one after the other. An array that is iterated plainly is one itself, so do not change it.
		bool ToList(int at, bool hasMethod = false)
		{
			// The callers read the items without a look at accessors or at the elements of prototypes.
			if (Stack[at].IsArray && ((JsArray)Stack[at].Object).Odd == null && IteratesPlainly((JsArray)Stack[at].Object) && !HasProtoItems((JsArray)Stack[at].Object))
				return true;

			int state, before;

			if (!Hold(4, out state, out before))
				return false;

			// The items stand in a register while scripts run.
			JsArray items = MakeArray(JsObject.None, 0);
			Stack[state + 3].SetObject(Tag.Array, items);
			Stack[state].Set(ref Stack[at]);

			if (hasMethod)
				Stack[state + 1].Set(ref Stack[at + 1]);

			int step = OpenIterator(state, hasMethod) ? 1 : -1;

			while (step > 0 && (step = StepIterator(state, state + 2)) > 0)
				if (!Work(4) || !SetItem(items, items.Length, ref Stack[state + 2]))
				{
					CloseIterator(state, true);
					step = -1;
				}

			m_NativeTop = before;
			return step == 0 && Return(at, items);
		}

		// What is left of the iterator at `at` as an array in Stack[to].
		bool RestOf(int at, int to)
		{
			JsArray items = MakeArray(JsObject.None, 0);
			int own, before, step;

			if (!Hold(2, out own, out before))
				return false;

			Stack[own + 1].SetObject(Tag.Array, items);

			while ((step = StepIterator(at, own)) > 0)
				if (!Work(4) || !SetItem(items, items.Length, ref Stack[own]))
				{
					CloseIterator(at, true);
					step = -1;
					break;
				}

			m_NativeTop = before;
			return step == 0 && Return(to, items);
		}

		// ---- for await: at + 2 is true for an iterator that is not async ----

		bool OpenAsync(int at)
		{
			Value self = Stack[at];
			Stack[at + 3].SetBoolean(false);

			if (!self.IsNullish)
			{
				if (!Get(ref self, SymbolAsyncIterator, at + 1))
					return false;

				if (!Stack[at + 1].IsNullish)
				{
					if (!Stack[at + 1].IsFunction)
						return FailType(TextOf(Stack[at + 1]) + " is not a function");

					Stack[at + 2].SetBoolean(false);

					if (!CallWith((JsFunction)Stack[at + 1].Object, self, 0, default(Value), at))
						return false;

					if (!Stack[at].HasProperties)
						return FailType("Result of the Symbol.asyncIterator method is not an object");

					return ReadNext(at);
				}
			}

			Stack[at + 2].SetBoolean(true);
			return OpenIterator(at);
		}

		// What has to be awaited next into Stack[to].
		bool NextAsync(int at, int to)
		{
			if (Stack[at + 2].IsTrue)
				return AwaitTwice(StepIterator(at, to, true) >= 0, to);

			if (!Stack[at + 1].IsFunction)
				return FailType(TextOf(Stack[at + 1]) + " is not a function");

			return CallWith((JsFunction)Stack[at + 1].Object, Stack[at], 0, default(Value), to);
		}

		// What an iterator that is not async gave is awaited as if a promise for it came first, and an error comes out of a promise too.
		bool AwaitTwice(bool ok, int to)
		{
			if (!ok && m_Stopped)
				return false;

			if (!ok)
			{
				JsObject promise = NewPromise();
				((PromiseData)promise.Data).Handled = true;
				RejectPromise(promise, Error);
				Stack[to] = Value.Of(promise);
			}

			m_AwaitsTwice = ok;
			return true;
		}

		// Stack[to] was awaited: the value itself; at + 3 says whether that was the end.
		bool ValueAsync(int at, int to)
		{
			bool done = Stack[at].IsUndefined;

			if (!Stack[at + 2].IsTrue && !ReadResult(to, out done))
			{
				ForgetIterator(at);
				return false;
			}

			if (done)
				ForgetIterator(at);

			Stack[at + 3].SetBoolean(done);
			return true;
		}

		// The value of an iterator that is not async was awaited, and that failed. mode: the register with that of yield*, or -1.
		bool CloseRejected(int at, int mode)
		{
			if (!Stack[at + 2].IsTrue || Stack[at + 3].IsTrue || mode >= 0 && Stack[mode].Number == (int)ResumeMode.Return)
				return true;

			return CloseIterator(at, false) || !m_Stopped;
		}

		// What to await before the loop is left into Stack[to].
		bool CloseAsync(int at, int to)
		{
			Value self = Stack[at];
			Stack[to].SetEmpty(Tag.Undefined);
			Stack[at + 3].SetBoolean(Stack[at + 2].IsTrue); // whether there is something to wait for

			bool isPlain = self.IsUndefined || Stack[at + 1].IsNumber, isSync = Stack[at + 2].IsTrue, done;
			ForgetIterator(at);

			if (isSync)
			{
				if (isPlain)
					return true;

				bool ok = Get(ref self, NameReturn, to), calls = ok && !Stack[to].IsNullish;

				if (ok && !calls)
					return Return(to, Value.Undefined);

				ok = ok && (Stack[to].IsFunction ? CallWith((JsFunction)Stack[to].Object, self, 0, default(Value), to) : FailType(TextOf(Stack[to]) + " is not a function"));
				return AwaitTwice(ok && ReadResult(to, out done), to);
			}

			if (self.IsUndefined)
				return true;

			if (!Get(ref self, NameReturn, to))
				return false;

			if (Stack[to].IsNullish)
				return true;

			Stack[at + 3].SetBoolean(true);
			return Stack[to].IsFunction ? CallWith((JsFunction)Stack[to].Object, self, 0, default(Value), to) : FailType(TextOf(Stack[to]) + " is not a function");
		}
	}
}
