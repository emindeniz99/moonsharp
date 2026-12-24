using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// Converts a <typeparamref name="T"/> to a VM value as <see cref="DynValue.FromObject"/> does, without
	/// boxing it when <typeparamref name="T"/> is a common primitive type. The converter is chosen once per
	/// type, so a call does not test the type again (idea 7 of docs/research/xlua.md).
	/// </summary>
	internal static class ClrToScript<T>
	{
		// Null when T has no typed conversion. Created from method groups, not by reflection, so AOT
		// compilers see every instantiation the code uses.
		static readonly Func<Script, T, LuaValue> s_Typed = (Func<Script, T, LuaValue>)TypedConversions.ClrToScriptFor(typeof(T));

		internal static LuaValue Convert(Script script, T value)
		{
			// A custom converter, registered at any time, wins as in ClrToScriptConversions.
			if (s_Typed != null && !Script.GlobalOptions.CustomConverters.HasClrToScript<T>())
				return s_Typed(script, value);

			LuaValue v = ClrToScriptConversions.ObjectToLuaValue(script, value);
			TypedConversions.CheckOwnership(script, ref v);
			return v;
		}

		/// <summary>
		/// Whether an argument of this declared type is the whole list of a <c>params object[]</c>: C# passes a
		/// string[] as the list, and a value declared as object or IEnumerable as one item, whatever it holds.
		/// </summary>
		internal static readonly bool IsArgumentList = typeof(object[]).IsAssignableFrom(typeof(T));

		static readonly bool s_HasNoOwner = typeof(T).IsPrimitive || typeof(T) == typeof(string);

		/// <summary>
		/// A result of a callback: <see cref="Convert"/> without the check of the owner, which results do not have.
		/// </summary>
		internal static LuaValue ConvertResult(Script script, T value)
		{
			return s_HasNoOwner ? Convert(script, value) : ClrToScriptConversions.ObjectToLuaValue(script, value);
		}
	}

	/// <summary>
	/// Converts a VM value to a <typeparamref name="T"/> as <see cref="DynValue.ToObject{T}"/> does, without a
	/// <see cref="DynValue"/> when <typeparamref name="T"/> is a common type and the value already has it.
	/// </summary>
	internal static class ScriptToClr<T>
	{
		static readonly Func<LuaValue, bool, T> s_Convert = (Func<LuaValue, bool, T>)TypedConversions.ScriptToClrFor(typeof(T)) ?? ToObject;


		static readonly bool s_IsDynValue = typeof(T) == typeof(DynValue);

		/// <summary>
		/// The result of a call: the first of several values, or all of them as a <see cref="DynValue"/>.
		/// </summary>
		internal static T ConvertResult(Script script, LuaValue result)
		{
			return s_Convert(s_IsDynValue ? result : result.ToScalar(), script.Lua55);
		}

		// Nullable<X> takes the general path: it converts to X first.
		static readonly bool s_IsNullable = Nullable.GetUnderlyingType(typeof(T)) != null;

		internal static T ToObject(LuaValue value, bool lua55)
		{
			// A userdata whose object already is a T, as DynValueToObjectOfType returns it, without a
			// DynValue for the value (40 bytes per call returning a class or struct to C#).
			if (value.Type == DataType.UserData && !s_IsNullable)
			{
				UserData ud = (UserData)value.Object;
				object o = ud.Object;

				if (o is T && !Script.GlobalOptions.CustomConverters.HasScriptToClr<T>(DataType.UserData)
					&& ud.Descriptor.IsTypeCompatible(typeof(T), o))
					return (T)o;
			}

			object converted = ScriptToClrConversions.DynValueToObjectOfType(value.ToDynValue(), TypeOf<T>.Value, null, false, lua55);
			return converted == null ? default(T) : (T)converted;
		}
	}

	internal static class TypedConversions
	{
		internal static Delegate ClrToScriptFor(Type t)
		{
			if (t == typeof(double)) return new Func<Script, double, LuaValue>(FromDouble);
			if (t == typeof(float)) return new Func<Script, float, LuaValue>(FromSingle);
			if (t == typeof(int)) return new Func<Script, int, LuaValue>(FromInt32);
			if (t == typeof(long)) return new Func<Script, long, LuaValue>(FromInt64);
			if (t == typeof(bool)) return new Func<Script, bool, LuaValue>(FromBoolean);
			if (t == typeof(string)) return new Func<Script, string, LuaValue>(FromString);
			if (t == typeof(DynValue)) return new Func<Script, DynValue, LuaValue>(FromDynValue);
			if (t == typeof(Table)) return new Func<Script, Table, LuaValue>(FromTable);
			if (t == typeof(Closure)) return new Func<Script, Closure, LuaValue>(FromClosure);
			return null;
		}

		static LuaValue FromDouble(Script script, double x) { return LuaValue.FromNumber(x); }
		static LuaValue FromSingle(Script script, float x) { return LuaValue.FromNumber(x); }
		static LuaValue FromBoolean(Script script, bool x) { return LuaValue.FromBoolean(x); }

		// Two returns: Mono copies the value once more for a conditional expression.
		static LuaValue FromInt32(Script script, int x)
		{
			if (Script.HasIntegers(script))
				return LuaValue.FromInteger(x);

			return LuaValue.FromNumber(x);
		}

		static LuaValue FromInt64(Script script, long x)
		{
			if (Script.HasIntegers(script))
				return LuaValue.FromInteger(x);

			if (script != null && script.Options.ExactInt64Interop)
				return LuaInt64.NewDynValue(x).ToLuaValue();

			return LuaValue.FromNumber(x);
		}

		static LuaValue FromString(Script script, string x)
		{
			return x == null ? LuaValue.Nil : LuaValue.FromString(x);
		}

		static LuaValue FromDynValue(Script script, DynValue x)
		{
			if (x == null)
				return LuaValue.Nil;

			LuaValue v = x.ToLuaValue(script);
			CheckOwnership(script, ref v);
			return v;
		}

		static LuaValue FromTable(Script script, Table x)
		{
			if (x == null)
				return LuaValue.Nil;

			script.CheckScriptOwnership(x);
			return LuaValue.FromObject(DataType.Table, x);
		}

		static LuaValue FromClosure(Script script, Closure x)
		{
			if (x == null)
				return LuaValue.Nil;

			script.CheckScriptOwnership(x);
			return LuaValue.FromObject(DataType.Function, x);
		}

		/// <summary>
		/// The check Script.Call makes on each argument: tables, functions, coroutines and userdata of another
		/// script are refused.
		/// </summary>
		internal static void CheckOwnership(Script script, ref LuaValue v)
		{
			if (ScriptPrivateResource_Extension.IsPrivate(v.Type))
				script.CheckScriptOwnership((IScriptPrivateResource)v.Object);
		}

		internal static Delegate ScriptToClrFor(Type t)
		{
			if (t == typeof(double)) return new Func<LuaValue, bool, double>(ToDouble);
			if (t == typeof(float)) return new Func<LuaValue, bool, float>(ToSingle);
			if (t == typeof(int)) return new Func<LuaValue, bool, int>(ToInt32);
			if (t == typeof(long)) return new Func<LuaValue, bool, long>(ToInt64);
			if (t == typeof(bool)) return new Func<LuaValue, bool, bool>(ToBoolean);
			if (t == typeof(string)) return new Func<LuaValue, bool, string>(ToStringValue);
			if (t == typeof(DynValue)) return new Func<LuaValue, bool, DynValue>(ToDynValue);
			if (t == typeof(Table)) return new Func<LuaValue, bool, Table>(ToTable);
			if (t == typeof(Closure)) return new Func<LuaValue, bool, Closure>(ToClosure);
			return null;
		}

		// Whether no custom converter is registered from this script type to this CLR type.
		static bool NoConv<T>(DataType from)
		{
			return !Script.GlobalOptions.CustomConverters.HasScriptToClr<T>(from);
		}

		// The ranges and Convert calls below are NumericConversions.DoubleToType's: a number outside them
		// takes the general conversion, which reports the error.
		static double ToDouble(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Number && NoConv<double>(DataType.Number))
				return v.Number;
			if (v.Type == LuaValue.IntegerType && NoConv<double>(DataType.Number))
				return v.Integer;
			return ScriptToClr<double>.ToObject(v, lua55);
		}

		static float ToSingle(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Number && NoConv<float>(DataType.Number))
				return System.Convert.ToSingle(v.Number);
			if (v.Type == LuaValue.IntegerType && NoConv<float>(DataType.Number))
				return (float)(double)v.Integer;
			return ScriptToClr<float>.ToObject(v, lua55);
		}

		static int ToInt32(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Number && !lua55 && NoConv<int>(DataType.Number) && v.Number >= -2147483648.0 && v.Number <= 2147483647.0)
				return System.Convert.ToInt32(v.Number);
			if (v.Type == LuaValue.IntegerType && v.Integer == (int)v.Integer && NoConv<int>(DataType.Number))
				return (int)v.Integer;
			return ScriptToClr<int>.ToObject(v, lua55);
		}

		static long ToInt64(LuaValue v, bool lua55)
		{
			if (v.Type == LuaValue.IntegerType && NoConv<long>(DataType.Number))
				return v.Integer;
			// 2^63 is an exact double; below it Convert does not overflow.
			if (v.Type == DataType.Number && !lua55 && NoConv<long>(DataType.Number) && v.Number >= -9223372036854775808.0 && v.Number < 9223372036854775808.0)
				return NumericConversions.ToInt64(v.Number);
			return ScriptToClr<long>.ToObject(v, lua55);
		}

		static bool ToBoolean(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Boolean && NoConv<bool>(DataType.Boolean))
				return v.Number != 0;
			return ScriptToClr<bool>.ToObject(v, lua55);
		}

		static string ToStringValue(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.String && NoConv<string>(DataType.String))
				return (string)v.Object;
			return ScriptToClr<string>.ToObject(v, lua55);
		}

		static DynValue ToDynValue(LuaValue v, bool lua55)
		{
			if (NoConv<DynValue>((DataType)((int)v.Type & LuaValue.TypeMask)))
				return v.ToDynValue();
			return ScriptToClr<DynValue>.ToObject(v, lua55);
		}

		static Table ToTable(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Table && NoConv<Table>(DataType.Table))
				return (Table)v.Object;
			return ScriptToClr<Table>.ToObject(v, lua55);
		}

		static Closure ToClosure(LuaValue v, bool lua55)
		{
			if (v.Type == DataType.Function && NoConv<Closure>(DataType.Function))
				return (Closure)v.Object;
			return ScriptToClr<Closure>.ToObject(v, lua55);
		}
	}
}
