using System;

namespace MoonSharp.Interpreter.DataStructs
{
	/// <summary>
	/// A list without the interfaces of List&lt;T&gt;. il2cpp makes the whole code of a generic class again for each struct:
	/// 25 to 29 KB for a List&lt;T&gt;, most of it sorting, comparing and enumerating that nobody calls. For classes it makes
	/// that code once, but sets up the type, its interfaces and theirs at the first use of each List&lt;T&gt;: 0.02 ms on a desktop,
	/// and a game waits for all of them when it starts. So what every start needs is one of these too.
	/// </summary>
	internal sealed class GrowingArray<T>
	{
		T[] m_Items;

		public int Count { get; private set; }

		public int Capacity { get { return m_Items == null ? 0 : m_Items.Length; } }

		// Without a check against Count: an index is one that the caller has from Add.
		public ref T this[int index] { get { return ref m_Items[index]; } }

		public void Add(T item)
		{
			if (m_Items == null)
				m_Items = new T[4];
			else if (Count == m_Items.Length)
				Array.Resize(ref m_Items, 2 * Count);

			m_Items[Count++] = item;
		}

		public void Reserve(int capacity)
		{
			if (Capacity < capacity)
				Array.Resize(ref m_Items, capacity);
		}

		public T RemoveLast()
		{
			T last = m_Items[--Count];
			m_Items[Count] = default(T);
			return last;
		}

		public void Clear()
		{
			Truncate(0);
		}

		public void Truncate(int count)
		{
			if (Count > count)
				Array.Clear(m_Items, count, Count - count);

			Count = count;
		}

		public T[] ToArray()
		{
			if (Count == 0)
				return NoItems<T>.Array;

			T[] items = new T[Count];
			Array.Copy(m_Items, items, Count);
			return items;
		}
	}

	/// <summary>
	/// One empty array for all. Not in <see cref="GrowingArray{T}"/>: il2cpp asks in each method of a class with a static field
	/// whether it is initialized.
	/// </summary>
	internal static class NoItems<T>
	{
		public static readonly T[] Array = new T[0];
	}
}
