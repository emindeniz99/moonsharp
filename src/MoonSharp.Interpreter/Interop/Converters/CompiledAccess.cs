using System;
using System.Linq.Expressions;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// What the expression trees of the optimized access modes call to convert between the VM and C#. The common
	/// numbers and bool pass without a box; any other type passes as an object, with the conversion of
	/// <see cref="ScriptToClrConversions"/> and <see cref="ClrToScriptConversions"/>.
	/// </summary>
	internal static class CompiledAccess
	{
		// How often reflection serves a member before LazyOptimized compiles it. A game that loads uses many members once, and
		// on Mono compiling takes as long as a thousand uses through reflection.
		internal static int UsesBefore = 32; // the tests set it to 1

		/// <summary>
		/// Counts a use of a member that is not compiled yet, and says whether it is time. Threads can lose a count.
		/// </summary>
		internal static bool IsDue(ref int uses)
		{
			return uses >= UsesBefore || ++uses == UsesBefore;
		}

		/// <summary>
		/// Whether every member uses reflection, whatever access mode a host asks for. An IL2CPP build has no code for expression
		/// trees. It would never run it, but Unity's linker can keep all of a package, and with that 1.3 MB.
		/// </summary>
		public static bool IsOff
		{
			get
			{
#if ENABLE_IL2CPP
				return true;
#else
				return Script.GlobalOptions.Platform.IsRunningOnAOT();
#endif
			}
		}

		/// <summary>
		/// Whether <see cref="TryGet(LuaValue, out double)"/> and <see cref="Value(Script, double)"/> have an overload for the type.
		/// </summary>
		public static bool IsUnboxed(Type t)
		{
			return t == typeof(double) || t == typeof(float) || t == typeof(int) || t == typeof(bool);
		}

#if !ENABLE_IL2CPP
		/// <summary>TryGet(value, out result).</summary>
		public static Expression CallTryGet(Expression value, ParameterExpression result)
		{
			return Expression.Call(typeof(CompiledAccess).GetMethod("TryGet", new[] { typeof(LuaValue), result.Type.MakeByRefType() }), value, result);
		}

		/// <summary>Value(script, x), a <see cref="LuaValue"/>.</summary>
		public static Expression CallValue(Expression script, Expression x)
		{
			return Expression.Call(typeof(CompiledAccess).GetMethod("Value", new[] { typeof(Script), x.Type }), script, x);
		}

		/// <summary>
		/// A getter that gives a number or bool to the VM without a box.
		/// </summary>
		public static Func<Script, object, LuaValue> CompileGetter(Func<Expression, Expression> read)
		{
			var script = Expression.Parameter(typeof(Script), "script");
			var obj = Expression.Parameter(typeof(object), "obj");
			return Expression.Lambda<Func<Script, object, LuaValue>>(CallValue(script, read(obj)), script, obj).Compile();
		}

		/// <summary>
		/// A setter that takes a number or bool of the VM without a box; false, with nothing written, when the value
		/// needs the general conversion.
		/// </summary>
		public static Func<object, LuaValue, bool> CompileSetter(Type type, Func<Expression, Expression, Expression> store)
		{
			var obj = Expression.Parameter(typeof(object), "obj");
			var value = Expression.Parameter(typeof(LuaValue), "value");
			var x = Expression.Variable(type, "x");

			return Expression.Lambda<Func<object, LuaValue, bool>>(
				Expression.Block(new[] { x }, Expression.AndAlso(CallTryGet(value, x), Expression.Block(store(obj, x), Expression.Constant(true)))),
				obj, value).Compile();
		}

		/// <summary>
		/// The object of an instance member: a struct in place inside its box (Unbox, not Convert, which would copy
		/// it), so a member that changes it changes the userdata as it does under reflection.
		/// </summary>
		public static Expression Instance(Expression obj, Type type)
		{
			return type.IsValueType ? Expression.Unbox(obj, type) : Expression.Convert(obj, type);
		}
#endif

		static bool IsPlain(LuaValue v, DataType type, Type to)
		{
			return v.Type == type && Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(type, to) == null;
		}

		static bool IsPlainNumber(LuaValue v, Type to)
		{
			return (v.Type == DataType.Number || v.Type == LuaValue.IntegerType)
				&& Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(DataType.Number, to) == null;
		}

		public static bool TryGet(LuaValue v, out double x)
		{
			x = v.Type == LuaValue.IntegerType ? v.Integer : v.Number;
			return IsPlainNumber(v, typeof(double));
		}

		public static bool TryGet(LuaValue v, out float x)
		{
			x = (float)(v.Type == LuaValue.IntegerType ? v.Integer : v.Number);
			return IsPlainNumber(v, typeof(float));
		}

		public static bool TryGet(LuaValue v, out int x)
		{
			if (v.Type == LuaValue.IntegerType)
			{
				x = unchecked((int)v.Integer);
				return x == v.Integer && IsPlainNumber(v, typeof(int));
			}

			// A number with a fraction takes the general conversion, which knows the version of the script.
			x = v.Number >= int.MinValue && v.Number <= int.MaxValue ? (int)v.Number : 0;
			return x == v.Number && IsPlainNumber(v, typeof(int));
		}

		public static bool TryGet(LuaValue v, out bool x)
		{
			x = v.Number != 0;
			return IsPlain(v, DataType.Boolean, typeof(bool));
		}

		static bool IsPlain(Type from)
		{
			return Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(from) == null;
		}

		public static LuaValue Value(Script script, double x)
		{
			return IsPlain(typeof(double)) ? LuaValue.FromNumber(x) : ClrToScriptConversions.ObjectToLuaValue(script, x);
		}

		public static LuaValue Value(Script script, float x)
		{
			return IsPlain(typeof(float)) ? LuaValue.FromNumber(x) : ClrToScriptConversions.ObjectToLuaValue(script, x);
		}

		public static LuaValue Value(Script script, int x)
		{
			return IsPlain(typeof(int)) ? (Script.HasIntegers(script) ? LuaValue.FromInteger(x) : LuaValue.FromNumber(x)) : ClrToScriptConversions.ObjectToLuaValue(script, x);
		}

		public static LuaValue Value(Script script, bool x)
		{
			return IsPlain(typeof(bool)) ? LuaValue.FromBoolean(x) : ClrToScriptConversions.ObjectToLuaValue(script, x);
		}

		/// <summary>An argument of any other type, or one that <c>TryGet</c> does not take.</summary>
		public static object Argument(CallbackArguments args, int index, ParameterDescriptor parameter)
		{
			return ScriptToClrConversions.ArgumentToObject(args, index, parameter.NonByRefType, parameter.Name, parameter.DefaultValue, parameter.HasDefaultValue);
		}

		/// <summary>The result of a method, by <see cref="Value(Script, double)"/>.</summary>
		public static DynValue Return(ScriptExecutionContext context, LuaValue result)
		{
			return context != null && context.LentByProcessor ? context.Return(result) : NewDynValue(result);
		}

		/// <summary>
		/// A DynValue that belongs to the caller: <see cref="LuaValue.ToDynValue"/> shares the ones of small numbers.
		/// </summary>
		public static DynValue NewDynValue(LuaValue value)
		{
			return value.Type == DataType.Number ? DynValue.NewNumber(value.Number)
				: value.Type == LuaValue.IntegerType ? DynValue.NewInteger(value.Integer)
				: value.Type == DataType.Boolean ? DynValue.NewBoolean(value.Number != 0)
				: value.ToDynValue();
		}

		/// <summary>
		/// The result of a method of any other type, by <see cref="ScriptExecutionContext.Return(object)"/>.
		/// </summary>
		public static DynValue Return(ScriptExecutionContext context, Script script, object result)
		{
			return context != null ? context.Return(result) : ClrToScriptConversions.ObjectToDynValue(script, result);
		}
	}
}
