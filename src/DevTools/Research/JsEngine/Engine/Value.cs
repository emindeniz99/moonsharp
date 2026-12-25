using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace JsEngine
{
	// Hole: an element that an array does not have, and a let or const before its declaration has run. No script sees it.
	// Cell: a register that holds the variable of closures. Rope: a text that nobody has read yet.
	// The order counts: a text or more from String on, something with properties from Object on.
	enum Tag { Number = 0, Undefined = 1, Null = 2, Hole = 3, Boolean = 4, BigInt = 5, Symbol = 7, String = 8, Rope = 9, Object = 16, Array = 17, Function = 18, Cell = 32, Literal = 33 }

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
		public bool IsObject { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Object); } }
		public bool HasProperties { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type >= Tag.Object; } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetPlain(Tag type, uint payload) { Number = payload; m_Type = type; }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetNumberOnly(double number) { Number = number; m_Type = Tag.Number; }

		bool Payload { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Number != 0; } }

		// true or false itself, not what counts as that in a condition.
		public bool IsJustTrue { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type == Tag.Boolean && Number != 0; } }
		public bool IsJustFalse { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Type == Tag.Boolean && Number == 0; } }

		public static bool SameBits(ref Value a, ref Value b) { return a.m_Type == b.m_Type && a.Number == b.Number; }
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
		public bool IsObject { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return Is(Tag.Object); } }
		public bool HasProperties { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits >= (Tags | (ulong)Tag.Object << 32); } }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetPlain(Tag type, uint payload) { m_Bits = Tags | (ulong)type << 32 | payload; }

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void SetNumberOnly(double number) { Number = number; }

		bool Payload { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return (m_Bits & 1) != 0; } }

		// true or false itself, not what counts as that in a condition.
		public bool IsJustTrue { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits == (Tags | (ulong)Tag.Boolean << 32 | 1); } }
		public bool IsJustFalse { [MethodImpl(MethodImplOptions.AggressiveInlining)] get { return m_Bits == (Tags | (ulong)Tag.Boolean << 32); } }

		public static bool SameBits(ref Value a, ref Value b) { return a.m_Bits == b.m_Bits; }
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
		public static Value Of(JsObject o) { return Of(o.Kind == ObjectKind.Array ? Tag.Array : o.Kind == ObjectKind.Function ? Tag.Function : Tag.Object, o); }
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
				case Tag.BigInt: return !((BigInt)Object).IsZero;
				case Tag.Rope:
				case Tag.Symbol: return true;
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
				return b.IsText && (ReferenceEquals(a.Object, b.Object) || Rope.LengthOf(a.Object) == Rope.LengthOf(b.Object) && Rope.TextOf(a.Object) == Rope.TextOf(b.Object));

			return SameBits(ref a, ref b) && (ReferenceEquals(a.Object, b.Object) || a.Is(Tag.BigInt) && BigInt.Same((BigInt)a.Object, (BigInt)b.Object));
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

		public const int Bytes = 56;
		readonly Runtime m_Runtime; // whose memory it takes when it becomes one text

		public Rope(Runtime runtime, object left, object right, int length)
		{
			m_Runtime = runtime;
			m_Left = left;
			m_Right = right;
			Length = length;
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Add(m_Left);
			meter.Add(m_Right);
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

				m_Runtime.Charge(24 + 2 * Length);
				var characters = new char[Length];
				int end = Length;
				Stack<object> open = null;
				object part = this;

				// From the end: the left side is the long one, and what is on the right is nearly always a text.
				while (true)
				{
					var rope = part as Rope;

					if (rope != null && rope.m_Right != null)
					{
						if (rope.m_Right is string)
						{
							var last = (string)rope.m_Right;
							end -= last.Length;
							last.CopyTo(0, characters, end, last.Length);
							part = rope.m_Left;
						}
						else
						{
							open = open ?? new Stack<object>();
							open.Push(rope.m_Left);
							part = rope.m_Right;
						}

						continue;
					}

					string s = rope != null ? (string)rope.m_Left : (string)part;
					end -= s.Length;
					s.CopyTo(0, characters, end, s.Length);

					if (open == null || open.Count == 0)
						break;

					part = open.Pop();
				}

				m_Left = new string(characters);
				m_Right = null;
				return (string)m_Left;
			}
		}
	}

}
