using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	// Groups of the library that a host adds when its scripts need them. Without the call the linker takes the group out of the program.
	static partial class Library
	{
		public static class Buffers
		{
			// ArrayBuffer, the typed arrays and DataView; with BigInts, in whichever order, also what has elements of 64 bits.
			public static void Install(Runtime runtime) { runtime.InstallBuffers(); }
		}
	}

	// The three functions of a kind of number are in Numbers.
	enum ElementType : byte { Int8, Uint8, Uint8Clamped, Int16, Uint16, Int32, Uint32, Float16, Float32, Float64, BigInt64, BigUint64 }

	// Numbers in bytes. Each access goes through a span or an index that .NET and IL2CPP check: whatever a caller got wrong, nothing outside is read.
	static class Numbers
	{
		public static int ShiftOf(ElementType type) { return type <= ElementType.Uint8Clamped ? 0 : type <= ElementType.Uint16 || type == ElementType.Float16 ? 1 : type >= ElementType.Float64 ? 3 : 2; }

		public static double Get(byte[] bytes, int at, ElementType type, bool little)
		{
			switch (type)
			{
				case ElementType.Int8: return (sbyte)bytes[at];
				case ElementType.Uint8:
				case ElementType.Uint8Clamped: return bytes[at];
				case ElementType.Int16: return (short)Get16(bytes, at, little);
				case ElementType.Uint16: return Get16(bytes, at, little);
				case ElementType.Int32: return Get32(bytes, at, little);
				case ElementType.Uint32: return (uint)Get32(bytes, at, little);
				case ElementType.Float16: return FromHalf(Get16(bytes, at, little));
				case ElementType.Float32: return Plain(BitConverter.Int32BitsToSingle(Get32(bytes, at, little)));
				default: return Plain(BitConverter.Int64BitsToDouble(Get64(bytes, at, little)));
			}
		}

		// The tag of a Value is in the bits of a NaN, and a script can write any bits here: so every NaN that comes out is the plain one.
		static double Plain(double d) { return double.IsNaN(d) ? double.NaN : d; }

		static ushort Get16(byte[] bytes, int at, bool little)
		{
			var span = new ReadOnlySpan<byte>(bytes, at, 2);
			return little ? BinaryPrimitives.ReadUInt16LittleEndian(span) : BinaryPrimitives.ReadUInt16BigEndian(span);
		}

		static int Get32(byte[] bytes, int at, bool little)
		{
			var span = new ReadOnlySpan<byte>(bytes, at, 4);
			return little ? BinaryPrimitives.ReadInt32LittleEndian(span) : BinaryPrimitives.ReadInt32BigEndian(span);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static long Get64(byte[] bytes, int at, bool little)
		{
			var span = new ReadOnlySpan<byte>(bytes, at, 8);
			return little ? BinaryPrimitives.ReadInt64LittleEndian(span) : BinaryPrimitives.ReadInt64BigEndian(span);
		}

		public static void Set(byte[] bytes, int at, ElementType type, bool little, double d)
		{
			switch (type)
			{
				case ElementType.Int8:
				case ElementType.Uint8: bytes[at] = unchecked((byte)Runtime.WholeOf(d)); break;
				case ElementType.Uint8Clamped: bytes[at] = d > 0 ? d >= 255 ? (byte)255 : (byte)Math.Round(d) : (byte)0; break; // to the even one of two, and NaN is 0
				case ElementType.Int16:
				case ElementType.Uint16: Set16(bytes, at, little, unchecked((ushort)Runtime.WholeOf(d))); break;
				case ElementType.Int32:
				case ElementType.Uint32: Set32(bytes, at, little, Runtime.WholeOf(d)); break;
				case ElementType.Float16: Set16(bytes, at, little, ToHalf(d)); break;
				case ElementType.Float32: Set32(bytes, at, little, BitConverter.SingleToInt32Bits((float)d)); break;
				default: Set64(bytes, at, little, BitConverter.DoubleToInt64Bits(d)); break;
			}
		}

		static void Set16(byte[] bytes, int at, bool little, ushort n)
		{
			var span = new Span<byte>(bytes, at, 2);

			if (little)
				BinaryPrimitives.WriteUInt16LittleEndian(span, n);
			else
				BinaryPrimitives.WriteUInt16BigEndian(span, n);
		}

		static void Set32(byte[] bytes, int at, bool little, int n)
		{
			var span = new Span<byte>(bytes, at, 4);

			if (little)
				BinaryPrimitives.WriteInt32LittleEndian(span, n);
			else
				BinaryPrimitives.WriteInt32BigEndian(span, n);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static void Set64(byte[] bytes, int at, bool little, long n)
		{
			var span = new Span<byte>(bytes, at, 8);

			if (little)
				BinaryPrimitives.WriteInt64LittleEndian(span, n);
			else
				BinaryPrimitives.WriteInt64BigEndian(span, n);
		}

		static double PowerOf2(int n) { return BitConverter.Int64BitsToDouble((long)(n + 1023) << 52); }

		// Halves: a bit for the sign, five for the exponent, ten more digits.
		public static double FromHalf(int half)
		{
			int exponent = half >> 10 & 31, digits = half & 1023;
			double d = exponent == 0 ? digits * PowerOf2(-24) : exponent < 31 ? (1024 + digits) * PowerOf2(exponent - 25) : digits == 0 ? double.PositiveInfinity : double.NaN;
			return half >> 15 != 0 && !double.IsNaN(d) ? -d : d;
		}

		public static ushort ToHalf(double d)
		{
			int sign = BitConverter.DoubleToInt64Bits(d) < 0 ? 0x8000 : 0;
			double size = Math.Abs(d);

			if (double.IsNaN(d))
				return 0x7E00;

			if (size >= 65520)
				return (ushort)(sign | 0x7C00);

			if (size < PowerOf2(-14))
				return (ushort)(sign | (int)Math.Round(size * PowerOf2(24)));

			// Rounding can carry into the exponent, which is what it should do.
			int exponent = (int)(BitConverter.DoubleToInt64Bits(size) >> 52) - 1023;
			return (ushort)(sign | ((exponent + 14 << 10) + (int)Math.Round(size * PowerOf2(10 - exponent))));
		}
	}

	// What an ArrayBuffer and the views on it share.
	sealed class ByteBuffer : IHeld
	{
		public byte[] Bytes; // exactly as long as the buffer
		public int Most = -1; // of one that can be resized
		public bool IsDetached;
		public PlainObject Object; // the ArrayBuffer, made when somebody asks a typed array for it

		public const int Size = 64 + 24;

		public void Visit(MemoryMeter meter)
		{
			meter.Count(Size + (long)Bytes.Length);
			meter.Add(Object);
		}
	}

	sealed class TypedView : ElementView
	{
		public readonly ElementType Type;
		public readonly ByteBuffer Buffer;
		public readonly int Offset, Shift;
		public readonly int Count; // -1: as many as the buffer has room for

		public const int Size = 48;

		public TypedView(Runtime runtime, ElementType type, ByteBuffer buffer, int offset, int count) : base(type >= ElementType.BigInt64 ? runtime.BigInts : null)
		{
			Type = type;
			Shift = Numbers.ShiftOf(type);
			Buffer = buffer;
			Offset = offset;
			Count = count;
		}

		// An own length that no longer fits is no length at all.
		public override int Length
		{
			get
			{
				int there = Buffer.Bytes.Length - Offset >> Shift;
				return Count < 0 ? Math.Max(there, 0) : Count <= there ? Count : 0;
			}
		}

		public override bool IsOut { get { return Buffer.IsDetached || (Count < 0 ? Offset > Buffer.Bytes.Length : Count > Buffer.Bytes.Length - Offset >> Shift); } }
		public override double Get(int at) { return Numbers.Get(Buffer.Bytes, Offset + (at << Shift), Type, true); }
		public override BigInt GetBig(int at) { return Big.FromBits(GetBits(at), Type == ElementType.BigInt64); }
		public void Set(int at, double value) { Numbers.Set(Buffer.Bytes, Offset + (at << Shift), Type, true, value); }

		public override bool Write(Runtime runtime, int at, ref Value value)
		{
			if (Big != null)
			{
				long bits;

				if (!ToBits(runtime, ref value, out bits))
					return false;

				if ((uint)at < (uint)Length)
					SetBits(at, bits);

				return true;
			}

			double d;

			if (!runtime.ToNumber(ref value, out d))
				return false;

			if ((uint)at < (uint)Length)
				Set(at, d);

			return true;
		}

		// An element as 64 bits, whatever the kind: those of a double, or the big integer itself.
		public long GetBits(int at) { return Big == null ? BitConverter.DoubleToInt64Bits(Get(at)) : Numbers.Get64(Buffer.Bytes, Offset + (at << 3), true); }

		public void SetBits(int at, long bits)
		{
			if (Big == null)
				Set(at, BitConverter.Int64BitsToDouble(bits));
			else
				Numbers.Set64(Buffer.Bytes, Offset + (at << 3), true, bits);
		}

		public bool ToBits(Runtime runtime, ref Value value, out long bits)
		{
			BigInt n = null;
			double d = 0;
			bool isThere = Big == null ? runtime.ToNumber(ref value, out d) : Big.ToBigInt(value, out n);
			bits = !isThere ? 0 : n == null ? BitConverter.DoubleToInt64Bits(d) : n.Bits;
			return isThere;
		}

		public Value Of(long bits) { return Big == null ? Value.Of(BitConverter.Int64BitsToDouble(bits)) : Value.Of(Tag.BigInt, Big.FromBits(bits, Type == ElementType.BigInt64)); }

		public override void Visit(MemoryMeter meter)
		{
			meter.Count(Size);
			meter.Add(Buffer);
		}
	}

	sealed class DataView : IHeld
	{
		public ByteBuffer Buffer;
		public int Offset, Count; // Count as above, in bytes

		public bool IsOut { get { return Buffer.IsDetached || Offset > Buffer.Bytes.Length || Count > Buffer.Bytes.Length - Offset; } }
		public int Length { get { return Count < 0 ? Buffer.Bytes.Length - Offset : Count; } }

		public void Visit(MemoryMeter meter)
		{
			meter.Count(TypedView.Size);
			meter.Add(Buffer);
		}
	}

	sealed partial class Runtime
	{
		BufferLibrary m_Buffers;

		internal void InstallBuffers()
		{
			if (m_Buffers != null)
				return;

			m_Buffers = new BufferLibrary(this);

			if (BigInts != null)
				m_Buffers.AddBig(this);
			else
				WhenBigInts = () => m_Buffers.AddBig(this);
		}

		internal static int WholeOf(double d) { return ToInt32(d); }

		// A nested class, so that nothing of it is in a Runtime without buffers.
		sealed class BufferLibrary
		{
			const int Longest = 0x7FFFFFC7; // bytes in an array of .NET
			const double MaxSafe = 9007199254740991;
			static readonly string[] s_Names = { "Int8Array", "Uint8Array", "Uint8ClampedArray", "Int16Array", "Uint16Array", "Int32Array", "Uint32Array", "Float16Array", "Float32Array", "Float64Array", "BigInt64Array", "BigUint64Array" };

			readonly JsObject m_BufferProto, m_ViewProto, m_DataProto;
			readonly Shape m_BufferShape, m_DataShape;
			readonly Shape[] m_Shapes = new Shape[s_Names.Length];
			readonly JsFunction[] m_Classes = new JsFunction[s_Names.Length];
			readonly JsFunction m_BufferClass, m_ViewClass;

			public BufferLibrary(Runtime r)
			{
				m_BufferProto = r.NewProto();
				m_BufferShape = r.NewRoot(m_BufferProto);
				m_BufferClass = r.Constructor("ArrayBuffer", 1, m_BufferProto, NewBuffer);
				SetupBuffer(r);

				// The class above all typed arrays, which has no name of its own among the globals.
				m_ViewProto = r.NewProto();
				m_ViewClass = new JsFunction { Name = "TypedArray", Constructs = true, Native = (x, at, n, to) => x.FailType("Abstract class TypedArray not directly constructable") };
				r.Define(r.PropertiesOf(m_ViewClass), r.NamePrototype, Flags.None, Value.Of(m_ViewProto));
				r.Define(m_ViewProto, r.NameConstructor, Flags.Writable | Flags.Configurable, Value.Of(m_ViewClass));
				SetupViews(r);

				m_DataProto = r.NewProto();
				m_DataShape = r.NewRoot(m_DataProto);
				r.Constructor("DataView", 1, m_DataProto, NewData);
				SetupData(r);

				for (var type = ElementType.Int8; type <= ElementType.Float64; type++)
					AddType(r, type);
			}

			public void AddBig(Runtime r)
			{
				AddType(r, ElementType.BigInt64);
				AddType(r, ElementType.BigUint64);
			}

			// The class, and the two methods of DataView.
			void AddType(Runtime r, ElementType type)
			{
				string name = s_Names[(int)type];
				var proto = new PlainObject(r.NewRoot(m_ViewProto)) { IsProto = true };
				m_Shapes[(int)type] = r.NewRoot(proto);
				JsFunction f = m_Classes[(int)type] = r.Constructor(name, 3, proto, (x, at, n, to) => NewView(x, type, at, n, to));
				r.SetPrototype(r.PropertiesOf(f), m_ViewClass);
				Value size = Value.Of((double)(1 << Numbers.ShiftOf(type)));
				r.Define(f, r.NameOf("BYTES_PER_ELEMENT", true), Flags.None, size);
				r.Define(proto, r.NameOf("BYTES_PER_ELEMENT", true), Flags.None, size);

				if (type == ElementType.Uint8Clamped)
					return;

				name = name.Substring(0, name.Length - 5);
				r.Method(m_DataProto, "get" + name, 1, (x, at, n, to) => Access(x, at, n, to, type, false));
				r.Method(m_DataProto, "set" + name, 2, (x, at, n, to) => Access(x, at, n, to, type, true));
			}

			// ---- arguments ----

			static double Whole(double d) { return double.IsNaN(d) ? 0 : Math.Truncate(d) + 0.0; }

			// A number of bytes or elements, or where one starts.
			static bool Index(Runtime r, Value v, string what, out double index)
			{
				index = 0;

				if (!v.IsUndefined && !r.ToNumber(ref v, out index))
					return false;

				index = Whole(index);
				return index >= 0 && index <= MaxSafe || r.Fail("RangeError", "Invalid " + what);
			}

			// A place from the start or, below 0, from the end; between 0 and length.
			static bool Place(Runtime r, int at, int count, int k, int missing, int length, out int place)
			{
				Value v = r.Argument(at, count, k);
				double d;
				place = missing;

				if (v.IsUndefined)
					return true;

				if (!r.ToNumber(ref v, out d))
					return false;

				d = Whole(d);
				place = (int)Math.Max(0, Math.Min(length, d < 0 ? d + length : d));
				return true;
			}

			static T DataOf<T>(Value v) where T : class { return v.IsObject ? ((PlainObject)v.Object).Data as T : null; }

			static bool This(Runtime r, int at, out TypedView view)
			{
				view = DataOf<TypedView>(r.Stack[at]);
				return view != null ? IsThere(r, view) : r.FailType("this is not a typed array.");
			}

			// Numbers and big integers do not go into each other's arrays.
			static bool IsAlike(Runtime r, ElementType a, ElementType b)
			{
				return a >= ElementType.BigInt64 == b >= ElementType.BigInt64 || r.FailType("Cannot mix BigInt and other types, use explicit conversions");
			}

			static bool IsThere(Runtime r, TypedView view) { return !view.IsOut || r.FailType("Cannot perform the operation on a detached or too short ArrayBuffer"); }

			// ---- making ----

			// Memory for the limits first: the size is the script's.
			static bool Allocate(Runtime r, double length, out ByteBuffer buffer)
			{
				buffer = null;

				if (length > Longest)
					return r.Fail("RangeError", "Array buffer allocation failed");

				if (!r.Room(ByteBuffer.Size + (long)length) || !r.Work((int)length >> 7))
					return false;

				buffer = new ByteBuffer { Bytes = new byte[(int)length] };
				return true;
			}

			Value ObjectOf(Runtime r, ByteBuffer buffer)
			{
				if (buffer.Object == null)
				{
					r.Charge(PlainObject.Bytes);
					buffer.Object = new PlainObject(m_BufferShape) { Data = buffer };
				}

				return Value.Of(buffer.Object);
			}

			Value Wrap(Runtime r, TypedView view)
			{
				r.Charge(PlainObject.Bytes + TypedView.Size);
				return Value.Of(new PlainObject(m_Shapes[(int)view.Type], ObjectKind.View) { Data = view });
			}

			bool Make(Runtime r, ElementType type, double length, out TypedView view)
			{
				ByteBuffer buffer;
				view = null;

				if (!Allocate(r, length * (1 << Numbers.ShiftOf(type)), out buffer))
					return false;

				view = new TypedView(r, type, buffer, 0, (int)length);
				return true;
			}

			// ---- ArrayBuffer ----

			bool NewBuffer(Runtime r, int at, int count, int to)
			{
				double length, most = -1;
				ByteBuffer buffer;
				JsFunction target = r.NewTarget;

				if (r.NewTarget == null)
					return r.FailType("Constructor ArrayBuffer requires 'new'");

				if (!Index(r, r.Argument(at, count, 0), "array buffer length", out length))
					return false;

				Value options = r.Argument(at, count, 1);

				if (options.HasProperties)
				{
					int own;

					if (!r.Reserve(1, out own) || !r.Get(ref options, r.NameOf("maxByteLength", true), own) || !r.Stack[own].IsUndefined && !Index(r, r.Stack[own], "array buffer max length", out most))
						return false;

					if (most >= 0 && length > most)
						return r.Fail("RangeError", "Invalid array buffer max length");
				}

				if (!r.ReadPrototype(m_BufferProto, target))
					return false;

				if (most > Longest)
					return r.Fail("RangeError", "Invalid array buffer max length");

				if (!Allocate(r, length, out buffer))
					return false;

				buffer.Most = (int)most;
				return r.Return(to, ObjectOf(r, buffer));
			}

			static bool ThisBuffer(Runtime r, int at, out ByteBuffer buffer)
			{
				buffer = DataOf<ByteBuffer>(r.Stack[at]);
				return buffer != null || r.FailType("this is not an ArrayBuffer");
			}

			static bool IsAttached(Runtime r, ByteBuffer buffer) { return !buffer.IsDetached || r.FailType("Cannot perform the operation on a detached ArrayBuffer"); }

			void SetupBuffer(Runtime runtime)
			{
				Species(runtime, m_BufferClass);
				runtime.Method(runtime.PropertiesOf(m_BufferClass), "isView", 1, (r, at, n, to) =>
				{
					Value v = r.Argument(at, n, 0);
					return r.Return(to, Value.Of(DataOf<TypedView>(v) != null || DataOf<DataView>(v) != null));
				});
				BufferGetter(runtime, "byteLength", b => Value.Of((double)b.Bytes.Length));
				BufferGetter(runtime, "maxByteLength", b => Value.Of((double)(b.Most < 0 || b.IsDetached ? b.Bytes.Length : b.Most)));
				BufferGetter(runtime, "resizable", b => Value.Of(b.Most >= 0));
				BufferGetter(runtime, "detached", b => Value.Of(b.IsDetached));
				runtime.Method(m_BufferProto, "resize", 1, (r, at, n, to) =>
				{
					ByteBuffer buffer;
					double length;

					if (!ThisBuffer(r, at, out buffer))
						return false;

					if (buffer.Most < 0)
						return r.FailType("ArrayBuffer.prototype.resize called on a buffer of fixed length");

					if (!Index(r, r.Argument(at, n, 0), "array buffer length", out length) || !IsAttached(r, buffer))
						return false;

					if (length > buffer.Most)
						return r.Fail("RangeError", "ArrayBuffer.prototype.resize: Invalid length parameter");

					if (!r.Room(24 + (long)length) || !r.Work((int)length >> 7))
						return false;

					Array.Resize(ref buffer.Bytes, (int)length);
					return r.Return(to, Value.Undefined);
				});
				runtime.Method(m_BufferProto, "slice", 2, SliceBuffer);
				runtime.Method(m_BufferProto, "transfer", 0, (r, at, n, to) => Transfer(r, at, n, to, true));
				runtime.Method(m_BufferProto, "transferToFixedLength", 0, (r, at, n, to) => Transfer(r, at, n, to, false));
				runtime.Define(m_BufferProto, runtime.SymbolToStringTag, Flags.Configurable, Value.Of("ArrayBuffer"));
			}

			static void Species(Runtime runtime, JsFunction f) { runtime.Getter(runtime.PropertiesOf(f), runtime.SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at])); }

			void BufferGetter(Runtime runtime, string name, Func<ByteBuffer, Value> get)
			{
				runtime.Getter(m_BufferProto, name, (r, at, n, to) =>
				{
					ByteBuffer buffer;
					return ThisBuffer(r, at, out buffer) && r.Return(to, get(buffer));
				});
			}

			bool SliceBuffer(Runtime r, int at, int count, int to)
			{
				ByteBuffer buffer, made;
				int from, end, own;
				Value c;

				if (!ThisBuffer(r, at, out buffer) || !IsAttached(r, buffer) || !Place(r, at, count, 0, 0, buffer.Bytes.Length, out from)
					|| !Place(r, at, count, 1, buffer.Bytes.Length, buffer.Bytes.Length, out end) || !r.SpeciesOf(r.Stack[at], m_BufferClass, out c) || !r.Reserve(2, out own))
					return false;

				int length = Math.Max(0, end - from);
				r.Stack[own + 1].SetNumber(length);

				if (!r.Construct((JsFunction)c.Object, own, 1, own))
					return false;

				made = DataOf<ByteBuffer>(r.Stack[own]);

				if (made == null || made == buffer || made.IsDetached || made.Bytes.Length < length)
					return r.FailType("the species of an ArrayBuffer gave none that is long enough");

				if (!IsAttached(r, buffer))
					return false;

				// The constructor can have made this one shorter.
				length = Math.Min(length, buffer.Bytes.Length - from);

				if (length > 0)
					Buffer.BlockCopy(buffer.Bytes, from, made.Bytes, 0, length);

				return r.Return(to, r.Stack[own]);
			}

			bool Transfer(Runtime r, int at, int count, int to, bool keepsMost)
			{
				ByteBuffer buffer, made;
				double length;

				if (!ThisBuffer(r, at, out buffer))
					return false;

				length = buffer.Bytes.Length;

				if (!r.Argument(at, count, 0).IsUndefined && !Index(r, r.Argument(at, count, 0), "array buffer length", out length) || !IsAttached(r, buffer))
					return false;

				if (keepsMost && buffer.Most >= 0 && length > buffer.Most)
					return r.Fail("RangeError", "Invalid array buffer length");

				if (length == buffer.Bytes.Length)
				{
					r.Charge(ByteBuffer.Size);
					made = new ByteBuffer { Bytes = buffer.Bytes };
				}
				else
				{
					if (!Allocate(r, length, out made))
						return false;

					Buffer.BlockCopy(buffer.Bytes, 0, made.Bytes, 0, Math.Min(made.Bytes.Length, buffer.Bytes.Length));
				}

				made.Most = keepsMost ? buffer.Most : -1;
				Detach(buffer);
				return r.Return(to, ObjectOf(r, made));
			}

			static void Detach(ByteBuffer buffer)
			{
				buffer.Bytes = new byte[0];
				buffer.IsDetached = true;
			}

			// ---- new Int8Array(..) and the others ----

			bool NewView(Runtime r, ElementType type, int at, int count, int to)
			{
				Value v = r.Argument(at, count, 0);
				TypedView view;
				double length;

				if (r.NewTarget == null)
					return r.FailType("Constructor " + s_Names[(int)type] + " requires 'new'");

				JsObject proto = m_Shapes[(int)type].Proto;
				JsFunction target = r.NewTarget;

				if (!v.HasProperties)
					return Index(r, v, "typed array length: " + r.TextOf(v), out length) && r.ReadPrototype(proto, target) && Make(r, type, length, out view) && r.Return(to, Wrap(r, view));

				if (!r.ReadPrototype(proto))
					return false;

				var buffer = DataOf<ByteBuffer>(v);

				if (buffer != null)
					return OverBuffer(r, type, buffer, r.Argument(at, count, 1), r.Argument(at, count, 2), out view) && r.Return(to, Wrap(r, view));

				var from = DataOf<TypedView>(v);

				if (from != null)
					return IsThere(r, from) && IsAlike(r, from.Type, type) && Make(r, type, from.Length, out view) && CopyView(r, from, 0, view, 0, from.Length) && r.Return(to, Wrap(r, view));

				int own;

				if (!r.Reserve(3, out own))
					return false;

				r.Stack[own] = v;
				return ListOf(r, own, out length) && Make(r, type, length, out view) && r.Return(own + 2, Wrap(r, view)) && FillFrom(r, own, view, 0, length)
					&& r.Return(to, r.Stack[own + 2]);
			}

			bool OverBuffer(Runtime r, ElementType type, ByteBuffer buffer, Value offset, Value length, out TypedView view)
			{
				double from, count = -1;
				int shift = Numbers.ShiftOf(type), size = 1 << shift;
				view = null;

				if (!Index(r, offset, "offset", out from))
					return false;

				if (from % size != 0)
					return r.Fail("RangeError", "start offset of " + s_Names[(int)type] + " should be a multiple of " + size);

				if (!length.IsUndefined && !Index(r, length, "typed array length", out count) || !IsAttached(r, buffer))
					return false;

				int there = buffer.Bytes.Length;

				if (count < 0 && buffer.Most < 0)
				{
					if (there % size != 0)
						return r.Fail("RangeError", "byte length of " + s_Names[(int)type] + " should be a multiple of " + size);

					count = (there - from) / size;

					if (count < 0)
						return r.Fail("RangeError", "Start offset " + from + " is outside the bounds of the buffer");
				}

				if (from > there || count >= 0 && from + count * size > there)
					return r.Fail("RangeError", count >= 0 && from <= there ? "Invalid typed array length: " + count : "Start offset " + from + " is outside the bounds of the buffer");

				view = new TypedView(r, type, buffer, (int)from, (int)count);
				return true;
			}

			// Stack[own] becomes something with a length: a list if it can be iterated, else what it was. Stack[own + 1] is used.
			static bool ListOf(Runtime r, int own, out double length)
			{
				Value v = r.Stack[own];
				length = 0;

				if (v.IsNullish)
					return r.FailType(r.TextOf(v) + " is not iterable");

				if (!r.Get(ref v, r.SymbolIterator, own + 1))
					return false;

				if (!r.Stack[own + 1].IsNullish)
				{
					if (!r.ToList(own))
						return false;

					var list = (JsArray)r.Stack[own].Object;
					length = list.Length;
					bool isPlain = true;

					for (int k = 0; k < list.Length && isPlain; k++)
						isPlain = list.Items[k].IsNumber || list.Items[k].Is(Tag.BigInt);

					if (isPlain)
						return r.Work(list.Length >> 3);

					// It can be the array of the script itself, and converting an element can change the others.
					if (!r.Room(JsArray.Bytes + 16L * list.Length) || !r.Work(list.Length >> 2))
						return false;

					var items = new Value[list.Length];
					Array.Copy(list.Items, items, items.Length);
					return r.Return(own, Value.Of(r.MakeArray(items, items.Length)));
				}

				return LengthOf(r, own, out length);
			}

			static bool LengthOf(Runtime r, int own, out double length)
			{
				Value v = r.Stack[own];
				length = 0;

				if (!r.Get(ref v, r.NameLength, own + 1) || !r.ToNumber(ref r.Stack[own + 1], out length))
					return false;

				length = Math.Max(0, Math.Min(MaxSafe, Whole(length)));
				return true;
			}

			// The elements of Stack[own] into a view. Reading and converting one can run a script. Stack[own + 1] is used.
			static bool FillFrom(Runtime r, int own, TypedView view, int offset, double length)
			{
				var list = r.Stack[own].IsArray ? (JsArray)r.Stack[own].Object : null;

				for (double k = 0; k < length; k++)
				{
					int place = offset + (int)k; // it was in the view when this began

					// The common case: a list of numbers.
					if (list != null && k < list.Length && list.Items[(int)k].IsNumber && view.Big == null)
					{
						if ((uint)place < (uint)view.Length)
							view.Set(place, list.Items[(int)k].Number);
					}
					else
					{
						Value from = r.Stack[own], key = Value.Of(k);

						if (!r.ReadElement(ref from, ref key, own + 1) || !view.Write(r, place, ref r.Stack[own + 1]))
							return false;
					}

					if (!r.Work(1))
						return false;
				}

				return true;
			}

			// count elements, whatever the types, if they are alike: as if all were read before the first is written.
			static bool CopyView(Runtime r, TypedView from, int start, TypedView to, int at, int count)
			{
				if (count <= 0)
					return true;

				byte[] bytes = from.Buffer.Bytes;
				int place = from.Offset + (start << from.Shift);

				if (from.Type == to.Type || from.Shift == 0 && to.Type <= ElementType.Uint8 || from.Big != null)
				{
					Buffer.BlockCopy(bytes, place, to.Buffer.Bytes, to.Offset + (at << to.Shift), count << to.Shift);
					return r.Work(count << to.Shift >> 6);
				}

				if (bytes == to.Buffer.Bytes)
				{
					if (!r.Room(24 + ((long)count << from.Shift)))
						return false;

					var copy = new byte[count << from.Shift];
					Buffer.BlockCopy(bytes, place, copy, 0, copy.Length);
					bytes = copy;
					place = 0;
				}

				for (int k = 0; k < count; k++)
					to.Set(at + k, Numbers.Get(bytes, place + (k << from.Shift), from.Type, true));

				return r.Work(count >> 1);
			}

			// new C(count arguments from Stack[own + 1] on), which has to give a typed array of that length at least. It stays in Stack[own].
			static bool Construct(Runtime r, Value c, int own, int count, double length, out TypedView made)
			{
				made = null;

				if (!r.Construct((JsFunction)c.Object, own, count, own))
					return false;

				made = DataOf<TypedView>(r.Stack[own]);

				if (made == null)
					return r.FailType("the constructor gave no typed array");

				return IsThere(r, made) && (made.Length >= length || r.FailType("Derived typed array constructor created an array which was too small"));
			}

			bool ConstructLike(Runtime r, int at, TypedView view, int own, double length, out TypedView made)
			{
				Value c;
				made = null;
				r.Stack[own + 1].SetNumber(length);
				return r.SpeciesOf(r.Stack[at], m_Classes[(int)view.Type], out c) && Construct(r, c, own, 1, length, out made) && IsAlike(r, view.Type, made.Type);
			}

			// ---- %TypedArray% ----

			void SetupViews(Runtime runtime)
			{
				JsObject statics = runtime.PropertiesOf(m_ViewClass);
				Species(runtime, m_ViewClass);
				runtime.Method(statics, "from", 1, From);
				runtime.Method(statics, "of", 0, (r, at, n, to) =>
				{
					Value c = r.Stack[at];
					int own;
					TypedView made;

					if (!c.IsFunction || !((JsFunction)c.Object).IsConstructor)
						return r.FailType(r.TextOf(c) + " is not a constructor");

					if (!r.Reserve(2, out own))
						return false;

					r.Stack[own + 1].SetNumber(n);

					if (!Construct(r, c, own, 1, n, out made))
						return false;

					for (int k = 0; k < n; k++)
						if (!r.WriteView((JsObject)r.Stack[own].Object, k, ref r.Stack[at + 1 + k]))
							return false;

					return r.Work(n) && r.Return(to, r.Stack[own]);
				});

				JsObject proto = m_ViewProto;
				ViewGetter(runtime, "buffer", (r, v) => ObjectOf(r, v.Buffer));
				ViewGetter(runtime, "byteLength", (r, v) => Value.Of((double)((long)v.Length << v.Shift)));
				ViewGetter(runtime, "byteOffset", (r, v) => Value.Of((double)(v.IsOut ? 0 : v.Offset)));
				ViewGetter(runtime, "length", (r, v) => Value.Of((double)v.Length));
				runtime.m_ViewLength = ((Accessor)proto.Slot(proto.Shape.Find(runtime.NameLength)).Object).Getter;
				runtime.Getter(proto, runtime.SymbolToStringTag, "[Symbol.toStringTag]", (r, at, n, to) =>
				{
					var view = DataOf<TypedView>(r.Stack[at]);
					return r.Return(to, view != null ? Value.Of(s_Names[(int)view.Type]) : Value.Undefined);
				});

				JsFunction values = runtime.Method(proto, "values", 0, (r, at, n, to) => Iterate(r, at, to, IterationKind.Values));
				runtime.Define(proto, runtime.SymbolIterator, Flags.Writable | Flags.Configurable, Value.Of(values));
				runtime.Method(proto, "keys", 0, (r, at, n, to) => Iterate(r, at, to, IterationKind.Keys));
				runtime.Method(proto, "entries", 0, (r, at, n, to) => Iterate(r, at, to, IterationKind.Entries));
				runtime.Define(proto, runtime.NameToString, Flags.Writable | Flags.Configurable, runtime.ArrayProto.Slot(runtime.ArrayProto.Shape.Find(runtime.NameToString)));

				for (int k = 0; k <= (int)Visit.FindLastIndex; k++)
				{
					var how = (Visit)k;
					string name = how.ToString();
					runtime.Method(proto, char.ToLowerInvariant(name[0]) + name.Substring(1), 1, (r, at, n, to) => Each(r, at, n, to, how));
				}

				runtime.Method(proto, "reduce", 1, (r, at, n, to) => Reduce(r, at, n, to, false));
				runtime.Method(proto, "reduceRight", 1, (r, at, n, to) => Reduce(r, at, n, to, true));
				runtime.Method(proto, "at", 1, (r, at, n, to) =>
				{
					TypedView view;
					double d;

					if (!This(r, at, out view))
						return false;

					int length = view.Length;

					if (!r.NumberArgument(at, n, 0, out d))
						return false;

					d = Whole(d);
					d = d < 0 ? d + length : d;
					return r.Return(to, d >= 0 && d < view.Length ? view.Of(view.GetBits((int)d)) : Value.Undefined);
				});
				runtime.Method(proto, "copyWithin", 2, CopyWithin);
				runtime.Method(proto, "fill", 1, (r, at, n, to) =>
				{
					TypedView view;
					Value v = r.Argument(at, n, 0);
					long bits;
					int from, end;

					if (!This(r, at, out view))
						return false;

					int length = view.Length;

					if (!view.ToBits(r, ref v, out bits) || !Place(r, at, n, 1, 0, length, out from) || !Place(r, at, n, 2, length, length, out end) || !IsThere(r, view))
						return false;

					end = Math.Min(end, view.Length);

					if (from < end)
					{
						// The first one, and then what is there as often as it fits: 1, 2, 4 ..
						byte[] bytes = view.Buffer.Bytes;
						int start = view.Offset + (from << view.Shift), size = end - from << view.Shift;
						view.SetBits(from, bits);

						for (int done = 1 << view.Shift; done < size; done += Math.Min(done, size - done))
							Buffer.BlockCopy(bytes, start, bytes, start + done, Math.Min(done, size - done));
					}

					return r.Work(Math.Max(0, end - from) >> 2) && r.Return(to, r.Stack[at]);
				});
				runtime.Method(proto, "includes", 1, (r, at, n, to) => Search(r, at, n, to, true, false));
				runtime.Method(proto, "indexOf", 1, (r, at, n, to) => Search(r, at, n, to, false, false));
				runtime.Method(proto, "lastIndexOf", 1, (r, at, n, to) => Search(r, at, n, to, false, true));
				runtime.Method(proto, "join", 1, (r, at, n, to) => Join(r, at, to, r.Argument(at, n, 0), false));
				runtime.Method(proto, "toLocaleString", 0, (r, at, n, to) => Join(r, at, to, Value.Undefined, true));
				runtime.Method(proto, "reverse", 0, (r, at, n, to) =>
				{
					TypedView view;
					return This(r, at, out view) && Reverse(r, view) && r.Return(to, r.Stack[at]);
				});
				runtime.Method(proto, "set", 1, SetAll);
				runtime.Method(proto, "slice", 2, Slice);
				runtime.Method(proto, "subarray", 2, Subarray);
				runtime.Method(proto, "sort", 1, (r, at, n, to) => Sort(r, at, n, to, false));
				runtime.Method(proto, "toSorted", 1, (r, at, n, to) => Sort(r, at, n, to, true));
				runtime.Method(proto, "toReversed", 0, (r, at, n, to) =>
				{
					TypedView view, copy;
					return This(r, at, out view) && Copy(r, view, out copy) && Reverse(r, copy) && r.Return(to, Wrap(r, copy));
				});
				runtime.Method(proto, "with", 2, (r, at, n, to) =>
				{
					TypedView view, copy;
					Value v = r.Argument(at, n, 1);
					double index;
					long bits;

					if (!This(r, at, out view))
						return false;

					int length = view.Length;

					if (!r.NumberArgument(at, n, 0, out index) || !view.ToBits(r, ref v, out bits))
						return false;

					index = Whole(index);
					index = index < 0 ? index + length : index;

					if (!(index >= 0 && index < view.Length))
						return r.Fail("RangeError", "Invalid typed array index");

					if (!Make(r, view.Type, length, out copy) || !CopyView(r, view, 0, copy, 0, Math.Min(length, view.Length)))
						return false;

					// What it lost while the arguments were read is undefined: NaN, or an error for a big integer.
					for (int k = view.Length; k < length; k++)
					{
						v = Value.Undefined;

						if (!copy.Write(r, k, ref v))
							return false;
					}

					if (index < length)
						copy.SetBits((int)index, bits);

					return r.Return(to, Wrap(r, copy));
				});
			}

			void ViewGetter(Runtime runtime, string name, Func<Runtime, TypedView, Value> get)
			{
				runtime.Getter(m_ViewProto, name, (r, at, n, to) =>
				{
					var view = DataOf<TypedView>(r.Stack[at]);
					return view != null ? r.Return(to, get(r, view)) : r.FailType("this is not a typed array.");
				});
			}

			bool Copy(Runtime r, TypedView view, out TypedView copy) { return Make(r, view.Type, view.Length, out copy) && CopyView(r, view, 0, copy, 0, copy.Length); }

			static bool Iterate(Runtime r, int at, int to, IterationKind kind)
			{
				TypedView view;
				return This(r, at, out view) && r.Return(to, r.MakeIterator(r.ArrayIteratorProto, new ArrayIterator { Of = r.Stack[at], Kind = kind }));
			}

			bool From(Runtime r, int at, int count, int to)
			{
				Value c = r.Stack[at], map = r.Argument(at, count, 1), self = r.Argument(at, count, 2);
				int own;
				double length;
				TypedView made;

				if (!c.IsFunction || !((JsFunction)c.Object).IsConstructor)
					return r.FailType(r.TextOf(c) + " is not a constructor");

				if (!map.IsUndefined && !map.IsFunction)
					return r.FailType(r.TextOf(map) + " is not a function");

				// The source, a register for its elements, the result, and a call.
				if (!r.Reserve(6, out own))
					return false;

				r.Stack[own] = r.Argument(at, count, 0);

				if (!ListOf(r, own, out length))
					return false;

				r.Stack[own + 3].SetNumber(length);

				if (!Construct(r, c, own + 2, 1, length, out made))
					return false;

				if (map.IsUndefined && made.Length >= length)
				{
					if (!FillFrom(r, own, made, 0, length))
						return false;
				}
				else
					for (double k = 0; k < length; k++)
					{
						Value from = r.Stack[own], key = Value.Of(k);

						if (!r.ReadElement(ref from, ref key, own + 4))
							return false;

						r.Stack[own + 3] = self;
						r.Stack[own + 5] = key;

						if (!r.Call((JsFunction)map.Object, own + 3, 2, own + 3) || !r.WriteView((JsObject)r.Stack[own + 2].Object, (int)k, ref r.Stack[own + 3]) || !r.Work(1))
							return false;
					}

				return r.Return(to, r.Stack[own + 2]);
			}

			enum Visit { ForEach, Map, Filter, Every, Some, Find, FindIndex, FindLast, FindLastIndex }

			bool Each(Runtime r, int at, int count, int to, Visit how)
			{
				TypedView view, made = null;
				JsFunction f;
				int own;

				if (!This(r, at, out view) || !r.FunctionArgument(at, count, 0, out f) || !r.Reserve(6, out own))
					return false;

				// Stack[own] has what filter keeps, where the memory limit sees it, and the one after it what is made.
				int length = view.Length, call = own + 2;
				Value self = r.Argument(at, count, 1);
				JsArray kept = how == Visit.Filter ? r.MakeArray(new Value[0], 0) : null;

				if (kept != null)
					r.Stack[own] = Value.Of(kept);

				if (how == Visit.Map && !ConstructLike(r, at, view, own + 1, length, out made))
					return false;

				for (int step = 0; step < length; step++)
				{
					int k = how >= Visit.FindLast ? length - 1 - step : step;
					Value item = Value.Undefined;

					if (k < view.Length)
						view.Read(k, ref item);

					r.Stack[call].Set(ref self);
					r.Stack[call + 1].Set(ref item);
					r.Stack[call + 2].SetNumber(k);
					r.Stack[call + 3].Set(ref r.Stack[at]);

					if (!r.Call(f, call, 3, call) || !r.Work(1))
						return false;

					bool yes = r.Stack[call].Truthy;

					switch (how)
					{
						case Visit.Map:
							if (!r.WriteView((JsObject)r.Stack[own + 1].Object, k, ref r.Stack[call]))
								return false;

							break;
						case Visit.Filter:
							if (yes && !r.SetItem(kept, kept.Length, ref item))
								return false;

							break;
						case Visit.Every:
							if (!yes)
								return r.Return(to, Value.Of(false));

							break;
						case Visit.Some:
							if (yes)
								return r.Return(to, Value.Of(true));

							break;
						case Visit.Find:
						case Visit.FindLast:
							if (yes)
								return r.Return(to, item);

							break;
						case Visit.FindIndex:
						case Visit.FindLastIndex:
							if (yes)
								return r.Return(to, Value.Of((double)k));

							break;
					}
				}

				if (how == Visit.Filter)
				{
					if (!ConstructLike(r, at, view, own + 1, kept.Length, out made))
						return false;

					for (int k = 0; k < kept.Length; k++)
						if (!made.Write(r, k, ref kept.Items[k]))
							return false;

					if (!r.Work(kept.Length >> 2))
						return false;
				}

				return r.Return(to, how == Visit.Map || how == Visit.Filter ? r.Stack[own + 1] : how == Visit.Every ? Value.Of(true) : how == Visit.Some ? Value.Of(false)
					: how == Visit.FindIndex || how == Visit.FindLastIndex ? Value.Of(-1.0) : Value.Undefined);
			}

			static bool Reduce(Runtime r, int at, int count, int to, bool fromEnd)
			{
				TypedView view;
				JsFunction f;
				int own, step = 0;

				if (!This(r, at, out view) || !r.FunctionArgument(at, count, 0, out f) || !r.Reserve(6, out own))
					return false;

				int length = view.Length;

				if (count > 1)
					r.Stack[own] = r.Stack[at + 2];
				else if (length == 0)
					return r.FailType("Reduce of empty array with no initial value");
				else
					view.Read(fromEnd ? length - 1 - step++ : step++, ref r.Stack[own]);

				for (; step < length; step++)
				{
					int k = fromEnd ? length - 1 - step : step;
					Value item = Value.Undefined;

					if (k < view.Length)
						view.Read(k, ref item);

					r.Stack[own + 1].SetEmpty(Tag.Undefined);
					r.Stack[own + 2].Set(ref r.Stack[own]);
					r.Stack[own + 3].Set(ref item);
					r.Stack[own + 4].SetNumber(k);
					r.Stack[own + 5].Set(ref r.Stack[at]);

					if (!r.Call(f, own + 1, 4, own) || !r.Work(1))
						return false;
				}

				return r.Return(to, r.Stack[own]);
			}

			static bool CopyWithin(Runtime r, int at, int count, int to)
			{
				TypedView view;
				int target, from, end;

				if (!This(r, at, out view))
					return false;

				int length = view.Length;

				if (!Place(r, at, count, 0, 0, length, out target) || !Place(r, at, count, 1, 0, length, out from) || !Place(r, at, count, 2, length, length, out end))
					return false;

				int many = Math.Min(end - from, length - target);

				if (many > 0)
				{
					if (!IsThere(r, view))
						return false;

					length = view.Length;
					many = Math.Min(many, length - Math.Max(from, target));

					if (!CopyView(r, view, from, view, target, many))
						return false;
				}

				return r.Return(to, r.Stack[at]);
			}

			static bool Search(Runtime r, int at, int count, int to, bool includes, bool fromEnd)
			{
				TypedView view;
				Value wanted = r.Argument(at, count, 0);

				if (!This(r, at, out view))
					return false;

				int length = view.Length, found = -1;
				double from = fromEnd ? length - 1 : 0;

				if (length > 0 && count > 1)
				{
					if (!r.NumberArgument(at, count, 1, out from))
						return false;

					from = Whole(from);
					from = fromEnd ? from < 0 ? from + length : Math.Min(from, length - 1) : from < 0 ? Math.Max(0, from + length) : from;
				}

				int there = Math.Min(length, view.Length), steps = 0;

				// A length that became smaller meanwhile leaves undefined behind.
				if (includes && wanted.IsUndefined && from < length && there < length)
					return r.Return(to, Value.Of(true));

				var big = view.Big != null ? wanted.Object as BigInt : null;

				// Is there an element that can be it?
				if ((big != null ? BigInt.Same(big, (BigInt)view.Of(big.Bits).Object) : view.Big == null && wanted.IsNumber) && from >= 0 && from < length)
				{
					bool nan = includes && double.IsNaN(wanted.Number);

					for (int k = fromEnd ? Math.Min((int)from, there - 1) : (int)from; k >= 0 && k < there && found < 0; k += fromEnd ? -1 : 1, steps++)
					{
						double d = 0;

						if (big == null ? (d = view.Get(k)) == wanted.Number || nan && double.IsNaN(d) : view.GetBits(k) == big.Bits)
							found = k;
					}
				}

				return r.Work(steps >> 1) && r.Return(to, includes ? Value.Of(found >= 0) : Value.Of((double)found));
			}

			static bool Join(Runtime r, int at, int to, Value by, bool local)
			{
				long held = r.m_HeldBytes;
				string text;
				bool ok = JoinTexts(r, at, by, local, out text);
				r.m_HeldBytes = held;
				return ok && r.Return(to, Value.Of(text));
			}

			static bool JoinTexts(Runtime r, int at, Value by, bool local, out string text)
			{
				text = null;
				TypedView view;
				string separator = ",";
				int own;

				if (!This(r, at, out view))
					return false;

				int length = view.Length;

				if (!by.IsUndefined && !r.ToText(ref by, out separator) || !r.Reserve(2, out own) || !r.Room(24 + 8L * length) || !r.Work(length))
					return false;

				var parts = new string[length];
				long size = 0;

				for (int k = 0; k < length; k++)
				{
					parts[k] = "";

					if (k < view.Length)
					{
						Value item = Value.Undefined;
						view.Read(k, ref item);

						if (local)
						{
							if (!r.Get(ref item, r.NameOf("toLocaleString", true), own))
								return false;

							if (!r.Stack[own].IsFunction)
								return r.FailType("toLocaleString is not a function");

							if (!r.CallWith((JsFunction)r.Stack[own].Object, item, 0, default(Value), own) || !r.ToText(ref r.Stack[own], out parts[k]))
								return false;
						}
						else if (item.IsNumber)
							parts[k] = r.NumberText(item.Number);
						else if (!r.ToText(ref item, out parts[k]))
							return false;

						if (!r.HoldText(parts[k]))
							return false;
					}

					size += parts[k].Length + separator.Length;
				}

				if (!r.RoomForText(size) || !r.Work((int)Math.Min(int.MaxValue, size >> 4)))
					return false;

				text = string.Join(separator, parts);
				return true;
			}

			static bool Reverse(Runtime r, TypedView view)
			{
				int length = view.Length;

				for (int a = 0, b = length - 1; a < b; a++, b--)
				{
					long left = view.GetBits(a);
					view.SetBits(a, view.GetBits(b));
					view.SetBits(b, left);
				}

				return r.Work(length >> 1);
			}

			static bool SetAll(Runtime r, int at, int count, int to)
			{
				TypedView view = DataOf<TypedView>(r.Stack[at]), from = DataOf<TypedView>(r.Argument(at, count, 0));
				double offset = 0, length;
				int own;

				if (view == null)
					return r.FailType("this is not a typed array.");

				if (count > 1 && !r.NumberArgument(at, count, 1, out offset))
					return false;

				offset = Whole(offset);

				if (offset < 0)
					return r.Fail("RangeError", "offset is out of bounds");

				if (!IsThere(r, view) || from != null && (!IsThere(r, from) || !IsAlike(r, from.Type, view.Type)))
					return false;

				if (from != null)
					return from.Length + offset > view.Length ? r.Fail("RangeError", "offset is out of bounds")
						: CopyView(r, from, 0, view, (int)offset, from.Length) && r.Return(to, Value.Undefined);

				int there = view.Length;

				if (!r.Reserve(2, out own))
					return false;

				r.Stack[own] = r.Argument(at, count, 0);

				if (r.Stack[own].IsNullish)
					return r.FailType("Cannot convert undefined or null to object");

				if (!LengthOf(r, own, out length))
					return false;

				if (length + offset > there)
					return r.Fail("RangeError", "offset is out of bounds");

				return FillFrom(r, own, view, (int)offset, length) && r.Return(to, Value.Undefined);
			}

			bool Slice(Runtime r, int at, int count, int to)
			{
				TypedView view, made;
				int from, end, own;

				if (!This(r, at, out view))
					return false;

				int length = view.Length;

				if (!Place(r, at, count, 0, 0, length, out from) || !Place(r, at, count, 1, length, length, out end) || !r.Reserve(2, out own))
					return false;

				int many = Math.Max(0, end - from);

				if (!ConstructLike(r, at, view, own, many, out made))
					return false;

				if (many > 0)
				{
					if (!IsThere(r, view))
						return false;

					many = Math.Min(Math.Min(end, view.Length) - from, made.Length);

					// Bytes from the first to the last, also over themselves.
					if (made.Type == view.Type && made.Buffer.Bytes == view.Buffer.Bytes)
					{
						for (int k = 0; k < many << view.Shift; k++)
							made.Buffer.Bytes[made.Offset + k] = view.Buffer.Bytes[view.Offset + (from << view.Shift) + k];

						if (!r.Work(Math.Max(0, many) >> 1))
							return false;
					}
					else if (!CopyView(r, view, from, made, 0, many))
						return false;
				}

				return r.Return(to, r.Stack[own]);
			}

			bool Subarray(Runtime r, int at, int count, int to)
			{
				var view = DataOf<TypedView>(r.Stack[at]);
				TypedView made;
				int from, end, own;
				Value c;

				if (view == null)
					return r.FailType("this is not a typed array.");

				int length = view.Length;

				if (!Place(r, at, count, 0, 0, length, out from) || !Place(r, at, count, 1, length, length, out end) || !r.Reserve(4, out own))
					return false;

				bool follows = view.Count < 0 && r.Argument(at, count, 1).IsUndefined;
				r.Stack[own + 1] = ObjectOf(r, view.Buffer);
				r.Stack[own + 2].SetNumber(view.Offset + ((double)from * (1 << view.Shift)));
				r.Stack[own + 3].SetNumber(Math.Max(0, end - from));
				return r.SpeciesOf(r.Stack[at], m_Classes[(int)view.Type], out c) && Construct(r, c, own, follows ? 2 : 3, 0, out made) && IsAlike(r, view.Type, made.Type)
					&& r.Return(to, r.Stack[own]);
			}

			// ---- sorting ----

			bool Sort(Runtime r, int at, int count, int to, bool copies)
			{
				Value by = r.Argument(at, count, 0);
				TypedView view, target;

				if (!by.IsUndefined && !by.IsFunction)
					return r.FailType("The comparison function must be either a function or undefined");

				if (!This(r, at, out view))
					return false;

				int length = view.Length, depth = 1;
				target = view;

				while (length >> depth > 0)
					depth++;

				if (copies && !Make(r, view.Type, length, out target) || !r.Room(48 + 16L * length) || !r.Work((int)Math.Min(int.MaxValue, (long)length * depth >> 2)))
					return false;

				var items = new long[length];

				for (int k = 0; k < length; k++)
				{
					long bits = view.GetBits(k);

					// NaN is last, so not a negative one.
					if (view.Big == null && double.IsNaN(BitConverter.Int64BitsToDouble(bits)))
						bits = 0x7FF8000000000000;

					items[k] = by.IsUndefined ? KeyOf(view.Type, bits) : bits;
				}

				if (by.IsUndefined)
					Array.Sort(items);
				else if (!SortBy(r, (JsFunction)by.Object, view, ref items))
					return false;

				length = Math.Min(length, target.Length);

				for (int k = 0; k < length; k++)
					target.SetBits(k, by.IsUndefined ? KeyOf(view.Type, items[k]) : items[k]);

				return r.Return(to, copies ? Wrap(r, target) : r.Stack[at]);
			}

			// What sorts as the elements do, from their bits, and those bits from it. -0 is before 0.
			static long KeyOf(ElementType type, long bits) { return type == ElementType.BigInt64 ? bits : type == ElementType.BigUint64 ? bits ^ long.MinValue : bits < 0 ? bits ^ long.MaxValue : bits; }

			// Merging, from runs of one on: stable, whatever the function says.
			static bool SortBy(Runtime r, JsFunction f, TypedView view, ref long[] items)
			{
				int own, length = items.Length;
				var other = new long[length];

				if (!r.Reserve(3, out own))
					return false;

				for (long run = 1; run < length; run *= 2)
				{
					for (long start = 0; start < length; start += 2 * run)
					{
						int left = (int)start, middle = (int)Math.Min(start + run, length), right = middle, end = (int)Math.Min(start + 2 * run, length);

						for (int k = left; k < end; k++)
						{
							bool takesRight = left == middle;

							if (left < middle && right < end)
							{
								double order;
								r.Stack[own].SetEmpty(Tag.Undefined);
								r.Stack[own + 1] = view.Of(items[left]);
								r.Stack[own + 2] = view.Of(items[right]);

								if (!r.Call(f, own, 2, own) || !r.ToNumber(ref r.Stack[own], out order) || !r.Work(1))
									return false;

								takesRight = order > 0;
							}

							other[k] = takesRight ? items[right++] : items[left++];
						}
					}

					long[] sorted = other;
					other = items;
					items = sorted;
				}

				return true;
			}

			// ---- DataView ----

			bool NewData(Runtime r, int at, int count, int to)
			{
				var buffer = DataOf<ByteBuffer>(r.Argument(at, count, 0));
				double from, length = -1;
				JsFunction target = r.NewTarget;

				if (r.NewTarget == null)
					return r.FailType("Constructor DataView requires 'new'");

				if (buffer == null)
					return r.FailType("First argument to DataView constructor must be an ArrayBuffer");

				if (!Index(r, r.Argument(at, count, 1), "offset", out from) || !IsAttached(r, buffer))
					return false;

				if (from > buffer.Bytes.Length)
					return r.Fail("RangeError", "Start offset " + from + " is outside the bounds of the buffer");

				Value wanted = r.Argument(at, count, 2);

				if (!wanted.IsUndefined && !Index(r, wanted, "DataView length", out length) || !IsAttached(r, buffer))
					return false;

				if (length < 0 && buffer.Most < 0)
					length = buffer.Bytes.Length - from;

				if (from > buffer.Bytes.Length || length >= 0 && from + length > buffer.Bytes.Length)
					return r.Fail("RangeError", "Invalid DataView length " + length);

				// Reading it can have changed the buffer.
				if (!r.ReadPrototype(m_DataProto, target) || !IsAttached(r, buffer))
					return false;

				if (from + Math.Max(length, 0) > buffer.Bytes.Length)
					return r.Fail("RangeError", "Invalid DataView length " + length);

				r.Charge(PlainObject.Bytes + TypedView.Size);
				return r.Return(to, Value.Of(new PlainObject(m_DataShape) { Data = new DataView { Buffer = buffer, Offset = (int)from, Count = (int)length } }));
			}

			void SetupData(Runtime runtime)
			{
				DataGetter(runtime, "buffer", (r, v) => ObjectOf(r, v.Buffer));
				DataGetter(runtime, "byteLength", (r, v) => Value.Of(v.IsOut ? 0.0 : v.Length));
				DataGetter(runtime, "byteOffset", (r, v) => Value.Of(v.IsOut ? 0.0 : v.Offset));
				runtime.Define(m_DataProto, runtime.SymbolToStringTag, Flags.Configurable, Value.Of("DataView"));
			}

			void DataGetter(Runtime runtime, string name, Func<Runtime, DataView, Value> get)
			{
				runtime.Getter(m_DataProto, name, (r, at, n, to) =>
				{
					var view = DataOf<DataView>(r.Stack[at]);

					if (view == null)
						return r.FailType("this is not a DataView");

					return r.Return(to, get(r, view));
				});
			}

			static bool Access(Runtime r, int at, int count, int to, ElementType type, bool writes)
			{
				var view = DataOf<DataView>(r.Stack[at]);
				double index, d = 0;
				bool isBig = type >= ElementType.BigInt64;
				BigInt big = null;

				if (view == null)
					return r.FailType("this is not a DataView");

				if (!Index(r, r.Argument(at, count, 0), "offset", out index) || writes && !(isBig ? r.BigInts.ToBigInt(r.Argument(at, count, 1), out big) : r.NumberArgument(at, count, 1, out d)))
					return false;

				bool little = r.Argument(at, count, writes ? 2 : 1).Truthy;

				if (view.IsOut)
					return r.FailType("the buffer of the DataView is detached or too short");

				if (index + (1 << Numbers.ShiftOf(type)) > view.Length)
					return r.Fail("RangeError", "Offset is outside the bounds of the DataView");

				byte[] bytes = view.Buffer.Bytes;
				int place = view.Offset + (int)index;

				if (!writes)
					return r.Return(to, isBig ? Value.Of(Tag.BigInt, r.BigInts.FromBits(Numbers.Get64(bytes, place, little), type == ElementType.BigInt64)) : Value.Of(Numbers.Get(bytes, place, type, little)));

				if (isBig)
					Numbers.Set64(bytes, place, little, big.Bits);
				else
					Numbers.Set(bytes, place, type, little, d);

				return r.Return(to, Value.Undefined);
			}
		}
	}
}
