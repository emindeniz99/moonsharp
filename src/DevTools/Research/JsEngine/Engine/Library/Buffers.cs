#if !JSENGINE_NO_TYPED_ARRAYS || JSENGINE_ATOMICS || JSENGINE_WEB // a tick of a Unity game: LeftOut.cs
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace JsEngine
{
	// Groups of the library that a host adds when its scripts need them. Without the call the linker takes the group out of the program.
	static partial class Library
	{
		public static class Buffers
		{
			// ArrayBuffer, the typed arrays and DataView.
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

		public static long Get64(byte[] bytes, int at, bool little)
		{
			var span = new ReadOnlySpan<byte>(bytes, at, 8);
			return little ? BinaryPrimitives.ReadInt64LittleEndian(span) : BinaryPrimitives.ReadInt64BigEndian(span);
		}

		// The tag of a Value is in the bits of a NaN, and a script can write any bits here: so every NaN that comes out is the plain one.
		public static double Plain(double d) { return double.IsNaN(d) ? double.NaN : d; }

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

		// NaN has the same bits on every device: what arithmetic makes is 0xFFF8.. on x64 and 0x7FF8.. on ARM64.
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
				case ElementType.Float32: Set32(bytes, at, little, double.IsNaN(d) ? 0x7FC00000 : BitConverter.SingleToInt32Bits((float)d)); break;
				default: Set64(bytes, at, little, double.IsNaN(d) ? 0x7FF8L << 48 : BitConverter.DoubleToInt64Bits(d)); break; // the same NaN on every processor
			}
		}

		public static void Set64(byte[] bytes, int at, bool little, long bits)
		{
			var span = new Span<byte>(bytes, at, 8);

			if (little)
				BinaryPrimitives.WriteInt64LittleEndian(span, bits);
			else
				BinaryPrimitives.WriteInt64BigEndian(span, bits);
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
			int sign = !double.IsNaN(d) && BitConverter.DoubleToInt64Bits(d) < 0 ? 0x8000 : 0;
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
	sealed class ByteBuffer : ObjectPart, IHeld
	{
		public ObjectKind Makes; // the kind of Object: another one than Plain in the module Atomics
		public override ObjectKind Kind { get { return Makes; } }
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
		public const int Size = 56;

		public TypedView(Runtime r, ElementType type, ByteBuffer buffer, int offset, int count) : base(type, buffer, offset, Numbers.ShiftOf(type), count, type >= ElementType.BigInt64 ? r.BigInts : null) { }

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

		public override void Set(int at, double value) { Numbers.Set(Buffer.Bytes, Offset + (at << Shift), Type, true, value); }
		public override long GetBits(int at) { return Numbers.Get64(Buffer.Bytes, Offset + (at << Shift), true); }
		public override void SetBits(int at, long bits) { Numbers.Set64(Buffer.Bytes, Offset + (at << Shift), true, bits); }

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
			if (m_Buffers == null)
				m_Buffers = new BufferLibrary(this);
		}

		// A Uint8Array over bytes of C#. False: this runtime has no typed arrays.
		// (No ArraySegment<byte> inside of the engine: it is 4 KB in a game of IL2CPP.)
		public bool ViewBytes(byte[] bytes, int offset, int count, out Value view)
		{
			view = m_Buffers == null ? Value.Undefined : m_Buffers.ViewBytes(this, bytes, offset, count);
			return m_Buffers != null;
		}

		// The bytes behind an ArrayBuffer, a typed array or a DataView.
		public static bool BytesOf(Value v, out byte[] bytes, out int offset, out int count)
		{
			object data = v.IsObject ? ((PlainObject)v.Object).Data : null;
			var buffer = data as ByteBuffer;
			var array = data as TypedView;
			var part = data as DataView;
			bytes = null;
			offset = count = 0;

			if (buffer != null && !buffer.IsDetached)
			{
				bytes = buffer.Bytes;
				count = bytes.Length;
			}
			else if (array != null && !array.IsOut)
			{
				bytes = array.Buffer.Bytes;
				offset = array.Offset;
				count = array.Length << array.Shift;
			}
			else if (part != null && !part.IsOut)
			{
				bytes = part.Buffer.Bytes;
				offset = part.Offset;
				count = part.Length;
			}

			return bytes != null;
		}

		internal static int WholeOf(double d) { return ToInt32(d); }

		// A nested class, so that nothing of it is in a Runtime without buffers.
		internal sealed partial class BufferLibrary
		{
			internal const int Longest = 0x7FFFFFC7; // bytes in an array of .NET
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

				for (ElementType type = 0; type < ElementType.BigInt64; type++)
					SetupType(r, type);

				SetupBase64(r);
				m_DataProto = r.NewProto();
				m_DataShape = r.NewRoot(m_DataProto);
				r.Constructor("DataView", 1, m_DataProto, NewData);
				SetupData(r);

				if (r.BigInts != null)
					SetupBig(r);
				else
					r.m_WhenBig = () => SetupBig(r);
			}

			void SetupBig(Runtime r)
			{
				for (ElementType type = ElementType.BigInt64; type <= ElementType.BigUint64; type++)
				{
					SetupType(r, type);
					SetupAccess(r, type);
				}
			}

			void SetupType(Runtime r, ElementType type)
			{
				var k = (int)type;
				var proto = new PlainObject(r.NewRoot(m_ViewProto)) { IsProto = true };
				m_Shapes[k] = r.NewRoot(proto);
				JsFunction f = m_Classes[k] = r.Constructor(s_Names[k], 3, proto, (x, at, n, to) => NewView(x, type, at, n, to));
				r.SetPrototype(r.PropertiesOf(f), m_ViewClass);
				Value size = Value.Of((double)(1 << Numbers.ShiftOf(type)));
				r.Define(f, r.NameOf("BYTES_PER_ELEMENT", true), Flags.None, size);
				r.Define(proto, r.NameOf("BYTES_PER_ELEMENT", true), Flags.None, size);
			}

			// ---- arguments ----

			internal static double Whole(double d) { return double.IsNaN(d) ? 0 : Math.Truncate(d) + 0.0; }

			// A number of bytes or elements, or where one starts.
			internal static bool Index(Runtime r, Value v, string what, out double index)
			{
				index = 0;

				if (!v.IsUndefined && !r.ToNumber(ref v, out index))
					return false;

				index = Whole(index);
				return index >= 0 && index <= MaxSafe || r.Fail("RangeError", "Invalid " + what);
			}

			// A place from the start or, below 0, from the end; between 0 and length.
			internal static bool Place(Runtime r, int at, int count, int k, int missing, int length, out int place)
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

			internal static T DataOf<T>(Value v) where T : class { return v.IsObject ? ((PlainObject)v.Object).Data as T : null; }

			static bool This(Runtime r, int at, out TypedView view)
			{
				view = DataOf<TypedView>(r.Stack[at]);
				return view != null ? IsThere(r, view) : r.FailType("this is not a typed array.");
			}

			// v as an element of such an array: a number, or a big integer.
			internal static bool ToItem(Runtime r, TypedView view, Value v, out Value item)
			{
				item = v;

				if (view.Big != null)
				{
					BigInt n;
					bool ok = r.BigInts.ToBigInt(v, out n);
					item = Value.Of(Tag.BigInt, n);
					return ok;
				}

				double d;

				if (!r.ToNumber(ref v, out d))
					return false;

				item = Value.Of(d);
				return true;
			}

			static bool IsLike(Runtime r, TypedView a, TypedView b) { return a.Big == b.Big || r.FailType("Cannot mix BigInt and other types, use explicit conversions"); }

			internal static bool IsThere(Runtime r, TypedView view) { return !view.IsOut || r.FailType("Cannot perform the operation on a detached or too short ArrayBuffer"); }

			// ---- making ----

			// Memory for the limits first: the size is the script's.
			internal static bool Allocate(Runtime r, double length, out ByteBuffer buffer)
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

			public Value ViewBytes(Runtime r, byte[] bytes, int offset, int count)
			{
				r.Charge(ByteBuffer.Size + bytes.Length);
				return Wrap(r, new TypedView(r, ElementType.Uint8, new ByteBuffer { Bytes = bytes }, offset, count));
			}

			Value Wrap(Runtime r, TypedView view)
			{
				r.Charge(PlainObject.Bytes + TypedView.Size);
				return Value.Of(new PlainObject(m_Shapes[(int)view.Type]) { Data = view });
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
					return r.Return(to, DataOf<TypedView>(v) != null || DataOf<DataView>(v) != null);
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

			internal static void Species(Runtime runtime, JsFunction f) { runtime.Getter(runtime.PropertiesOf(f), runtime.SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at])); }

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
					return IsThere(r, from) && Make(r, type, from.Length, out view) && CopyView(r, from, 0, view, 0, from.Length) && r.Return(to, Wrap(r, view));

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
						return r.Fail("RangeError", "Start offset " + r.NumberText(from) + " is outside the bounds of the buffer");
				}

				if (from > there || count >= 0 && from + count * size > there)
					return r.Fail("RangeError", count >= 0 && from <= there ? "Invalid typed array length: " + r.NumberText(count) : "Start offset " + r.NumberText(from) + " is outside the bounds of the buffer");

				view = new TypedView(r, type, buffer, (int)from, (int)count);
				return true;
			}

			// Stack[own] becomes something with a length: a list if it can be iterated, else what it was. Stack[own + 1] is used.
			static bool ListOf(Runtime r, int own, out double length, bool copies = false)
			{
				Value v = r.Stack[own];
				length = 0;

				if (v.IsNullish)
					return r.FailType(r.TextOf(v) + " is not iterable");

				if (!r.Get(ref v, r.SymbolIterator, own + 1))
					return false;

				if (!r.Stack[own + 1].IsNullish)
				{
					if (!r.ToList(own, true))
						return false;

					var list = (JsArray)r.Stack[own].Object;
					length = list.Length;
					bool isPlain = true;

					for (int k = 0; k < list.Length && isPlain; k++)
						isPlain = list.Items[k].IsNumber;

					if (isPlain && !copies)
						return r.Work(list.Length >> 3);

					// It can be the array of the script itself, and making a number of an element can change the others.
					if (!r.Room(JsArray.Bytes + 16L * list.Length) || !r.Work(list.Length >> 2))
						return false;

					var items = new Value[list.Length];

					for (int k = 0; k < items.Length; k++)
						items[k] = r.Item(list, k);

					return r.Return(own, r.MakeArray(items, items.Length));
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

			// The elements of Stack[own] into a view. Reading one, and making it a number, can run a script. Stack[own + 1] is used.
			static bool FillFrom(Runtime r, int own, TypedView view, int offset, double length)
			{
				var list = r.Stack[own].IsArray ? (JsArray)r.Stack[own].Object : null;

				for (double k = 0; k < length; k++)
				{
					Value item;

					// The common case: a list of numbers.
					if (list != null && k < list.Length && list.Items[(int)k].IsNumber && view.Big == null)
						item = list.Items[(int)k];
					else
					{
						Value from = r.Stack[own], key = Value.Of(k);

						if (!r.ReadElement(ref from, ref key, own + 1) || !ToItem(r, view, r.Stack[own + 1], out item))
							return false;
					}

					if (offset + k < view.Length)
						view.Put(offset + (int)k, item);

					if (!r.Work(1))
						return false;
				}

				return true;
			}

			// count elements, whatever the types: as if all were read before the first is written.
			static bool CopyView(Runtime r, TypedView from, int start, TypedView to, int at, int count)
			{
				if (!IsLike(r, from, to))
					return false;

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
				return r.SpeciesOf(r.Stack[at], m_Classes[(int)view.Type], out c) && Construct(r, c, own, 1, length, out made) && IsLike(r, view, made);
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
					return r.Return(to, d >= 0 && d < Math.Min(length, view.Length) ? view.Item((int)d) : Value.Undefined);
				});
				runtime.Method(proto, "copyWithin", 2, CopyWithin);
				runtime.Method(proto, "fill", 1, (r, at, n, to) =>
				{
					TypedView view;
					Value item;
					int from, end;

					if (!This(r, at, out view))
						return false;

					int length = view.Length;

					if (!ToItem(r, view, r.Argument(at, n, 0), out item) || !Place(r, at, n, 1, 0, length, out from) || !Place(r, at, n, 2, length, length, out end) || !IsThere(r, view))
						return false;

					end = Math.Min(end, view.Length);

					for (int k = from; k < end; k++)
						view.Put(k, item);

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
					double index;
					Value item, lost;

					if (!This(r, at, out view))
						return false;

					int length = view.Length;

					if (!r.NumberArgument(at, n, 0, out index) || !ToItem(r, view, r.Argument(at, n, 1), out item))
						return false;

					index = Whole(index);
					index = index < 0 ? index + length : index;

					if (!(index >= 0 && index < view.Length))
						return r.Fail("RangeError", "Invalid typed array index");

					if (!Make(r, view.Type, length, out copy) || !CopyView(r, view, 0, copy, 0, Math.Min(length, view.Length)))
						return false;

					// What it lost while the arguments were read is undefined.
					for (int k = view.Length; k < length; k++)
						if (ToItem(r, copy, Value.Undefined, out lost))
							copy.Put(k, lost);
						else
							return false;

					if (index < length)
						copy.Put((int)index, item);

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

				if (!ListOf(r, own, out length, map.IsFunction))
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
				long held = r.m_HeldBytes;
				bool ok = EachItem(r, at, count, to, how);
				r.m_HeldBytes = held;
				return ok;
			}

			bool EachItem(Runtime r, int at, int count, int to, Visit how)
			{
				TypedView view, made = null;
				JsFunction f;
				int own;

				if (!This(r, at, out view) || (f = r.FunctionArgument(at, count, 0)) == null || !r.Reserve(6, out own))
					return false;

				int length = view.Length, call = own + 2;
				Value self = r.Argument(at, count, 1);
				var kept = how == Visit.Filter ? new Rows<Value>() : null;

				if (how == Visit.Map && !ConstructLike(r, at, view, own, length, out made))
					return false;

				for (int step = 0; step < length; step++)
				{
					int k = how >= Visit.FindLast ? length - 1 - step : step;
					Value item = k < view.Length ? view.Item(k) : Value.Undefined;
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
							if (!r.WriteView((JsObject)r.Stack[own].Object, k, ref r.Stack[call]))
								return false;

							break;
						case Visit.Filter:
							if (yes)
							{
								// Only this list has them until the end.
								int bytes = view.Big != null ? 16 + BigInt.Bytes : 16;

								if (!r.Room(bytes))
									return false;

								r.m_HeldBytes += bytes;
								kept.Add(item);
							}

							break;
						case Visit.Every:
							if (!yes)
								return r.Return(to, false);

							break;
						case Visit.Some:
							if (yes)
								return r.Return(to, true);

							break;
						case Visit.Find:
						case Visit.FindLast:
							if (yes)
								return r.Return(to, item);

							break;
						case Visit.FindIndex:
						case Visit.FindLastIndex:
							if (yes)
								return r.Return(to, (double)k);

							break;
					}
				}

				if (how == Visit.Filter)
				{
					if (!ConstructLike(r, at, view, own, kept.Count, out made))
						return false;

					for (int k = 0; k < kept.Count; k++)
						if (!ToItem(r, made, kept.Items[k], out kept.Items[k]))
							return false;
						else if (k < made.Length)
							made.Put(k, kept.Items[k]);

					if (!r.Work(kept.Count >> 2))
						return false;
				}

				return r.Return(to, how == Visit.Map || how == Visit.Filter ? r.Stack[own] : how == Visit.Every ? Value.Of(true) : how == Visit.Some ? Value.Of(false)
					: how == Visit.FindIndex || how == Visit.FindLastIndex ? Value.Of(-1.0) : Value.Undefined);
			}

			static bool Reduce(Runtime r, int at, int count, int to, bool fromEnd)
			{
				TypedView view;
				JsFunction f;
				int own, step = 0;

				if (!This(r, at, out view) || (f = r.FunctionArgument(at, count, 0)) == null || !r.Reserve(6, out own))
					return false;

				int length = view.Length;

				if (count > 1)
					r.Stack[own] = r.Stack[at + 2];
				else if (length == 0)
					return r.FailType("Reduce of empty array with no initial value");
				else
					r.Stack[own] = view.Item(fromEnd ? length - 1 - step++ : step++);

				for (; step < length; step++)
				{
					int k = fromEnd ? length - 1 - step : step;
					Value item = k < view.Length ? view.Item(k) : Value.Undefined;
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
					return r.Return(to, true);

				if ((view.Big != null ? wanted.Is(Tag.BigInt) : wanted.IsNumber) && from >= 0 && from < length)
				{
					bool nan = view.Big == null && includes && double.IsNaN(wanted.Number);
					long bits = 0;

					if (view.Big != null)
					{
						bits = ((BigInt)wanted.Object).Bits;
						Value same = Value.Of(Tag.BigInt, view.Big.FromBits(bits, view.Type == ElementType.BigInt64));

						if (!Value.StrictEquals(ref same, ref wanted))
							there = 0; // more than 64 bits
					}

					for (int k = fromEnd ? Math.Min((int)from, there - 1) : (int)from; k >= 0 && k < there && found < 0; k += fromEnd ? -1 : 1, steps++)
					{
						if (view.Big != null)
						{
							if (view.GetBits(k) == bits)
								found = k;

							continue;
						}

						double d = view.Get(k);

						if (d == wanted.Number || nan && double.IsNaN(d))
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

				if (!by.IsUndefined && (separator = r.ToText(ref by)) == null || !r.Reserve(2, out own) || !r.Room(24 + 8L * length) || !r.Work(length))
					return false;

				var parts = new string[length];
				long size = 0;

				for (int k = 0; k < length; k++)
				{
					parts[k] = "";

					if (k < view.Length)
					{
						Value item = view.Item(k);

						if (local)
						{
							if (!r.Get(ref item, r.NameOf("toLocaleString", true), own))
								return false;

							if (!r.Stack[own].IsFunction)
								return r.FailType("toLocaleString is not a function");

							if (!r.CallWith((JsFunction)r.Stack[own].Object, item, 0, default(Value), own) || (parts[k] = r.ToText(ref r.Stack[own])) == null)
								return false;
						}
						else if ((parts[k] = r.ToText(ref item)) == null)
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
					Value left = view.Item(a);
					view.Put(a, view.Item(b));
					view.Put(b, left);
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

				if (!IsThere(r, view) || from != null && !IsThere(r, from))
					return false;

				if (from != null && !IsLike(r, view, from))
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
				return r.SpeciesOf(r.Stack[at], m_Classes[(int)view.Type], out c) && Construct(r, c, own, follows ? 2 : 3, 0, out made) && IsLike(r, view, made) && r.Return(to, r.Stack[own]);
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

				if (view.Big != null)
					return SortBig(r, view, by, target) && r.Return(to, copies ? Wrap(r, target) : r.Stack[at]);

				var items = new double[length];

				for (int k = 0; k < length; k++)
					items[k] = view.Get(k);

				if (by.IsUndefined)
					SortNumbers(items);
				else if (!SortBy(r, (JsFunction)by.Object, ref items))
					return false;

				length = Math.Min(length, target.Length);

				for (int k = 0; k < length; k++)
					target.Set(k, items[k]);

				return r.Return(to, copies ? Wrap(r, target) : r.Stack[at]);
			}

			static bool SortBig(Runtime r, TypedView view, Value by, TypedView target)
			{
				var items = new long[view.Length];
				long flip = view.Type == ElementType.BigUint64 ? long.MinValue : 0;

				for (int k = 0; k < items.Length; k++)
					items[k] = view.GetBits(k) ^ flip;

				if (by.IsUndefined)
				{
					Array.Sort(items);

					for (int k = 0; k < items.Length; k++)
						target.SetBits(k, items[k] ^ flip);

					return true;
				}

				// The function gets the elements, and what is sorted are their places.
				var values = new Value[items.Length];
				var places = new double[items.Length];

				if (!r.Room(24L * items.Length))
					return false;

				for (int k = 0; k < places.Length; k++)
				{
					places[k] = k;
					values[k] = view.Item(k);
				}

				if (!SortBy(r, (JsFunction)by.Object, ref places, values))
					return false;

				for (int k = 0; k < Math.Min(places.Length, target.Length); k++)
					target.Put(k, values[(int)places[k]]);

				return true;
			}

			// By their bits, so that -0 is before 0, and NaN is last.
			static void SortNumbers(double[] items)
			{
				var keys = new long[items.Length];

				for (int k = 0; k < keys.Length; k++)
				{
					long bits = double.IsNaN(items[k]) ? long.MaxValue : BitConverter.DoubleToInt64Bits(items[k]);
					keys[k] = bits < 0 ? bits ^ long.MaxValue : bits;
				}

				Array.Sort(keys);

				for (int k = 0; k < keys.Length; k++)
					items[k] = keys[k] == long.MaxValue ? double.NaN : BitConverter.Int64BitsToDouble(keys[k] < 0 ? keys[k] ^ long.MaxValue : keys[k]);
			}

			// Merging, from runs of one on: stable, whatever the function says.
			static bool SortBy(Runtime r, JsFunction f, ref double[] items, Value[] values = null)
			{
				int own, length = items.Length;
				var other = new double[length];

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
								r.Stack[own + 1] = values != null ? values[(int)items[left]] : Value.Of(items[left]);
								r.Stack[own + 2] = values != null ? values[(int)items[right]] : Value.Of(items[right]);

								if (!r.Call(f, own, 2, own) || !r.ToNumber(ref r.Stack[own], out order) || !r.Work(1))
									return false;

								takesRight = order > 0;
							}

							other[k] = takesRight ? items[right++] : items[left++];
						}
					}

					double[] sorted = other;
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
					return r.Fail("RangeError", "Start offset " + r.NumberText(from) + " is outside the bounds of the buffer");

				Value wanted = r.Argument(at, count, 2);

				if (!wanted.IsUndefined && !Index(r, wanted, "DataView length", out length) || !IsAttached(r, buffer))
					return false;

				if (length < 0 && buffer.Most < 0)
					length = buffer.Bytes.Length - from;

				if (from > buffer.Bytes.Length || length >= 0 && from + length > buffer.Bytes.Length)
					return r.Fail("RangeError", "Invalid DataView length " + r.NumberText(length));

				// Reading it can have changed the buffer.
				if (!r.ReadPrototype(m_DataProto, target) || !IsAttached(r, buffer))
					return false;

				if (from + Math.Max(length, 0) > buffer.Bytes.Length)
					return r.Fail("RangeError", "Invalid DataView length " + r.NumberText(length));

				r.Charge(PlainObject.Bytes + TypedView.Size);
				return r.Return(to, new PlainObject(m_DataShape) { Data = new DataView { Buffer = buffer, Offset = (int)from, Count = (int)length } });
			}

			void SetupData(Runtime runtime)
			{
				DataGetter(runtime, "buffer", (r, v) => ObjectOf(r, v.Buffer));
				DataGetter(runtime, "byteLength", (r, v) => Value.Of(v.IsOut ? 0.0 : v.Length));
				DataGetter(runtime, "byteOffset", (r, v) => Value.Of(v.IsOut ? 0.0 : v.Offset));
				runtime.Define(m_DataProto, runtime.SymbolToStringTag, Flags.Configurable, Value.Of("DataView"));

				for (ElementType type = 0; type < ElementType.BigInt64; type++)
					if (type != ElementType.Uint8Clamped)
						SetupAccess(runtime, type);
			}

			void SetupAccess(Runtime runtime, ElementType type)
			{
				string name = s_Names[(int)type].Substring(0, s_Names[(int)type].Length - 5);
				runtime.Method(m_DataProto, "get" + name, 1, (r, at, n, to) => Access(r, at, n, to, type, false));
				runtime.Method(m_DataProto, "set" + name, 2, (r, at, n, to) => Access(r, at, n, to, type, true));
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
				BigInt n = null;

				if (view == null)
					return r.FailType("this is not a DataView");

				if (!Index(r, r.Argument(at, count, 0), "offset", out index) || writes && !(isBig ? r.BigInts.ToBigInt(r.Argument(at, count, 1), out n) : r.NumberArgument(at, count, 1, out d)))
					return false;

				bool little = r.Argument(at, count, writes ? 2 : 1).Truthy;

				if (view.IsOut)
					return r.FailType("the buffer of the DataView is detached or too short");

				if (index + (1 << Numbers.ShiftOf(type)) > view.Length)
					return r.Fail("RangeError", "Offset is outside the bounds of the DataView");

				if (isBig && writes)
					Numbers.Set64(view.Buffer.Bytes, view.Offset + (int)index, little, n.Bits);
				else if (isBig)
					return r.Return(to, Value.Of(Tag.BigInt, r.BigInts.FromBits(Numbers.Get64(view.Buffer.Bytes, view.Offset + (int)index, little), type == ElementType.BigInt64)));
				else if (writes)
					Numbers.Set(view.Buffer.Bytes, view.Offset + (int)index, type, little, d);
				else
					d = Numbers.Get(view.Buffer.Bytes, view.Offset + (int)index, type, little);

				return r.Return(to, writes ? Value.Undefined : Value.Of(d));
			}
		}
	}
}
#else // left out
using System;

namespace JsEngine
{
	static partial class Library
	{
		public static class Buffers
		{
			public static void Install(Runtime runtime) { }
		}
	}

	enum ElementType : byte { Int8, Uint8, Uint8Clamped, Int16, Uint16, Int32, Uint32, Float16, Float32, Float64, BigInt64, BigUint64 }

	sealed class ByteBuffer : IHeld
	{
		public readonly byte[] Bytes = null;
		public readonly bool IsDetached = false;
		public readonly int Most = -1;
		public void Visit(MemoryMeter meter) { }
	}

	abstract class TypedView : ElementView
	{
		TypedView() : base(ElementType.Int8, null, 0, 0, 0, null) { }
	}

	sealed class DataView
	{
		public readonly ByteBuffer Buffer = null;
		public readonly int Offset = 0, Length = 0;
		public readonly bool IsOut = true;
	}

	sealed partial class Runtime
	{
		public bool ViewBytes(byte[] bytes, int offset, int count, out Value view) { throw new NotSupportedException(LeftOut.Why("a typed array", LeftOut.TypedArrays)); }

		public static bool BytesOf(Value v, out byte[] bytes, out int offset, out int count)
		{
			bytes = null;
			offset = count = 0;
			return false;
		}
	}
}
#endif
