using System;
using System.Collections.Generic;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// A collection of custom converters between MoonSharp types and CLR types.
	/// If a converter function is not specified or returns null, the standard conversion path applies.
	/// </summary>
	public class CustomConvertersCollection 
	{
		private Dictionary<Type, Func<DynValue, object>>[] m_Script2Clr = new Dictionary<Type, Func<DynValue, object>>[(int)LuaTypeExtensions.MaxConvertibleTypes + 1];
		private Dictionary<Type, Func<Script, object, DynValue>> m_Clr2Script = new Dictionary<Type, Func<Script, object, DynValue>>();



		internal CustomConvertersCollection()
		{
			for (int i = 0; i < m_Script2Clr.Length; i++)
				m_Script2Clr[i] = new Dictionary<Type, Func<DynValue, object>>();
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
			if ((int)scriptDataType >= m_Script2Clr.Length)
				throw new ArgumentException("scriptDataType");

			Dictionary<Type, Func<DynValue, object>> map = m_Script2Clr[(int)scriptDataType];

			if (converter == null)
			{
				if (map.ContainsKey(clrDataType))
					map.Remove(clrDataType);
			}
			else
			{
				UserDataRegistries.UnloadableTypes.Watch(clrDataType);
				map[clrDataType] = converter;
			}

			CountScriptToClrConversions();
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
		/// Changes whenever a converter from a script type to a CLR type is set, removed or cleared, so
		/// overload resolution can forget choices made under other converters.
		/// </summary>
		internal int ScriptToClrVersion
		{
			get { return m_Script2ClrVersion; }
		}

		int m_Script2ClrCount;
		int m_Script2ClrVersion;

		void CountScriptToClrConversions()
		{
			int count = 0;
			m_Script2ClrVersion++;

			foreach (var map in m_Script2Clr)
				count += map.Count;

			m_Script2ClrCount = count;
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
			if ((int)scriptDataType >= m_Script2Clr.Length)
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
			if (converter == null)
			{
				if (m_Clr2Script.ContainsKey(clrDataType))
					m_Clr2Script.Remove(clrDataType);
			}
			else
			{
				UserDataRegistries.UnloadableTypes.Watch(clrDataType);
				m_Clr2Script[clrDataType] = converter;
			}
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
			m_Clr2Script.Clear();

			for (int i = 0; i < m_Script2Clr.Length; i++)
				m_Script2Clr[i].Clear();

			m_Script2ClrCount = 0;
			m_Script2ClrVersion++;
		}

		/// <summary>
		/// Drops the converters of types that are unloading. A converter for another type stays, also when
		/// its function is code that unloads: the host removes that one.
		/// </summary>
		internal void Forget(Func<Type, bool> unloading)
		{
			UserDataRegistries.UnloadableTypes.Forget(m_Clr2Script, unloading);

			for (int i = 0; i < m_Script2Clr.Length; i++)
				UserDataRegistries.UnloadableTypes.Forget(m_Script2Clr[i], unloading);

			CountScriptToClrConversions();
		}

	}
}
