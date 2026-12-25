using System;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The VM's own representation of a Lua value: a 24-byte struct kept on the value stack, in locals and
	/// in upvalues, so arithmetic, comparisons and variable traffic allocate nothing. <see cref="DynValue"/>
	/// stays the public type and is created only where a value leaves the VM (C# functions, tables, the
	/// host API, the debugger).
	///
	/// Number and Boolean keep their payload in <see cref="Number"/> (a boolean as 0 or 1) and null in
	/// <see cref="Object"/>. String, Function (a <see cref="Closure"/>), ClrFunction, Table, UserData and
	/// Thread keep the object itself. Tuple, TailCallRequest and YieldRequest keep the
	/// <see cref="DynValue"/> that carries them, except the generic for's iterator state, a Tuple whose
	/// object is a <see cref="LuaValue"/>[3], and the '...' of a running function, a Tuple whose object is
	/// the <see cref="ValueStack"/> that holds the values (<see cref="ValueStack.VarArgs"/>).
	/// default(LuaValue) is nil.
	///
	/// The design follows Lua-CSharp's LuaValue and WattleScript's struct DynValue on MoonSharp's own code
	/// (ideas only):
	/// https://github.com/nuskey8/Lua-CSharp/blob/a8d84c7c5e858a6118e2a9747f08856f5224793a/src/Lua/LuaValue.cs#L23-L37
	/// https://github.com/WattleScript/wattlescript/commit/abbf807d0aa013a1cfc2292b7be02d23a04886b1
	/// </summary>
#if !MOONSHARP_COMPACT_VALUES
	[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
#endif
	internal struct LuaValue
	{
#if MOONSHARP_COMPACT_VALUES
		// For builds that run where a reference has four bytes (ARMv7): no explicit layout, so a value takes
		// 16 bytes there and not 24. The integer is in the bits of the number, which costs a move between two
		// kinds of registers at each use. Not for 32-bit x86: its x87 registers can change such bits.
		public object Object;
		public double Number;
		public DataType Type;

		public long Integer
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get { return System.BitConverter.DoubleToInt64Bits(Number); }
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			set { Number = System.BitConverter.Int64BitsToDouble(value); }
		}
#else
		[System.Runtime.InteropServices.FieldOffset(0)] public object Object;
		[System.Runtime.InteropServices.FieldOffset(8)] public double Number;
		[System.Runtime.InteropServices.FieldOffset(8)] public long Integer;
		[System.Runtime.InteropServices.FieldOffset(16)] public DataType Type;
#endif

		/// <summary>
		/// The type of a number of the integer subtype, which only scripts of Lua 5.3 and later and
		/// <see cref="DynValue.NewInteger"/> create. It is not a member of <see cref="DataType"/>: the public
		/// type of an integer is Number (<see cref="TypeMask"/>). The value is in <see cref="Integer"/>, which
		/// shares its bytes with <see cref="Number"/>; a test for DataType.Number therefore finds floats only.
		/// </summary>
		public const DataType IntegerType = (DataType)(16 | (int)DataType.Number);
		public const int TypeMask = 15;

#if ENABLE_IL2CPP
		// Not fields: il2cpp asks in each method of a class with static fields whether the class is initialized. Those
		// questions were 9% of the instructions of a script.
		public static LuaValue Nil { get { return default(LuaValue); } }
		public static LuaValue Void { get { return new LuaValue() { Type = DataType.Void }; } }
		public static LuaValue True { get { return new LuaValue() { Type = DataType.Boolean, Number = 1 }; } }
		public static LuaValue False { get { return new LuaValue() { Type = DataType.Boolean, Number = 0 }; } }
#else
		public static readonly LuaValue Nil = default(LuaValue);
		public static readonly LuaValue Void = new LuaValue() { Type = DataType.Void };
		public static readonly LuaValue True = new LuaValue() { Type = DataType.Boolean, Number = 1 };
		public static readonly LuaValue False = new LuaValue() { Type = DataType.Boolean, Number = 0 };
#endif

		/// <summary>
		/// Object = value, for every slot that a script writes to often. Unity's incremental garbage collector, which is
		/// on by default, has to hear of each reference that is stored: il2cpp puts a call after the store that marks the
		/// page with an atomic instruction (a write barrier). It does so for null too, and for each copy of a LuaValue,
		/// also of a number. That took 40% of the time of a script. So look first: most stores put null where
		/// null is, and a store of what is there already needs no mark. Other runtimes make cheaper barriers.
		/// Copy a LuaValue into a slot with Set, not with an assignment; into a local variable an assignment is free.
		/// <c>VmLoops/barriers.sh</c> counts what is left.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void StoreObject(object value)
		{
			if (WriteBarrier.IsFree || !ReferenceEquals(Object, value))
				Object = value;
		}

		/// <summary>
		/// Stores another object, with its write barrier, and is true: the last call of a method that returns true.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		public bool Replace(object value)
		{
			Object = value;
			return true;
		}

		/// <summary>
		/// This slot = value, as <see cref="StoreObject"/> says.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Set(ref LuaValue value)
		{
#if ENABLE_IL2CPP
			StoreObject(value.Object);
			Number = value.Number;
			Type = value.Type;
#else
			this = value;
#endif
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Set(LuaValue value)
		{
#if ENABLE_IL2CPP
			Set(ref value);
#else
			this = value;
#endif
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetNil()
		{
#if ENABLE_IL2CPP
			StoreObject(null);
			Number = 0;
			Type = DataType.Nil;
#else
			this = Nil;
#endif
		}

		/// <summary>
		/// Makes this slot the value of a local whose variable is not declared yet or went out of scope: a nil
		/// whose number is 1. Only the debugger and symbol lookup tell it from nil, to skip locals that are
		/// not in scope. Every call and every block writes it.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetUndeclared()
		{
			if (WriteBarrier.IsFree || Object != null)
				Object = null;

			Number = 1;
			Type = DataType.Nil;
		}

		public bool IsUndeclared
		{
			get { return Type == DataType.Nil && Number == 1; }
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static LuaValue FromNumber(double number)
		{
#if ENABLE_IL2CPP
			// il2cpp marks v.Object = null too. Mono makes a detour for default(LuaValue).
			LuaValue v = default(LuaValue);
#else
			LuaValue v;
			v.Object = null;
#if !MOONSHARP_COMPACT_VALUES
			v.Integer = 0; // the same eight bytes as Number: the compiler wants every field assigned
#endif
#endif
			v.Number = number;
			v.Type = DataType.Number;
			return v;
		}

		/// <summary>
		/// Makes this slot a number. Storing field by field writes the slot once, without the copies that
		/// assigning FromNumber costs on Mono.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetNumber(double number)
		{
			if (WriteBarrier.IsFree || Object != null)
				Object = null;

			Number = number;
			Type = DataType.Number;
		}

		/// <summary>
		/// Makes this slot an integer, as <see cref="SetNumber"/> does.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetInteger(long number)
		{
			if (WriteBarrier.IsFree || Object != null)
				Object = null;

			Integer = number;
			Type = IntegerType;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static LuaValue FromInteger(long number)
		{
#if ENABLE_IL2CPP
			LuaValue v = default(LuaValue);
#else
			LuaValue v;
			v.Object = null;
			v.Number = 0; // the same eight bytes as Integer: the compiler wants every field assigned
			v.Type = IntegerType;
#endif
			v.Integer = number;
			v.Type = IntegerType;
			return v;
		}

		/// <summary>
		/// Makes this slot a boolean, as <see cref="SetNumber"/> does.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetBoolean(bool value)
		{
			if (WriteBarrier.IsFree || Object != null)
				Object = null;

			Number = value ? 1 : 0;
			Type = DataType.Boolean;
		}

		/// <summary>
		/// This slot = FromObject(type, value), without a LuaValue in between, whose field has a write barrier too.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void SetObject(DataType type, object value)
		{
			StoreObject(value);
			Number = 0;
			Type = type;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public static LuaValue FromBoolean(bool value)
		{
			return value ? True : False;
		}

		public static LuaValue FromObject(DataType type, object obj)
		{
			LuaValue v = default(LuaValue);
			v.Object = obj;
			v.Number = 0;
			v.Type = type;
			return v;
		}

		public static LuaValue FromString(string str)
		{
			return FromObject(DataType.String, str);
		}

		/// <summary>
		/// The value a <see cref="DynValue"/> holds (a copy: changing either does not change the other).
		/// </summary>
		public static LuaValue FromDynValue(DynValue value)
		{
			return value.ToLuaValue();
		}

		/// <summary>
		/// A read-only <see cref="DynValue"/> for this value. Nil, booleans and small integers come from
		/// shared instances; other values allocate.
		/// </summary>
		public DynValue ToDynValue()
		{
			return DynValue.FromLuaValue(ref this);
		}

		public string String { get { return Object as string; } }
		public Table Table { get { return Object as Table; } }
		public Closure Function { get { return Object as Closure; } }
		public CallbackFunction Callback { get { return Object as CallbackFunction; } }
		public UserData UserData { get { return Object as UserData; } }

		/// <summary>
		/// The values of a Tuple, TailCallRequest or YieldRequest that came from a <see cref="DynValue"/>.
		/// </summary>
		public DynValue TupleValue { get { return Object as DynValue; } }

		/// <summary>
		/// Whether this is one value: not a list of them (Tuple) and not the result of a call without results.
		/// </summary>
		public bool IsSingle
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get { return Type != DataType.Tuple && Type != DataType.Void; }
		}

		public bool IsNil()
		{
			return Type == DataType.Nil || Type == DataType.Void;
		}

		public bool IsNotNil()
		{
			return Type != DataType.Nil && Type != DataType.Void;
		}

		/// <summary>
		/// The first value of a tuple (void for an empty one); any other value itself.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public LuaValue ToScalar()
		{
			if (Type != DataType.Tuple)
				return this;

			ValueStack stack = Object as ValueStack;

			// By reference, see ValueStack.VarArg.
			if (stack != null)
				return stack.VarArg(Number, 0);

			DynValue[] values = ((DynValue)Object).Tuple;

			if (values.Length == 0)
				return Void;

			return values[0].ToScalar().ToLuaValue();
		}

		/// <summary>
		/// False for false, nil and void; true for everything else (call on a scalar).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public bool CastToBool()
		{
			if (Type == DataType.Boolean)
				return Number != 0;

			return Type != DataType.Nil && Type != DataType.Void;
		}

		/// <summary>
		/// The number, or a string that reads as a Lua numeral; null otherwise (call on a scalar).
		/// </summary>
		public double? CastToNumber()
		{
			if (Type == DataType.Number)
				return Number;

			if (Type == IntegerType)
				return Integer;

			if (Type == DataType.String)
			{
				double num;
				if (CoreLib.BasicModule.TryParseLuaNumber((string)Object, out num))
					return num;
			}

			return null;
		}

		/// <summary>
		/// The string, or a number as text; null otherwise (call on a scalar).
		/// </summary>
		public string CastToString()
		{
			if (Type == DataType.String)
				return (string)Object;

			if (Type == DataType.Number)
				return NumberFormatting.ToLua52String(Number);

			if (Type == IntegerType)
				return LuaInteger.ToString(Integer);

			return null;
		}

		/// <summary>
		/// Raw equality, as <see cref="DynValue.Equals(object)"/> defines it: nil equals void, numbers,
		/// strings and booleans by value, userdata by descriptor and object, everything else by reference.
		/// </summary>
		public static bool RawEquals(ref LuaValue a, ref LuaValue b)
		{
			if (a.Type != b.Type)
			{
				// An integer and a float are equal when they have the same value (Lua 5.3 and later).
				if (a.Type == IntegerType)
					return b.Type == DataType.Number && LuaInteger.Equals(a.Integer, b.Number);

				if (b.Type == IntegerType)
					return a.Type == DataType.Number && LuaInteger.Equals(b.Integer, a.Number);

				return (a.Type == DataType.Nil && b.Type == DataType.Void) || (a.Type == DataType.Void && b.Type == DataType.Nil);
			}

			switch (a.Type)
			{
				case DataType.Nil:
				case DataType.Void:
					return true;
				case DataType.Boolean:
				case DataType.Number:
					return a.Number == b.Number;
				case IntegerType:
					return a.Integer == b.Integer;
				case DataType.String:
					return (string)a.Object == (string)b.Object;
				case DataType.UserData:
					{
						UserData ud1 = (UserData)a.Object;
						UserData ud2 = (UserData)b.Object;

						if (ud1 == null || ud2 == null)
							return false;

						if (ud1.Descriptor != ud2.Descriptor)
							return false;

						if (ud1.Object == null && ud2.Object == null)
							return true;

						if (ud1.Object != null && ud2.Object != null)
							return ud1.Object.Equals(ud2.Object);

						return false;
					}
				case DataType.Tuple:
				case DataType.TailCallRequest:
					return ReferenceEquals(TupleArray(ref a), TupleArray(ref b));
				default:
					return ReferenceEquals(a.Object, b.Object);
			}
		}

		static object TupleArray(ref LuaValue v)
		{
			DynValue d = v.Object as DynValue;
			return d != null ? (object)d.Tuple : v.Object;
		}

		public override string ToString()
		{
			return ToDynValue().ToString();
		}
	}
}
