using System.Collections.Generic;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// This class is a container for arguments received by a CallbackFunction
	/// </summary>
	public class CallbackArguments
	{
		// The arguments: a list, or (m_Args null) a StackArguments view over the top slots of the VM's value
		// stack, which the standard library reads in place while the call runs. A view is valid only during
		// the call; library functions never keep it. The view is a subclass so that list arguments, which
		// any host callback gets, stay as small as they were.
		static readonly DynValue[] s_NoValues = new DynValue[0];

		IList<DynValue> m_Args;
		int m_Count;
		bool m_LastIsTuple = false;
		Flags m_Flags;

		// One byte for them: another field would make every argument object eight bytes larger. They are only set, for a new object.
		[System.Flags]
		enum Flags : byte { None = 0, SkippedSelf = 1, Lua55 = 2, IsValue = 4 }

		/// <summary>
		/// Initializes a new instance of the <see cref="CallbackArguments" /> class.
		/// </summary>
		/// <param name="args">The arguments.</param>
		/// <param name="isMethodCall">if set to <c>true</c> [is method call].</param>
		public CallbackArguments(IList<DynValue> args, bool isMethodCall)
		{
			m_Args = args;

			if (m_Args.Count > 0)
			{
				var last = m_Args[m_Args.Count - 1];
				CountArguments(m_Args.Count, last.Type, last.Type == DataType.Tuple ? last.Tuple.Length : 0);
			}

			IsMethodCall = isMethodCall;
		}

		private protected CallbackArguments(bool isMethodCall)
		{
			IsMethodCall = isMethodCall;
		}

		private protected void CountArguments(int slots, DataType lastType, int lastTupleLength)
		{
			m_LastIsTuple = false;

			if (lastType == DataType.Tuple)
			{
				m_Count = lastTupleLength - 1 + slots;
				m_LastIsTuple = true;
			}
			else if (lastType == DataType.Void)
			{
				m_Count = slots - 1;
			}
			else
			{
				m_Count = slots;
			}
		}

		/// <summary>
		/// The arguments of a call to a C# function that uses them only during the call, read in place from
		/// the value stack: the <c>slots</c> values from <c>first</c>, one argument each (the call expanded a
		/// last argument holding several values or none). The processor reuses one view per call depth
		/// (<see cref="Reuse"/>).
		/// </summary>
		internal sealed class StackArguments : CallbackArguments
		{
			ValueStack m_Stack;
			int m_First;
			// Here because each argument asks: a static field costs a test of its class on IL2CPP.
			// The options, not the converters, which a host can replace.
			readonly ScriptGlobalOptions m_Options = Script.GlobalOptions;

			internal StackArguments(ValueStack stack, int first, int slots, bool isMethodCall)
				: base(isMethodCall)
			{
				Reuse(stack, first, slots, isMethodCall);
			}

			internal void Reuse(ValueStack stack, int first, int slots, bool isMethodCall)
			{
				if (WriteBarrier.IsFree || !ReferenceEquals(m_Stack, stack))
					m_Stack = stack;

				m_First = first;
				IsMethodCall = isMethodCall;
				CountArguments(slots, DataType.Nil, 0);
			}

			/// <summary>
			/// The arguments of a userdata indexer, on a stack of their own: the script keeps one for its next
			/// indexer call (<see cref="Script.FreeIndexerArguments"/>).
			/// </summary>
			internal StackArguments()
				: this(new ValueStack(2, 2), 0, 0, false)
			{
			}

			/// <summary>
			/// Sets the arguments of an indexer: one index or a tuple of them, and the value to assign unless
			/// <paramref name="value"/> is void. False when the last one is a tuple or void, which counts as
			/// several arguments or none.
			/// </summary>
			internal bool SetIndexer(LuaValue index, LuaValue value)
			{
				DynValue[] indices = index.Type == DataType.Tuple ? index.ToDynValue().Tuple : null;
				int n = indices != null ? indices.Length : 1;
				bool assigns = value.Type != DataType.Void;
				int count = assigns ? n + 1 : n;
				DataType last = assigns ? value.Type : indices == null ? index.Type : n > 0 ? indices[n - 1].Type : DataType.Void;

				if (last == DataType.Tuple || last == DataType.Void)
					return false;

				if (m_Stack.Items.Length < count)
					m_Stack = new ValueStack(count, count);

				for (int i = 0; i < n; i++)
					m_Stack.Items[i] = indices != null ? indices[i].ToLuaValue() : index;

				if (assigns)
					m_Stack.Items[n] = value;

				Reuse(m_Stack, 0, count, false);
				return true;
			}

			/// <summary>
			/// The argument of a property or field that is written, on a stack of its own, for <see cref="SetValue"/>.
			/// The script keeps one (<see cref="Script.FreeValueArguments"/>). The nil after the value keeps one that is
			/// void or a tuple from counting as no argument or several.
			/// </summary>
			internal static StackArguments ForValue(Script script)
			{
				var args = new StackArguments() { Lua55 = script.Lua55, IsValue = true };
				args.m_Stack.Items[1] = LuaValue.Nil;
				args.Reuse(args.m_Stack, 0, 2, false);
				return args;
			}

			internal void SetValue(LuaValue value)
			{
				m_Stack.Items[0] = value;
			}

			/// <summary>
			/// Lets go of the values of <see cref="SetIndexer"/>.
			/// </summary>
			internal void Clear()
			{
				System.Array.Clear(m_Stack.Items, 0, m_Stack.Items.Length);
			}

			/// <summary>
			/// Whether there is an argument at <paramref name="index"/> and no custom converter for such values.
			/// </summary>
			internal bool Unconverted(int index, DataType type)
			{
				return (uint)index < (uint)m_Count && !m_Options.CustomConverters.ConvertsFrom(type);
			}

			internal LuaValue[] Items(out int first)
			{
				first = m_First;
				return m_Stack.Items;
			}

			// The value where it lies, which may be a tuple.
			internal ref LuaValue Slot(int index)
			{
				return ref m_Stack.Items[m_First + index];
			}

			// The same value RawGet reads in list mode: a tuple (a call or '...' in the middle of the argument
			// list) gives its first value, or nil when empty.
			internal LuaValue Value(int index)
			{
				LuaValue v = m_Stack.Items[m_First + index];

				if (v.Type == DataType.Tuple)
				{
					ValueStack varArgs = v.Object as ValueStack;

					if (varArgs != null)
						return ValueStack.VarArgsCount(v.Number) > 0 ? varArgs.FirstVarArg(v.Number) : LuaValue.Nil;

					DynValue[] tuple = v.TupleValue.Tuple;
					v = tuple.Length > 0 ? tuple[0].ToLuaValue() : LuaValue.Nil;
				}

				return v;
			}
		}

		/// <summary>
		/// Gets the count of arguments
		/// </summary>
		public int Count
		{
			get { return m_Count; }
		}

		/// <summary>
		/// Gets or sets a value indicating whether this is a method call.
		/// </summary>
		public bool IsMethodCall { get; private set; }

		/// <summary>
		/// Whether <see cref="SkipMethodCall"/> took the object before the ':' out of these arguments.
		/// </summary>
		internal bool SkippedSelf
		{
			get { return (m_Flags & Flags.SkippedSelf) != 0; }
			private set { if (value) m_Flags |= Flags.SkippedSelf; }
		}

		/// <summary>
		/// Whether a Lua 5.5 script gave these arguments: a float with a fraction is then no integer.
		/// </summary>
		internal bool Lua55
		{
			get { return (m_Flags & Flags.Lua55) != 0; }
			set { if (value) m_Flags |= Flags.Lua55; }
		}

		/// <summary>
		/// Whether argument 0 is the value of a property or field that is written, for messages.
		/// </summary>
		internal bool IsValue
		{
			get { return (m_Flags & Flags.IsValue) != 0; }
			set { if (value) m_Flags |= Flags.IsValue; }
		}

		/// <summary>
		/// Whether the script wrote <c>obj:f(...)</c>, whatever <see cref="ScriptOptions.ColonOperatorClrCallbackBehaviour"/>
		/// makes of it.
		/// </summary>
		internal bool ColonCall { get; set; }

		/// <summary>
		/// The argument number an error message gives: a colon call does not count the object before the colon
		/// (luaL_argerror).
		/// </summary>
		internal int NumberInMessage(int argNum)
		{
			return ColonCall && argNum > 0 ? argNum - 1 : argNum;
		}


		/// <summary>
		/// Gets the <see cref="DynValue"/> at the specified index, or Void if not found 
		/// </summary>
		public DynValue this[int index]
		{
			get
			{
				return RawGet(index, true) ?? DynValue.Void;
			}
		}

		/// <summary>
		/// Gets the <see cref="DynValue" /> at the specified index, or null.
		/// </summary>
		/// <param name="index">The index.</param>
		/// <param name="translateVoids">if set to <c>true</c> all voids are translated to nils.</param>
		/// <returns></returns>
		public DynValue RawGet(int index, bool translateVoids)
		{
			DynValue v;

			if ((uint)index >= (uint)m_Count)
				return null;

			if (m_Args == null)
			{
				LuaValue lv = ((StackArguments)this).Value(index);

				if (translateVoids && lv.Type == DataType.Void)
					return DynValue.Nil;

				return lv.ToDynValue();
			}

			if (!m_LastIsTuple || index < m_Args.Count - 1)
				v = m_Args[index];
			else
				v = m_Args[m_Args.Count - 1].Tuple[index - (m_Args.Count - 1)];

			if (v.Type == DataType.Tuple)
			{
				if (v.Tuple.Length > 0)
					v = v.Tuple[0];
				else
					v = DynValue.Nil;
			}

			if (translateVoids && v.Type == DataType.Void)
			{
				v = DynValue.Nil;
			}

			return v;
		}

		/// <summary>
		/// The slots of the value stack that hold the arguments, or none when they are elsewhere. Returns how many there are. A slot
		/// can hold a tuple.
		/// </summary>
		internal int Slots(out LuaValue[] items, out int first)
		{
			if (m_Args != null)
			{
				items = null;
				return first = 0;
			}

			items = ((StackArguments)this).Items(out first);
			return m_Count;
		}

		/// <summary>
		/// The argument at <paramref name="index"/> as the VM holds it, without creating a DynValue: nil when
		/// absent or void, the first value of a tuple.
		/// </summary>
		internal LuaValue GetLuaValue(int index)
		{
			if ((uint)index >= (uint)m_Count)
				return LuaValue.Nil;

			// Nearly every argument, with one copy.
			if (m_Args == null)
			{
				ref LuaValue slot = ref ((StackArguments)this).Slot(index);

				if (slot.IsSingle)
					return slot;
			}

			LuaValue v = m_Args == null ? ((StackArguments)this).Value(index) : RawGet(index, false).ToLuaValue();
			return v.Type == DataType.Void ? LuaValue.Nil : v;
		}

		// The argument at index as RawGet(index, false) ?? DynValue.Void gives it, without creating a DynValue.
		internal LuaValue ValueAt(int index)
		{
			if ((uint)index >= (uint)m_Count)
				return LuaValue.Void;

			return m_Args == null ? ((StackArguments)this).Value(index) : RawGet(index, false).ToLuaValue();
		}

		/// <summary>
		/// The type of the argument at <paramref name="index"/>, without creating a <see cref="DynValue"/>:
		/// <see cref="DataType.Void"/> when it is missing or is a call that returned no value (the type of
		/// <c>RawGet(index, false) ?? DynValue.Void</c>). With <see cref="NumberAt"/>, <see cref="StringAt"/> and
		/// the other readers below, a callback reads its arguments without allocating.
		/// </summary>
		public DataType TypeAt(int index)
		{
			// In place where it can: a copy of the value costs more than the read, and generated code reads the type and
			// the number of each argument. An integer of a Lua 5.5 script is a number.
			if (m_Args == null && index < m_Count)
			{
				DataType type = ((StackArguments)this).Slot(index).Type;

				if (type != DataType.Tuple)
					return (DataType)((int)type & LuaValue.TypeMask);
			}

			return (DataType)((int)ValueAt(index).Type & LuaValue.TypeMask);
		}

		/// <summary>
		/// The <see cref="DynValue.Number"/> of the argument at <paramref name="index"/>, without creating a
		/// <see cref="DynValue"/>: the number, 1 or 0 for a boolean, 0 for anything else.
		/// </summary>
		public double NumberAt(int index)
		{
			if (m_Args == null && index < m_Count)
			{
				ref LuaValue v = ref ((StackArguments)this).Slot(index);

				if (v.Type != DataType.Tuple)
					return v.Type == LuaValue.IntegerType ? v.Integer : v.Number;
			}

			LuaValue copy = ValueAt(index);
			return copy.Type == LuaValue.IntegerType ? copy.Integer : copy.Number;
		}

		/// <summary>
		/// The integer at <paramref name="index"/>, without creating a <see cref="DynValue"/>; false when that argument is
		/// not a number of the integer subtype (<see cref="DynValue.IsInteger"/>), which only Lua 5.5 scripts have.
		/// </summary>
		public bool TryGetInteger(int index, out long value)
		{
			if (m_Args == null && index < m_Count)
			{
				ref LuaValue v = ref ((StackArguments)this).Slot(index);

				if (v.Type != DataType.Tuple)
				{
					value = v.Integer;
					return v.Type == LuaValue.IntegerType;
				}
			}

			LuaValue copy = ValueAt(index);
			value = copy.Integer;
			return copy.Type == LuaValue.IntegerType;
		}

		/// <summary>
		/// For the code of the source generator: whether an argument can be an integer. On the stack of a Lua 5.2 script
		/// there are none.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public bool MayHaveIntegers
		{
			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
			get { return m_Args != null || (m_Flags & Flags.Lua55) != 0; }
		}

		/// <summary>
		/// For the code of the source generator: the argument for a parameter of an integral type with this range, when a Lua
		/// 5.5 script gave a number for it. An integer outside the range and a float with a fraction are script errors that
		/// name <paramref name="parameter"/>, a name or the method. False, for the general conversion, in a Lua 5.2 script and for anything else.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public bool TryGetIntegral(int index, long min, long max, object parameter, out long value)
		{
			if (!TryGetInteger(index, out value))
			{
				if (!Lua55 || TypeAt(index) != DataType.Number)
					return false;

				double d = NumberAt(index);

				if (!LuaInteger.TryFromDouble(d, out value))
				{
					// Infinities, NaN and floats beyond 64 bits have no fraction.
					if (System.Math.Floor(d) != d && !double.IsNaN(d))
						throw Interop.Converters.IntegerConversions.BadArgument(this, index, parameter, Interop.Converters.IntegerConversions.NoInteger(d));

					return false;
				}

				return value >= min && value <= max;
			}

			if (value < min || value > max)
				throw Interop.Converters.IntegerConversions.BadArgument(this, index, parameter, Interop.Converters.IntegerConversions.OutOfRange(value, min, max));

			return true;
		}

		// For the code of the source generator, which asks these first: the argument where it lies on the stack of the VM, with
		// one test of its type. False or null when there is anything to convert, to check or to refuse, or when a custom
		// converter takes values of that type: the code then goes the general way, which gives the same value for all others.

		/// <summary>
		/// For the code of the source generator: a number that is whole and fits.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public bool TryGetInt32(int index, out int value)
		{
			StackArguments stack = this as StackArguments;

			if (stack != null && stack.Unconverted(index, DataType.Number))
			{
				ref LuaValue v = ref stack.Slot(index);

				if (v.Type == LuaValue.IntegerType)
				{
					value = unchecked((int)v.Integer);
					return value == v.Integer;
				}

				if (v.Type == DataType.Number)
				{
					value = unchecked((int)v.Number);
					return value == v.Number;
				}
			}

			value = 0;
			return false;
		}

		/// <summary>
		/// For the code of the source generator: an integer, or a float that is whole and below 2^53.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public bool TryGetInt64(int index, out long value)
		{
			StackArguments stack = this as StackArguments;

			if (stack != null && stack.Unconverted(index, DataType.Number))
			{
				ref LuaValue v = ref stack.Slot(index);

				if (v.Type == LuaValue.IntegerType)
				{
					value = v.Integer;
					return true;
				}

				if (v.Type == DataType.Number)
				{
					double d = v.Number;
					value = unchecked((long)d);
					return value == d && d < 9007199254740992.0 && d > -9007199254740992.0;
				}
			}

			value = 0;
			return false;
		}

		/// <summary>
		/// For the code of the source generator: a number.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public bool TryGetDouble(int index, out double value)
		{
			StackArguments stack = this as StackArguments;

			if (stack != null && stack.Unconverted(index, DataType.Number))
			{
				ref LuaValue v = ref stack.Slot(index);

				if (v.Type == DataType.Number || v.Type == LuaValue.IntegerType)
				{
					value = v.Type == DataType.Number ? v.Number : v.Integer;
					return true;
				}
			}

			value = 0;
			return false;
		}

		/// <summary>
		/// For the code of the source generator: the string, table, function or userdata of an argument of that type.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public object TryGetObject(int index, DataType type)
		{
			StackArguments stack = this as StackArguments;

			if (stack != null && stack.Unconverted(index, type))
			{
				ref LuaValue v = ref stack.Slot(index);

				if (v.Type == type)
					return v.Object;
			}

			return null;
		}

		/// <summary>
		/// For the code of the source generator: the argument at <paramref name="index"/> as a C# type, by the conversion that
		/// reflection uses. An error names <paramref name="parameter"/>: a name, or the method, whose parameters have it.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public object ToObject(int index, System.Type type, object parameter)
		{
			return Interop.Converters.ScriptToClrConversions.ArgumentToObject(this, index, type, parameter, null, false);
		}

		/// <summary>
		/// The <see cref="DynValue.Boolean"/> of the argument at <paramref name="index"/>, without creating a
		/// <see cref="DynValue"/>.
		/// </summary>
		public bool BooleanAt(int index)
		{
			return NumberAt(index) != 0;
		}

		/// <summary>
		/// The string at <paramref name="index"/>, or null when that argument is not a string.
		/// </summary>
		public string StringAt(int index)
		{
			return ValueAt(index).Object as string;
		}

		/// <summary>
		/// The table at <paramref name="index"/>, or null when that argument is not a table.
		/// </summary>
		public Table TableAt(int index)
		{
			return ValueAt(index).Object as Table;
		}

		/// <summary>
		/// The Lua function at <paramref name="index"/>, or null when that argument is not one.
		/// </summary>
		public Closure FunctionAt(int index)
		{
			return ValueAt(index).Object as Closure;
		}

		/// <summary>
		/// The userdata at <paramref name="index"/>, or null when that argument is not a userdata.
		/// </summary>
		public UserData UserDataAt(int index)
		{
			return ValueAt(index).Object as UserData;
		}

		/// <summary>
		/// Converts the arguments to an array
		/// </summary>
		/// <param name="skip">The number of elements to skip (default= 0).</param>
		/// <returns></returns>
		public DynValue[] GetArray(int skip = 0)
		{
			if (skip >= m_Count)
				return s_NoValues;

			DynValue[] vals = new DynValue[m_Count - skip];

			for (int i = skip; i < m_Count; i++)
				vals[i - skip] = this[i];

			return vals;
		}

		/// <summary>
		/// Gets the specified argument as as an argument of the specified type. If not possible,
		/// an exception is raised.
		/// </summary>
		/// <param name="argNum">The argument number.</param>
		/// <param name="funcName">Name of the function.</param>
		/// <param name="type">The type desired.</param>
		/// <param name="allowNil">if set to <c>true</c> nil values are allowed.</param>
		/// <returns></returns>
		public DynValue AsType(int argNum, string funcName, DataType type, bool allowNil = false)
		{
			return this[argNum].CheckType(funcName, type, NumberInMessage(argNum), allowNil ? TypeValidationFlags.AllowNil | TypeValidationFlags.AutoConvert : TypeValidationFlags.AutoConvert, Lua55);
		}

		/// <summary>
		/// Gets the specified argument as as an argument of the specified user data type. If not possible,
		/// an exception is raised.
		/// </summary>
		/// <typeparam name="T">The desired userdata type</typeparam>
		/// <param name="argNum">The argument number.</param>
		/// <param name="funcName">Name of the function.</param>
		/// <param name="allowNil">if set to <c>true</c> nil values are allowed.</param>
		/// <returns></returns>
		public T AsUserData<T>(int argNum, string funcName, bool allowNil = false)
		{
			DynValue v = this[argNum];

			// Lua calls a file a FILE* where it expects one: "bad argument #1 to 'close' (FILE* expected, got table)".
			if (!v.IsVoid() && !(allowNil && v.IsNil()) && !(v.Type == DataType.UserData && v.UserData.Object is T)
				&& typeof(CoreLib.IO.FileUserDataBase).IsAssignableFrom(typeof(T)))
				throw ScriptRuntimeException.BadArgument(NumberInMessage(argNum), funcName, "FILE*", v, Lua55);

			return this[argNum].CheckUserDataType<T>(funcName, NumberInMessage(argNum), allowNil ? TypeValidationFlags.AllowNil : TypeValidationFlags.None);
		}

		/// <summary>
		/// Gets the specified argument as an integer
		/// </summary>
		/// <param name="argNum">The argument number.</param>
		/// <param name="funcName">Name of the function.</param>
		/// <returns></returns>
		public int AsInt(int argNum, string funcName)
		{
			long i;

			if (TryAsInteger(argNum, funcName, out i))
			{
				if (i != (int)i)
					throw ScriptRuntimeException.BadArgument(NumberInMessage(argNum), funcName, Interop.Converters.IntegerConversions.OutOfRange(i, int.MinValue, int.MaxValue));

				return (int)i;
			}

			DynValue v = AsType(argNum, funcName, DataType.Number, false);
			double d = v.Number;
			return Interop.Converters.NumericConversions.TruncateToInt32(d);
		}

		/// <summary>
		/// Gets the specified argument as a long integer
		/// </summary>
		/// <param name="argNum">The argument number.</param>
		/// <param name="funcName">Name of the function.</param>
		/// <returns></returns>
		public long AsLong(int argNum, string funcName)
		{
			long i;

			if (TryAsInteger(argNum, funcName, out i))
				return i;

			DynValue v = AsType(argNum, funcName, DataType.Number, false);
			double d = v.Number;
			return Interop.Converters.NumericConversions.TruncateToInt64(d);
		}

		// AsInt and AsLong as Lua 5.5 reads an integer argument: exact, also from a string, and an error for a number with
		// a fraction. False for a Lua 5.2 script, whose numbers are cut off as they always were, and for no number.
		private bool TryAsInteger(int argNum, string funcName, out long integer)
		{
			if (TryGetInteger(argNum, out integer))
				return true;

			if (!Lua55)
				return false;

			LuaValue v = GetLuaValue(argNum);

			if (v.Type == DataType.String && !LuaInteger.TryParseNumber((string)v.Object, out v))
				return false;

			if (v.Type != DataType.Number && v.Type != LuaValue.IntegerType)
				return false;

			if (!Processor.ToInteger(ref v, out integer))
				throw ScriptRuntimeException.BadArgument(NumberInMessage(argNum), funcName, Interop.Converters.IntegerConversions.NO_INTEGER);

			return true;
		}


		/// <summary>
		/// Gets the specified argument as a string, calling the __tostring metamethod if needed, in a NON
		/// yield-compatible way.
		/// </summary>
		/// <param name="executionContext">The execution context.</param>
		/// <param name="argNum">The argument number.</param>
		/// <param name="funcName">Name of the function.</param>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">'tostring' must return a string to '{0}', and in a Lua 5.5 script
		/// '__tostring' must return a string</exception>
		public string AsStringUsingMeta(ScriptExecutionContext executionContext, int argNum, string funcName)
		{
			if ((this[argNum].Type == DataType.Table) && (this[argNum].Table.MetaTable != null) &&
				(this[argNum].Table.MetaTable.RawGet("__tostring") != null))
			{
				var v = executionContext.Call(this[argNum].Table.MetaTable.RawGet("__tostring"), this[argNum]);

				if (v.Type != DataType.String && v.Type != DataType.Number)
					throw executionContext.Lua55 ? new ScriptRuntimeException("'__tostring' must return a string")
						: new ScriptRuntimeException("'tostring' must return a string to '{0}'", funcName);

				return CoreLib.LibraryResults.ToPrintString(executionContext, v);
			}
			else
			{
				return CoreLib.LibraryResults.ToPrintString(executionContext, this[argNum]);
			}
		}


		/// <summary>
		/// Returns a copy of CallbackArguments where the first ("self") argument is skipped if this was a method call,
		/// otherwise returns itself. Arguments read in place on the value stack are copied, so the result stays
		/// valid after the call: CLR methods that take a <see cref="CallbackArguments"/> parameter get it from here.
		/// </summary>
		/// <returns></returns>
		public CallbackArguments SkipMethodCall()
		{
			if (m_Args == null)
			{
				int skip = this.IsMethodCall ? 1 : 0;
				DynValue[] values = new DynValue[System.Math.Max(0, m_Count - skip)];

				for (int i = 0; i < values.Length; i++)
					values[i] = RawGet(i + skip, false);

				return new CallbackArguments(values, false) { SkippedSelf = this.IsMethodCall, Lua55 = Lua55 };
			}

			if (this.IsMethodCall)
			{
				Slice<DynValue> slice = new Slice<DynValue>(m_Args, 1, m_Args.Count - 1, false);
				return new CallbackArguments(slice, false) { SkippedSelf = true, Lua55 = Lua55 };
			}
			else return this;
		}
	}
}
