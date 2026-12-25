using System;

namespace JsEngine
{
	// A list of objects for what runs at each start. The first use of a List<X> costs IL2CPP 0.2 million instructions for each X, since it sets up
	// eight interfaces and eighty methods; this has none of the one and few of the other.
	sealed class Many<T> where T : class
	{
		T[] m_Items = new T[4];

		public int Count { get; private set; }

		public T this[int k] { get { return m_Items[k]; } }

		public void Add(T item)
		{
			if (Count == m_Items.Length)
				Array.Resize(ref m_Items, 2 * Count);

			m_Items[Count++] = item;
		}

		public int IndexOf(T item)
		{
			for (int k = 0; k < Count; k++)
				if ((object)m_Items[k] == item)
					return k;

			return -1;
		}

		// Leaves so many of them, if there are more.
		public void Cut(int count)
		{
			while (Count > count)
				m_Items[--Count] = null;
		}

		public void Clear()
		{
			if (Count > 0)
				Array.Clear(m_Items, 0, Count);

			Count = 0;
		}

		public T[] ToArray()
		{
			if (Count == 0)
				return Array.Empty<T>();

			var all = new T[Count];
			Array.Copy(m_Items, all, Count);
			return all;
		}
	}
}
