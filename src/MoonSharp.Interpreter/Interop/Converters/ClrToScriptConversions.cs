using System;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
using MoonSharp.Interpreter.Interop.StandardDescriptors;
using MoonSharp.Interpreter.Interop.UserDataRegistries;

namespace MoonSharp.Interpreter.Interop.Converters
{
	internal static class ClrToScriptConversions
	{
		/// <summary>
		/// Tries to convert a CLR object to a MoonSharp value, using "trivial" logic.
		/// Skips on custom conversions, etc.
		/// Does NOT throw on failure.
		/// </summary>
		internal static DynValue TryObjectToTrivialDynValue(Script script, object obj)
		{
			if (obj == null)
				return DynValue.Nil;

			if (obj is DynValue)
				return (DynValue)obj;

			if (obj is bool)
				return DynValue.NewBoolean((bool)obj);

			if (obj is string || obj is StringBuilder || obj is char)
				return DynValue.NewString(obj.ToString());

			double number;

			if (NumericConversions.TryToDouble(obj, out number))
				return NewNumber(script, obj, number);

			if (obj is Table)
				return DynValue.NewTable((Table)obj);

			return null;
		}


		/// <summary>
		/// Tries to convert a CLR object to a MoonSharp value, using "simple" logic.
		/// Does NOT throw on failure.
		/// </summary>
		internal static DynValue TryObjectToSimpleDynValue(Script script, object obj)
		{
			if (obj == null)
				return DynValue.Nil;

			if (obj is DynValue)
				return (DynValue)obj;

			var converter = Script.GlobalOptions.CustomConverters.GetClrToScriptOf(obj);
			if (converter != null)
			{
				var v = converter(script, obj);
				if (v != null)
					return v;
			}

			if (obj is bool)
				return DynValue.NewBoolean((bool)obj);

			if (obj is string)
				return DynValue.NewString((string)obj);

			if (obj is Closure)
				return DynValue.NewClosure((Closure)obj);

			if (obj is Table)
				return DynValue.NewTable((Table)obj);

			double number;

			if (IsLuaNumber(script, obj, out number))
				return NewNumber(script, obj, number);

			return TryOtherToSimpleDynValue(script, obj);
		}

		static DynValue NewNumber(Script script, object obj, double number)
		{
			return Script.HasIntegers(script) ? CompiledAccess.NewDynValue(IntegerConversions.ToNumber(true, obj, number)) : DynValue.NewNumber(number);
		}

		// Whether a C# value is a Lua number: a long or ulong is not one with ExactInt64Interop.
		static bool IsLuaNumber(Script script, object obj, out double number)
		{
			return NumericConversions.TryToDouble(obj, out number)
				&& !((obj is long || obj is ulong) && script != null && script.Options.ExactInt64Interop);
		}

		// The rest of TryObjectToSimpleDynValue, after the types that ObjectToLuaValue converts by itself.
		static DynValue TryOtherToSimpleDynValue(Script script, object obj)
		{
			if (obj is StringBuilder || obj is char)
				return DynValue.NewString(obj.ToString());

			// With ExactInt64Interop: IsLuaNumber.
			if (obj is long)
				return LuaInt64.NewDynValue((long)obj);
			if (obj is ulong)
				return LuaUInt64.NewDynValue((ulong)obj);

			if (obj is CallbackFunction)
				return DynValue.NewCallback((CallbackFunction)obj);

			// A type check, not d.Method: reading Method throws on NativeAOT and IL2CPP for a delegate
			// compiled from an expression tree, and the old signature check cast any other delegate
			// type with the same signature, which threw InvalidCastException.
			var callback = obj is Delegate ? obj as Func<ScriptExecutionContext, CallbackArguments, DynValue> : null;
			if (callback != null)
				return DynValue.NewCallback(callback);

			return null;
		}


		/// <summary>
		/// Tries to convert a CLR object to a MoonSharp value, using more in-depth analysis
		/// </summary>
		internal static DynValue ObjectToDynValue(Script script, object obj)
		{
			DynValue v = TryObjectToSimpleDynValue(script, obj);
			if (v != null) return v;

			UserData created;
			v = ObjectToValue(script, obj, out created);
			return created != null ? DynValue.NewUserData(created) : v;
		}

		/// <summary>
		/// <see cref="ObjectToDynValue"/> as a VM value. A new userdata, what an object of a registered type
		/// becomes, goes into the value without a <see cref="DynValue"/> around it (40 bytes per argument of a
		/// call from C#).
		/// </summary>
		internal static LuaValue ObjectToLuaValue(Script script, object obj)
		{
			if (obj == null)
				return LuaValue.Nil;

			DynValue v = obj as DynValue;

			if (v == null)
			{
				// "is", not GetType and typeof: on IL2CPP each of those is a lookup under a lock.
				if (Script.GlobalOptions.CustomConverters.GetClrToScriptOf(obj) != null)
				{
					v = TryObjectToSimpleDynValue(script, obj);
				}
				else
				{
					// These go into the value directly, without the DynValue that it would be converted from (40 bytes).
					if (obj is string)
						return LuaValue.FromString((string)obj);

					if (obj is bool)
						return LuaValue.FromBoolean((bool)obj);

					double number;

					if (IsLuaNumber(script, obj, out number))
						return Script.HasIntegers(script) ? IntegerConversions.ToNumber(true, obj, number) : LuaValue.FromNumber(number);

					if (obj is Table)
					{
						((Table)obj).EnterScript(script);
						return LuaValue.FromObject(DataType.Table, obj);
					}

					if (obj is Closure)
						return LuaValue.FromObject(DataType.Function, obj);

					TypeDescriptorRegistry.ObjectType known = TypeDescriptorRegistry.RecentObjectType(obj.GetType());

					if (known != null && known.BecomesUserData)
						return LuaValue.FromObject(DataType.UserData, UserData.New(obj, known.Descriptor));

					v = TryOtherToSimpleDynValue(script, obj);
				}

				if (v == null)
				{
					UserData created;
					v = ObjectToValue(script, obj, out created);

					if (created != null)
						return LuaValue.FromObject(DataType.UserData, created);
				}
			}

			return v.ToLuaValue(script);
		}

		// The conversion of an object that is not simple: a new userdata comes back in created and the result is null,
		// anything else as the result.
		static DynValue ObjectToValue(Script script, object obj, out UserData created)
		{
			created = null;
			DynValue v = null;

			// int64 and uint64 carry their own descriptor and need no registration.
			if (obj is LuaInt64)
				return ((LuaInt64)obj).ToDynValue();
			if (obj is LuaUInt64)
				return ((LuaUInt64)obj).ToDynValue();

			// Lists and dictionaries convert to tables below, also under automatic registration, unless
			// a registered type covers them (upstream #274). The policy is asked first: the interface
			// checks cost more than its answer, and only an auto-registering policy needs them.
			Type objType = obj.GetType();
			if (TypeDescriptorRegistry.RegistrationPolicy.AllowTypeAutoRegistration(objType)
				&& (obj is System.Collections.IList || obj is System.Collections.IDictionary))
			{
				IUserDataDescriptor descriptor = TypeDescriptorRegistry.GetDescriptorForType(objType, true, allowAutoRegistration: false);
				if (descriptor != null)
				{
					created = UserData.New(obj, descriptor);
					return null;
				}
			}
			else
			{
				v = UserData.Create(obj, objType, out created);

				if (created != null)
				{
					// The next object of this type skips all that. Not an enum, whose named values share one userdata.
					TypeDescriptorRegistry.ObjectType known = TypeDescriptorRegistry.RecentObjectType(objType);

					if (known != null && known.Descriptor == created.Descriptor && !(created.Descriptor is StandardEnumUserDataDescriptor))
						known.BecomesUserData = true;
				}

				if (v != null || created != null) return v;
			}

			if (obj is Type)
				v = UserData.CreateStatic(obj as Type);

			// unregistered enums go as integers
			if (obj is Enum)
				return CompiledAccess.NewDynValue(IntegerConversions.EnumToNumber(Script.HasIntegers(script), obj));

			if (v != null) return v;

			if (obj is Delegate)
				return DynValue.NewCallback(CallbackFunction.FromDelegate(script, (Delegate)obj));

			if (obj is MethodInfo)
			{
				MethodInfo mi = (MethodInfo)obj;

				if (mi.IsStatic)
				{
					return DynValue.NewCallback(CallbackFunction.FromMethodInfo(script, mi));
				}
			}

			// An array of rank 2 or more is an IList whose indexer throws: not convertible, as other types.
			if (obj is Array && ((Array)obj).Rank != 1)
				throw ScriptRuntimeException.ConvertObjectFailed(obj);

			if (obj is System.Collections.IList)
			{
				Table t = TableConversions.ConvertIListToTable(script, (System.Collections.IList)obj);
				return DynValue.NewTable(t);
			}

			if (obj is System.Collections.IDictionary)
			{
				Table t = TableConversions.ConvertIDictionaryToTable(script, (System.Collections.IDictionary)obj);
				return DynValue.NewTable(t);
			}

			var enumerator = EnumerationToDynValue(script, obj);
			if (enumerator != null) return enumerator;


			throw ScriptRuntimeException.ConvertObjectFailed(obj);
		}

		/// <summary>
		/// Converts an IEnumerable or IEnumerator to a DynValue
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <returns></returns>
		public static DynValue EnumerationToDynValue(Script script, object obj)
		{
			if (obj is System.Collections.IEnumerable)
			{
				var enumer = (System.Collections.IEnumerable)obj;
				return EnumerableWrapper.ConvertIterator(script, enumer.GetEnumerator());
			}

			if (obj is System.Collections.IEnumerator)
			{
				var enumer = (System.Collections.IEnumerator)obj;
				return EnumerableWrapper.ConvertIterator(script, enumer);
			}

			return null;
		}



	}
}
