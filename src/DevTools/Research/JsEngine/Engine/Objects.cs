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
	}

	// A name that is not a text.
	sealed class Symbol
	{
		public readonly string Description;

		public Symbol(string description) { Description = description; }
	}

	sealed class ByReference : IEqualityComparer<object>
	{
		public static readonly ByReference Comparer = new ByReference();

		bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
		int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
	}

	// What the objects with the same prototype and the same names, added in the same order with the same flags, share. Slot k of the object has the value of
	// the k-th name, so the order of the names is the order that Object.keys gives. A name is a string of the engine's table (Runtime.NameOf) or
	// a Symbol, and is compared by reference only.
	//
	// An object with more than MostShared names, one that is used as a map, gets a shape of its own that grows with it: IsOwn. A cache may remember the
	// slot of a name that such an object has, but not that it lacks one.
	sealed class Shape
	{
		public readonly JsObject Proto;
		public readonly Shape Root; // without names
		public int Count { get; private set; }
		public readonly bool IsOwn;
		public bool IsNew; // its memory is not charged yet
		public const int MostShared = 64, Bytes = 128;
		const int MostNext = 256;
		readonly Shape m_Parent;
		readonly object m_Key;
		readonly Flags m_Flags;
		object[] m_Keys;
		Flags[] m_AllFlags;
		Dictionary<object, int> m_Index;
		// The shapes with one name more: the last one used, and all by their name. Those with the same name and other flags hang on m_Other.
		Shape m_Next, m_Other;
		Dictionary<object, Shape> m_More;

		public Shape(JsObject proto)
		{
			Proto = proto;
			Root = this;
		}

		Shape(Shape parent, object key, Flags flags)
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
			m_Keys = new object[2 * Count];
			Array.Copy(from.Keys, m_Keys, Count);
			m_AllFlags = new Flags[2 * Count];
			Array.Copy(from.m_AllFlags, m_AllFlags, Count);
			MakeIndex();
		}

		public Shape With(object key, Flags flags = Flags.All)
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
				own.m_Index[key] = own.Count++;
				return own;
			}

			if (m_Next != null && m_Next.m_Key == key && m_Next.m_Flags == flags)
				return m_Next;

			Shape first = null;

			if (m_More != null)
			{
				m_More.TryGetValue(key, out first);

				for (Shape s = first; s != null; s = s.m_Other)
					if (s.m_Flags == flags)
						return m_Next = s;
			}
			else
				m_More = new Dictionary<object, Shape>(ByReference.Comparer);

			var next = new Shape(this, key, flags) { m_Other = first, IsNew = true };

			// So many names after this one are no layout that objects share: do not keep them all.
			if (m_More.Count < MostNext || first != null)
				m_More[key] = next;

			return m_Next = next;
		}

		public object KeyOf(int slot) { return Keys[slot]; }

		public void Visit(MemoryMeter meter)
		{
			meter.Add(Proto);
			meter.Add(m_Parent);
			meter.Add(m_Next);
			meter.Add(m_Other);

			if (m_More != null)
				foreach (Shape s in m_More.Values)
					meter.Add(s);
		}

		// Count of them; there can be room for more after them.
		object[] Keys
		{
			get
			{
				if (m_Keys == null)
				{
					var keys = new object[Count];
					var flags = new Flags[Count];
					Shape s = this;

					for (int k = Count - 1; k >= 0; k--, s = s.m_Parent)
					{
						keys[k] = s.m_Key;
						flags[k] = s.m_Flags;
					}

					m_AllFlags = flags;
					m_Keys = keys;
				}

				return m_Keys;
			}
		}

		public Flags FlagsOf(int slot)
		{
			object[] keys = Keys; // makes both
			return m_AllFlags[slot];
		}

		public int Find(object name)
		{
			object[] keys = m_Keys ?? Keys;

			if (Count > 8)
			{
				int at;
				return (m_Index ?? MakeIndex()).TryGetValue(name, out at) ? at : -1;
			}

			for (int k = 0; k < Count; k++)
				if (keys[k] == name)
					return k;

			return -1;
		}

		Dictionary<object, int> MakeIndex()
		{
			var index = new Dictionary<object, int>(Count, ByReference.Comparer);

			for (int k = 0; k < Count; k++)
				index[m_Keys[k]] = k;

			return m_Index = index;
		}
	}

	enum ObjectKind : byte { Plain, Array, RegExp, Error, OfFunction }

	// One sealed class for everything with properties, so that a cast to it is one comparison. Kind and Data say what else it is.
	sealed class JsObject
	{
		public Shape Shape;
#if JS_INLINE
		// The first four values, so that a small object is one allocation.
		public const int Inline = 4;
		Value m_S0, m_S1, m_S2, m_S3;
#else
		public const int Inline = 0;
#endif
		public Value[] Slots;
		// The elements, for arrays and for objects with small whole numbers as keys. Holes between them are Tag.Hole.
		public Value[] Items;
		public int Length;
		public ObjectKind Kind;
		// Another object has it as its prototype: what changes its names or their flags raises Runtime.Epoch.
		public bool IsProto;
		public bool IsClosed; // no new properties: Object.preventExtensions
		// The program of a regular expression, the function whose properties these are, whole numbers as keys that are too far apart for Items.
		public object Data;

		// What one takes in memory, for the limit: about what .NET and IL2CPP give it.
		public const int Bytes = 72 + 16 * Inline;
		static readonly Value[] s_None = new Value[0];

		public JsObject(Shape shape) { Shape = shape; Slots = s_None; Items = s_None; }

		public JsObject(Shape shape, Value[] items, int length)
		{
			Shape = shape;
			Slots = s_None;
			Items = items;
			Length = length;
			Kind = ObjectKind.Array;
		}

		public int Room { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Slots.Length + Inline; } }

		// The value of the k-th name of the shape.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ref Value Slot(int k)
		{
#if JS_INLINE
			if (k >= Inline)
				return ref Slots[k - Inline];

			if (k < 2)
				return ref (k == 0 ? ref m_S0 : ref m_S1);

			return ref (k == 2 ? ref m_S2 : ref m_S3);
#else
			return ref Slots[k];
#endif
		}

		// Room for count values.
		public void Make(int count)
		{
			if (count > Inline)
				Slots = new Value[count - Inline];
		}
	}

	// A library function. this is Stack[at], count arguments follow it, and the result goes to Stack[to]; Stack can be another array after a call into a script, so
	// keep no reference into it across one. False: the error is in Runtime.Error (Runtime.Fail). Never a .NET exception.
	delegate bool Native(Runtime runtime, int at, int count, int to);

	// A function. Its properties are an object of their own, made when somebody asks: most closures never need it. Everything that takes "an object" goes
	// through Runtime.ObjectOf and back through Runtime.ValueOf, so no other code has to know.
	sealed class JsFunction
	{
		public FunctionCode Code;
		public Cell[] Cells;
		public Native Native;
		public string Name;
		public bool IsClass;
		public bool Constructs; // a library function that new may call: Runtime.NewTarget is the function after new then
		public JsObject Properties;
		// What new gives an object: made at the first one, and how many slots the last ones had.
		public Shape Instance;
		public int InstanceSlots;

		public const int Bytes = 88;
	}

	// For C# outside: what a script did not catch.
	sealed class JsError : Exception
	{
		public JsError(string message) : base(message) { }
	}
}
