using System;
using System.Collections.Generic;
using System.Threading;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// A collection of custom converters between MoonSharp types and CLR types.
	/// If a converter function is not specified or returns null, the standard conversion path applies.
	/// </summary>
	public class CustomConvertersCollection 
	{
		// Scripts on every thread read these without a lock. So a change makes a copy and replaces the array or the
		// dictionary, with Volatile.Write for the reason that OverloadedMethodMemberDescriptor gives.
		private readonly object m_Lock = new object();

		// One for each script type, and a last one that is always empty and new in each array (ScriptToClrState).
		private Dictionary<Type, Func<DynValue, object>>[] m_Script2Clr;
		private Dictionary<Type, Func<Script, object, DynValue>> m_Clr2Script;



		internal CustomConvertersCollection()
		{
			Clear();
		}

		// This needs to be evaluated further (doesn't work well with inheritance)
		//
		// 		private Dictionary<Type, Dictionary<Type, Func<object, object>>> m_Script2ClrUserData = new Dictionary<Type, Dictionary<Type, Func<object, object>>>();
		//
		//public void SetScriptToClrUserDataSpecificCustomConversion(Type destType, Type userDataType, Func<object, object> converter = null)
		//{
		//	var destTypeMap = m_Script2ClrUserData.GetOrCreate(destType, () => new Dictionary<Type, Func<object, object>>());
		//	destTypeMap[userDataType] = converter;

		//	SetScriptToClrCustomConversion(DataType.UserData, destType, v => DispatchUserDataCustomConverter(destTypeMap, v));
		//}

		//private object DispatchUserDataCustomConverter(Dictionary<Type, Func<object, object>> destTypeMap, DynValue v)
		//{
		//	if (v.Type != DataType.UserData)
		//		return null;

		//	if (v.UserData.Object == null)
		//		return null;

		//	Func<object, object> converter;

		//	for (Type userDataType = v.UserData.Object.GetType();
		//		userDataType != typeof(object);
		//		userDataType = userDataType.BaseType)
		//	{
		//		if (destTypeMap.TryGetValue(userDataType, out converter))
		//		{
		//			return converter(v.UserData.Object);
		//		}
		//	}

		//	return null;
		//}

		//public Func<object, object> GetScriptToClrUserDataSpecificCustomConversion(Type destType, Type userDataType)
		//{
		//	Dictionary<Type, Func<object, object>> destTypeMap;

		//	if (m_Script2ClrUserData.TryGetValue(destType, out destTypeMap))
		//	{
		//		Func<object, object> converter;

		//		if (destTypeMap.TryGetValue(userDataType, out converter))
		//		{
		//			return converter;
		//		}
		//	}

		//	return null;
		//}



		/// <summary>
		/// Sets a custom converter from a script data type to a CLR data type. Set null to remove a previous custom converter.
		/// </summary>
		/// <param name="scriptDataType">The script data type</param>
		/// <param name="clrDataType">The CLR data type.</param>
		/// <param name="converter">The converter, or null.</param>
		public void SetScriptToClrCustomConversion(DataType scriptDataType, Type clrDataType, Func<DynValue, object> converter = null)
		{
			if ((int)scriptDataType > (int)LuaTypeExtensions.MaxConvertibleTypes)
				throw new ArgumentException("scriptDataType");

			if (converter != null)
				UserDataRegistries.UnloadableTypes.Watch(clrDataType);

			lock (m_Lock)
			{
				var maps = (Dictionary<Type, Func<DynValue, object>>[])m_Script2Clr.Clone();
				maps[(int)scriptDataType] = Changed(maps[(int)scriptDataType], clrDataType, converter);
				ReplaceScriptToClr(maps);
			}
		}

		private static Dictionary<Type, T> Changed<T>(Dictionary<Type, T> map, Type type, T converter) where T : class
		{
			map = new Dictionary<Type, T>(map);

			if (converter == null)
				map.Remove(type);
			else
				map[type] = converter;

			return map;
		}

		/// <summary>
		/// Whether any converter from a script type to a CLR type is registered. Overload resolution
		/// weighs such conversions, so its signature table is used only while there are none.
		/// </summary>
		internal bool HasScriptToClrConversions
		{
			get { return m_Script2ClrCount > 0; }
		}

		/// <summary>
		/// Another object whenever a converter from a script type to a CLR type is set, removed or cleared, so
		/// overload resolution can forget choices made under other converters. Found through the array, so a thread that
		/// sees the new one sees the new converters. Not the array itself, which would keep the types of unloaded code.
		/// </summary>
		internal object ScriptToClrState
		{
			get { return m_Script2Clr[STATE]; }
		}

		const int STATE = (int)LuaTypeExtensions.MaxConvertibleTypes + 1;

		int m_Script2ClrCount;

		void ReplaceScriptToClr(Dictionary<Type, Func<DynValue, object>>[] maps)
		{
			int count = 0;
			maps[STATE] = new Dictionary<Type, Func<DynValue, object>>();

			foreach (var map in maps)
				count += map.Count;

			Volatile.Write(ref m_Script2Clr, maps);
			m_Script2ClrCount = count;
		}

		/// <summary>
		/// Whether there is a converter from a script type to any CLR type.
		/// </summary>
		internal bool ConvertsFrom(DataType from)
		{
			return m_Script2ClrCount > 0 && (int)from <= (int)LuaTypeExtensions.MaxConvertibleTypes && m_Script2Clr[(int)from].Count > 0;
		}

		/// <summary>
		/// Whether there is a converter from a script type to <typeparamref name="T"/>. The type comes last: on
		/// IL2CPP typeof is a lookup under a lock, about 300 instructions.
		/// </summary>
		internal bool HasScriptToClr<T>(DataType from)
		{
			return m_Script2ClrCount > 0 && GetScriptToClrCustomConversion(from, typeof(T)) != null;
		}

		/// <summary>
		/// Whether there is a converter from <typeparamref name="T"/> to a script value (see <see cref="HasScriptToClr"/>).
		/// </summary>
		internal bool HasClrToScript<T>()
		{
			return m_Clr2Script.Count > 0 && GetClrToScriptCustomConversion(typeof(T)) != null;
		}

		/// <summary>
		/// The converter from the type of <paramref name="obj"/> to a script value, or null.
		/// </summary>
		internal Func<Script, object, DynValue> GetClrToScriptOf(object obj)
		{
			return m_Clr2Script.Count > 0 ? GetClrToScriptCustomConversion(obj.GetType()) : null;
		}

		/// <summary>
		/// Gets a custom converter from a script data type to a CLR data type, or null
		/// </summary>
		/// <param name="scriptDataType">The script data type</param>
		/// <param name="clrDataType">The CLR data type.</param>
		/// <returns>The converter function, or null if not found</returns>
		public Func<DynValue, object> GetScriptToClrCustomConversion(DataType scriptDataType, Type clrDataType)
		{
			// Generated code asks for every argument, and nearly no program has one.
			if (m_Script2ClrCount == 0 || (int)scriptDataType > (int)LuaTypeExtensions.MaxConvertibleTypes)
				return null;

			// Checked on every argument conversion: an empty map answers without hashing the type.
			Dictionary<Type, Func<DynValue, object>> map = m_Script2Clr[(int)scriptDataType];
			return (map.Count == 0) ? null : map.GetOrDefault(clrDataType);
		}

		/// <summary>
		/// Sets a custom converter from a CLR data type. Set null to remove a previous custom converter.
		/// </summary>
		/// <param name="clrDataType">The CLR data type.</param>
		/// <param name="converter">The converter, or null.</param>
		public void SetClrToScriptCustomConversion(Type clrDataType, Func<Script, object, DynValue> converter = null)
		{
			if (converter != null)
				UserDataRegistries.UnloadableTypes.Watch(clrDataType);

			lock (m_Lock)
				Volatile.Write(ref m_Clr2Script, Changed(m_Clr2Script, clrDataType, converter));
		}

		/// <summary>
		/// Sets a custom converter from a CLR data type. Set null to remove a previous custom converter.
		/// </summary>
		/// <typeparam name="T">The CLR data type.</typeparam>
		/// <param name="converter">The converter, or null.</param>
		public void SetClrToScriptCustomConversion<T>(Func<Script, T, DynValue> converter = null)
		{
			SetClrToScriptCustomConversion(typeof(T), converter == null ? null : (Func<Script, object, DynValue>)((s, o) => converter(s, (T)o)));
		}


		/// <summary>
		/// Gets a custom converter from a CLR data type, or null
		/// </summary>
		/// <param name="clrDataType">Type of the color data.</param>
		/// <returns>The converter function, or null if not found</returns>
		public Func<Script, object, DynValue> GetClrToScriptCustomConversion(Type clrDataType)
		{
			return (m_Clr2Script.Count == 0) ? null : m_Clr2Script.GetOrDefault(clrDataType);
		}

		/// Sets a custom converter from a CLR data type. Set null to remove a previous custom converter.
		/// </summary>
		/// <param name="clrDataType">The CLR data type.</param>
		/// <param name="converter">The converter, or null.</param>
		[Obsolete("This method is deprecated. Use the overloads accepting functions with a Script argument.")]
		public void SetClrToScriptCustomConversion(Type clrDataType, Func<object, DynValue> converter = null)
		{
			SetClrToScriptCustomConversion(clrDataType, converter == null ? null : (Func<Script, object, DynValue>)((s, o) => converter(o)));
		}

		/// <summary>
		/// Sets a custom converter from a CLR data type. Set null to remove a previous custom converter.
		/// </summary>
		/// <typeparam name="T">The CLR data type.</typeparam>
		/// <param name="converter">The converter, or null.</param>
		[Obsolete("This method is deprecated. Use the overloads accepting functions with a Script argument.")]
		public void SetClrToScriptCustomConversion<T>(Func<T, DynValue> converter = null)
		{
			SetClrToScriptCustomConversion(typeof(T), converter == null ? null : (Func<Script, object, DynValue>)((s, o) => converter((T)o)));
		}


		/// <summary>
		/// Removes all converters.
		/// </summary>
		public void Clear()
		{
			var maps = new Dictionary<Type, Func<DynValue, object>>[STATE + 1];

			// One empty map for all: a change replaces a map and does not write into it.
			var empty = new Dictionary<Type, Func<DynValue, object>>();

			for (int i = 0; i < STATE; i++)
				maps[i] = empty;

			lock (m_Lock)
			{
				Volatile.Write(ref m_Clr2Script, new Dictionary<Type, Func<Script, object, DynValue>>());
				ReplaceScriptToClr(maps);
			}
		}

		/// <summary>
		/// Drops the converters of types that are unloading. A converter for another type stays, also when
		/// its function is code that unloads: the host removes that one.
		/// </summary>
		internal void Forget(Func<Type, bool> unloading)
		{
			lock (m_Lock)
			{
				var toScript = new Dictionary<Type, Func<Script, object, DynValue>>(m_Clr2Script);
				UserDataRegistries.UnloadableTypes.Forget(toScript, unloading);
				Volatile.Write(ref m_Clr2Script, toScript);

				var maps = Array.ConvertAll(m_Script2Clr, map => new Dictionary<Type, Func<DynValue, object>>(map));

				foreach (var map in maps)
					UserDataRegistries.UnloadableTypes.Forget(map, unloading);

				ReplaceScriptToClr(maps);
			}
		}

	}
}
