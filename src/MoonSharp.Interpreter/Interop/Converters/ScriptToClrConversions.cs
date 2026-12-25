using System;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Interop.Converters
{
	internal static class ScriptToClrConversions
	{
		internal const int WEIGHT_MAX_VALUE = 101;
		// Below an exact match (upstream #294), above every other conversion.
		internal const int WEIGHT_CUSTOM_CONVERTER_MATCH = 100;
		internal const int WEIGHT_EXACT_MATCH = 101;
		internal const int WEIGHT_STRING_TO_STRINGBUILDER = 99;
		internal const int WEIGHT_STRING_TO_CHAR = 98;
		internal const int WEIGHT_NIL_TO_NULLABLE = 101;
		internal const int WEIGHT_NIL_TO_REFTYPE = 101;
		internal const int WEIGHT_VOID_WITH_DEFAULT = 50;
		internal const int WEIGHT_VOID_WITHOUT_DEFAULT = 25;
		internal const int WEIGHT_NIL_WITH_DEFAULT = 25;
		internal const int WEIGHT_BOOL_TO_STRING = 5;
		internal const int WEIGHT_NUMBER_TO_STRING = 50;
		internal const int WEIGHT_NUMBER_TO_ENUM = 90;
		internal const int WEIGHT_USERDATA_TO_STRING = 5;
		internal const int WEIGHT_TABLE_CONVERSION = 90;
		// Below double, which holds every number: decimal rounds to 15 digits and ends at 7.9e28.
		internal const int WEIGHT_NUMBER_TO_DECIMAL = 100;
		internal const int WEIGHT_NUMBER_DOWNCAST = 99;
		internal const int WEIGHT_FRACTION_TO_INTEGER = 98;
		// An integer of a Lua 5.5 script: the smallest integral type that holds it, below a custom converter and above
		// everything else; then double, whatever its size, as C# takes long to double before it boxes it. (1, 1.0) is
		// (double, double), as in C#, and not (int, int).
		internal const int WEIGHT_INTEGER_TO_1_BYTE = 99;
		internal const int WEIGHT_INTEGER_TO_2_BYTES = 98;
		internal const int WEIGHT_INTEGER_TO_4_BYTES = 97;
		internal const int WEIGHT_INTEGER_TO_8_BYTES = 96;
		internal const int WEIGHT_INTEGER_TO_DOUBLE = 95;
		internal const int WEIGHT_INTEGER_TO_DECIMAL = 94;
		internal const int WEIGHT_INTEGER_TO_FLOAT = 93;
		internal const int WEIGHT_INTEGER_TO_OBJECT = 92;
		internal const int WEIGHT_WHOLE_FLOAT_TO_INTEGER = 91;
		// Above string: the error says what is wrong with the number, where its text would hide it.
		internal const int WEIGHT_NO_INTEGER = 60;
		// Added to the score of an overload that takes all arguments; more than any score of one that would drop some.
		internal const int SCORE_TAKES_ALL_ARGUMENTS = 1000000;
		// A Lua function as a delegate (upstream #186): below Closure and ScriptFunctionDelegate.
		internal const int WEIGHT_FUNCTION_TO_DELEGATE = 90;
		internal const int WEIGHT_NO_MATCH = 0;
		internal const int WEIGHT_NO_EXTRA_PARAMS_BONUS = 100;
		internal const int WEIGHT_EXTRA_PARAMS_MALUS = 2;
		internal const int WEIGHT_BYREF_BONUSMALUS = -10;
		internal const int WEIGHT_VARARGS_MALUS = 1;
		internal const int WEIGHT_VARARGS_EMPTY = 40;

		/// <summary>
		/// Converts a DynValue to a CLR object [simple conversion]
		/// </summary>
		internal static object DynValueToObject(DynValue value)
		{
			var converter = Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(value.Type, TypeOf<object>.Value);
			if (converter != null)
			{
				var v = converter(value);
				if (v != null)
					return v;
			}

			switch (value.Type)
			{
				case DataType.Void:
				case DataType.Nil:
					return null;
				case DataType.Boolean:
					return value.Boolean;
				case DataType.Number:
					return value.IsInteger ? value.Integer : (object)value.Number;
				case DataType.String:
					return value.String;
				case DataType.Function:
					return value.Function;
				case DataType.Table:
					return value.Table;
				case DataType.Tuple:
					return value.Tuple;
				case DataType.UserData:
					if (value.UserData.Object != null)
						return value.UserData.Object;
					else if (value.UserData.Descriptor != null)
						return value.UserData.Descriptor.Type;
					else
						return null;
				case DataType.ClrFunction:
					return value.Callback;
				default:
					throw ScriptRuntimeException.ConvertObjectFailed(value.Type);
			}
		}


		/// <summary>
		/// Converts a DynValue to a CLR object of a specific type
		/// </summary>
		/// <param name="strict">Whether the value is from a Lua 5.5 script: a float with a fraction is then no integer, and a
		/// float has the text of Lua 5.5. <see cref="DynValue.ToObject(Type)"/> does not know, and rounds.</param>
		internal static object DynValueToObjectOfType(DynValue value, Type desiredType, object defaultValue, bool isOptional, bool strict = false)
		{
			if (desiredType.IsByRef)
				desiredType = desiredType.GetElementType();

			return DynValueToObjectOfNonByRefType(value, desiredType, defaultValue, isOptional, strict);
		}

		/// <summary>
		/// What a custom converter gave, as the type it was asked for when the CLR widens it to that: an int for a long,
		/// a number for an enum. Reflection does so when it calls a method; compiled and generated code casts.
		/// </summary>
		static object Widened(object v, Type desiredType)
		{
			Type to = Nullable.GetUnderlyingType(desiredType) ?? desiredType;

			if (v.GetType() == to)
				return v;

			// Storing into an array widens by the same rule. The type code of an enum is that of its base type.
			Array one;

			switch (Type.GetTypeCode(to))
			{
				case TypeCode.Char: one = new char[1]; break;
				case TypeCode.Int16: one = new short[1]; break;
				case TypeCode.UInt16: one = new ushort[1]; break;
				case TypeCode.Int32: one = new int[1]; break;
				case TypeCode.UInt32: one = new uint[1]; break;
				case TypeCode.Int64: one = new long[1]; break;
				case TypeCode.UInt64: one = new ulong[1]; break;
				case TypeCode.Single: one = new float[1]; break;
				case TypeCode.Double: one = new double[1]; break;
				case TypeCode.SByte: one = new sbyte[1]; break;
				case TypeCode.Byte: one = new byte[1]; break;
				default: return v;
			}

			try
			{
				one.SetValue(v, 0);
			}
			catch (Exception ex) when (ex is ArgumentException || ex is InvalidCastException)
			{
				return v; // nothing that widens: the call reports it
			}

			return Framework.Do.IsEnum(to) ? Enum.ToObject(to, one.GetValue(0)) : one.GetValue(0);
		}

		/// <summary>
		/// <see cref="DynValueToObjectOfType"/> for a type already known not to be by-reference.
		/// </summary>
		internal static object DynValueToObjectOfNonByRefType(DynValue value, Type desiredType, object defaultValue, bool isOptional, bool strict)
		{
			var converter = Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(value.Type, desiredType);
			if (converter != null)
			{
				var v = converter(value);
				if (v != null) return Widened(v, desiredType);
			}

			if (desiredType == TypeOf<DynValue>.Value)
				return value;

			if (desiredType == TypeOf<object>.Value)
				return DynValueToObject(value);

			string str = null;

			Type nt = Nullable.GetUnderlyingType(desiredType);
			Type nullableType = null;

			if (nt != null)
			{
				nullableType = desiredType;
				desiredType = nt;
			}

			StringConversions.StringSubtype stringSubType = StringConversions.GetStringSubtype(desiredType);

			switch (value.Type)
			{
				case DataType.Void:
					if (isOptional)
						return defaultValue;
					else if ((!Framework.Do.IsValueType(desiredType)) || (nullableType != null))
						return null;
					break;
				case DataType.Nil:
					if (Framework.Do.IsValueType(desiredType))
					{
						if (nullableType != null)
							return null;

						if (isOptional)
							return defaultValue;
					}
					else
					{
						return null;
					}
					break;
				case DataType.Boolean:
					if (desiredType == TypeOf<bool>.Value)
						return value.Boolean;
					if (stringSubType != StringConversions.StringSubtype.None)
						str = value.Boolean.ToString();
					break;
				case DataType.Number:
					{
						LuaValue number = value.ToLuaValue();
						string error;
						object converted = IntegerConversions.ToClr(ref number, desiredType, IntegerConversions.CodeOf(desiredType), strict, out error);

						if (converted == null && error == null)
							converted = IntegerConversions.ToEnum(ref number, desiredType, strict, out error);

						if (converted != null)
							return converted;

						if (error != null)
							throw new ScriptRuntimeException(error);
					}
					// Not for a char: the first digit of the number's text is no answer.
					if (stringSubType != StringConversions.StringSubtype.None && stringSubType != StringConversions.StringSubtype.Char)
						str = value.IsInteger ? LuaInteger.ToString(value.Integer) : strict ? NumberFormatting.ToLua55String(value.Number) : NumberFormatting.ToLua52String(value.Number);
					break;
				case DataType.String:
					if (stringSubType != StringConversions.StringSubtype.None)
						str = value.String;
					break;
				case DataType.Function:
					if (desiredType == TypeOf<Closure>.Value) return value.Function;
					else if (desiredType == TypeOf<ScriptFunctionDelegate>.Value) return value.Function.GetDelegate();
					else if (IsDelegateType(desiredType)) return value.Function.ToDelegate(desiredType);
					break;
				case DataType.ClrFunction:
					if (desiredType == TypeOf<CallbackFunction>.Value) return value.Callback;
					else if (desiredType == TypeOf<Func<ScriptExecutionContext, CallbackArguments, DynValue>>.Value) return value.Callback.ClrCallback;
					break;
				case DataType.UserData:
					if (value.UserData.Object != null)
					{
						var udObj = value.UserData.Object;
						var udDesc = value.UserData.Descriptor;

						if (udDesc.IsTypeCompatible(desiredType, udObj))
							return udObj;

						object exact;
						if (TryConvertExactInteger(udObj, desiredType, out exact))
							return exact;

						if (stringSubType != StringConversions.StringSubtype.None)
							str = udDesc.AsString(udObj);
					}
					break;
				case DataType.Table:
					if (desiredType == TypeOf<Table>.Value || Framework.Do.IsAssignableFrom(desiredType, TypeOf<Table>.Value))
						return value.Table;
					else
					{
						object o = TableConversions.ConvertTableToType(value.Table, desiredType);
						if (o != null)
							return o;
					}
					break;
				case DataType.Tuple:
					break;
			}

			if (stringSubType != StringConversions.StringSubtype.None && str != null)
				return StringConversions.ConvertString(stringSubType, str, desiredType, value.Type);

			throw ScriptRuntimeException.ConvertObjectFailed(value.Type, desiredType);
		}

		/// <summary>
		/// The conversion of <see cref="DynValueToObjectOfNonByRefType"/> of the argument at
		/// <paramref name="index"/>, without a <see cref="DynValue"/> for it (40 bytes) when it already has the
		/// type or is a number for a numeric parameter. A custom converter, int64, a Nullable and everything
		/// else take the general conversion. <paramref name="name"/> is that of the parameter, for an error, or the method (<see cref="IntegerConversions.BadArgument"/>).
		/// </summary>
		internal static object ArgumentToObject(CallbackArguments args, int index, Type desiredType, object name, object defaultValue, bool isOptional)
		{
			string error;
			object o = ConvertInPlace(args.ValueAt(index), desiredType, args.Lua55, out error);

			if (o != null)
				return o;

			if (error != null)
				throw IntegerConversions.BadArgument(args, index, name, error);

			DynValue value = args.RawGet(index, false) ?? DynValue.Void;

			// An argument that is missing or of another kind: the error names the parameter and what it takes. The
			// throw is after the block, see AGENTS.md. A number that does not fit keeps its own text.
			try
			{
				return DynValueToObjectOfNonByRefType(value, desiredType, defaultValue, isOptional, args.Lua55);
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (ScriptRuntimeException e) // a filter loses the stack trace of every exception: see Processing_LoopValue
			{
				if (!(name != null && !args.IsValue && e.ConversionTo == desiredType && e.ConversionFrom != DataType.Number))
					throw;

#else
			catch (ScriptRuntimeException e) when (name != null && !args.IsValue && e.ConversionTo == desiredType && e.ConversionFrom != DataType.Number)
			{
#endif
			}

			throw IntegerConversions.BadArgument(args, index, name, TypeText(desiredType) + " expected, got " + ValueText(value));
		}

		// For an error: the type as C# code writes it.
		internal static string TypeText(Type type)
		{
			Type inner = Nullable.GetUnderlyingType(type);

			if (inner != null)
				return TypeText(inner) + "?";

			if (Framework.Do.IsEnum(type))
				return type.Name;

			switch (Type.GetTypeCode(type))
			{
				case TypeCode.Boolean: return "bool";
				case TypeCode.Char: return "char";
				case TypeCode.SByte: return "sbyte";
				case TypeCode.Byte: return "byte";
				case TypeCode.Int16: return "short";
				case TypeCode.UInt16: return "ushort";
				case TypeCode.Int32: return "int";
				case TypeCode.UInt32: return "uint";
				case TypeCode.Int64: return "long";
				case TypeCode.UInt64: return "ulong";
				case TypeCode.Single: return "float";
				case TypeCode.Double: return "double";
				case TypeCode.Decimal: return "decimal";
				case TypeCode.String: return "string";
				default: return type.Name;
			}
		}

		// For an error: what the script gave, a userdata with the name of its type.
		private static string ValueText(DynValue value)
		{
			if (value.Type == DataType.Void)
				return "no value";

			if (value.Type == DataType.UserData && value.UserData.Descriptor != null)
				return value.UserData.Descriptor.Type.Name;

			return value.Type.ToLuaTypeString();
		}

		/// <summary>
		/// <see cref="DynValueToObjectOfType"/> of a VM value, with the same fast path as
		/// <see cref="ArgumentToObject"/>.
		/// </summary>
		/// <param name="name">The property or field that is written, for an error.</param>
		internal static object LuaValueToObjectOfType(Script script, LuaValue value, Type desiredType, string name)
		{
			bool lua55 = script != null && script.Lua55;
			string error;
			object o = ConvertInPlace(value, desiredType, lua55, out error);

			if (error != null)
				throw IntegerConversions.BadValue(name, error);

			return o ?? DynValueToObjectOfType(value.ToDynValue(), desiredType, null, false, lua55);
		}

		// Null for a value that needs the general conversion. A number or bool gets a box of its own at every call:
		// C# code that receives it as an object can lock it, compare it by reference or write into it.
		private static object ConvertInPlace(LuaValue value, Type desiredType, bool lua55, out string error)
		{
			error = null;

			if (Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion((DataType)((int)value.Type & LuaValue.TypeMask), desiredType) != null)
				return null;

			switch (value.Type)
			{
				case DataType.Boolean:
					if (desiredType == TypeOf<bool>.Value || desiredType == TypeOf<object>.Value)
						return value.Number != 0;
					break;
				case DataType.Number:
					if (lua55)
						goto case LuaValue.IntegerType;

					if (NumericConversions.IsNumericType(desiredType))
					{
						object d = NumericConversions.DoubleToType(desiredType, value.Number);
						if (!(d is double) || desiredType == TypeOf<double>.Value) // a double is what does not fit
							return d;
					}
					else if (desiredType == TypeOf<object>.Value)
						return value.Number;
					break;
				case LuaValue.IntegerType:
					{
						TypeCode code = IntegerConversions.CodeOf(desiredType);

						if (code != TypeCode.Empty)
							return IntegerConversions.ToClr(ref value, desiredType, code, true, out error);

						if (desiredType == TypeOf<object>.Value)
							return value.Type == LuaValue.IntegerType ? value.Integer : (object)value.Number;

						// The general conversion takes these too; here an error can name the parameter.
						Type type = Nullable.GetUnderlyingType(desiredType) ?? desiredType;
						return IntegerConversions.ToClr(ref value, type, IntegerConversions.CodeOf(type), true, out error)
							?? (error == null ? IntegerConversions.ToEnum(ref value, type, true, out error) : null);
					}
				case DataType.String:
					if (desiredType == TypeOf<string>.Value || desiredType == TypeOf<object>.Value)
						return value.Object;
					break;
				case DataType.Table:
					if (desiredType == TypeOf<Table>.Value || desiredType == TypeOf<object>.Value)
						return value.Object;
					break;
				case DataType.Function:
					if (desiredType == TypeOf<Closure>.Value || desiredType == TypeOf<object>.Value)
						return value.Object;
					break;
				case DataType.UserData:
					{
						UserData ud = (UserData)value.Object;

						if (ud.Object != null && desiredType != TypeOf<DynValue>.Value && Nullable.GetUnderlyingType(desiredType) == null
							&& (desiredType == TypeOf<object>.Value || ud.Descriptor.IsTypeCompatible(desiredType, ud.Object)))
							return ud.Object;
					}
					break;
			}

			return null;
		}

		/// <summary>
		/// Gets a relative weight of how much the conversion is matching the given types.
		/// Implementation must follow that of DynValueToObjectOfType.. it's not very DRY in that sense.
		/// However here we are in perf-sensitive path.. TODO : double-check the gain and see if a DRY impl is better.
		/// </summary>
		internal static int DynValueToObjectOfTypeWeight(DynValue value, Type desiredType, bool isOptional, bool lua55)
		{
			if (desiredType.IsByRef)
				desiredType = desiredType.GetElementType();

			var customConverter = Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(value.Type, desiredType);
			if (customConverter != null)
				return WEIGHT_CUSTOM_CONVERTER_MATCH;

			if (desiredType == TypeOf<DynValue>.Value)
				return WEIGHT_EXACT_MATCH;

			if (desiredType == TypeOf<object>.Value)
				return value.IsInteger ? WEIGHT_INTEGER_TO_OBJECT : WEIGHT_EXACT_MATCH;

			Type nt = Nullable.GetUnderlyingType(desiredType);
			Type nullableType = null;

			if (nt != null)
			{
				nullableType = desiredType;
				desiredType = nt;
			}

			StringConversions.StringSubtype stringSubType = StringConversions.GetStringSubtype(desiredType);

			switch (value.Type)
			{
				case DataType.Void:
					if (isOptional)
						return WEIGHT_VOID_WITH_DEFAULT;
					else if ((!Framework.Do.IsValueType(desiredType)) || (nullableType != null))
						return WEIGHT_VOID_WITHOUT_DEFAULT;
					break;
				case DataType.Nil:
					if (Framework.Do.IsValueType(desiredType))
					{
						if (nullableType != null)
							return WEIGHT_NIL_TO_NULLABLE;

						if (isOptional)
							return WEIGHT_NIL_WITH_DEFAULT;
					}
					else
					{
						return WEIGHT_NIL_TO_REFTYPE;
					}
					break;
				case DataType.Boolean:
					if (desiredType == TypeOf<bool>.Value)
						return WEIGHT_EXACT_MATCH;
					if (stringSubType != StringConversions.StringSubtype.None)
						return WEIGHT_BOOL_TO_STRING;
					break;
				case DataType.Number:
					if (Framework.Do.IsEnum(desiredType))
					{	// number to enum conv
						return WEIGHT_NUMBER_TO_ENUM;
					}
					if (NumericConversions.IsNumericType(desiredType))
						return value.IsInteger ? GetIntegerWeight(IntegerConversions.CodeOf(desiredType), value.Integer)
							: GetNumericTypeWeight(desiredType, value.Number, lua55);
					if (stringSubType != StringConversions.StringSubtype.None && stringSubType != StringConversions.StringSubtype.Char)
						return WEIGHT_NUMBER_TO_STRING;
					break;
				case DataType.String:
					if (stringSubType == StringConversions.StringSubtype.String)
						return WEIGHT_EXACT_MATCH;
					else if (stringSubType == StringConversions.StringSubtype.StringBuilder)
						return WEIGHT_STRING_TO_STRINGBUILDER;
					else if (stringSubType == StringConversions.StringSubtype.Char)
						return WEIGHT_STRING_TO_CHAR;
					break;
				case DataType.Function:
					if (desiredType == TypeOf<Closure>.Value) return WEIGHT_EXACT_MATCH;
					else if (desiredType == TypeOf<ScriptFunctionDelegate>.Value) return WEIGHT_EXACT_MATCH;
					else if (IsDelegateType(desiredType) && ClosureDelegates.CanCreate(desiredType)) return WEIGHT_FUNCTION_TO_DELEGATE;
					break;
				case DataType.ClrFunction:
					if (desiredType == TypeOf<CallbackFunction>.Value) return WEIGHT_EXACT_MATCH;
					else if (desiredType == TypeOf<Func<ScriptExecutionContext, CallbackArguments, DynValue>>.Value) return WEIGHT_EXACT_MATCH;
					break;
				case DataType.UserData:
					if (value.UserData.Object != null)
					{
						var udObj = value.UserData.Object;
						var udDesc = value.UserData.Descriptor;

						if (udDesc.IsTypeCompatible(desiredType, udObj))
							return WEIGHT_EXACT_MATCH;

						int exactWeight = GetExactIntegerWeight(udObj, desiredType);
						if (exactWeight != WEIGHT_NO_MATCH)
							return exactWeight;

						if (stringSubType != StringConversions.StringSubtype.None)
							return WEIGHT_USERDATA_TO_STRING;
					}
					break;
				case DataType.Table:
					if (desiredType == TypeOf<Table>.Value || Framework.Do.IsAssignableFrom(desiredType, TypeOf<Table>.Value))
						return WEIGHT_EXACT_MATCH;
					else if (TableConversions.CanConvertTableToType(value.Table, desiredType))
						return WEIGHT_TABLE_CONVERSION;
					break;
				case DataType.Tuple:
					break;
			}

			return WEIGHT_NO_MATCH;
		}

		/// <summary>
		/// A concrete delegate type: not Delegate or MulticastDelegate themselves, which have no signature.
		/// </summary>
		private static bool IsDelegateType(Type t)
		{
			return t != TypeOf<Delegate>.Value && t != TypeOf<MulticastDelegate>.Value && Framework.Do.IsAssignableFrom(TypeOf<Delegate>.Value, t);
		}

		/// <summary>
		/// A fractional number weighs less for an integral type than for float, so F(1.5) does not
		/// pick F(int) over F(float) and lose the fraction (upstream #293).
		/// </summary>
		private static int GetNumericTypeWeight(Type desiredType, double number, bool lua55)
		{
			if (desiredType == TypeOf<double>.Value)
				return WEIGHT_EXACT_MATCH;
			else if (desiredType == TypeOf<decimal>.Value)
				return WEIGHT_NUMBER_TO_DECIMAL;
			else if (desiredType == TypeOf<float>.Value)
				return WEIGHT_NUMBER_DOWNCAST;
			else if (lua55)
				return IsFractional(number) ? WEIGHT_NO_INTEGER : WEIGHT_WHOLE_FLOAT_TO_INTEGER;
			else
				return IsFractional(number) ? WEIGHT_FRACTION_TO_INTEGER : WEIGHT_NUMBER_DOWNCAST;
		}

		private static int GetIntegerWeight(TypeCode type, long integer)
		{
			switch (type)
			{
				case TypeCode.Double:
					return WEIGHT_INTEGER_TO_DOUBLE;
				case TypeCode.Decimal:
					return WEIGHT_INTEGER_TO_DECIMAL;
				case TypeCode.Single:
					return WEIGHT_INTEGER_TO_FLOAT;
			}

			if (!IntegerConversions.Fits(integer, type))
				return WEIGHT_NO_INTEGER;

			return type <= TypeCode.Byte ? WEIGHT_INTEGER_TO_1_BYTE
				: type <= TypeCode.UInt16 ? WEIGHT_INTEGER_TO_2_BYTES
				: type <= TypeCode.UInt32 ? WEIGHT_INTEGER_TO_4_BYTES : WEIGHT_INTEGER_TO_8_BYTES;
		}

		/// <summary>
		/// Whether a number has a fractional part (NaN counts as one). Overload resolution weighs
		/// such numbers differently, so its cache keys on this too.
		/// </summary>
		internal static bool IsFractional(double number)
		{
			return number != Math.Floor(number);
		}

		/// <summary>
		/// int64 goes to long and uint64 to ulong as exact matches. Either goes to any other
		/// integral type or decimal with a range check, weighted like a number downcast. They
		/// never go to double or float: that would bring back the rounding they exist to avoid.
		/// </summary>
		private static int GetExactIntegerWeight(object udObj, Type desiredType)
		{
			if (udObj is LuaInt64)
				return desiredType == TypeOf<long>.Value ? WEIGHT_EXACT_MATCH
					: IsIntegralOrDecimal(desiredType) ? WEIGHT_NUMBER_DOWNCAST : WEIGHT_NO_MATCH;

			if (udObj is LuaUInt64)
				return desiredType == TypeOf<ulong>.Value ? WEIGHT_EXACT_MATCH
					: IsIntegralOrDecimal(desiredType) ? WEIGHT_NUMBER_DOWNCAST : WEIGHT_NO_MATCH;

			return WEIGHT_NO_MATCH;
		}

		private static bool IsIntegralOrDecimal(Type t)
		{
			return t == TypeOf<long>.Value || t == TypeOf<ulong>.Value || t == TypeOf<int>.Value || t == TypeOf<uint>.Value
				|| t == TypeOf<short>.Value || t == TypeOf<ushort>.Value || t == TypeOf<sbyte>.Value || t == TypeOf<byte>.Value
				|| t == TypeOf<decimal>.Value;
		}

		/// <summary>
		/// Converts an int64 or uint64 to an integral CLR type or decimal. A value that does not
		/// fit raises a script error instead of wrapping.
		/// </summary>
		private static bool TryConvertExactInteger(object udObj, Type desiredType, out object result)
		{
			result = null;

			LuaInt64 i = udObj as LuaInt64;
			LuaUInt64 u = udObj as LuaUInt64;

			if ((i == null && u == null) || !IsIntegralOrDecimal(desiredType))
				return false;

			if (i != null && desiredType == TypeOf<long>.Value)
			{
				result = i.Value;
				return true;
			}

			if (u != null && desiredType == TypeOf<ulong>.Value)
			{
				result = u.Value;
				return true;
			}

			// decimal holds every 64-bit integer exactly, and its explicit conversions throw
			// OverflowException whatever the checked context.
			decimal d = (i != null) ? (decimal)i.Value : (decimal)u.Value;

			try
			{
				if (desiredType == TypeOf<long>.Value) result = (long)d;
				else if (desiredType == TypeOf<ulong>.Value) result = (ulong)d;
				else if (desiredType == TypeOf<int>.Value) result = (int)d;
				else if (desiredType == TypeOf<uint>.Value) result = (uint)d;
				else if (desiredType == TypeOf<short>.Value) result = (short)d;
				else if (desiredType == TypeOf<ushort>.Value) result = (ushort)d;
				else if (desiredType == TypeOf<sbyte>.Value) result = (sbyte)d;
				else if (desiredType == TypeOf<byte>.Value) result = (byte)d;
				else result = d;
			}
			catch (OverflowException)
			{
				throw new ScriptRuntimeException("{0} value {1} is out of range for {2}",
					(i != null) ? "int64" : "uint64", udObj, desiredType.Name);
			}

			return true;
		}




	}
}
