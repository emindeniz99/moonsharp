using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using MoonSharp.Interpreter.Compatibility;

namespace MoonSharp.Interpreter.Interop.Converters
{
	internal static class TableConversions
	{
		// How many lists and dictionaries this thread is converting, each inside the one before.
		[ThreadStatic]
		static int s_Depth;

		// A collection can contain itself. At this depth the conversion fails instead of overflowing the stack.
		static void EnterCollection()
		{
			if (s_Depth >= Execution.VM.Processor.MAX_NATIVE_NESTING || !Execution.VM.Processor.HasStackLeft(s_Depth))
				throw new ScriptRuntimeException("collection nesting exceeds {0} levels", Execution.VM.Processor.MAX_NATIVE_NESTING);

			s_Depth++;
		}

		/// <summary>
		/// Converts an IList to a Lua table.
		/// </summary>
		internal static Table ConvertIListToTable(Script script, System.Collections.IList list)
		{
			EnterCollection();

			try
			{
				Table t = new Table(script);
				for (int i = 0; i < list.Count; i++)
				{
					t[i + 1] = ClrToScriptConversions.ObjectToDynValue(script, list[i]);
				}
				return t;
			}
			finally
			{
				s_Depth--;
			}
		}

		/// <summary>
		/// Converts an IDictionary to a Lua table.
		/// </summary>
		internal static Table ConvertIDictionaryToTable(Script script, System.Collections.IDictionary dict)
		{
			EnterCollection();

			try
			{
				Table t = new Table(script);

				foreach (System.Collections.DictionaryEntry kvp in dict)
				{
					DynValue key = ClrToScriptConversions.ObjectToDynValue(script, kvp.Key);
					DynValue val = ClrToScriptConversions.ObjectToDynValue(script, kvp.Value);
					t.Set(key, val);
				}

				return t;
			}
			finally
			{
				s_Depth--;
			}
		}

		/// <summary>
		/// Determines whether the specified table can be converted to the specified type
		/// </summary>
		/// <param name="table">The table.</param>
		/// <param name="t">The type.</param>
		/// <returns></returns>
		internal static bool CanConvertTableToType(Table table, Type t)
		{
			if (Framework.Do.IsAssignableFrom(t, typeof(Dictionary<object, object>)))
				return true;
			else if (Framework.Do.IsAssignableFrom(t, typeof(Dictionary<DynValue, DynValue>)))
				return true;
			else if (Framework.Do.IsAssignableFrom(t, typeof(List<object>)))
				return true;
			else if (Framework.Do.IsAssignableFrom(t, typeof(List<DynValue>)))
				return true;
			else if (Framework.Do.IsAssignableFrom(t, typeof(object[])))
				return true;
			else if (Framework.Do.IsAssignableFrom(t, typeof(DynValue[])))
				return true;

			if (Framework.Do.IsGenericType(t))
			{
				Type generic = t.GetGenericTypeDefinition();

				if ((generic == typeof(List<>))
					|| (generic == typeof(IList<>))
					 || (generic == typeof(ICollection<>))
					 || (generic == typeof(IEnumerable<>)))
				{
					return true;
				}
				else if ((generic == typeof(Dictionary<,>))
					|| (generic == typeof(IDictionary<,>)))
				{
					return true;
				}
			}

			if (t.IsArray && t.GetArrayRank() == 1)
				return true;

			return false;
		}

		

		/// <summary>
		/// Converts a table to a CLR object of a given type
		/// </summary>
		internal static object ConvertTableToType(Table table, Type t)
		{
			if (Framework.Do.IsAssignableFrom(t, typeof(Dictionary<object, object>)))
				return TableToDictionary<object, object>(table, v => v.ToObject(), v => v.ToObject());
			else if (Framework.Do.IsAssignableFrom(t, typeof(Dictionary<DynValue, DynValue>)))
				return TableToDictionary<DynValue, DynValue>(table, v => v, v => v);
			else if (Framework.Do.IsAssignableFrom(t, typeof(List<object>)))
				return TableToList<object>(table, v => v.ToObject());
			else if (Framework.Do.IsAssignableFrom(t, typeof(List<DynValue>)))
				return TableToList<DynValue>(table, v => v);
			else if (Framework.Do.IsAssignableFrom(t, typeof(object[])))
				return TableToList<object>(table, v => v.ToObject()).ToArray();
			else if (Framework.Do.IsAssignableFrom(t, typeof(DynValue[])))
				return TableToList<DynValue>(table, v => v).ToArray();

			if (Framework.Do.IsGenericType(t))
			{
				Type generic = t.GetGenericTypeDefinition();

				if ((generic == typeof(List<>))
					|| (generic == typeof(IList<>))
					 || (generic == typeof(ICollection<>))
					 || (generic == typeof(IEnumerable<>)))
				{
					return ConvertTableToListOfGenericType(t, Framework.Do.GetGenericArguments(t)[0], table);
				}
				else if ((generic == typeof(Dictionary<,>))
					|| (generic == typeof(IDictionary<,>)))
				{
					return ConvertTableToDictionaryOfGenericType(t, Framework.Do.GetGenericArguments(t)[0], Framework.Do.GetGenericArguments(t)[1], table);
				}
			}

			if (t.IsArray && t.GetArrayRank() == 1)
				return ConvertTableToArrayOfGenericType(t, t.GetElementType(), table);

			return null;
		}


		/// <summary>
		/// Converts a table to a <see cref="Dictionary{K,V}"/>
		/// </summary>
		// The constructor is found by reflection; NativeAOT keeps it only when told.
		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(Dictionary<,>))]
		internal static object ConvertTableToDictionaryOfGenericType(Type dictionaryType, Type keyType, Type valueType, Table table)
		{
			var dic = (System.Collections.IDictionary)Create(dictionaryType, typeof(Dictionary<,>), keyType, valueType);

			foreach (var kvp in table.Pairs)
			{
				object key = ScriptToClrConversions.DynValueToObjectOfType(kvp.Key, keyType, null, false, Script.RefusesFractions(table.OwnerScript));
				object val = ScriptToClrConversions.DynValueToObjectOfType(kvp.Value, valueType, null, false, Script.RefusesFractions(table.OwnerScript));

				if (dic.Contains(key))
					throw SameKey(keyType, key);

				dic.Add(key, val);
			}

			return dic;
		}

		/// <summary>
		/// Converts a table to a T[]
		/// </summary>
		internal static object ConvertTableToArrayOfGenericType(Type arrayType, Type itemType, Table table)
		{
			List<object> lst = new List<object>();

			for (int i = 1, l = table.Length; i <= l; i++)
			{
				DynValue v = table.Get(i);
				object o = ScriptToClrConversions.DynValueToObjectOfType(v, itemType, null, false, Script.RefusesFractions(table.OwnerScript));
				lst.Add(o);
			}

			System.Collections.IList array = (System.Collections.IList)Activator.CreateInstance(arrayType, new object[] { lst.Count });

			for (int i = 0; i < lst.Count; i++)
				array[i] = lst[i];

			return array;
		}


		/// <summary>
		/// Converts a table to a <see cref="List{T}"/>
		/// </summary>
		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(List<>))]
		internal static object ConvertTableToListOfGenericType(Type listType, Type itemType, Table table)
		{
			var lst = (System.Collections.IList)Create(listType, typeof(List<>), itemType);

			for (int i = 1, l = table.Length; i <= l; i++)
			{
				DynValue v = table.Get(i);
				object o = ScriptToClrConversions.DynValueToObjectOfType(v, itemType, null, false, Script.RefusesFractions(table.OwnerScript));
				lst.Add(o);
			}

			return lst;
		}

		// A new collection for a parameter of the given type, which can be an interface of it.
		private static object Create(Type type, Type generic, params Type[] arguments)
		{
			Exception reason;

			try
			{
				return Activator.CreateInstance(type.GetGenericTypeDefinition() == generic ? type : generic.MakeGenericType(arguments));
			}
			catch (Exception ex)
			{
				reason = ex;
			}

			// NativeAOT and IL2CPP before Unity 2022.1 have no code for a List of a value type that the app never makes.
			// What they throw differs, and no pcall catches it.
			string name = generic.Name.Substring(0, generic.Name.IndexOf('`')) + "<"
				+ string.Join(", ", Array.ConvertAll(arguments, ScriptToClrConversions.TypeText)) + ">";
			throw new ScriptRuntimeException("cannot make a {0} from a table: this build has no code for it. Write 'new {0}();' in C# code that runs when the game starts ({1})",
				name, reason.GetType().Name);
		}

		/// <summary>
		/// Converts a table to a <see cref="List{T}"/>, known in advance
		/// </summary>
		internal static List<T> TableToList<T>(Table table, Func<DynValue, T> converter)
		{
			List<T> lst = new List<T>();

			for (int i = 1, l = table.Length; i <= l; i++)
			{
				DynValue v = table.Get(i);
				T o = converter(v);
				lst.Add(o);
			}

			return lst;
		}

		private static ScriptRuntimeException SameKey(Type keyType, object key)
		{
			return new ScriptRuntimeException("two keys of the table convert to the same {0}, {1}", keyType.Name, key);
		}

		/// <summary>
		/// Converts a table to a Dictionary, known in advance
		/// </summary>
		internal static Dictionary<TK, TV> TableToDictionary<TK, TV>(Table table, Func<DynValue, TK> keyconverter, Func<DynValue, TV> valconverter)
		{
			Dictionary<TK, TV> dict = new Dictionary<TK, TV>();

			foreach (var kvp in table.Pairs)
			{
				TK key = keyconverter(kvp.Key);
				TV val = valconverter(kvp.Value);

				// A custom converter, or a DynValue that is equal to another, can give one key twice.
				if (dict.ContainsKey(key))
					throw SameKey(typeof(TK), key);

				dict.Add(key, val);
			}

			return dict;
		}





	}
}
