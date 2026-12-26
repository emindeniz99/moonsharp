using System;
using System.Collections.Generic;
using Buffers = JsEngine.Runtime.BufferLibrary;

namespace JsEngine
{
	// SharedArrayBuffer and Atomics of the standard for a program of one agent, and one that may not block, such as the main thread of a browser. A runtime belongs to one thread, so
	// nobody comes between a read and a write, and each operation is the plain one. What is left of the group is what it says about its arguments, and waitAsync with notify.
	sealed class AtomicsLibrary : IHeld
	{
		// A SharedArrayBuffer is a ByteBuffer that makes an Object of this kind. The core does not know it, and has therefore nothing for this module.
		const ObjectKind Shared = (ObjectKind)100;

		enum Do { Add, And, CompareExchange, Exchange, Load, Or, Store, Sub, Xor }

		// Who called waitAsync.
		sealed class Waiter
		{
			public AtomicsLibrary Library;
			public ByteBuffer Buffer;
			public int At; // the byte
			public JsObject Promise;

			public const int Bytes = 64;

			public bool EndOfTime(Runtime r, int at, int count, int to)
			{
				return r.Work(Library.m_Waiters.Count >> 3) && (!Library.m_Waiters.Remove(this) || r.ResolvePromise(Promise, Value.Of("timed-out"))) && r.Return(to, Value.Undefined);
			}
		}

		readonly Shape m_Shape, m_Plain; // of a SharedArrayBuffer, and of {}
		readonly JsFunction m_Class;
		readonly List<Waiter> m_Waiters = new List<Waiter>(); // for all places, the first one first

		public AtomicsLibrary(Runtime r)
		{
			JsObject proto = r.NewProto(), atomics = r.NewProto();
			m_Shape = r.NewRoot(proto);
			m_Plain = atomics.Shape;
			m_Class = r.Constructor("SharedArrayBuffer", 1, proto, New);
			Buffers.Species(r, m_Class);
			Tell(r, proto, "byteLength", b => Value.Of((double)b.Bytes.Length));
			Tell(r, proto, "growable", b => Value.Of(b.Most >= 0));
			Tell(r, proto, "maxByteLength", b => Value.Of((double)Math.Max(b.Most, b.Bytes.Length)));
			r.Method(proto, "grow", 1, Grow);
			r.Method(proto, "slice", 2, Slice);
			r.Define(proto, r.SymbolToStringTag, Flags.Configurable, Value.Of("SharedArrayBuffer"));

			r.Define(r.Global, r.NameOf("Atomics", true), Flags.Writable | Flags.Configurable, Value.Of(atomics));
			r.Define(atomics, r.SymbolToStringTag, Flags.Configurable, Value.Of("Atomics"));
			string[] names = "add and compareExchange exchange load or store sub xor".Split(' '); // as in Do

			for (int k = 0; k < names.Length; k++)
			{
				var what = (Do)k;
				r.Method(atomics, names[k], what == Do.Load ? 2 : what == Do.CompareExchange ? 4 : 3, (x, at, n, to) => Access(x, what, at, n, to));
			}

			r.Method(atomics, "isLockFree", 1, (x, at, n, to) =>
			{
				double size;
				return x.NumberArgument(at, n, 0, out size) && x.Return(to, (size = Buffers.Whole(size)) == 1 || size == 2 || size == 4 || size == 8);
			});
			r.Method(atomics, "notify", 3, Notify);
			r.Method(atomics, "pause", 0, (x, at, n, to) =>
			{
				Value v = x.Argument(at, n, 0);
				return v.IsUndefined || v.IsNumber && Math.Floor(v.Number) == v.Number && !double.IsInfinity(v.Number) ? x.Return(to, Value.Undefined) : x.FailType("Atomics.pause takes a whole number");
			});
			r.Method(atomics, "wait", 4, (x, at, n, to) => Wait(x, at, n, to, false));
			r.Method(atomics, "waitAsync", 4, (x, at, n, to) => Wait(x, at, n, to, true));
			Close(r);
		}

		// The functions of the library that a script can still call hold it: so what waits counts for the memory limit.
		public void Visit(MemoryMeter meter)
		{
			for (int k = 0; k < m_Waiters.Count; k++) // foreach is 250 bytes more of machine code
			{
				meter.Count(Waiter.Bytes);
				meter.Add(m_Waiters[k].Buffer);
				meter.Add(m_Waiters[k].Promise);
			}
		}

		// ---- SharedArrayBuffer ----

		static bool IsShared(Value v) { return v.IsObject && ((JsObject)v.Object).Kind == Shared; }

		static ByteBuffer BufferOf(Value v) { return IsShared(v) ? (ByteBuffer)((PlainObject)v.Object).Data : null; }

		static bool This(Runtime r, int at, out ByteBuffer buffer)
		{
			buffer = BufferOf(r.Stack[at]);
			return buffer != null || r.FailType("this is not a SharedArrayBuffer");
		}

		// Its data is that of an ArrayBuffer, so the methods of ArrayBuffer would take it, which the standard forbids.
		static void Close(Runtime r)
		{
			JsObject proto = r.PropertiesOf((JsFunction)r.Global.Slot(r.Global.Shape.Find(r.NameOf("ArrayBuffer", true))).Object);
			proto = (JsObject)proto.Slot(proto.Shape.Find(r.NameOf("prototype", true))).Object;

			foreach (string name in "byteLength detached maxByteLength resizable resize slice transfer transferToFixedLength".Split(' '))
			{
				object value = proto.Slot(proto.Shape.Find(r.NameOf(name, true))).Object;
				JsFunction f = value as JsFunction ?? ((Accessor)value).Getter;
				Native native = f.Native;
				f.Native = (x, at, n, to) => (!IsShared(x.Stack[at]) || x.FailType("this is a SharedArrayBuffer")) && native(x, at, n, to)
					&& (!IsShared(x.Stack[to]) || x.FailType("the species of an ArrayBuffer gave a SharedArrayBuffer"));
			}
		}

		static void Tell(Runtime runtime, JsObject proto, string name, Func<ByteBuffer, Value> get)
		{
			runtime.Getter(proto, name, (r, at, n, to) =>
			{
				ByteBuffer buffer;
				return This(r, at, out buffer) && r.Return(to, get(buffer));
			});
		}

		bool New(Runtime r, int at, int count, int to)
		{
			double length, most = -1;
			ByteBuffer buffer;
			JsFunction target = r.NewTarget;
			int own;

			if (target == null)
				return r.FailType("Constructor SharedArrayBuffer requires 'new'");

			if (!Buffers.Index(r, r.Argument(at, count, 0), "array buffer length", out length))
				return false;

			Value options = r.Argument(at, count, 1);

			if (options.HasProperties && (!r.Reserve(1, out own) || !r.Get(ref options, r.NameOf("maxByteLength", true), own)
				|| !r.Stack[own].IsUndefined && !Buffers.Index(r, r.Stack[own], "array buffer max length", out most)))
				return false;

			if (most >= 0 && length > most)
				return r.Fail("RangeError", "Invalid array buffer max length");

			if (!r.ReadPrototype(m_Shape.Proto, target) || most > Buffers.Longest && !r.Fail("RangeError", "Invalid array buffer max length") || !Buffers.Allocate(r, length, out buffer))
				return false;

			r.Charge(PlainObject.Bytes);
			buffer.Most = (int)most;
			buffer.Makes = Shared;
			buffer.Object = new PlainObject(m_Shape) { Data = buffer };
			return r.Return(to, Value.Of(buffer.Object));
		}

		static bool Grow(Runtime r, int at, int count, int to)
		{
			ByteBuffer buffer;
			double length;

			if (!This(r, at, out buffer) || buffer.Most < 0 && !r.FailType("SharedArrayBuffer.prototype.grow called on a buffer of fixed length")
				|| !Buffers.Index(r, r.Argument(at, count, 0), "array buffer length", out length))
				return false;

			if (length > buffer.Most || length < buffer.Bytes.Length)
				return r.Fail("RangeError", "SharedArrayBuffer.prototype.grow: Invalid length parameter");

			if (!r.Room(24 + (long)length) || !r.Work((int)length >> 7))
				return false;

			Array.Resize(ref buffer.Bytes, (int)length);
			return r.Return(to, Value.Undefined);
		}

		bool Slice(Runtime r, int at, int count, int to)
		{
			ByteBuffer buffer;
			int from, end, own;
			Value c;

			if (!This(r, at, out buffer) || !Buffers.Place(r, at, count, 0, 0, buffer.Bytes.Length, out from) || !Buffers.Place(r, at, count, 1, buffer.Bytes.Length, buffer.Bytes.Length, out end)
				|| !r.SpeciesOf(r.Stack[at], m_Class, out c) || !r.Reserve(2, out own))
				return false;

			int length = Math.Max(0, end - from);
			r.Stack[own + 1].SetNumber(length);

			if (!r.Construct((JsFunction)c.Object, own, 1, own))
				return false;

			ByteBuffer made = BufferOf(r.Stack[own]);

			if (made == null || made == buffer || made.Bytes.Length < length)
				return r.FailType("the species of a SharedArrayBuffer gave none that is long enough");

			Buffer.BlockCopy(buffer.Bytes, from, made.Bytes, 0, length);
			return r.Return(to, r.Stack[own]);
		}

		// ---- Atomics ----

		// The first two arguments: a typed array of whole numbers, and a place in it. waits: one that can be waited on.
		static bool View(Runtime r, int at, int count, bool waits, bool needsShared, out TypedView view, out int place)
		{
			Value v = r.Argument(at, count, 0);
			double index;
			view = Buffers.DataOf<TypedView>(v);
			place = 0;

			if (view == null)
				return r.FailType("Atomics takes a typed array");

			ElementType type = view.Type;

			if (!Buffers.IsThere(r, view))
				return false;

			if (waits ? type != ElementType.Int32 && type != ElementType.BigInt64 : type == ElementType.Uint8Clamped || type >= ElementType.Float16 && type <= ElementType.Float64)
				return r.FailType(waits ? "Atomics can only wait on an Int32Array or a BigInt64Array" : "Atomics takes a typed array of whole numbers");

			if (needsShared && !IsShared(view.Buffer))
				return r.FailType("Atomics can only wait on a SharedArrayBuffer");

			int length = view.Length; // before the index is made a number, which can run a script

			if (!Buffers.Index(r, r.Argument(at, count, 1), "atomic access index", out index))
				return false;

			place = (int)Math.Min(index, int.MaxValue);
			return IsIn(r, place, length);
		}

		static bool IsShared(ByteBuffer buffer) { return buffer.Object != null && buffer.Object.Kind == Shared; }

		static bool IsIn(Runtime r, int place, int length) { return place < length || r.Fail("RangeError", "Invalid atomic access index"); }

		// An argument as an element, and its lowest 64 bits.
		static bool Item(Runtime r, TypedView view, Value v, out Value item, out long bits)
		{
			bits = 0;

			if (!Buffers.ToItem(r, view, v, out item))
				return false;

			if (view.Big == null)
				item = Value.Of(Buffers.Whole(item.Number));

			bits = BitsOf(item);
			return true;
		}

		static long BitsOf(Value item) { return item.IsNumber ? Runtime.WholeOf(item.Number) : ((BigInt)item.Object).Bits; }

		static bool Access(Runtime r, Do what, int at, int count, int to)
		{
			TypedView view;
			int place;
			long bits = 0, expected = 0;
			Value item = Value.Undefined;

			if (!View(r, at, count, false, false, out view, out place) || what != Do.Load && !Item(r, view, r.Argument(at, count, 2), out item, out bits))
				return false;

			if (what == Do.CompareExchange)
			{
				expected = bits;

				if (!Item(r, view, r.Argument(at, count, 3), out item, out bits))
					return false;
			}

			// Making a number of an argument can have run a script.
			if (!Buffers.IsThere(r, view) || !IsIn(r, place, view.Length))
				return false;

			Value was = view.Item(place);
			long old = BitsOf(was);

			switch (what)
			{
				case Do.Add: bits = old + bits; break;
				case Do.And: bits &= old; break;
				case Do.CompareExchange:
					// As many bits as an element has.
					if ((old ^ expected) << 64 - (8 << view.Shift) != 0)
						bits = old;

					break;
				case Do.Load: return r.Return(to, was);
				case Do.Or: bits |= old; break;
				case Do.Store: was = item; break;
				case Do.Sub: bits = old - bits; break;
				case Do.Xor: bits ^= old; break;
			}

			if (view.Big != null)
				view.SetBits(place, bits);
			else
				view.Set(place, bits);

			return r.Return(to, was);
		}

		// A runtime is one thread, which has nobody to wait for: wait says what the standard has for an agent that may not block. A promise of waitAsync can be woken by a script
		// that runs later, or by the time.
		bool Wait(Runtime r, int at, int count, int to, bool isAsync)
		{
			TypedView view;
			int place, own;
			double time = 0;
			long bits;
			Value item, given = r.Argument(at, count, 3);

			if (!View(r, at, count, true, true, out view, out place) || !Item(r, view, r.Argument(at, count, 2), out item, out bits) || !given.IsUndefined && !r.ToNumber(ref given, out time))
				return false;

			if (!isAsync)
				return r.FailType("Atomics.wait cannot be called in this context: the engine has one thread, use Atomics.waitAsync");

			bool isEver = given.IsUndefined || double.IsNaN(time), waits = false;
			Value value;

			if (BitsOf(view.Item(place)) != bits)
				value = Value.Of("not-equal");
			else if (!isEver && time <= 0)
				value = Value.Of("timed-out");
			else
			{
				var waiter = new Waiter { Library = this, Buffer = view.Buffer, At = view.Offset + (place << view.Shift), Promise = r.NewPromise() };
				waits = true;
				value = Value.Of(waiter.Promise);
				r.Charge(Waiter.Bytes + JsFunction.Bytes);
				m_Waiters.Add(waiter);

				if (!isEver)
				{
					if (!r.Reserve(3, out own))
						return false;

					r.Stack[own + 1].SetObject(Tag.Function, new JsFunction { Native = waiter.EndOfTime });
					r.Stack[own + 2].SetNumber(time);

					if (!r.SetTimer(own, 2, own, false))
						return false;
				}
			}

			var result = new PlainObject(m_Plain);
			r.Charge(PlainObject.Bytes);
			r.Define(result, r.NameOf("async", true), Flags.All, Value.Of(waits));
			r.Define(result, r.NameOf("value", true), Flags.All, value);
			return r.Return(to, Value.Of(result));
		}

		bool Notify(Runtime r, int at, int count, int to)
		{
			TypedView view;
			int place, kept = 0;
			double most = double.PositiveInfinity;
			Value given = r.Argument(at, count, 2);

			if (!View(r, at, count, true, false, out view, out place) || !given.IsUndefined && !r.ToNumber(ref given, out most) || !r.Work(m_Waiters.Count))
				return false;

			most = Math.Max(0, Buffers.Whole(most));
			place = view.Offset + (place << view.Shift);
			int all = m_Waiters.Count;

			// The timer of one that is woken stays until its time and finds nothing to do.
			for (int k = 0; k < all; k++)
			{
				Waiter waiter = m_Waiters[k];

				if (k - kept < most && waiter.Buffer == view.Buffer && waiter.At == place)
					r.ResolvePromise(waiter.Promise, Value.Of("ok"));
				else
					m_Waiters[kept++] = waiter;
			}

			m_Waiters.RemoveRange(kept, all - kept);
			return r.Return(to, all - kept);
		}
	}
}
