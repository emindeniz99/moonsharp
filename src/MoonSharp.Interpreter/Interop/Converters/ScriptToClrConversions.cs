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
					return value.Number;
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
		internal static object DynValueToObjectOfType(DynValue value, Type desiredType, object defaultValue, bool isOptional)
		{
			if (desiredType.IsByRef)
				desiredType = desiredType.GetElementType();

			return DynValueToObjectOfNonByRefType(value, desiredType, defaultValue, isOptional);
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
		internal static object DynValueToObjectOfNonByRefType(DynValue value, Type desiredType, object defaultValue, bool isOptional)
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
					if (Framework.Do.IsEnum(desiredType))
					{	// number to enum conv
						Type underType = Enum.GetUnderlyingType(desiredType);
						object n = NumericConversions.DoubleToType(underType, value.Number);
						if (n.GetType() == underType)
							return Enum.ToObject(desiredType, n);
						break;
					}
					if (NumericConversions.IsNumericType(desiredType))
					{
						object d = NumericConversions.DoubleToType(desiredType, value.Number);
						if (!(d is double) || desiredType == TypeOf<double>.Value) // a double is what does not fit
							return d;
						break;
					}
					// Not for a char: the first digit of the number's text is no answer.
					if (stringSubType != StringConversions.StringSubtype.None && stringSubType != StringConversions.StringSubtype.Char)
						str = NumberFormatting.ToShortestString(value.Number);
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
		/// else take the general conversion.
		/// </summary>
		internal static object ArgumentToObject(CallbackArguments args, int index, Type desiredType, object defaultValue, bool isOptional)
		{
			return ConvertInPlace(args.ValueAt(index), desiredType)
				?? DynValueToObjectOfNonByRefType(args.RawGet(index, false) ?? DynValue.Void, desiredType, defaultValue, isOptional);
		}

		/// <summary>
		/// <see cref="DynValueToObjectOfType"/> of a VM value, with the same fast path as
		/// <see cref="ArgumentToObject"/>.
		/// </summary>
		internal static object LuaValueToObjectOfType(LuaValue value, Type desiredType)
		{
			return ConvertInPlace(value, desiredType) ?? DynValueToObjectOfType(value.ToDynValue(), desiredType, null, false);
		}

		// Null for a value that needs the general conversion. A number or bool gets a box of its own at every call:
		// C# code that receives it as an object can lock it, compare it by reference or write into it.
		private static object ConvertInPlace(LuaValue value, Type desiredType)
		{
			if (Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(value.Type, desiredType) != null)
				return null;

			switch (value.Type)
			{
				case DataType.Boolean:
					if (desiredType == TypeOf<bool>.Value || desiredType == TypeOf<object>.Value)
						return value.Number != 0;
					break;
				case DataType.Number:
					if (NumericConversions.IsNumericType(desiredType))
					{
						object d = NumericConversions.DoubleToType(desiredType, value.Number);
						if (!(d is double) || desiredType == TypeOf<double>.Value) // a double is what does not fit
							return d;
					}
					else if (desiredType == TypeOf<object>.Value)
						return value.Number;
					break;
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
		internal static int DynValueToObjectOfTypeWeight(DynValue value, Type desiredType, bool isOptional)
		{
			if (desiredType.IsByRef)
				desiredType = desiredType.GetElementType();

			var customConverter = Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(value.Type, desiredType);
			if (customConverter != null)
				return WEIGHT_CUSTOM_CONVERTER_MATCH;

			if (desiredType == TypeOf<DynValue>.Value)
				return WEIGHT_EXACT_MATCH;

			if (desiredType == TypeOf<object>.Value)
				return WEIGHT_EXACT_MATCH;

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
						return GetNumericTypeWeight(desiredType, value.Number);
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
		private static int GetNumericTypeWeight(Type desiredType, double number)
		{
			if (desiredType == TypeOf<double>.Value)
				return WEIGHT_EXACT_MATCH;
			else if (desiredType == TypeOf<decimal>.Value)
				return WEIGHT_NUMBER_TO_DECIMAL;
			else if (desiredType == TypeOf<float>.Value || !IsFractional(number))
				return WEIGHT_NUMBER_DOWNCAST;
			else
				return WEIGHT_FRACTION_TO_INTEGER;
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
