using System.Collections.Generic;

namespace MoonSharp.Interpreter.DataStructs
{
	/// <summary>
	/// A set of objects that are not null. A player has the code of Dictionary for objects anyway; HashSet brings its own.
	/// </summary>
	internal sealed class KeySet<T> where T : class
	{
		private readonly Dictionary<T, object> m_Items = new Dictionary<T, object>();

		public KeySet(params T[] items)
		{
			foreach (T item in items)
				Add(item);
		}

		/// <summary>
		/// A copy, so that the set can change while a loop goes over it.
		/// </summary>
		public List<T> ToList()
		{
			return new List<T>(m_Items.Keys);
		}

		/// <summary>
		/// Returns false when the item was there.
		/// </summary>
		public bool Add(T item)
		{
			if (m_Items.ContainsKey(item))
				return false;

			m_Items.Add(item, null);
			return true;
		}

		public bool Contains(T item)
		{
			return m_Items.ContainsKey(item);
		}

		public void Remove(T item)
		{
			m_Items.Remove(item);
		}
	}
}
