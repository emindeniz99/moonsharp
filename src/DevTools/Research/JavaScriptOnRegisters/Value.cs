using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace JsOnRegisters
{
	// Hole: an element that an array does not have, and a let or const before its declaration has run. No script sees it.
	// Cell: a register that holds the variable of closures.
	enum Tag { Undefined, Null, Boolean, Number, String, Object, Array, Function, Cell, Hole }

	// LuaValue of the interpreter with other types: the same 24 bytes and the same care for write barriers.
	[StructLayout(LayoutKind.Explicit)]
	struct Value
	{
		[FieldOffset(0)] public object Object;
		[FieldOffset(8)] public double Number;
		[FieldOffset(16)] public Tag Type;

#if ENABLE_IL2CPP
		const bool BarrierIsFree = false;
#else
		const bool BarrierIsFree = true;
#endif

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Set(ref Value value)
		{
#if ENABLE_IL2CPP
			if (!ReferenceEquals(Object, value.Object))
				Object = value.Object;

			Number = value.Number;
			Type = value.Type;
#else
			this = value;
#endif
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetNumber(double number)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			Number = number;
			Type = Tag.Number;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetBoolean(bool value)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			Number = value ? 1 : 0;
			Type = Tag.Boolean;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetEmpty(Tag type)
		{
			if (BarrierIsFree || Object != null)
				Object = null;

			Number = 0;
			Type = type;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetObject(Tag type, object value)
		{
			if (BarrierIsFree || !ReferenceEquals(Object, value))
				Object = value;

			Number = 0;
			Type = type;
		}

		public static Value Undefined { get { return default(Value); } }
		public static Value Of(double n) { Value v = default(Value); v.Number = n; v.Type = Tag.Number; return v; }
		public static Value Of(bool b) { Value v = default(Value); v.Number = b ? 1 : 0; v.Type = Tag.Boolean; return v; }
		public static Value Of(string s) { Value v = default(Value); v.Object = s; v.Type = Tag.String; return v; }
		public static Value Of(JsFunction f) { Value v = default(Value); v.Object = f; v.Type = Tag.Function; return v; }
		public static Value Of(JsObject o) { Value v = default(Value); v.Object = o; v.Type = o.IsArray ? Tag.Array : Tag.Object; return v; }
		public static Value Null { get { Value v = default(Value); v.Type = Tag.Null; return v; } }

		public bool Truthy
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get
			{
				if (Type == Tag.Boolean)
					return Number != 0;

				return Type >= Tag.Object || TruthyPrimitive();
			}
		}

		bool TruthyPrimitive()
		{
			if (Type == Tag.Number)
				return Number != 0 && !double.IsNaN(Number);

			return Type == Tag.String && ((string)Object).Length > 0;
		}

		public static bool StrictEquals(ref Value a, ref Value b)
		{
			if (a.Type != b.Type)
				return false;

			switch (a.Type)
			{
				case Tag.Number:
				case Tag.Boolean:
					return a.Number == b.Number;
				case Tag.String:
					return (object)a.Object == (object)b.Object || string.Equals((string)a.Object, (string)b.Object);
				default:
					return ReferenceEquals(a.Object, b.Object);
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

		public void AddSlot(Shape next, ref Value value)
		{
			int k = Shape.Count;

			if (k == Slots.Length)
				Array.Resize(ref Slots, k < 4 ? 4 : 2 * k);

			Slots[k].Set(ref value);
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
				Items[Length].Type = Tag.Hole;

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
