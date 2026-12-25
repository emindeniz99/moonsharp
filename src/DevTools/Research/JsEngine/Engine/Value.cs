using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace JsEngine
{
	// Hole: an element that an array does not have, and a let or const before its declaration has run. No script sees it.
	// Cell: a register that holds the variable of closures. Rope: a text that nobody has read yet.
	// The order counts: a text or more from String on, something with properties from Object on.
	enum Tag { Number = 0, Undefined = 1, Null = 2, Hole = 3, Boolean = 4, String = 8, Rope = 9, Object = 16, Array = 17, Function = 18, Cell = 32, Literal = 33 }

	// A value of a script: a number, or a tag and an object. Two layouts for the same members.
	//
	// 16 bytes: the tag is in the bits of the number, among the NaNs that no arithmetic makes (x64 gives 0xFFF8.., ARM64 0x7FF8..). A number from
	// outside whose bits are in that range has to become the plain NaN first.
	// 24 bytes (JS_VALUE24): the tag beside the number, as LuaValue of the interpreter for Lua has it.
	//
	// A store of a reference costs a write barrier in IL2CPP, also of null: so each store looks first.
	[StructLayout(LayoutKind.Explicit)]
	struct Value
	{
#if JS_VALUE24
		[FieldOffset(0)] public object Object;
		[FieldOffset(8)] public double Number;
		[FieldOffset(16)] Tag m_Type;

		public Tag Type { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type; } }
		public bool IsNumber { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type == Tag.Number; } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool Is(Tag type) { return m_Type == type; }

		// An object or an array.
		public bool HasItems { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return (m_Type & ~(Tag)1) == Tag.Object; } }
		public bool HasProperties { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type >= Tag.Object; } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetPlain(Tag type, uint payload) { Number = payload; m_Type = type; }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetNumberOnly(double number) { Number = number; m_Type = Tag.Number; }

		bool Payload { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Number != 0; } }

		static bool SameBits(ref Value a, ref Value b) { return a.m_Type == b.m_Type && a.Number == b.Number; }
#else
		[FieldOffset(0)] public double Number;
		[FieldOffset(0)] ulong m_Bits;
		[FieldOffset(8)] public object Object;

		const ulong Tags = 0xFFFC000000000000;

		public Tag Type { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits < Tags ? Tag.Number : (Tag)((m_Bits >> 32) & 0xFF); } }
		public bool IsNumber { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits < Tags; } }

		// Not for Number, and for Boolean only without its payload: see IsBoolean.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool Is(Tag type) { return m_Bits == (Tags | (ulong)type << 32); }

		public bool HasItems { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return (m_Bits & ~(1UL << 32)) == (Tags | (ulong)Tag.Object << 32); } }
		public bool HasProperties { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits >= (Tags | (ulong)Tag.Object << 32); } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetPlain(Tag type, uint payload) { m_Bits = Tags | (ulong)type << 32 | payload; }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetNumberOnly(double number) { Number = number; }

		bool Payload { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return (m_Bits & 1) != 0; } }

		static bool SameBits(ref Value a, ref Value b) { return a.m_Bits == b.m_Bits; }
#endif

#if ENABLE_IL2CPP
		const bool BarrierIsFree = false;
#else
		const bool BarrierIsFree = true;
#endif

		public bool IsHole { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Hole); } }
		public bool IsArray { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Array); } }
		public bool IsFunction { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Function); } }
		public bool IsUndefined { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Undefined); } }
		public bool IsString { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.String); } }
		public bool IsNullish { get { return Is(Tag.Undefined) || Is(Tag.Null); } }
		public bool IsText { get { return Is(Tag.String) || Is(Tag.Rope); } }
		public bool IsBoolean { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Type == Tag.Boolean; } }
		// Of a boolean.
		public bool IsTrue { get { return Payload; } }
		// A text or something with properties: + joins texts then.
		public bool IsTextOrMore { get { return Type >= Tag.String; } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Set(ref Value value)
		{
#if ENABLE_IL2CPP
			if (!ReferenceEquals(Object, value.Object))
				Object = value.Object;

			Number = value.Number;
#if JS_VALUE24
			m_Type = value.m_Type;
#endif
#else
			this = value;
#endif
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetNumber(double number)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			SetNumberOnly(number);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetBoolean(bool value)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			SetPlain(Tag.Boolean, value ? 1u : 0u);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetEmpty(Tag type)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			SetPlain(type, 0);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetObject(Tag type, object value)
		{
			if (BarrierIsFree || !ReferenceEquals(Object, value))
				Object = value;

			SetPlain(type, 0);
		}

		public static Value Of(double n) { Value v = default(Value); v.SetNumberOnly(n); return v; }
		public static Value Of(bool b) { Value v = default(Value); v.SetPlain(Tag.Boolean, b ? 1u : 0u); return v; }
		public static Value Of(string s) { return Of(Tag.String, s); }
		public static Value Of(JsFunction f) { return Of(Tag.Function, f); }
		public static Value Of(JsObject o) { return Of(o.IsArray ? Tag.Array : Tag.Object, o); }
		public static Value Of(Tag type, object o) { Value v = default(Value); v.Object = o; v.SetPlain(type, 0); return v; }
		public static Value Undefined { get { Value v = default(Value); v.SetPlain(Tag.Undefined, 0); return v; } }
		public static Value Null { get { Value v = default(Value); v.SetPlain(Tag.Null, 0); return v; } }

		public bool Truthy
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get { return HasProperties || TruthyPrimitive(); }
		}

		bool TruthyPrimitive()
		{
			switch (Type)
			{
				case Tag.Number: return Number != 0 && !double.IsNaN(Number);
				case Tag.Boolean: return Payload;
				case Tag.String: return ((string)Object).Length > 0;
				case Tag.Rope: return true;
				default: return false;
			}
		}

		public static bool StrictEquals(ref Value a, ref Value b)
		{
			if (a.IsNumber)
				return b.IsNumber && a.Number == b.Number;

			if (a.IsString && b.IsString)
				return ReferenceEquals(a.Object, b.Object) || string.Equals((string)a.Object, (string)b.Object);

			if (a.IsText)
				return b.IsText && (ReferenceEquals(a.Object, b.Object) || Rope.TextOf(a.Object) == Rope.TextOf(b.Object));

			return SameBits(ref a, ref b) && ReferenceEquals(a.Object, b.Object);
		}

		// For a table of constants: 0 and -0 are two, NaN is one.
		public static bool Same(ref Value a, ref Value b)
		{
			return a.Type == b.Type && ReferenceEquals(a.Object, b.Object) && BitConverter.DoubleToInt64Bits(a.Number) == BitConverter.DoubleToInt64Bits(b.Number);
		}
	}

	// What + makes of longer texts: the two parts, joined when somebody reads the text. s = s + x in a loop copies each character a few times and not once
	// for every round.
	sealed class Rope
	{
		public const int Least = 256;

		object m_Left, m_Right; // each a string or a Rope; m_Right is null once this is one text
		public readonly int Length;

		public Rope(object left, object right, int length)
		{
			m_Left = left;
			m_Right = right;
			Length = length;
		}

		public static int LengthOf(object text)
		{
			var s = text as string;
			return s != null ? s.Length : ((Rope)text).Length;
		}

		public static string TextOf(object text)
		{
			return text as string ?? ((Rope)text).Text;
		}

		public string Text
		{
			get
			{
				if (m_Right == null)
					return (string)m_Left;

				var characters = new char[Length];
				int end = Length;
				var open = new Stack<object>();
				open.Push(this);

				// From the end: the left side is the long one, and stays a small stack that way.
				while (open.Count > 0)
				{
					object part = open.Pop();
					var rope = part as Rope;

					if (rope != null && rope.m_Right != null)
					{
						open.Push(rope.m_Left);
						open.Push(rope.m_Right);
						continue;
					}

					string s = rope != null ? (string)rope.m_Left : (string)part;
					end -= s.Length;
					s.CopyTo(0, characters, end, s.Length);
				}

				m_Left = new string(characters);
				m_Right = null;
				return (string)m_Left;
			}
		}
	}

	sealed class Cell
	{
		public Value Value;
	}

	// What the objects with the same prototype and the same names, added in the same order, share. Slot k of the object has the
	// value of the k-th name, so the order of the names is the order that Object.keys gives.
	sealed class Shape
	{
		public readonly JsObject Proto;
		public readonly int Count;
		readonly Shape m_Parent;
		readonly string m_Key;
		string[] m_Keys;
		Dictionary<string, int> m_Index;
		Shape m_Next;
		Dictionary<string, Shape> m_More;

		public Shape(JsObject proto) { Proto = proto; }

		Shape(Shape parent, string key)
		{
			Proto = parent.Proto;
			Count = parent.Count + 1;
			m_Parent = parent;
			m_Key = key;
		}

		public Shape With(string key)
		{
			if (m_Next != null && m_Next.m_Key == key)
				return m_Next;

			Shape next;

			if (m_More != null && m_More.TryGetValue(key, out next))
				return next;

			next = new Shape(this, key);

			if (m_Next == null)
				m_Next = next;
			else
				(m_More ?? (m_More = new Dictionary<string, Shape>()))[key] = next;

			return next;
		}

		public string[] Keys
		{
			get
			{
				if (m_Keys == null)
				{
					var keys = new string[Count];
					Shape s = this;

					for (int k = Count - 1; k >= 0; k--, s = s.m_Parent)
						keys[k] = s.m_Key;

					m_Keys = keys;
				}

				return m_Keys;
			}
		}

		public int Find(string key)
		{
			string[] keys = m_Keys ?? Keys;

			if (keys.Length > 8)
			{
				int at;
				return (m_Index ?? MakeIndex()).TryGetValue(key, out at) ? at : -1;
			}

			for (int k = 0; k < keys.Length; k++)
				if ((object)keys[k] == (object)key)
					return k;

			for (int k = 0; k < keys.Length; k++)
				if (keys[k].Length == key.Length && string.Equals(keys[k], key))
					return k;

			return -1;
		}

		Dictionary<string, int> MakeIndex()
		{
			var index = new Dictionary<string, int>(Count);

			for (int k = 0; k < Count; k++)
				index[m_Keys[k]] = k;

			return m_Index = index;
		}
	}

	// One sealed class for objects and arrays: a cast to it is one comparison.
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
		public bool IsArray;
		// Another object has it as its prototype: a new name in it can change what lookups find (Runtime.Epoch).
		public bool IsProto;
		public object Data; // the program of a regular expression; whole numbers as keys that are too far apart for Items

		static readonly Value[] s_None = new Value[0];

		public JsObject(Shape shape) { Shape = shape; Slots = s_None; Items = s_None; }

		public JsObject(Shape shape, Value[] items, int length)
		{
			Shape = shape;
			Slots = s_None;
			Items = items;
			Length = length;
			IsArray = true;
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

		public void AddSlot(Shape next, ref Value value)
		{
			int k = Shape.Count;

			if (k == Room)
				Array.Resize(ref Slots, Slots.Length < 4 ? 4 : 2 * Slots.Length);

			Slot(k).Set(ref value);
			Shape = next;
		}

		// False for a key that is too far away: a dictionary has it then.
		public bool SetItem(int at, ref Value value)
		{
			if (at >= Items.Length)
			{
				if (at > 1024 && at > 4 * Length)
					return false;

				Array.Resize(ref Items, Math.Max(at + 1, Items.Length < 4 ? 4 : 2 * Items.Length));
			}

			for (; Length < at; Length++)
				Items[Length].SetEmpty(Tag.Hole);

			Items[at].Set(ref value);

			if (at == Length)
				Length++;

			return true;
		}
	}

	delegate Value Native(Runtime runtime, int at, int count);

	sealed class JsFunction
	{
		public FunctionCode Code;
		public Cell[] Cells;
		public Native Native;
		public string Name;
		public bool IsClass;
		// Its own properties, prototype among them; made when somebody asks.
		public JsObject Properties;
		// What new gives an object: made at the first one, and how many slots the last ones had.
		public Shape Instance;
		public int InstanceSlots;
	}

	class JsError : Exception
	{
		public JsError(string message) : base(message) { }
	}
}
