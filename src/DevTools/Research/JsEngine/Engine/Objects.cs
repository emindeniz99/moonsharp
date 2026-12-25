using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	sealed class Cell
	{
		public Value Value;
	}

	// What a property allows. It is part of the shape, so an access that found a plain value once needs no look at it again.
	[Flags]
	enum Flags : byte { None = 0, Writable = 1, Enumerable = 2, Configurable = 4, All = 7, Accessor = 8 }

	// The value in the slot of a property with a getter or a setter.
	sealed class Accessor
	{
		public JsFunction Getter, Setter;
		public Cell Cell; // neither: an element of an arguments object, which is this parameter
	}

	// The name of a property: one object for each text (Runtime.NameOf), or a symbol, whose Text is null. Compared by reference.
	sealed class Name
	{
		public readonly string Text, Description;
		public readonly bool IsPrivate; // #name
		public Name Brand; // of a private method or accessor of objects: the hidden property of each object with the prototype that has it
		public readonly int Hash;
		public readonly int Place; // in the index of a shape: another one for each name, so that no script can choose names that collide there
		public Name Next; // in the table of the runtime
		public bool IsUsed; // somebody asked the table for it since it looked for old ones here
		public PlainObject Entries; // of a symbol that is a key of a WeakMap: what an object has in itself

		public const int Bytes = 48;

		public Name(string text, string description, int hash, bool isPrivate = false) : this(text, description, hash, hash, isPrivate) { }

		public Name(string text, string description, int hash, int place, bool isPrivate)
		{
			Place = place;
			IsPrivate = isPrivate;
			Text = text;
			Description = description;
			Hash = hash;
		}

		public override string ToString() { return Text ?? (IsPrivate ? Description : "Symbol(" + Description + ")"); }
	}

	// All names of a runtime by their texts. A script can make new ones for ever, o["enemy" + id], and most of them are garbage soon. Which ones only the collector knows, since C# can hold
	// an object that no script reaches. So with more than MostStrong names those that nobody has asked for lately are held weakly. A smaller program never comes to that.
	sealed class Names
	{
		// A name that is held weakly. WeakReference<T> is sealed, and with one object beside it an entry would be twice as large.
		sealed class Old : WeakReference
		{
			public int Hash;
			public Old Next;
			public const int Bytes = 64;

			public Old(Name n) : base(n) { }
		}

		readonly Name[] m_Recent = new Name[64];
		// The last key that a script made, and its name: o[k] = o[k] + 1 asks twice.
		string m_LastText;
		Name m_LastName;
		Name[] m_Buckets = new Name[256];
		int m_Count, m_Made, m_Hand; // m_Hand: the bucket where the next names get old
		Old[] m_Old; // null until there are any
		int m_OldCount, m_UnusedCount;
		Old m_Unused; // entries whose names are gone, for the next ones: a new one costs much
		public int Steps; // of a search that was long; who sees it counts them and sets it to 0
		public bool HasFar; // there is a name for which IsFar is true
		public int MostStrong = 16384;

		static readonly bool s_StopsAtZero = "\0a".GetHashCode() == "\0b".GetHashCode();

		// Mono and IL2CPP take only the characters before the first 0 into the hash of a text: all texts that begin with one would be in one bucket.
		public static int HashOf(string text)
		{
			int hash = text.GetHashCode();

			if (s_StopsAtZero && text.IndexOf('\0') >= 0)
				foreach (char c in text)
					hash = hash * 31 + c;

			return hash;
		}

		// add: make it if there is none; else null then.
		public Name Find(string text, bool add)
		{
			// Most keys are literals of the program, which are the very texts of their names.
			ReadOnlySpan<char> s = text; // the indexer of a text is a call
			ref Name recent = ref m_Recent[s.Length == 0 ? 0 : 7 * s.Length + s[0] + 3 * s[s.Length - 1] & (m_Recent.Length - 1)];

			if (recent != null && ReferenceEquals(recent.Text, text))
				return recent;

			if (ReferenceEquals(m_LastText, text))
				return m_LastName;

			int hash = HashOf(text), steps = 0;

			for (Name n = m_Buckets[hash & (m_Buckets.Length - 1)]; n != null; n = n.Next)
			{
				if (++steps > 32)
					Steps = steps;

				if (n.Hash == hash && string.Equals(n.Text, text))
				{
					if (!n.IsUsed)
						n.IsUsed = true;

					if (ReferenceEquals(n.Text, text))
						recent = n;
					else
						IsLast(text, n);

					return n;
				}
			}

			if (m_OldCount > 0)
			{
				Name old = FindOld(text, hash);

				if (old != null)
				{
					IsLast(text, old);
					return old;
				}
			}

			if (!add)
				return null;

			if (m_Count >= MostStrong)
				Age();

			if (m_Count++ == m_Buckets.Length)
			{
				Name[] old = m_Buckets;
				m_Buckets = new Name[2 * old.Length];

				foreach (Name first in old)
					for (Name n = first, next; n != null; n = next)
					{
						next = n.Next;
						Put(n);
					}
			}

			var name = new Name(text, null, hash, unchecked(++m_Made * (int)2654435769), false);
			Put(name);
			HasFar |= IsFar(text);
			return name;
		}

		// A whole number that is a name because it is too large for a place, but that comes among the places when somebody asks for all keys: 1000000000 to 4294967294.
		public static bool IsFar(string text)
		{
			if (text == null || text.Length != 10 || text[0] == '0' || text[0] > '4')
				return false;

			long number = 0;

			foreach (char c in text)
			{
				if (c < '0' || c > '9')
					return false;

				number = 10 * number + c - '0';
			}

			return number < uint.MaxValue;
		}

		void IsLast(string text, Name n)
		{
			m_LastText = text;

			if (!ReferenceEquals(m_LastName, n))
				m_LastName = n;
		}

		void Put(Name n)
		{
			ref Name first = ref m_Buckets[n.Hash & (m_Buckets.Length - 1)];
			n.Next = first;
			first = n;
		}

		// ---- the old ones ----

		// Goes on through the buckets until a name was not asked for since the last round. With 8 buckets full of names in use there is room for one more.
		void Age()
		{
			for (int k = 0, before = m_Count; k < 8 && m_Count == before; k++)
			{
				ref Name first = ref m_Buckets[m_Hand++ & (m_Buckets.Length - 1)];
				Name n = first;
				first = null;

				for (Name next; n != null; n = next)
				{
					next = n.Next;
					n.Next = null; // else it keeps the next one

					if (n.IsUsed)
					{
						n.IsUsed = false;
						Put(n);
						continue;
					}

					m_Count--;
					PutOld(n);
				}
			}
		}

		void PutOld(Name n)
		{
			if (m_Old == null)
				m_Old = new Old[1024];
			else if (m_OldCount >= m_Old.Length)
			{
				Forget();

				if (m_OldCount > m_Old.Length / 4 * 3)
					Resize(2 * m_Old.Length);
			}

			Old entry = m_Unused;

			if (entry == null)
				entry = new Old(n);
			else
			{
				m_Unused = entry.Next;
				m_UnusedCount--;
				entry.Target = n;
			}

			entry.Hash = n.Hash;
			Put(entry);
			m_OldCount++;
		}

		void Resize(int length)
		{
			Old[] before = m_Old;
			m_Old = new Old[length];

			foreach (Old first in before)
				for (Old o = first, next; o != null; o = next)
				{
					next = o.Next;
					Put(o);
				}
		}

		// The collector ran because the memory is short: gives back what was for names that are gone.
		public void Shrink()
		{
			if (m_Old == null)
				return;

			Forget();
			m_Unused = null;
			m_UnusedCount = 0;
			int length = 1024;

			while (length < m_OldCount)
				length *= 2;

			if (length < m_Old.Length)
				Resize(length);
		}

		void Put(Old o)
		{
			ref Old first = ref m_Old[o.Hash & (m_Old.Length - 1)];
			o.Next = first;
			first = o;
		}

		Name FindOld(string text, int hash)
		{
			int steps = 0;

			for (Old o = m_Old[hash & (m_Old.Length - 1)]; o != null; o = o.Next)
			{
				if (++steps > 32)
					Steps = steps;

				if (o.Hash == hash && o.Target is Name n && string.Equals(n.Text, text))
					return n;
			}

			return null;
		}

		// Takes out the names that the collector has taken.
		void Forget()
		{
			if (m_Old == null)
				return;

			for (int k = 0; k < m_Old.Length; k++)
			{
				Old o = m_Old[k];
				m_Old[k] = null;

				for (Old next; o != null; o = next)
				{
					next = o.Next;

					if (o.IsAlive)
					{
						Put(o);
						continue;
					}

					m_OldCount--;

					if (m_UnusedCount < m_Old.Length / 2)
					{
						o.Next = m_Unused;
						m_Unused = o;
						m_UnusedCount++;
					}
				}
			}
		}

		// What the entries of the old ones take. Most are for names that are gone, but nobody has looked yet.
		public long OldBytes { get { return m_Old == null ? 0 : 8L * m_Old.Length + (long)Old.Bytes * (m_OldCount + m_UnusedCount); } }

		// An old name counts where an object has it.
		public void Visit(MemoryMeter meter)
		{
			foreach (Name first in m_Buckets)
				for (Name n = first; n != null; n = n.Next)
					meter.Add(n);

			meter.Count(OldBytes);
			meter.HasOldNames = m_OldCount > 0;
		}
	}

	sealed class ByReference : IEqualityComparer<object>, IEqualityComparer<Name>
	{
		public static readonly ByReference Comparer = new ByReference();

		bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
		bool IEqualityComparer<Name>.Equals(Name a, Name b) { return ReferenceEquals(a, b); }
		int IEqualityComparer<Name>.GetHashCode(Name n) { return n.Place; }
		int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
	}

	// What the objects with the same prototype and the same names, added in the same order with the same flags, share. Slot k of the object has the value of
	// the k-th name, so the order of the names is the order that Object.keys gives. 
	//
	// An object with more than MostShared names, one that is used as a map, gets a shape of its own that grows with it: IsOwn. A cache may remember the
	// slot of a name that such an object has, but not that it lacks one.
	sealed class Shape
	{
		public JsObject Proto { get; private set; }
		public readonly Shape Root; // without names
		public int Count { get; private set; }
		public readonly bool IsOwn;
		public bool IsNew; // its memory is not charged yet
		public readonly int Place = s_Places += 3; // in Runtime.m_Seconds; that two have the same does no harm
		static int s_Places;
		public const int MostShared = 64, Bytes = 128;
		const int MostNext = 256;
		readonly Shape m_Parent;
		readonly Name m_Key;
		readonly Flags m_Flags;
		// A shape with one name more has the same three arrays, when this is the first one after this shape and there is room: who looks minds Count.
		Name[] m_Keys;
		Flags[] m_AllFlags;
		int[] m_Index; // slot + 1 of a name at its Place, or at the next free one
		// The shapes with one name more: the last one used, and all by their name. Those with the same name and other flags hang on m_Other.
		Shape m_Next, m_Other;
		Dictionary<Name, Shape> m_More;

		public Shape(JsObject proto)
		{
			Proto = proto;
			Root = this;
		}

		Shape(Shape parent, Name key, Flags flags)
		{
			Proto = parent.Proto;
			Root = parent.Root;
			Count = parent.Count + 1;
			m_Parent = parent;
			m_Key = key;
			m_Flags = flags;
		}

		// The names of another one, for one object only.
		Shape(Shape from)
		{
			Proto = from.Proto;
			Root = from.Root;
			Count = from.Count;
			IsOwn = true;
			m_Keys = new Name[2 * Count + 4];
			Array.Copy(from.Keys, m_Keys, Count);
			m_AllFlags = new Flags[2 * Count + 4];
			Array.Copy(from.m_AllFlags, m_AllFlags, Count);
			MakeIndex();
		}

		// Another shape with the arrays of an own one, which has none after that.
		Shape(Shape from, Name[] keys, Flags[] flags, int[] index)
		{
			Proto = from.Proto;
			Root = from.Root;
			Count = from.Count;
			IsOwn = true;
			m_Keys = keys;
			m_AllFlags = flags;
			m_Index = index;
			from.Count = 0;
			from.m_Keys = null;
			from.m_AllFlags = null;
			from.m_Index = null;
		}

		// An own shape without one of its names. It is another object, since caches remember where the old one has its names; nobody else reads that any more.
		public Shape Without(int slot)
		{
			var next = new Shape(this, m_Keys, m_AllFlags, m_Index);
			next.Remove(slot);
			return next;
		}

		void Remove(int slot)
		{
			int mask = m_Index.Length - 1, free = m_Keys[slot].Place & mask, last = Count - 1;

			while (m_Index[free] != slot + 1)
				free = free + 1 & mask;

			// Those after it move up, as far as their search begins at the free place or before it.
			for (int at = free + 1 & mask; m_Index[at] != 0; at = at + 1 & mask)
				if ((at - m_Keys[m_Index[at] - 1].Place & mask) >= (at - free & mask))
				{
					m_Index[free] = m_Index[at];
					free = at;
				}

			m_Index[free] = 0;

			// The names behind it get the slot before: each is looked for, or all places are gone through.
			if (4 * (last - slot) < m_Index.Length)
				for (int k = slot + 1; k <= last; k++)
				{
					int at = m_Keys[k].Place & mask;

					while (m_Index[at] != k + 1)
						at = at + 1 & mask;

					m_Index[at] = k;
				}
			else
				for (int k = 0; k < m_Index.Length; k++)
					if (m_Index[k] > slot + 1)
						m_Index[k]--;

			Array.Copy(m_Keys, slot + 1, m_Keys, slot, last - slot);
			Array.Copy(m_AllFlags, slot + 1, m_AllFlags, slot, last - slot);
			m_Keys[last] = null;
			Count = last;

			// It had many more names once.
			if (m_Index.Length > 16 * Count + 64)
			{
				Array.Resize(ref m_Keys, 2 * Count + 4);
				Array.Resize(ref m_AllFlags, 2 * Count + 4);
				MakeIndex();
			}
		}

		// The engine is gone: an object of C# that lives keeps its object of the scripts, but nothing behind it.
		public void LetGo()
		{
			for (Shape s = this; s != null; s = s.m_Parent)
			{
				s.Proto = null;
				s.m_Next = s.m_Other = null;
				s.m_More = null;
			}
		}

		// The same for one object, but another shape for everybody who remembers this one.
		public Shape Copy() { return new Shape(this); }

		public Shape With(Name key, Flags flags = Flags.All)
		{
			if (IsOwn || Count >= MostShared)
			{
				Shape own = IsOwn ? this : new Shape(this);

				if (own.Count == own.m_Keys.Length)
				{
					Array.Resize(ref own.m_Keys, 2 * own.Count);
					Array.Resize(ref own.m_AllFlags, 2 * own.Count);
				}

				own.m_Keys[own.Count] = key;
				own.m_AllFlags[own.Count] = flags;
				own.Count++;

				if (own.m_Index.Length < 2 * own.Count)
					own.MakeIndex();
				else
					own.Index(own.Count - 1);

				return own;
			}

			if (m_Next == null)
				return m_Next = After(key, flags);

			if (m_Next.m_Key == key && m_Next.m_Flags == flags)
				return m_Next;

			Shape first;

			if (m_More == null)
				m_More = new Dictionary<Name, Shape>(ByReference.Comparer) { { m_Next.m_Key, m_Next } };

			m_More.TryGetValue(key, out first);

			for (Shape s = first; s != null; s = s.m_Other)
				if (s.m_Flags == flags)
					return m_Next = s;

			Shape next = After(key, flags);
			next.m_Other = first;

			// So many names after this one are no layout that objects share: do not keep them all.
			if (m_More.Count < MostNext || first != null)
				m_More[key] = next;

			return m_Next = next;
		}

		Shape After(Name key, Flags flags)
		{
			var next = new Shape(this, key, flags) { IsNew = true };

			if (m_Keys != null && Count < m_Keys.Length && m_Keys[Count] == null)
			{
				m_Keys[Count] = key;
				m_AllFlags[Count] = flags;
				next.m_Keys = m_Keys;
				next.m_AllFlags = m_AllFlags;

				if (m_Index != null && m_Index.Length >= 2 * next.Count)
				{
					Index(Count);
					next.m_Index = m_Index;
				}
			}

			return next;
		}

		// The text name that an object with this shape got last, all flags set, or null: a guess at what comes next. This shape has no such name.
		public Name LastAdded { get { return m_Next != null && m_Next.m_Flags == Flags.All && m_Next.m_Key.Text != null ? m_Next.m_Key : null; } }

		public Name KeyOf(int slot) { return Keys[slot]; }

		public void Visit(MemoryMeter meter)
		{
			if (meter.HasOldNames)
			{
				meter.Add(m_Key);

				for (int k = 0; k < Count && IsOwn; k++)
					meter.Add(m_Keys[k]);
			}

			meter.Add(Proto);
			meter.Add(m_Parent);
			meter.Add(m_Next);
			meter.Add(m_Other);

			if (m_More != null)
				foreach (Shape s in m_More.Values)
					meter.Add(s);
		}

		// Count of them; there can be more after them, or room.
		Name[] Keys { get { return m_Keys ?? MakeKeys(); } }

		// And the flags.
		Name[] MakeKeys()
		{
			var keys = new Name[Count + Count / 2 + 1];
			var flags = new Flags[keys.Length];
			Shape s = this;

			for (int k = Count - 1; k >= 0; k--, s = s.m_Parent)
			{
				keys[k] = s.m_Key;
				flags[k] = s.m_Flags;
			}

			m_AllFlags = flags;
			return m_Keys = keys;
		}

		public Flags FlagsOf(int slot)
		{
			if (m_AllFlags == null)
				MakeKeys();

			return m_AllFlags[slot];
		}

		public int Find(Name name)
		{
			Name[] keys = m_Keys ?? MakeKeys();

			if (Count > 8)
			{
				int[] index = m_Index ?? MakeIndex();

				for (int at = name.Place; ; at++)
				{
					int slot = index[at & (index.Length - 1)] - 1;

					if (slot < 0 || keys[slot] == name)
						return slot < Count ? slot : -1;
				}
			}

			for (int k = 0; k < Count; k++)
				if (keys[k] == name)
					return k;

			return -1;
		}

		int[] MakeIndex()
		{
			int size = 32;

			while (size < 2 * Count)
				size *= 2;

			if (IsOwn)
				size *= 2;

			m_Index = new int[size];

			for (int k = 0; k < Count; k++)
				Index(k);

			return m_Index;
		}

		void Index(int slot)
		{
			int at = m_Keys[slot].Place;

			while (m_Index[at & (m_Index.Length - 1)] != 0)
				at++;

			m_Index[at & (m_Index.Length - 1)] = slot + 1;
		}
	}

	enum ObjectKind : byte { Plain, Array, Function, RegExp, Error, View, Arguments }

	// Everything with properties. Each of the kinds of value that a script can hold as an object has one sealed class, so the loop casts to exactly that,
	// which is one comparison; whatever is not in a hurry uses this one.
	abstract class JsObject
	{
		public Shape Shape; // null for a function until somebody asks: Runtime.PropertiesOf
		public Value[] Slots;
		// Data, and for a PlainObject an Unusual around it if it is one. Its other kinds and what is said about it have no field of their own, since IL2CPP's collector
		// adds a byte to each object and rounds to 16: 104 bytes take 112 there, and 112 would take 128.
		protected object m_Data;

		// PlainObject and JsFunction: the elements, if a script used small whole numbers as names, as an array of their own; or the program of a
		// regular expression. JsArray: the elements that are too far away for Items.
		public object Data
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get { return m_Data is Unusual u ? u.Data : m_Data; }
			set
			{
				if (m_Data is Unusual u)
					m_Data = Unusual.Of(value, u.IsProto, u.IsClosed);
				else
					m_Data = value;
			}
		}

		public abstract ObjectKind Kind { get; }
		// Another object has it as its prototype: what changes its names or their flags raises Runtime.Epoch.
		public abstract bool IsProto { get; set; }
		public abstract bool IsClosed { get; set; } // no new properties: Object.preventExtensions

		public static readonly Value[] None = new Value[0];

		protected JsObject(Shape shape)
		{
			Shape = shape;
			Slots = None;
		}

		// The value of the k-th name of the shape.
		public virtual ref Value Slot(int k) { return ref Slots[k]; }
		// The value in the slot `gone` is no more: those after it, up to the last one, move down.
		public void CloseSlot(int gone, int last)
		{
			int inside = Places - Slots.Length; // of a PlainObject, not in the array

			for (; gone < last && gone < inside; gone++)
				Slot(gone).Set(ref Slot(gone + 1));

			if (gone < last)
				Array.Copy(Slots, gone - inside + 1, Slots, gone - inside, last - gone);

			Slot(last).SetEmpty(Tag.Undefined);
		}

		// For how many of them there is a place.
		public virtual int Places { get { return Slots.Length; } }
	}

	// The Data of a PlainObject that is of another kind than Plain and Arguments.
	abstract class ObjectPart
	{
		public abstract ObjectKind Kind { get; }
	}

	// A PlainObject that is a prototype or closed. It never changes, so all without Data share theirs.
	sealed class Unusual
	{
		public readonly object Data;
		public readonly bool IsProto, IsClosed;
		static readonly Unusual s_Proto = new Unusual(null, true, false), s_Closed = new Unusual(null, false, true), s_Both = new Unusual(null, true, true);

		Unusual(object data, bool isProto, bool isClosed)
		{
			Data = data;
			IsProto = isProto;
			IsClosed = isClosed;
		}

		public static object Of(object data, bool isProto, bool isClosed)
		{
			return !isProto && !isClosed ? data : data != null ? new Unusual(data, isProto, isClosed) : !isClosed ? s_Proto : isProto ? s_Both : s_Closed;
		}
	}

	sealed class PlainObject : JsObject
	{
#if JS_NO_INLINE
		public const int Inline = 0;
#else
		// The first four values, so that a small object is one allocation.
		public const int Inline = 4;
		Value m_S0, m_S1, m_S2, m_S3;
#endif
		// What one takes in memory, for the limit: about what .NET and IL2CPP give it.
		public const int Bytes = 40 + 16 * Inline;

		public PlainObject(Shape shape) : base(shape) { }

		public override ObjectKind Kind
		{
			get
			{
				object data = Data;
				return data == null ? ObjectKind.Plain : data is ObjectPart part ? part.Kind : data is JsArray items && items.IsArguments ? ObjectKind.Arguments : ObjectKind.Plain;
			}
		}

		// Data for who has another way when it is Unusual.
		public object UsualData { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Data; } }
		// Neither a prototype nor closed.
		public bool IsUsual { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return !(m_Data is Unusual); } }
		public override bool IsProto { get { return m_Data is Unusual u && u.IsProto; } set { m_Data = Unusual.Of(Data, value, IsClosed); } }
		public override bool IsClosed { get { return m_Data is Unusual u && u.IsClosed; } set { m_Data = Unusual.Of(Data, IsProto, value); } }

		public override ref Value Slot(int k) { return ref At(k); }
		public override int Places { get { return Room; } }

		// The same without a virtual call.
		public int Room { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Slots.Length + Inline; } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ref Value At(int k)
		{
#if JS_NO_INLINE
			return ref Slots[k];
#else
			if (k >= Inline)
				return ref Slots[k - Inline];

			if (k < 2)
				return ref (k == 0 ? ref m_S0 : ref m_S1);

			return ref (k == 2 ? ref m_S2 : ref m_S3);
#endif
		}

		// Room for count values.
		public void Make(int count)
		{
			if (count > Inline)
				Slots = new Value[count - Inline];
		}
	}

	sealed class JsArray : JsObject
	{
		// Holes among them are Tag.Hole.
		public Value[] Items;
		public int Length; // the bits of an uint: it is negative from 2^31 on
		bool m_IsProto, m_IsClosed;
		public bool IsArguments; // the elements of an arguments object
		// Null, or what is special about some elements or about the length. Then write only with SetElement, and an accessor is a hole in Items.
		public OddItems Odd;

		public const int Bytes = 64 + 24;

		public override ObjectKind Kind { get { return ObjectKind.Array; } }
		public override bool IsProto { get { return m_IsProto; } set { m_IsProto = value; } }
		public override bool IsClosed { get { return m_IsClosed; } set { m_IsClosed = value; } }

		public double Size { get { return (uint)Length; } }

		// How many of the places are in Items: all, but for a sparse array (SparseItems.cs).
		public int Near { get { return (uint)Length <= (uint)Items.Length ? Length : Items.Length; } }

		public JsArray(Shape shape, Value[] items, int length) : base(shape)
		{
			Items = items;
			Length = length;
		}
	}

	// A library function. this is Stack[at], count arguments follow it, and the result goes to Stack[to]; Stack can be another array after a call into a script, so
	// keep no reference into it across one. False: the error is in Runtime.Error (Runtime.Fail). Never a .NET exception.
	delegate bool Native(Runtime runtime, int at, int count, int to);

	// What a function of the library has and one of a script does not, or only one that got another name.
	sealed class LibraryPart
	{
		public Native Native;
		public string Name;
		public int Length;
		public bool Constructs; // new may call it: Runtime.NewTarget is the function after new then
	}

	sealed class JsFunction : JsObject
	{
		public FunctionCode Code;
		public Cell[] Cells;
		public Value[] Values; // of variables that nobody assigns to
		public JsObject Home; // super.x starts at its prototype
		LibraryPart m_Library;
		// What new gives an object: made at the first one, and how many slots the last ones had.
		public Shape Instance;
		public int InstanceSlots;
		public bool IsClass;
		bool m_IsProto, m_IsClosed;

		public const int Bytes = 96;

		public override ObjectKind Kind { get { return ObjectKind.Function; } }
		public override bool IsProto { get { return m_IsProto; } set { m_IsProto = value; } }
		public override bool IsClosed { get { return m_IsClosed; } set { m_IsClosed = value; } }

		// Few fields, since closures are many and each collection walks over them.
		LibraryPart Library { get { return m_Library ?? (m_Library = new LibraryPart()); } }
		public Native Native { get { return m_Library != null ? m_Library.Native : null; } set { Library.Native = value; } }
		public int Length { get { return m_Library != null ? m_Library.Length : 0; } set { Library.Length = value; } }
		public bool Constructs { get { return m_Library != null && m_Library.Constructs; } set { Library.Constructs = value; } }

		public string Name
		{
			get { return m_Library != null && m_Library.Name != null ? m_Library.Name : Code != null ? Code.Name : null; }
			set { if (value != Name) Library.Name = value; }
		}

		public bool IsConstructor { get { return Code != null ? Code.IsConstructor : Constructs; } }

		public JsFunction() : base(null) { }

		// For a call that goes on another time. If the function can get other code until then (Reload.cs), a copy that keeps this one.
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
		public JsFunction ForLater()
		{
			if (Code.Living == null)
				return this;

			var copy = new JsFunction { Code = Code, Cells = Cells, Values = Values, Home = Home, Name = Name };
			(Code.Living.Waiting ?? (Code.Living.Waiting = new Living())).Add(copy);
			return copy;
		}
#else
		public JsFunction ForLater() { return this; }
#endif
	}

	// C# objects of the library that a script object has as its Data, or a library function as the target of its Native, and that hold memory of the script: the entries of a Map ..
	interface IHeld
	{
		void Visit(MemoryMeter meter); // Add what it holds and Count its own bytes
	}

	// The elements of a typed array, a PlainObject of the kind View with this as its Data. The core knows only this class: the rest, in Library/Buffers.cs, is
	// not in a program that does not install it.
	abstract class ElementView : ObjectPart, IHeld
	{
		public override ObjectKind Kind { get { return ObjectKind.View; } }
		public readonly ElementType Type;
		public readonly ByteBuffer Buffer;
		public readonly int Offset, Shift;
		public readonly int Count; // -1: as many as the buffer has room for
		public readonly BigIntRules Big; // of BigInt64Array and BigUint64Array, else null: their elements are GetBits and SetBits, and never a double, which can lose bits of a NaN

		protected ElementView(ElementType type, ByteBuffer buffer, int offset, int shift, int count, BigIntRules big)
		{
			Big = big;
			Type = type;
			Buffer = buffer;
			Offset = offset;
			Shift = shift;
			Count = count;
		}

		// The element as a script sees it.
		public Value Item(int at) { return Big != null ? Value.Of(Tag.BigInt, Big.FromBits(GetBits(at), Type == ElementType.BigInt64)) : Value.Of(Get(at)); }

		// A number, or a big integer for those.
		public void Put(int at, Value item)
		{
			if (Big != null)
				SetBits(at, ((BigInt)item.Object).Bits);
			else
				Set(at, item.Number);
		}

		// What Length and Get do, without calls for the usual types. False: there is no such element, or it is a big integer.
		public bool TryGet(int at, out double d)
		{
			byte[] bytes = Buffer.Bytes;
			int there = bytes.Length - Offset >> Shift;

			if (at < 0 || at >= there || Count >= 0 && (at >= Count || Count > there))
			{
				d = 0;
				return false;
			}

			int place = Offset + (at << Shift);

			switch (Type)
			{
				case ElementType.Uint8:
				case ElementType.Uint8Clamped: d = bytes[place]; return true;
				case ElementType.Int32: d = BitConverter.ToInt32(bytes, place); return true;
				case ElementType.Float32: d = BitConverter.ToSingle(bytes, place); break;
				case ElementType.Float64: d = BitConverter.ToDouble(bytes, place); break;
				default: d = Big == null ? Get(at) : 0; return Big == null;
			}

			// The tag of a Value is in the bits of a NaN, and a script can write any bits.
			if (double.IsNaN(d))
				d = double.NaN;

			return true;
		}

		// Set, if there is such an element. False: it wants a big integer.
		public bool TrySet(int at, double value)
		{
			byte[] bytes = Buffer.Bytes;
			int there = bytes.Length - Offset >> Shift;

			if (at < 0 || at >= there || Count >= 0 && (at >= Count || Count > there))
				return Big == null;

			if (Type == ElementType.Uint8)
				bytes[Offset + at] = unchecked((byte)Runtime.ToInt32(value));
			else if (Big != null)
				return false;
			else
				Set(at, value);

			return true;
		}

		public abstract int Length { get; } // 0 when the buffer is gone or too short now
		public abstract bool IsOut { get; } // that one: iterators end with an error
		public abstract double Get(int at);
		public abstract void Set(int at, double value);
		public abstract long GetBits(int at);
		public abstract void SetBits(int at, long bits);
		public abstract void Visit(MemoryMeter meter);
	}

	// A big integer: a sign and a size, whose lowest 128 bits are in High and Low. Those are all of it as long as Long is null, as in nearly every program. It never changes.
	// The core knows only this class and BigIntRules: the rest, in Library/BigInt.cs, is not in a program that does not install it.
	sealed class BigInt : IHeld
	{
		public readonly ulong Low, High;
		public readonly uint[] Long; // all digits of more than 128 bits, 32 bits each, the lowest first and the highest one not 0
		readonly Runtime m_Runtime; // of a long one: whose time it takes to compare it
		public readonly bool IsNegative; // 0 is not

		public const int Bytes = 56;

		public BigInt(ulong high, ulong low, bool isNegative)
		{
			High = high;
			Low = low;
			IsNegative = isNegative && (high | low) != 0;
		}

		public BigInt(Runtime runtime, uint[] digits, bool isNegative)
		{
			m_Runtime = runtime;
			Long = digits;
			High = (ulong)digits[3] << 32 | digits[2];
			Low = (ulong)digits[1] << 32 | digits[0];
			IsNegative = isNegative;
		}

		public bool IsZero { get { return (High | Low) == 0 && Long == null; } }

		// The lowest 64 bits as two's complement: what goes into 64 bits of memory.
		public long Bits { get { return IsNegative ? -(long)Low : (long)Low; } }

		public static bool Same(BigInt a, BigInt b)
		{
			return a.Low == b.Low && a.High == b.High && a.IsNegative == b.IsNegative && (a.Long == b.Long || a.Long != null && b.Long != null && a.IsSameLong(b.Long));
		}

		bool IsSameLong(uint[] y)
		{
			uint[] x = Long;

			if (x.Length != y.Length)
				return false;

			m_Runtime.CountOnly(x.Length >> 3);

			for (int k = 0; k < x.Length; k++)
				if (x[k] != y[k])
					return false;

			return true;
		}

		// With the array.
		public static int BytesOf(int count) { return Bytes + 24 + 4 * count; }

		// For a table: equal ones have the same.
		public int Hash()
		{
			ulong hash = Low * 0x9E3779B97F4A7C15 ^ High * 0xC2B2AE3D27D4EB4F ^ (IsNegative ? 1u : 0);
			uint digits = 0;

			if (Long != null)
			{
				m_Runtime.CountOnly(Long.Length >> 3);

				foreach (uint digit in Long)
					digits = (digits ^ digit) * 2654435769;
			}

			return (int)(hash ^ hash >> 32) ^ (int)digits;
		}

		public void Visit(MemoryMeter meter) { meter.Count(Long != null ? BytesOf(Long.Length) : Bytes); }
	}

	// What the core asks when a value is a big integer: Runtime.BigInts, null without Library.BigInts.Install. false: an error.
	abstract class BigIntRules
	{
		// l op r with op as in Runtime.Arithmetic, and these: -l, l + 1, l - 1.
		public const int Negative = 12, OneMore = 13, OneLess = 14;
		public const int None = 2;

		// For numbers, texts and big integers, at least one of the latter.
		public abstract bool Arithmetic(int op, ref Value l, ref Value r, int to);
		// -1, 0, 1, or None if one is not a number.
		public abstract bool Order(ref Value l, ref Value r, out int order);
		public abstract bool ToText(BigInt n, int radix, out string text);
		public abstract double ToNumber(BigInt n);
		// A literal without its n; null is an error.
		public abstract BigInt Read(string literal);
		// Where the language wants a big integer: a number is none.
		public abstract bool ToBigInt(Value v, out BigInt n);
		public abstract BigInt FromBits(long bits, bool isSigned);
	}

	// For C# outside: what a script did not catch.
	sealed class JsError : Exception
	{
		public JsError(string message) : base(message) { }

		// Message has the place in it. Text is what the error says, Name the name of its kind, and ScriptStack the text of its stack with the functions of the
		// script. Line and Column count from 1; 0 when nobody knows. Name is null for what is no error object: throw 5.
		public string Text, Name, File, ScriptStack;
		public int Line, Column;

		// The functions of the script as lines of a .NET stack trace, before those of C#. Debug.LogException of Unity shows Message and this, and its Console
		// makes a link of each `(at path:line)`: give Evaluate and ModuleSource names such as Assets/Scripts/enemy.ts.
		public override string StackTrace { get { return LinesFor(ScriptStack) + base.StackTrace; } }

		public static string LinesFor(string scriptStack)
		{
			var text = new System.Text.StringBuilder();

			if (scriptStack != null)
				foreach (string line in scriptStack.Split('\n'))
				{
					string name;
					int from, end;

					if (Place(line, out name, out from, out end))
						text.Append("  at ").Append(name).Append(" () (at ").Append(line, from, end - from).Append(")\n");
					else if (line.StartsWith("    at ", StringComparison.Ordinal))
						text.Append("  at ").Append(line, 7, line.Length - 7).Append('\n');
				}

			return text.ToString();
		}

		// A text with the stack of an error, such as console.error gets, with links for the Console of Unity's editor. Not for a player: there they are only text.
		public static string WithLinks(string text)
		{
			if (text.IndexOf("    at ", StringComparison.Ordinal) < 0)
				return text;

			string[] lines = text.Split('\n');

			for (int k = 0; k < lines.Length; k++)
			{
				string line = lines[k], name;
				int from, end;

				if (Place(line, out name, out from, out end))
					lines[k] = line.Substring(0, from) + "<a href=\"" + line.Substring(from, line.LastIndexOf(':', end - 1) - from) + "\" line=\"" + line.Substring(line.LastIndexOf(':', end - 1) + 1, end - 1 - line.LastIndexOf(':', end - 1)) + "\">" + line.Substring(from, end - from) + "</a>" + line.Substring(end);
			}

			return string.Join("\n", lines);
		}

		// `    at name (path:line:column)` or without the name: where path:line is. Also with more spaces, or something behind it.
		static bool Place(string line, out string name, out int from, out int end)
		{
			name = "script";
			from = end = 0;
			int at = line.IndexOf("at ", StringComparison.Ordinal), last = line.Length;

			if (at < 4 || line.Substring(0, at).Trim().Length > 0)
				return false;

			if (line.EndsWith(" {", StringComparison.Ordinal))
				last -= 2;

			from = at + 3;

			if (line[last - 1] == ')')
			{
				last--;
				int open = line.LastIndexOf(" (", last, StringComparison.Ordinal);

				if (open < from)
					return false;

				name = line.Substring(from, open - from);
				from = open + 2;
			}
			else if (string.CompareOrdinal(line, from, "async ", 0, 6) == 0)
				from += 6;

			end = line.LastIndexOf(':', last - 1);
			return end > from && line.LastIndexOf(':', end - 1) > from;
		}
	}
}
