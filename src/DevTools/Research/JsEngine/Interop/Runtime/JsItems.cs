using System;

namespace JsEngine.Generated
{
	// A new array for a script, which generated code fills from a list of C#.
	public struct JsItems
	{
		readonly JsRegistry m_Registry;
		readonly JsArray m_Array;
		readonly bool m_IsFrozen;

		internal JsItems(JsRegistry registry, int capacity, bool isFrozen, ref Value to)
		{
			m_Registry = registry;
			m_IsFrozen = isFrozen;
			m_Array = registry.Runtime.NewItems(capacity);
			to.SetObject(Tag.Array, m_Array);
		}

		ref Value Next()
		{
			if (m_Array.Length == m_Array.Items.Length)
			{
				m_Registry.Runtime.Charge(16 * (m_Array.Length + 4));
				Array.Resize(ref m_Array.Items, 2 * m_Array.Length + 4);
			}

			return ref m_Array.Items[m_Array.Length++];
		}

		public void Add(double value) { Next().SetNumber(double.IsNaN(value) ? double.NaN : value); }
		public void Add(bool value) { Next().SetBoolean(value); }
		public void AddLong(long value) { Next().SetNumber(JsCall.Exactly(value)); }
		public void AddLong(ulong value) { Next().SetNumber(JsCall.Exactly(value)); }
		public void Add(JsValue value) { Next() = value.For(m_Registry.Engine); }
		public void AddNull() { Next().SetEmpty(Tag.Null); }
		public void Add(string value) { m_Registry.Runtime.SetText(ref Next(), value); }
		public void AddObject(object value) { m_Registry.SetObject(ref Next(), value); }

		public JsFields AddStruct(JsStruct s)
		{
			PlainObject o = m_Registry.Runtime.MakeStruct(s);
			Next().SetObject(Tag.Object, o);
			return new JsFields(s, o);
		}

		public JsItems AddItems(int capacity) { return new JsItems(m_Registry, capacity, m_IsFrozen, ref Next()); }

		public JsStruct StructOf(Type type) { return m_Registry.StructOf(type); }

		// After the last one.
		public void End()
		{
			if (m_IsFrozen)
				m_Registry.Runtime.Freeze(m_Array);
		}
	}
}
