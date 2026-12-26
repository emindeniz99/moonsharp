using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Which parts a descriptor has. The first three are those of Flags.
	[Flags]
	enum Parts : byte { None = 0, Writable = 1, Enumerable = 2, Configurable = 4, Value = 8, Getter = 16, Setter = 32 }

	// A property as Object.defineProperty and Object.getOwnPropertyDescriptor see it.
	struct Descriptor
	{
		public Parts Has;
		public Flags Flags;
		public Value Value;
		public JsFunction Getter, Setter;

		public bool IsAccessor { get { return (Has & (Parts.Getter | Parts.Setter)) != 0; } }
	}

	// The elements of an array, or of an object, that are not writable, enumerable and configurable, or that have a getter or a setter. Such an array has one
	// in JsArray.Odd, and the loop leaves writing to it to SetElement. The values stay where they are; the place of an accessor is a hole.
	sealed class OddItems : IHeld
	{
		public Flags Rest = Flags.All; // of those that are not in m_Flags: a frozen array needs no entry for each
		public bool LengthIsFixed;
		public Runtime.Boxed Text; // of new String("..")
		readonly Dictionary<int, Flags> m_Flags = new Dictionary<int, Flags>();
		readonly Dictionary<int, Accessor> m_Accessors = new Dictionary<int, Accessor>();

		public bool IsPlain { get { return Rest == Flags.All && !LengthIsFixed && Text == null && m_Flags.Count == 0 && m_Accessors.Count == 0; } }

		public Dictionary<int, Accessor>.KeyCollection Accessors { get { return m_Accessors.Keys; } }

		public Flags FlagsOf(int at)
		{
			Flags flags;
			return m_Flags.TryGetValue(at, out flags) ? flags : Rest;
		}

		public Accessor AccessorAt(int at)
		{
			Accessor pair;
			return m_Accessors.Count > 0 && m_Accessors.TryGetValue(at, out pair) ? pair : null;
		}

		public void Set(int at, Flags flags, Accessor pair)
		{
			if (flags == Rest)
				m_Flags.Remove(at);
			else
				m_Flags[at] = flags;

			if (pair == null)
				m_Accessors.Remove(at);
			else
				m_Accessors[at] = pair;
		}

		public void Remove(int at)
		{
			m_Flags.Remove(at);
			m_Accessors.Remove(at);
		}

		// Only these flags stay, on all of them.
		public void Restrict(Flags keep)
		{
			Rest &= keep;

			foreach (int at in new List<int>(m_Flags.Keys))
				m_Flags[at] &= keep | Flags.Accessor;
		}

		// The last place from `from` on that cannot be deleted, or -1.
		public int LastFixed(JsArray o, int from)
		{
			int last = -1;
			var far = o.Data as FarItems;

			if (far != null)
				foreach (int at in far.Places())
					if (at >= from && (FlagsOf(at) & Flags.Configurable) == 0)
						last = at;

			foreach (int at in m_Accessors.Keys)
				if (at >= from && at > last && (FlagsOf(at) & Flags.Configurable) == 0)
					last = at;

			for (int k = o.Near - 1; k >= from && k > last; k--)
				if ((FlagsOf(k) & Flags.Configurable) == 0 && !o.Items[k].IsHole)
					return k;

			return last;
		}

		public void Cut(int length)
		{
			foreach (int at in new List<int>(m_Flags.Keys))
				if (at >= length)
					Remove(at);

			foreach (int at in new List<int>(m_Accessors.Keys))
				if (at >= length)
					Remove(at);
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Count(200 + 40L * (m_Flags.Count + m_Accessors.Count));

			meter.Add(Text);

			foreach (Accessor pair in m_Accessors.Values)
				meter.Add(pair);
		}
	}

	// The elements of an object whose Data is something else, a Date or an error, as a property that nobody sees.
	static class HiddenItems
	{
		public static readonly Name Name = new Name(null, "#elements", 0x23, true);

		public static JsArray Of(JsObject o)
		{
			int slot = o.Shape != null ? o.Shape.Find(Name) : -1;
			return slot >= 0 ? (JsArray)o.Slot(slot).Object : null;
		}
	}

	// Properties with all that the standard says of them: own ones, their descriptors, their order. What the loop and Properties.cs do in a hurry is the same for
	// plain ones.
	sealed partial class Runtime
	{
		bool m_HasOdd; // some elements somewhere are odd: until then a write to a new place does not look at the prototypes

		OddItems MakeOdd(JsArray elements)
		{
			Charge(200);
			m_HasOdd = true;
			return elements.Odd ?? (elements.Odd = new OddItems());
		}

		// ---- own properties ----

		bool GetOwn(JsObject o, int at, Name name, out Descriptor d)
		{
			d = default(Descriptor);

			if (o.Kind == ObjectKind.View && (at >= 0 || IsNumeral(name)))
			{
				if (at < 0 || !FindItem(o, at, out d.Value))
					return false;

				Describe(ref d, Flags.All, null);
				return true;
			}

			if (at >= 0)
			{
				JsArray elements = ElementsOf(o);
				Accessor pair = elements != null && elements.Odd != null ? elements.Odd.AccessorAt(at) : null;

				if (pair != null && pair.Cell != null)
				{
					d.Value = pair.Cell.Value;
					pair = null;
				}
				else if (pair == null && !FindItem(o, at, out d.Value))
					return false;

				Describe(ref d, elements.Odd != null ? elements.Odd.FlagsOf(at) : Flags.All, pair);
				return true;
			}

			if (o.Kind == ObjectKind.Array && name == NameLength)
			{
				var array = (JsArray)o;
				d.Value = Value.Of(array.Size);
				Describe(ref d, array.Odd != null && array.Odd.LengthIsFixed ? Flags.None : Flags.Writable, null);
				return true;
			}

			int slot = name != null ? o.Shape.Find(name) : -1;

			if (slot < 0)
				return false;

			Flags flags = o.Shape.FlagsOf(slot);
			Cell cell;

			// It has getters inside, which nobody sees.
			if (o.Data is NamespaceCells && ((NamespaceCells)o.Data).Cells.TryGetValue(name, out cell))
			{
				d.Value = cell.Value.IsHole ? Value.Undefined : cell.Value;
				Describe(ref d, Flags.Writable | Flags.Enumerable, null);
				return true;
			}

			d.Value = o.Slot(slot);
			Describe(ref d, flags & ~Flags.Accessor, (flags & Flags.Accessor) != 0 ? (Accessor)d.Value.Object : null);
			return true;
		}

		static void Describe(ref Descriptor d, Flags flags, Accessor pair)
		{
			d.Flags = flags;
			d.Has = Parts.Enumerable | Parts.Configurable | (pair != null ? Parts.Getter | Parts.Setter : Parts.Value | Parts.Writable);

			if (pair != null)
			{
				d.Value = Value.Undefined;
				d.Getter = pair.Getter;
				d.Setter = pair.Setter;
			}
		}

		// done is false when the property or the object does not allow it; with mustDo that is an error.
		internal bool DefineOwn(JsObject o, int at, Name name, ref Descriptor d, bool mustDo, out bool done)
		{
			done = false;

			if (m_HasProxy && ProxyOf(o) != null)
				return ProxyDefine(ProxyOf(o), at, name, ref d, mustDo, out done);

			if (at < 0 && o.Kind == ObjectKind.Array && name == NameLength)
				return DefineLength((JsArray)o, ref d, mustDo, out done);

			// An element of a typed array has a value and nothing else to choose.
			if (o.Kind == ObjectKind.View && (at >= 0 || IsNumeral(name)))
			{
				done = at >= 0 && at < ((ElementView)o.Data).Length && !d.IsAccessor && ((Flags)(d.Has & (Parts)Flags.All) & ~d.Flags) == 0;

				if (!done)
					return !mustDo || FailType("Cannot redefine property: " + KeyText(at, name));

				return (d.Has & Parts.Value) == 0 || WriteView(o, at, ref d.Value);
			}

			Descriptor old;
			bool exists = GetOwn(o, at, name, out old);
			Parts given = d.Has & (Parts)Flags.All;

			if (!exists)
			{
				var array = o as JsArray;

				if (o.IsClosed || array != null && Math.Max(at, at < 0 ? FarPlaceOf(name) : -1) >= array.Size && array.Odd != null && array.Odd.LengthIsFixed)
					return !mustDo || FailType("Cannot define property " + KeyText(at, name) + ", object is not extensible");
			}
			else if ((old.Flags & Flags.Configurable) == 0)
			{
				bool allowed = (given & (Parts)d.Flags & Parts.Configurable) == 0 && ((given & Parts.Enumerable) == 0 || ((old.Flags ^ d.Flags) & Flags.Enumerable) == 0);

				if (d.IsAccessor)
					allowed &= old.IsAccessor && ((d.Has & Parts.Getter) == 0 || d.Getter == old.Getter) && ((d.Has & Parts.Setter) == 0 || d.Setter == old.Setter);
				else if ((d.Has & (Parts.Value | Parts.Writable)) != 0)
					allowed &= !old.IsAccessor && ((old.Flags & Flags.Writable) != 0 || (given & (Parts)d.Flags & Parts.Writable) == 0 && ((d.Has & Parts.Value) == 0 || SameValue(ref d.Value, ref old.Value)));

				if (!allowed)
					return !mustDo || FailType("Cannot redefine property: " + KeyText(at, name));
			}

			done = true;

			if (o.Data is NamespaceCells)
			{
				// Its variables belong to the module: only what they are already can be said.
				done = at < 0 && (d.Has & Parts.Value) == 0 | SameValue(ref d.Value, ref old.Value) && ((given & Parts.Writable) == 0 || ((d.Flags ^ old.Flags) & Flags.Writable) == 0);
				return done || !mustDo || FailType("Cannot redefine property: " + KeyText(at, name));
			}

			bool isAccessor = d.IsAccessor || old.IsAccessor && (d.Has & (Parts.Value | Parts.Writable)) == 0;
			Flags flags = old.Flags & ~(Flags)given | d.Flags & (Flags)given;

			if (isAccessor != old.IsAccessor && exists)
				flags &= isAccessor ? ~Flags.Writable : (given & Parts.Writable) != 0 ? Flags.All : ~Flags.Writable;

			Accessor mapped = m_HasOdd && at >= 0 ? AccessorAt(o, at) : null;

			// What ties an element of `arguments` to a parameter ends when it gets a getter or cannot be written any more.
			if (mapped != null && mapped.Cell != null)
			{
				if (!isAccessor && (d.Has & Parts.Value) != 0)
					mapped.Cell.Value = d.Value;

				if (!isAccessor && (flags & Flags.Writable) != 0)
				{
					ElementsOf(o).Odd.Set(at, flags, mapped);
					return true;
				}

				ElementsOf(o).Odd.Remove(at);
			}

			if (isAccessor)
			{
				Charge(32);
				var pair = new Accessor { Getter = (d.Has & Parts.Getter) != 0 ? d.Getter : old.Getter, Setter = (d.Has & Parts.Setter) != 0 ? d.Setter : old.Setter };

				if (at < 0)
				{
					Reach(o, name);
					Define(o, name, flags | Flags.Accessor, Value.Of(Tag.Literal, pair));
					return true;
				}

				Value hole = Value.Of(Tag.Hole, null);

				if (!PlaceItem(o, at, ref hole))
					return false;

				MakeOdd(ElementsOf(o)).Set(at, flags, pair);
				Epoch++;
				return true;
			}

			Value value = (d.Has & Parts.Value) != 0 ? d.Value : old.Value;

			if (exists && old.IsAccessor && (d.Has & Parts.Value) == 0 || !exists && (d.Has & Parts.Value) == 0)
				value = Value.Undefined;

			if (at < 0)
			{
				Reach(o, name);
				Define(o, name, flags, value);
				return true;
			}

			if (!PlaceItem(o, at, ref value))
				return false;

			JsArray elements = ElementsOf(o);

			if (flags != Flags.All || elements.Odd != null)
				MakeOdd(elements).Set(at, flags, null);

			return true;
		}

		string KeyText(int at, Name name) { return at >= 0 ? NumberText(at) : name.ToString(); }

		// Puts a value at a place whatever the flags say.
		bool PlaceItem(JsObject o, int at, ref Value value)
		{
			JsArray elements = ElementsOf(o);

			if (elements == null)
			{
				elements = AddElements(o);
			}

			if (at < elements.Near)
			{
				Accessor pair = elements.Odd != null ? elements.Odd.AccessorAt(at) : null;

				if (pair != null && pair.Cell != null)
					pair.Cell.Value = value;
				else
					elements.Items[at].Set(ref value);

				return true;
			}

			var far = elements.Data as FarItems;
			Cell there;

			if (far != null && far.TryGet(at, out there))
			{
				if (value.IsHole)
					far.Remove(at);
				else
					there.Value.Set(ref value);

				return true;
			}

			return SetItem(elements, at, ref value, o == elements);
		}

		bool DefineLength(JsArray o, ref Descriptor d, bool mustDo, out bool done)
		{
			double length = o.Size, again;
			done = false;

			if ((d.Has & Parts.Value) != 0)
			{
				if (!ToNumber(ref d.Value, out length) || !ToNumber(ref d.Value, out again))
					return false;

				if (length != Math.Floor(length) || length < 0 || length > uint.MaxValue)
					return Fail("RangeError", "Invalid array length");
			}

			bool isFixed = o.Odd != null && o.Odd.LengthIsFixed, fix = (d.Has & Parts.Writable) != 0 && (d.Flags & Flags.Writable) == 0;
			Parts wrong = d.Has & (Parts)d.Flags & (isFixed ? Parts.Configurable | Parts.Enumerable | Parts.Writable : Parts.Configurable | Parts.Enumerable);

			if (d.IsAccessor || wrong != 0 || isFixed && length != o.Size)
				return !mustDo || FailType("Cannot redefine property: length");

			if (length != o.Size)
			{
				Value v = Value.Of(length);

				if (!CutTo(o, length, out done))
					return false;

				if (done && !SetLength(o, ref v))
					return false;
			}
			else
				done = true;

			if (fix)
				MakeOdd(o).LengthIsFixed = true;

			return done || !mustDo || FailType("Cannot delete property '" + (o.Size - 1) + "' of [object Array]");
		}

		// Before an array becomes shorter: done is false when an element does not go, and the array ends behind that one then.
		bool CutTo(JsArray o, double length, out bool done)
		{
			done = true;

			if (o.Odd == null || length >= o.Size)
				return true;

			if (!Work(o.Near))
				return false;

			int last = o.Odd.LastFixed(o, (int)Math.Min(length, int.MaxValue));

			if (last >= 0)
			{
				length = last + 1;
				done = false;
			}

			o.Odd.Cut((int)Math.Min(length, int.MaxValue));
			return done || Shorten(o, length);
		}

		// A write to an element when there are odd ones. handled: nothing is left to do.
		bool SetOdd(JsObject o, int at, ref Value value, out bool handled)
		{
			handled = true;

			for (JsObject x = o; x != null && x.Kind != ObjectKind.View; x = Above(x))
			{
				Descriptor d;

				if (ElementsOf(x) == null || !GetOwn(x, at, null, out d))
					continue;

				if (d.IsAccessor)
					return d.Setter != null ? CallWith(d.Setter, Value.Of(o), 1, value, Top()) : Refuse("Cannot set property " + at + " of " + NameOfObject(o) + " which has only a getter");

				if ((d.Flags & Flags.Writable) == 0)
				{
					Value self = Value.Of(o);
					return Refuse(ReadOnly(at, ref self));
				}

				if (x == o)
					return PlaceItem(o, at, ref value);

				break;
			}

			handled = o.IsClosed;
			return !handled || Refuse("Cannot add property " + at + ", object is not extensible");
		}

		// All own keys in the order of the standard: places, texts, symbols.
		internal bool OwnKeysOf(JsObject o, Rows<Value> keys, bool texts, bool symbols)
		{
			int before = keys.Count;

			if (m_HasProxy && ProxyOf(o) != null)
			{
				var all = new Rows<Value>();

				if (!ProxyKeys(ProxyOf(o), all))
					return false;

				for (int k = 0; k < all.Count; k++)
					if (all.Items[k].IsText ? texts : symbols)
						keys.Add(all.Items[k]);

				return true;
			}

			List<int> far = texts ? FarNames(o) : null;

			if (texts)
			{
				var places = new List<int>();

				if (!PlacesOf(o, places))
					return false;

				foreach (int at in places)
					keys.Add(Value.Of(NumberText(at)));

				for (int k = 0; far != null && k < far.Count; k++)
					keys.Add(Value.Of(o.Shape.KeyOf(far[k]).Text));

				if (o.Kind == ObjectKind.Array)
					keys.Add(Value.Of(NameLength.Text));
			}

			for (int pass = texts ? 0 : 1; pass < (symbols ? 2 : 1); pass++)
				for (int k = 0; k < o.Shape.Count; k++)
				{
					Name name = o.Shape.KeyOf(k);

					if (!name.IsPrivate && (name.Text != null) == (pass == 0) && (far == null || !Names.IsFar(name.Text)))
						keys.Add(name.Text != null ? Value.Of(name.Text) : Value.Of(Tag.Symbol, name));
				}

			Charge(16 * (keys.Count - before));
			return Work(o.Shape.Count);
		}

		// The places of the elements, the smallest first.
		bool PlacesOf(JsObject o, List<int> places)
		{
			JsArray elements = ElementsOf(o);

			if (o.Kind == ObjectKind.View)
			{
				int length = ((ElementView)o.Data).Length;

				if (!Room(48L * length) || !Work(length))
					return false;

				for (int k = 0; k < length; k++)
					places.Add(k);

				return true;
			}

			if (elements == null)
				return true;

			if (!Room(48L * elements.Near) || !Work(elements.Near))
				return false;

			for (int k = 0; k < elements.Near; k++)
				if (!elements.Items[k].IsHole || elements.Odd != null && elements.Odd.AccessorAt(k) != null)
					places.Add(k);

			var far = elements.Data as FarItems;

			if (far != null)
			{
				int near = places.Count;
				places.AddRange(far.Places());
				Cell cell;

				if (elements.Odd != null)
					foreach (int at in elements.Odd.Accessors)
						if (at >= elements.Near && !far.TryGet(at, out cell))
							places.Add(at);

				places.Sort();
				return Room(48L * (places.Count - near));
			}

			return true;
		}

		// ---- the object as a whole ----

		void Close(JsObject o)
		{
			o.IsClosed = true;
			JsArray elements = ElementsOf(o);

			// A hole is a new property too: with Odd the loop does not write into it.
			if (elements != null)
			{
				elements.IsClosed = true;
				MakeOdd(elements);
			}
		}

		// The elements of a typed array stay as they are.
		bool MayRestrict(JsObject o, string what)
		{
			if (o.Data is NamespaceCells && what == "freeze")
				foreach (Name name in ((NamespaceCells)o.Data).Cells.Keys)
					return IsThere((NamespaceCells)o.Data, name) && FailType("Cannot assign to read only property '" + name + "' of object '[object Module]'");

			if (o.Kind != ObjectKind.View)
				return true;

			if (HasLooseLength(o))
				return FailType("Cannot " + what + " a typed array whose length can change");

			if (((ElementView)o.Data).Length == 0)
				return true;

			// Closed it is all the same.
			Close(o);
			return FailType("Cannot " + what + " array buffer views with elements");
		}

		static bool HasLooseLength(JsObject o) { return o.Kind == ObjectKind.View && (((ElementView)o.Data).Count < 0 || ((ElementView)o.Data).Buffer.Most >= 0); }

		// Object.seal keeps Writable and Enumerable, Object.freeze only Enumerable.
		void Restrict(JsObject o, Flags keep)
		{
			Close(o);
			JsArray elements = ElementsOf(o);

			if (elements != null)
			{
				// An element of `arguments` that cannot be written any more keeps what the parameter has now.
				if ((keep & Flags.Writable) == 0)
					foreach (int at in new List<int>(elements.Odd.Accessors))
					{
						Accessor pair = elements.Odd.AccessorAt(at);

						if (pair.Cell == null)
							continue;

						elements.Items[at] = pair.Cell.Value;
						elements.Odd.Set(at, elements.Odd.FlagsOf(at), null);
					}

				elements.Odd.Restrict(keep);

				if (elements == o && (keep & Flags.Writable) == 0)
					elements.Odd.LengthIsFixed = true;
			}

			RestrictNames(o, keep);
		}

		bool IsRestricted(JsObject o, bool frozen)
		{
			if (!o.IsClosed || frozen && o.Data is NamespaceCells && ((NamespaceCells)o.Data).Cells.Count > 0)
				return false;

			for (int k = 0; k < o.Shape.Count; k++)
			{
				Flags flags = o.Shape.FlagsOf(k);

				if (!o.Shape.KeyOf(k).IsPrivate && (flags & (frozen ? Flags.Configurable | Flags.Writable : Flags.Configurable)) != 0)
					return false;
			}

			JsArray elements = ElementsOf(o);

			if (o.Kind == ObjectKind.View)
				return ((ElementView)o.Data).Length == 0;

			if (elements == null)
				return true;

			if (elements == o && frozen && !elements.Odd.LengthIsFixed)
				return false;

			var places = new List<int>();
			PlacesOf(o, places);

			foreach (int at in places)
			{
				Descriptor d;
				GetOwn(o, at, null, out d);

				if ((d.Flags & Flags.Configurable) != 0 || frozen && !d.IsAccessor && (d.Flags & Flags.Writable) != 0)
					return false;
			}

			return true;
		}

		// ---- values ----

		public static bool SameValue(ref Value a, ref Value b)
		{
			if (a.IsNumber && b.IsNumber)
				return a.Number == b.Number ? a.Number != 0 || 1 / a.Number == 1 / b.Number : double.IsNaN(a.Number) && double.IsNaN(b.Number);

			return Value.StrictEquals(ref a, ref b);
		}

		// v[key] = value as strict code does it.
		bool PutKey(Value v, Value key, Value value) { return WriteElement(ref v, ref key, ref value); }

		// ToObject.
		public bool ToObject(Value v, out JsObject o)
		{
			o = ObjectOf(ref v);

			if (o != null)
				return true;

			if (v.IsNullish)
				return FailType("Cannot convert undefined or null to object");

			if (!Room(PlainObject.Bytes + 40))
				return false;

			o = Box(v, v.IsText ? StringProto : v.IsNumber ? NumberProto : v.IsBoolean ? BooleanProto : v.Is(Tag.BigInt) ? m_BigIntProto : SymbolProto);
			return o != null;
		}

		// new Number(5) and the like. Null: out of memory.
		PlainObject Box(Value v, JsObject proto)
		{
			var o = new PlainObject(RootOf(proto));
			var box = new Boxed { Value = v };

			if (!v.IsText)
			{
				o.Data = box;
				return o;
			}

			// The characters are elements, so that everything that asks an object for them finds them.
			string s = Rope.TextOf(v.Object);

			if (!Room(JsArray.Bytes + 16L * s.Length) || !Work(s.Length))
				return null;

			var items = new Value[s.Length];

			for (int k = 0; k < s.Length; k++)
				items[k].SetObject(Tag.String, Character(s[k]));

			var elements = new JsArray(ArrayShape, items, s.Length);
			MakeOdd(elements).Rest = Flags.Enumerable;
			elements.Odd.Text = box;
			o.Data = elements;
			AddProperty(o, NameLength, Flags.None, Value.Of((double)s.Length));
			return o;
		}

		// The value in new Number(5), or the value itself.
		internal static Value Unbox(Value v)
		{
			if (!v.IsObject)
				return v;

			object data = ((PlainObject)v.Object).Data;
			var elements = data as JsArray;
			Boxed box = data as Boxed ?? (elements != null && elements.Odd != null ? elements.Odd.Text : null);
			return box != null ? box.Value : v;
		}

		readonly Dictionary<JsObject, Shape> m_Roots = new Dictionary<JsObject, Shape>();

		// One shape for all objects that a library function makes with this prototype.
		Shape RootOf(JsObject proto)
		{
			Shape shape;

			if (!m_Roots.TryGetValue(proto, out shape))
				m_Roots[proto] = shape = NewRoot(proto);

			return shape;
		}

		internal sealed class Boxed : IHeld
		{
			public Value Value;

			public void Visit(MemoryMeter meter)
			{
				meter.Count(40);
				meter.Add(Value.Object);
			}
		}
	}
}
