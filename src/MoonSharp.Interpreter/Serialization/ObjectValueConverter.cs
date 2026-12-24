using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Serialization
{
	public static class ObjectValueConverter
	{
		public static DynValue SerializeObjectToDynValue(Script script, object o, DynValue valueForNulls = null, DynValue valueForEmptyEnumerable = null)
		{
			return Convert(script, o, valueForNulls, valueForEmptyEnumerable, Script.HasIntegers(script), 1);
		}

		internal static DynValue Convert(Script script, object o, DynValue valueForNulls, DynValue valueForEmptyEnumerable, bool integers, int depth)
		{
			if (o == null)
				return valueForNulls ?? DynValue.Nil;

			Execution.VM.LuaValue number;

			if (integers && IntegerConversions.TryToNumber(true, o, out number))
				return CompiledAccess.NewDynValue(number);

			DynValue v = ClrToScriptConversions.TryObjectToTrivialDynValue(script, o);

			if (v != null)
				return v;

			if (o is Enum)
				return CompiledAccess.NewDynValue(IntegerConversions.EnumToNumber(integers, o));

			// An object that leads back to itself, or a property that makes a new one each time, such as
			// Vector3.normalized, would otherwise recurse until the process dies.
			if (depth > Execution.VM.Processor.MAX_NATIVE_NESTING || !Execution.VM.Processor.HasStackLeft(depth))
				throw new ScriptRuntimeException("object nesting exceeds {0} levels", Execution.VM.Processor.MAX_NATIVE_NESTING);

			Table t = new Table(script);

			System.Collections.IEnumerable ienum = o as System.Collections.IEnumerable;

			if (ienum != null)
			{
				foreach (object obj in ienum)
				{
					t.SetValue(t.Length + 1, Convert(script, obj, valueForNulls, valueForEmptyEnumerable, integers, depth + 1).ToLuaValue());
				}

				if (valueForEmptyEnumerable != null && t.Length == 0)
				{
					return valueForEmptyEnumerable;
				}
			}
			else
			{
				Type type = o.GetType();

				foreach (PropertyInfo pi in Framework.Do.GetProperties(type))
				{
					var getter = Framework.Do.GetGetMethod(pi);

					if (getter == null || getter.GetParameters().Length > 0)
						continue; // write-only, or an indexer

					var isStatic = getter.IsStatic;
					var obj = getter.Invoke(isStatic ? null : o, null); // convoluted workaround for --full-aot Mono execution

					// Not Set, which takes a value for the version of the script: JSON has integers without one.
					var key = Execution.VM.LuaValue.FromString(pi.Name);
					t.SetValue(ref key, Convert(script, obj, valueForNulls, valueForEmptyEnumerable, integers, depth + 1).ToLuaValue());
				}
			}

			return DynValue.NewTable(t);
		}
	}
}
