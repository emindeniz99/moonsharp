using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A class representing a value in a Lua/MoonSharp script.
	/// </summary>
#if !MOONSHARP_COMPACT_VALUES
	[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
#endif
	public sealed class DynValue
	{
		static int s_RefIDCounter = 0;

		// 40 bytes on 64-bit runtimes: the object, the number, the reference id, the type as a byte and the
		// read-only flag. The reference id is assigned on first read, so creating a value writes no shared
		// counter, and the hash code is computed when asked instead of cached.
		// An integer (Lua 5.5 scripts only) shares the eight bytes of the number and has its own type code,
		// which Type reports as Number. The fields overlap, as in LuaValue, so that an integer never passes
		// through a floating-point register.
#if MOONSHARP_COMPACT_VALUES
		private object m_Object;
		private double m_Number;
		private int m_RefID;
		private byte m_TypeCode;
		private bool m_ReadOnly;

		private long m_Integer
		{
			get { return BitConverter.DoubleToInt64Bits(m_Number); }
			set { m_Number = BitConverter.Int64BitsToDouble(value); }
		}
#else
		[System.Runtime.InteropServices.FieldOffset(0)] private object m_Object;
		[System.Runtime.InteropServices.FieldOffset(8)] private double m_Number;
		[System.Runtime.InteropServices.FieldOffset(8)] private long m_Integer;
		[System.Runtime.InteropServices.FieldOffset(16)] private int m_RefID;
		[System.Runtime.InteropServices.FieldOffset(20)] private byte m_TypeCode;
		[System.Runtime.InteropServices.FieldOffset(21)] private bool m_ReadOnly;
#endif

		private DataType m_Type
		{
			get { return (DataType)m_TypeCode; }
			set { m_TypeCode = (byte)value; }
		}


		/// <summary>
		/// Gets a unique reference identifier, assigned the first time it is read. This is guaranteed to be
		/// unique only for dynvalues created in a single thread as it's not thread-safe.
		/// </summary>
		public int ReferenceID
		{
			get
			{
				if (m_RefID == 0)
					m_RefID = ++s_RefIDCounter;

				return m_RefID;
			}
		}

		/// <summary>
		/// Gets the type of the value.
		/// </summary>
		public DataType Type { get { return (DataType)(m_TypeCode & Execution.VM.LuaValue.TypeMask); } }
		/// <summary>
		/// Gets the function (valid only if the <see cref="Type"/> is <see cref="DataType.Function"/>)
		/// </summary>
		public Closure Function { get { return m_Object as Closure; } }
		/// <summary>
		/// Gets the numeric value (valid only if the <see cref="Type"/> is <see cref="DataType.Number"/>)
		/// </summary>
		public double Number { get { return m_TypeCode != (byte)Execution.VM.LuaValue.IntegerType ? m_Number : (double)m_Integer; } }
		// The number of a value that is not an integer, without the test that Number makes.
		internal double Float { get { return m_Number; } }
		/// <summary>
		/// Whether the value is a number of the integer subtype. Only scripts of Lua 5.3 and later
		/// (<see cref="ScriptOptions.LanguageVersion"/>) and <see cref="NewInteger"/> create such numbers.
		/// </summary>
		public bool IsInteger { get { return m_TypeCode == (byte)Execution.VM.LuaValue.IntegerType; } }
		/// <summary>
		/// Gets the value of an integer, or of a float that has the value of one (<c>3.0</c>). A float with a
		/// fraction, beyond 64 bits or not a number throws <see cref="InvalidOperationException"/>, as
		/// <c>math.tointeger</c> gives nil for it; a value that is no number gives 0, as <see cref="Number"/> does.
		/// </summary>
		public long Integer
		{
			get
			{
				long integer;

				if (m_TypeCode == (byte)Execution.VM.LuaValue.IntegerType || Type != DataType.Number)
					return m_Integer;

				if (!Execution.VM.LuaInteger.TryFromDouble(m_Number, out integer))
					throw new InvalidOperationException("number has no integer representation");

				return integer;
			}
		}
		/// <summary>
		/// Gets the values in the tuple (valid only if the <see cref="Type"/> is Tuple).
		/// This field is currently also used to hold arguments in values whose <see cref="Type"/> is <see cref="DataType.TailCallRequest"/>.
		/// </summary>
		public DynValue[] Tuple { get { return m_Object as DynValue[]; } }
		/// <summary>
		/// Gets the coroutine handle. (valid only if the <see cref="Type"/> is Thread).
		/// </summary>
		public Coroutine Coroutine { get { return m_Object as Coroutine; } }
		/// <summary>
		/// Gets the table (valid only if the <see cref="Type"/> is <see cref="DataType.Table"/>)
		/// </summary>
		public Table Table { get { return m_Object as Table; } }
		/// <summary>
		/// Gets the boolean value (valid only if the <see cref="Type"/> is <see cref="DataType.Boolean"/>)
		/// </summary>
		public bool Boolean { get { return Number != 0; } }
		/// <summary>
		/// Gets the string value (valid only if the <see cref="Type"/> is <see cref="DataType.String"/>)
		/// </summary>
		public string String { get { return m_Object as string; } }
		/// <summary>
		/// Gets the CLR callback (valid only if the <see cref="Type"/> is <see cref="DataType.ClrFunction"/>)
		/// </summary>
		public CallbackFunction Callback { get { return m_Object as CallbackFunction; } }
		/// <summary>
		/// Gets the tail call data.
		/// </summary>
		public TailCallData TailCallData { get { return m_Object as TailCallData; } }
		/// <summary>
		/// Gets the yield request data.
		/// </summary>
		public YieldRequest YieldRequest { get { return m_Object as YieldRequest; } }
		/// <summary>
		/// Gets the tail call data.
		/// </summary>
		public UserData UserData { get { return m_Object as UserData; } }

		/// <summary>
		/// Returns true if this instance is write protected.
		/// </summary>
		public bool ReadOnly { get { return m_ReadOnly; } }



		/// <summary>
		/// Creates a new writable value initialized to Nil.
		/// </summary>
		public static DynValue NewNil()
		{
			return new DynValue();
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified boolean.
		/// </summary>
		public static DynValue NewBoolean(bool v)
		{
			return new DynValue()
			{
				m_Number = v ? 1 : 0,
				m_Type = DataType.Boolean,
			};
		}

		/// <summary>
		/// Returns the shared read-only <see cref="True"/> or <see cref="False"/> instance, without allocating.
		/// For values the VM produces; <see cref="NewBoolean"/> stays writable for hosts.
		/// </summary>
		internal static DynValue FromBoolean(bool v)
		{
			return v ? True : False;
		}

		/// <summary>
		/// The VM's struct form of this value (see <see cref="Execution.VM.LuaValue"/>).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal Execution.VM.LuaValue ToLuaValue()
		{
			Execution.VM.LuaValue v = default(Execution.VM.LuaValue);
			v.Type = m_Type;
			v.Integer = m_Integer;

			if (m_Type == DataType.Tuple || m_Type == DataType.TailCallRequest || m_Type == DataType.YieldRequest)
				v.Object = this;
			else
				v.Object = m_Object;

			return v;
		}

		/// <summary>
		/// Whether this may be or hold an integer, which a Lua 5.2 script does not get as it is: an integer, a tuple, or a table,
		/// if that one has no script.
		/// </summary>
		internal bool NeedsEntering
		{
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			get
			{
				// The first comparison is all that nil, a boolean, a float, a string and a function pay.
				return m_TypeCode >= (byte)DataType.Table && ((1 << m_TypeCode) & (1 << (int)Execution.VM.LuaValue.IntegerType | 1 << (int)DataType.Tuple | 1 << (int)DataType.Table)) != 0
					&& (m_TypeCode != (byte)DataType.Table || ((Table)m_Object).OwnerScript == null);
			}
		}

		private static void EnterScript(ref Execution.VM.LuaValue v, Script script)
		{
			if (v.Type == DataType.Table)
				((Table)v.Object).EnterScript(script);
			else if (v.Type == Execution.VM.LuaValue.IntegerType && !Script.HasIntegers(script))
				v.SetNumber(v.Integer);
		}

		/// <summary>
		/// As <see cref="ToLuaValue()"/>, for a value that C# code gives to a script: a Lua 5.2 script has no integers
		/// (<see cref="NewNumber(int)"/>), so it gets a float. Every value of a host has to enter this way: the VM of a
		/// Lua 5.2 script would compute with the integer. The items of a tuple are converted where the VM takes them out.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal Execution.VM.LuaValue ToLuaValue(Script script)
		{
			Execution.VM.LuaValue v = ToLuaValue();

			if (NeedsEntering)
				EnterScript(ref v, script);

			return v;
		}

		// Read-only instances for the integers -256..4095, the numbers scripts produce most (counters,
		// indices, small arithmetic), so handing them out of the VM does not allocate. Jint caches its
		// JsNumber values the same way:
		// https://github.com/sebastienros/jint/blob/9ec2352c222dff6b7bff806d16b087cf0f1e6384/Jint/Native/JsNumber.cs#L21-L47
		const int SMALL_INT_MIN = -256;
		const int SMALL_INT_MAX = 4095;
		// Each is made when it is needed first: all of them were a fifth of the first Script of a game, and 240 KB.
		static readonly DynValue[] s_SmallInts = new DynValue[SMALL_INT_MAX - SMALL_INT_MIN + 1];

		static DynValue ShareSmall(DynValue[] shared, int index, DynValue value)
		{
			value.m_ReadOnly = true;
			System.Threading.Volatile.Write(ref shared[index], value);
			return value;
		}

		/// <summary>
		/// Whether <see cref="FromNumber"/> returns a shared instance for <paramref name="num"/>.
		/// </summary>
		internal static bool IsSharedNumber(double num)
		{
			return num >= SMALL_INT_MIN && num <= SMALL_INT_MAX && (int)num == num
				&& (num != 0 || BitConverter.DoubleToInt64Bits(num) == 0);
		}

		/// <summary>
		/// A read-only number value, shared for small integers (not for -0, which must stay -0).
		/// </summary>
		internal static DynValue FromNumber(double num)
		{
			if (IsSharedNumber(num))
			{
				int index = (int)num - SMALL_INT_MIN;
				return s_SmallInts[index] ?? ShareSmall(s_SmallInts, index, NewNumber(num));
			}

			return new DynValue() { m_Number = num, m_Type = DataType.Number, m_ReadOnly = true };
		}

		/// <summary>
		/// A read-only <see cref="DynValue"/> holding the VM value <paramref name="v"/>.
		/// </summary>
		internal static DynValue FromLuaValue(ref Execution.VM.LuaValue v)
		{
			switch (v.Type)
			{
				case DataType.Nil:
					return Nil;
				case DataType.Void:
					return Void;
				case DataType.Boolean:
					return v.Number != 0 ? True : False;
				case DataType.Number:
					return FromNumber(v.Number);
				case Execution.VM.LuaValue.IntegerType:
					return FromInteger(v.Integer);
				case DataType.Tuple:
				case DataType.TailCallRequest:
				case DataType.YieldRequest:
					{
						DynValue d = v.Object as DynValue;

						if (d != null)
							return d;

						// The '...' of a running function.
						Execution.VM.ValueStack stack = v.Object as Execution.VM.ValueStack;

						if (stack != null)
							return stack.VarArgsToDynValue(v.Number);

						// The generic for's iterator state.
						Execution.VM.LuaValue[] values = (Execution.VM.LuaValue[])v.Object;
						DynValue[] tuple = new DynValue[values.Length];

						for (int i = 0; i < values.Length; i++)
							tuple[i] = values[i].ToDynValue();

						return new DynValue() { m_Object = tuple, m_Type = DataType.Tuple, m_ReadOnly = true };
					}
				default:
					return new DynValue() { m_Object = v.Object, m_Type = v.Type, m_ReadOnly = true };
			}
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified number: a float in a Lua 5.5 script, also when it is
		/// whole. For an integer see <see cref="NewNumber(long)"/>, which C# picks for an int, a long and what is smaller.
		/// </summary>
		public static DynValue NewNumber(double num)
		{
			return new DynValue()
			{
				m_Number = num,
				m_Type = DataType.Number,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified integer: a number of the integer subtype
		/// of Lua 5.3 and later, exact over all 64 bits. A Lua 5.2 script, which has no such subtype, gets the
		/// number as a double.
		/// </summary>
		public static DynValue NewNumber(int num)
		{
			return NewInteger(num);
		}

		/// <inheritdoc cref="NewNumber(int)"/>
		public static DynValue NewNumber(long num)
		{
			return NewInteger(num);
		}

		/// <inheritdoc cref="NewNumber(int)"/>
		public static DynValue NewInteger(long num)
		{
			return new DynValue()
			{
				m_Integer = num,
				m_Type = Execution.VM.LuaValue.IntegerType,
			};
		}

		// Read-only integers, shared for the same range as the numbers of FromNumber.
		static readonly DynValue[] s_SmallIntegers = new DynValue[SMALL_INT_MAX - SMALL_INT_MIN + 1];

		/// <summary>
		/// A read-only integer value, shared for small ones.
		/// </summary>
		internal static DynValue FromInteger(long num)
		{
			if (num >= SMALL_INT_MIN && num <= SMALL_INT_MAX)
			{
				int index = (int)num - SMALL_INT_MIN;
				return s_SmallIntegers[index] ?? ShareSmall(s_SmallIntegers, index, NewInteger(num));
			}

			return new DynValue() { m_Integer = num, m_Type = Execution.VM.LuaValue.IntegerType, m_ReadOnly = true };
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified string. A null reference gives the empty
		/// string: a string value without a string failed wherever the VM, a table or the library read it.
		/// </summary>
		public static DynValue NewString(string str)
		{
			return new DynValue()
			{
				m_Object = str ?? string.Empty,
				m_Type = DataType.String,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified StringBuilder.
		/// </summary>
		public static DynValue NewString(StringBuilder sb)
		{
			return new DynValue()
			{
				m_Object = sb.ToString(),
				m_Type = DataType.String,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified string using String.Format like syntax
		/// </summary>
		public static DynValue NewString(string format, params object[] args)
		{
			return new DynValue()
			{
				m_Object = string.Format(format, args),
				m_Type = DataType.String,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified coroutine.
		/// Internal use only, for external use, see Script.CoroutineCreate
		/// </summary>
		/// <param name="coroutine">The coroutine object.</param>
		/// <returns></returns>
		public static DynValue NewCoroutine(Coroutine coroutine)
		{
			return new DynValue()
			{
				m_Object = coroutine,
				m_Type = DataType.Thread
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified closure (function).
		/// </summary>
		public static DynValue NewClosure(Closure function)
		{
			return new DynValue()
			{
				m_Object = function,
				m_Type = DataType.Function,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified CLR callback.
		/// </summary>
		public static DynValue NewCallback(Func<ScriptExecutionContext, CallbackArguments, DynValue> callBack, string name = null)
		{
			return new DynValue()
			{
				m_Object = new CallbackFunction(callBack, name),
				m_Type = DataType.ClrFunction,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified CLR callback.
		/// See also CallbackFunction.FromDelegate and CallbackFunction.FromMethodInfo factory methods.
		/// </summary>
		public static DynValue NewCallback(CallbackFunction function)
		{
			return new DynValue()
			{
				m_Object = function,
				m_Type = DataType.ClrFunction,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to the specified table.
		/// </summary>
		public static DynValue NewTable(Table table)
		{
			return new DynValue()
			{
				m_Object = table,
				m_Type = DataType.Table,
			};
		}

		/// <summary>
		/// Creates a new writable value initialized to an empty prime table (a 
		/// prime table is a table made only of numbers, strings, booleans and other
		/// prime tables).
		/// </summary>
		public static DynValue NewPrimeTable()
		{
			return NewTable(new Table(null));
		}

		/// <summary>
		/// Creates a new writable value initialized to an empty table.
		/// </summary>
		public static DynValue NewTable(Script script)
		{
			return NewTable(new Table(script));
		}

		/// <summary>
		/// Creates a new writable value initialized to with array contents.
		/// </summary>
		public static DynValue NewTable(Script script, params DynValue[] arrayValues)
		{
			return NewTable(new Table(script, arrayValues));
		}

		/// <summary>
		/// Creates a new request for a tail call. This is the preferred way to execute Lua/MoonSharp code from a callback,
		/// although it's not always possible to use it. When a function (callback or script closure) returns a
		/// TailCallRequest, the bytecode processor immediately executes the function contained in the request.
		/// By executing script in this way, a callback function ensures it's not on the stack anymore and thus a number
		/// of functionality (state savings, coroutines, etc) keeps working at full power.
		/// </summary>
		/// <param name="tailFn">The function to be called.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		public static DynValue NewTailCallReq(DynValue tailFn, params DynValue[] args)
		{
			return new DynValue()
			{
				m_Object = new TailCallData()
				{
					Args = args,
					Function = tailFn,
				},
				m_Type = DataType.TailCallRequest,
			};
		}

		/// <summary>
		/// Creates a new request for a tail call. This is the preferred way to execute Lua/MoonSharp code from a callback,
		/// although it's not always possible to use it. When a function (callback or script closure) returns a
		/// TailCallRequest, the bytecode processor immediately executes the function contained in the request.
		/// By executing script in this way, a callback function ensures it's not on the stack anymore and thus a number
		/// of functionality (state savings, coroutines, etc) keeps working at full power.
		/// </summary>
		/// <param name="tailCallData">The data for the tail call.</param>
		/// <returns></returns>
		public static DynValue NewTailCallReq(TailCallData tailCallData)
		{
			return new DynValue()
			{
				m_Object = tailCallData,
				m_Type = DataType.TailCallRequest,
			};
		}



		/// <summary>
		/// Creates a new request for a yield of the current coroutine.
		/// </summary>
		/// <param name="args">The yield arguments.</param>
		/// <returns></returns>
		public static DynValue NewYieldReq(DynValue[] args)
		{
			return new DynValue()
			{
				m_Object = new YieldRequest() { ReturnValues = args },
				m_Type = DataType.YieldRequest,
			};
		}

		/// <summary>
		/// Creates a new request for a yield of the current coroutine.
		/// </summary>
		/// <param name="args">The yield arguments.</param>
		/// <returns></returns>
		internal static DynValue NewForcedYieldReq()
		{
			return new DynValue()
			{
				m_Object = new YieldRequest() { Forced = true },
				m_Type = DataType.YieldRequest,
			};
		}

		/// <summary>
		/// A request to suspend the coroutine until <paramref name="awaitable"/> is done: what
		/// <see cref="ScriptExecutionContext.Await(ScriptAwaitable)"/> returns for work that is not.
		/// </summary>
		internal static DynValue NewAwaitReq(ScriptAwaitable awaitable)
		{
			return new DynValue()
			{
				m_Object = new YieldRequest() { Forced = true, Awaited = awaitable },
				m_Type = DataType.YieldRequest,
			};
		}

		/// <summary>
		/// Creates a new tuple initialized to the specified values. No values give <see cref="Void"/>, the
		/// empty result of a function that returns nothing, so <c>select('#', f())</c> is 0 for a C#
		/// function that returns <c>NewTuple()</c>, as in Lua.
		/// </summary>
		public static DynValue NewTuple(params DynValue[] values)
		{
			if (values.Length == 0)
				return DynValue.Void;

			if (values.Length == 1)
				return values[0];

			return new DynValue()
			{
				m_Object = values,
				m_Type = DataType.Tuple,
			};
		}

		/// <summary>
		/// Creates a new tuple initialized to the specified values - which can be potentially other tuples.
		/// A last value that is <see cref="Void"/> (a call that returned nothing) adds no value.
		/// </summary>
		public static DynValue NewTupleNested(params DynValue[] values)
		{
			if (values.Length > 0 && values[values.Length - 1].Type == DataType.Void)
				Array.Resize(ref values, values.Length - 1);

			if (!values.Any(v => v.Type == DataType.Tuple))
				return NewTuple(values);

			if (values.Length == 1)
				return values[0];

			List<DynValue> vals = new List<DynValue>();

			foreach (var v in values)
			{
				if (v.Type == DataType.Tuple)
					vals.AddRange(v.Tuple);
				else
					vals.Add(v);
			}

			return new DynValue()
			{
				m_Object = vals.ToArray(),
				m_Type = DataType.Tuple,
			};
		}


		/// <summary>
		/// Creates a new userdata value
		/// </summary>
		public static DynValue NewUserData(UserData userData)
		{
			return new DynValue()
			{
				m_Object = userData,
				m_Type = DataType.UserData,
			};
		}

		/// <summary>
		/// Returns this value as readonly - eventually cloning it in the process if it isn't readonly to start with.
		/// </summary>
		public DynValue AsReadOnly()
		{
			if (ReadOnly)
				return this;
			else
			{
				return Clone(true);
			}
		}

		// The same for a value that nobody else has.
		internal DynValue MakeReadOnly()
		{
			m_ReadOnly = true;
			return this;
		}

		/// <summary>
		/// Clones this instance.
		/// </summary>
		/// <returns></returns>
		public DynValue Clone()
		{
			return Clone(this.ReadOnly);
		}

		/// <summary>
		/// Clones this instance, overriding the "readonly" status.
		/// </summary>
		/// <param name="readOnly">if set to <c>true</c> the new instance is set as readonly, or writeable otherwise.</param>
		/// <returns></returns>
		public DynValue Clone(bool readOnly)
		{
			DynValue v = new DynValue();
			v.m_Object = this.m_Object;
			v.m_Integer = this.m_Integer;
			v.m_Type = this.m_Type;
			v.m_ReadOnly = readOnly;
			return v;
		}

		/// <summary>
		/// Clones this instance, returning a writable copy.
		/// </summary>
		/// <exception cref="System.ArgumentException">Can't clone Symbol values</exception>
		public DynValue CloneAsWritable()
		{
			return Clone(false);
		}


		/// <summary>
		/// A preinitialized, readonly instance, equaling Void
		/// </summary>
		public static DynValue Void { get; private set; }
		/// <summary>
		/// A preinitialized, readonly instance, equaling Nil
		/// </summary>
		public static DynValue Nil { get; private set; }
		/// <summary>
		/// A preinitialized, readonly instance, equaling True
		/// </summary>
		public static DynValue True { get; private set; }
		/// <summary>
		/// A preinitialized, readonly instance, equaling False
		/// </summary>
		public static DynValue False { get; private set; }


		/// <summary>
		/// A read-only tuple of no values: the varargs of a call that passes none to '...'.
		/// </summary>
		internal static DynValue EmptyTuple { get; private set; }

		/// <summary>
		/// An empty argument list, shared by the calls that pass none.
		/// </summary>
		internal static readonly DynValue[] NoValues = new DynValue[0];

		static DynValue()
		{
			EmptyTuple = new DynValue() { m_Object = NoValues, m_Type = DataType.Tuple, m_ReadOnly = true };
			Nil = new DynValue() { m_Type = DataType.Nil }.AsReadOnly();
			Void = new DynValue() { m_Type = DataType.Void }.AsReadOnly();
			True = DynValue.NewBoolean(true).AsReadOnly();
			False = DynValue.NewBoolean(false).AsReadOnly();
		}


		/// <summary>
		/// What print writes for this value in a script of <paramref name="script"/>'s version of Lua: in Lua 5.5 a
		/// float always shows that it is one (<c>1.0</c>, <c>1e+100</c>, <c>-0.0</c>).
		/// </summary>
		public string ToPrintString(Script script)
		{
			if (m_TypeCode == (byte)DataType.Tuple)
				return string.Join("\t", Tuple.Select(t => t.ToPrintString(script)).ToArray());

			return IsLua55Float(script) ? NumberFormatting.ToLua55String(m_Number) : ToPrintStringPlain(script);
		}

		/// <summary>
		/// <see cref="ToDebugPrintString()"/> with the numbers as a script of <paramref name="script"/>'s version of Lua
		/// writes them.
		/// </summary>
		public string ToDebugPrintString(Script script)
		{
			return IsLua55Float(script) || m_TypeCode == (byte)DataType.Tuple ? ToPrintString(script) : ToDebugPrintString();
		}

		/// <summary>
		/// <see cref="CastToString()"/> as a script of <paramref name="script"/>'s version of Lua converts a number.
		/// </summary>
		public string CastToString(Script script)
		{
			DynValue rv = ToScalar();
			return rv.IsLua55Float(script) ? NumberFormatting.ToLua55String(rv.m_Number) : rv.CastToStringPlain();
		}

		// A float as a Lua 5.5 script writes it ("5.0"); a value without a script follows the default version.
		private bool IsLua55Float(Script script)
		{
			return m_TypeCode == (byte)DataType.Number && Script.RefusesFractions(script);
		}

		/// <summary>
		/// Returns a string which is what it's expected to be output by the print function applied to this value,
		/// in a script of the default version of Lua (<see cref="Script.DefaultOptions"/>): a value does not
		/// know its script. <see cref="ToPrintString(Script)"/> follows that script's version.
		/// </summary>
		public string ToPrintString()
		{
			return ToPrintString(null);
		}

		// The text for a Lua 5.2 script, and for every value but a float in a Lua 5.5 script. The script is the one that shows it.
		internal string ToPrintStringPlain(Script script = null)
		{
			if (this.m_Object != null && this.m_Object is RefIdObject)
			{
				RefIdObject refid = (RefIdObject)m_Object;

				string typeString = this.Type.ToLuaTypeString();

				if (m_Object is UserData)
				{
					UserData ud = (UserData)m_Object;

					// a file of the io module, whose ToString shows its number
					if (ud.Object is RefIdObject)
						((RefIdObject)ud.Object).NumberIn(script);

					string str = ud.Descriptor.AsString(ud.Object);
					if (str != null)
						return str;
				}

				return refid.FormatTypeString(typeString, script);
			}

			switch (Type)
			{
				case DataType.String:
					return String;
				case DataType.Number:
					return IsInteger ? Execution.VM.LuaInteger.ToString(m_Integer) : NumberFormatting.ToLua52String(m_Number);
				case DataType.Tuple:
					return string.Join("\t", Tuple.Select(t => t.ToPrintStringPlain()).ToArray());
				case DataType.TailCallRequest:
					return "(TailCallRequest -- INTERNAL!)";
				case DataType.YieldRequest:
					return "(YieldRequest -- INTERNAL!)";
				default:
					return ToString();
			}
		}

		/// <summary>
		/// Returns a string which is what it's expected to be output by debuggers.
		/// </summary>
		public string ToDebugPrintString()
		{
			if (this.m_Object != null && this.m_Object is RefIdObject)
			{
				RefIdObject refid = (RefIdObject)m_Object;

				string typeString = this.Type.ToLuaTypeString();

				if (m_Object is UserData)
				{
					UserData ud = (UserData)m_Object;
					return ud.Descriptor.Name;
				}

				return refid.FormatTypeString(typeString);
			}

			switch (Type)
			{
				case DataType.Tuple:
					return string.Join("\t", Tuple.Select(t => t.ToPrintStringPlain()).ToArray());
				case DataType.TailCallRequest:
					return "(TailCallRequest)";
				case DataType.YieldRequest:
					return "(YieldRequest)";
				default:
					return ToString();
			}
		}


		/// <summary>
		/// Returns a <see cref="System.String" /> that represents this instance.
		/// </summary>
		/// <returns>
		/// A <see cref="System.String" /> that represents this instance.
		/// </returns>
		public override string ToString()
		{
			switch (Type)
			{
				case DataType.Void:
					return "void";
				case DataType.Nil:
					return "nil";
				case DataType.Boolean:
					return Boolean.ToString().ToLower();
				case DataType.Number:
					return IsInteger ? Execution.VM.LuaInteger.ToString(m_Integer) : NumberFormatting.ToShortestString(m_Number);
				case DataType.String:
					return "\"" + String + "\"";
				case DataType.Function:
					return string.Format("(Function {0:X8})", Function.EntryPointByteCodeLocation);
				case DataType.ClrFunction:
					return string.Format("(Function CLR)", Function);
				case DataType.Table:
					return "(Table)";
				case DataType.Tuple:
					return string.Join(", ", Tuple.Select(t => t.ToString()).ToArray());
				case DataType.TailCallRequest:
					return "Tail:(" + string.Join(", ", Tuple.Select(t => t.ToString()).ToArray()) + ")";
				case DataType.UserData:
					return "(UserData)";
				case DataType.Thread:
					return string.Format("(Coroutine {0:X8})", this.Coroutine.ReferenceID);
				default:
					return "(???)";
			}
		}

		/// <summary>
		/// Returns a hash code for this instance.
		/// </summary>
		/// <returns>
		/// A hash code for this instance, suitable for use in hashing algorithms and data structures like a hash table. 
		/// </returns>
		public override int GetHashCode()
		{
			int baseValue = ((int)(Type)) << 27;

			switch (Type)
			{
				case DataType.Void:
				case DataType.Nil:
					return 0;
				case DataType.Boolean:
					return Boolean ? 1 : 2;
				case DataType.Number:
					return baseValue ^ Number.GetHashCode();
				case DataType.String:
					return baseValue ^ String.GetHashCode();
				case DataType.Function:
					return baseValue ^ Function.GetHashCode();
				case DataType.ClrFunction:
					return baseValue ^ Callback.GetHashCode();
				case DataType.Table:
					return baseValue ^ Table.GetHashCode();
				case DataType.Tuple:
				case DataType.TailCallRequest:
					return baseValue ^ Tuple.GetHashCode();
				case DataType.UserData:
					{
						// int64 and uint64 values are immutable and equal by value, so they can hash
						// by value too. Other userdata never hash by the object's own GetHashCode: their
						// Equals may depend on mutable state.
						object o = UserData.Object;
						if (o is LuaInt64 || o is LuaUInt64)
							return baseValue ^ o.GetHashCode();
						else
							return baseValue ^ UserData.GetHashCodeForEquals();
					}
				case DataType.Thread:
					return baseValue ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Coroutine);
				default:
					return 999;
			}
		}

		/// <summary>
		/// Determines whether the specified <see cref="System.Object" />, is equal to this instance.
		/// </summary>
		/// <param name="obj">The <see cref="System.Object" /> to compare with this instance.</param>
		/// <returns>
		///   <c>true</c> if the specified <see cref="System.Object" /> is equal to this instance; otherwise, <c>false</c>.
		/// </returns>
		public override bool Equals(object obj)
		{
			DynValue other = obj as DynValue;

			if (other == null) return false;

			if ((other.Type == DataType.Nil && this.Type == DataType.Void)
				|| (other.Type == DataType.Void && this.Type == DataType.Nil))
				return true;

			if (other.Type != this.Type) return false;


			switch (Type)
			{
				case DataType.Void:
				case DataType.Nil:
					return true;
				case DataType.Boolean:
					return Boolean == other.Boolean;
				case DataType.Number:
					if (IsInteger || other.IsInteger)
					{
						Execution.VM.LuaValue a = ToLuaValue(), b = other.ToLuaValue();
						return Execution.VM.LuaValue.RawEquals(ref a, ref b);
					}

					return Number == other.Number;
				case DataType.String:
					return String == other.String;
				case DataType.Function:
					return Function == other.Function;
				case DataType.ClrFunction:
					return Callback == other.Callback;
				case DataType.Table:
					return Table == other.Table;
				case DataType.Tuple:
				case DataType.TailCallRequest:
					return Tuple == other.Tuple;
				case DataType.Thread:
					return Coroutine == other.Coroutine;
				case DataType.UserData:
					{
						UserData ud1 = this.UserData;
						UserData ud2 = other.UserData;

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
				default:
					return object.ReferenceEquals(this, other);
			}
		}


		/// <summary>
		/// Casts this DynValue to string, using coercion if the type is number. A float is written as the default
		/// version of Lua writes it (<see cref="Script.DefaultOptions"/>; <c>1.0</c> in Lua 5.5, <c>1</c> in Lua 5.2):
		/// a value does not know its script. <see cref="CastToString(Script)"/> follows that script's version.
		/// </summary>
		/// <returns>The string representation, or null if not number, not string.</returns>
		public string CastToString()
		{
			return CastToString(null);
		}

		// The text for a Lua 5.2 script, and for every value but a float in a Lua 5.5 script.
		internal string CastToStringPlain()
		{
			DynValue rv = ToScalar();
			if (rv.Type == DataType.Number)
			{
				return rv.IsInteger ? Execution.VM.LuaInteger.ToString(rv.m_Integer) : NumberFormatting.ToLua52String(rv.m_Number);
			}
			else if (rv.Type == DataType.String)
			{
				return rv.String;
			}
			return null;
		}

		/// <summary>
		/// Casts this DynValue to a double, using coercion if the type is string.
		/// </summary>
		/// <returns>The string representation, or null if not number, not string or non-convertible-string.</returns>
		public double? CastToNumber()
		{
			DynValue rv = ToScalar();
			if (rv.Type == DataType.Number)
			{
				return rv.Number;
			}
			else if (rv.Type == DataType.String)
			{
				// Lua numerals only, as tonumber reads them: "0x10" is 16, "1,000" and "$5" are not numbers.
				double num;
				if (CoreLib.BasicModule.TryParseLuaNumber(rv.String, out num))
					return num;
			}
			return null;
		}


		/// <summary>
		/// Casts this DynValue to a bool
		/// </summary>
		/// <returns>False if value is false or nil, true otherwise.</returns>
		public bool CastToBool()
		{
			DynValue rv = ToScalar();
			if (rv.Type == DataType.Boolean)
				return rv.Boolean;
			else return (rv.Type != DataType.Nil && rv.Type != DataType.Void);
		}

		/// <summary>
		/// Returns this DynValue as an instance of <see cref="IScriptPrivateResource"/>, if possible,
		/// null otherwise
		/// </summary>
		/// <returns>False if value is false or nil, true otherwise.</returns>
		public IScriptPrivateResource GetAsPrivateResource()
		{
			return m_Object as IScriptPrivateResource;
		}


		/// <summary>
		/// Converts a tuple to a scalar value. If it's already a scalar value, this function returns "this".
		/// </summary>
		public DynValue ToScalar()
		{
			if (Type != DataType.Tuple)
				return this;

			if (Tuple.Length == 0)
				return DynValue.Void;

			return Tuple[0].ToScalar();
		}

		/// <summary>
		/// Performs an assignment, overwriting the value with the specified one.
		/// </summary>
		/// <param name="value">The value.</param>
		/// <exception cref="ScriptRuntimeException">If the value is readonly.</exception>
		public void Assign(DynValue value)
		{
			if (this.ReadOnly)
				throw new ScriptRuntimeException("Assigning on r-value");

			this.m_Integer = value.m_Integer;
			this.m_Object = value.m_Object;
			this.m_Type = value.m_Type;
		}



		/// <summary>
		/// Gets the length of a string or table value.
		/// </summary>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">Value is not a table or string.</exception>
		public DynValue GetLength()
		{
			if (this.Type == DataType.Table)
				return Whole(this.Table.Length, this.Table.OwnerScript);
			if (this.Type == DataType.String)
				return Whole(this.String.Length, null);

			throw new ScriptRuntimeException("Can't get length of type {0}", this.Type);
		}

		// A whole number that this library gives to a host, as a script of that version has it.
		internal static DynValue Whole(long number, Script script)
		{
			return Script.HasIntegers(script) ? NewInteger(number) : NewNumber((double)number);
		}

		/// <summary>
		/// Determines whether this instance is nil or void
		/// </summary>
		public bool IsNil()
		{
			return this.Type == DataType.Nil || this.Type == DataType.Void;
		}

		/// <summary>
		/// Determines whether this instance is not nil or void
		/// </summary>
		public bool IsNotNil()
		{
			return this.Type != DataType.Nil && this.Type != DataType.Void;
		}

		/// <summary>
		/// Determines whether this instance is void
		/// </summary>
		public bool IsVoid()
		{
			return this.Type == DataType.Void;
		}

		/// <summary>
		/// Determines whether this instance is not void
		/// </summary>
		public bool IsNotVoid()
		{
			return this.Type != DataType.Void;
		}

		/// <summary>
		/// Determines whether is nil, void or NaN (and thus unsuitable for using as a table key).
		/// </summary>
		public bool IsNilOrNan()
		{
			return (this.Type == DataType.Nil) || (this.Type == DataType.Void) || (this.Type == DataType.Number && double.IsNaN(this.Number));
		}

		/// <summary>
		/// Changes the numeric value of a number DynValue.
		/// </summary>
		internal void AssignNumber(double num)
		{
			if (this.ReadOnly)
				throw new InternalErrorException(null, "Writing on r-value");

			if (this.Type != DataType.Number)
				throw new InternalErrorException("Can't assign number to type {0}", this.Type);

			this.m_Number = num;
		}

		/// <summary>
		/// Creates a new DynValue from a CLR object
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public static DynValue FromObject(Script script, object obj)
		{
			return MoonSharp.Interpreter.Interop.Converters.ClrToScriptConversions.ObjectToDynValue(script, obj);
		}

		/// <summary>
		/// Converts this MoonSharp DynValue to a CLR object.
		/// </summary>
		public object ToObject()
		{
			return MoonSharp.Interpreter.Interop.Converters.ScriptToClrConversions.DynValueToObject(this);
		}

		/// <summary>
		/// Converts this MoonSharp DynValue to a CLR object of the specified type. A number with a fraction is an error for an
		/// integral type when <see cref="Script.DefaultOptions"/> say Lua 5.5, and is rounded for Lua 5.2: a value does not
		/// know its script.
		/// </summary>
		public object ToObject(Type desiredType)
		{
			//Contract.Requires(desiredType != null);
			return MoonSharp.Interpreter.Interop.Converters.ScriptToClrConversions.DynValueToObjectOfType(this, desiredType, null, false, Script.RefusesFractions(null));
		}

		/// <summary>
		/// Converts this MoonSharp DynValue to a CLR object of the specified type.
		/// </summary>
		public T ToObject<T>()
		{
			T myObject = (T)ToObject(typeof(T));
			if (myObject == null) {
				return default(T);
			}

			return myObject;
		}

#if HASDYNAMIC
		/// <summary>
		/// Converts this MoonSharp DynValue to a CLR object, marked as dynamic
		/// </summary>
		public dynamic ToDynamic()
		{
			return MoonSharp.Interpreter.Interop.Converters.ScriptToClrConversions.DynValueToObject(this);
		}
#endif

		/// <summary>
		/// Checks the type of this value corresponds to the desired type. A propert ScriptRuntimeException is thrown
		/// if the value is not of the specified type or - considering the TypeValidationFlags - is not convertible
		/// to the specified type.
		/// </summary>
		/// <param name="funcName">Name of the function requesting the value, for error message purposes.</param>
		/// <param name="desiredType">The desired data type.</param>
		/// <param name="argNum">The argument number, for error message purposes.</param>
		/// <param name="flags">The TypeValidationFlags.</param>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">Thrown
		/// if the value is not of the specified type or - considering the TypeValidationFlags - is not convertible
		/// to the specified type.</exception>
		public DynValue CheckType(string funcName, DataType desiredType, int argNum = -1, TypeValidationFlags flags = TypeValidationFlags.Default)
		{
			// A table of a Lua 5.5 script is called by the __name of its metatable in the error.
			return CheckType(funcName, desiredType, argNum, flags, this.Type == DataType.Table && this.Table.OwnerScript != null && this.Table.OwnerScript.Lua55);
		}

		internal DynValue CheckType(string funcName, DataType desiredType, int argNum, TypeValidationFlags flags, bool lua55)
		{
			if (this.Type == desiredType)
				return this;

			bool allowNil = ((int)(flags & TypeValidationFlags.AllowNil) != 0);

			if (allowNil && this.IsNil())
				return this;

			bool autoConvert = ((int)(flags & TypeValidationFlags.AutoConvert) != 0);

			if (autoConvert)
			{
				if (desiredType == DataType.Boolean)
					return DynValue.NewBoolean(this.CastToBool());

				if (desiredType == DataType.Number)
				{
					double? v = this.CastToNumber();
					if (v.HasValue)
						return DynValue.NewNumber(v.Value);
				}

				if (desiredType == DataType.String)
				{
					string v = this.CastToStringPlain();
					if (v != null)
						return DynValue.NewString(v);
				}
			}

			if (this.IsVoid())
				throw ScriptRuntimeException.BadArgumentNoValue(argNum, funcName, desiredType);

			throw ScriptRuntimeException.BadArgument(argNum, funcName, desiredType.ToErrorTypeString(), this, lua55);
		}

		/// <summary>
		/// Checks if the type is a specific userdata type, and returns it or throws.
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="funcName">Name of the function.</param>
		/// <param name="argNum">The argument number.</param>
		/// <param name="flags">The flags.</param>
		/// <returns></returns>
		public T CheckUserDataType<T>(string funcName, int argNum = -1, TypeValidationFlags flags = TypeValidationFlags.Default)
		{
			DynValue v = this.CheckType(funcName, DataType.UserData, argNum, flags);
			bool allowNil = ((int)(flags & TypeValidationFlags.AllowNil) != 0);

			if (v.IsNil())
				return default(T);

			object o = v.UserData.Object;
			if (o != null && o is T)
				return (T)o;

			throw ScriptRuntimeException.BadArgumentUserData(argNum, funcName, typeof(T), o, allowNil);
		}

	}




}
