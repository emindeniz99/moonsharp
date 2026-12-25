using System;

namespace MoonSharp.Interpreter.DataStructs
{
	/// <summary>
	/// A list of structs, instead of a List&lt;T&gt; of them. il2cpp makes the whole code of a generic class again for each struct:
	/// 25 to 29 KB for a List&lt;T&gt;, most of it sorting, comparing and enumerating that nobody calls. For classes
	/// it makes that code once, so for them List&lt;T&gt; is right.
	/// </summary>
	internal sealed class GrowingArray<T>
	{
		T[] m_Items = new T[4];

		public int Count { get; private set; }

		public int Capacity { get { return m_Items.Length; } }

		// Without a check against Count: an index is one that the caller has from Add.
		public ref T this[int index] { get { return ref m_Items[index]; } }

		public void Add(T item)
		{
			if (Count == m_Items.Length)
				Array.Resize(ref m_Items, 2 * Count);

			m_Items[Count++] = item;
		}

		public T RemoveLast()
		{
			return m_Items[--Count];
		}

		public void Clear()
		{
			if (Count > 0)
				Array.Clear(m_Items, 0, Count);

			Count = 0;
		}

		public T[] ToArray()
		{
			T[] items = new T[Count];
			Array.Copy(m_Items, items, Count);
			return items;
		}
	}
}
