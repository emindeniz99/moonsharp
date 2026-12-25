using System;

namespace JsEngine
{
	// An array that grows. A List of a struct brings all its methods as machine code of its own for that struct, 13 to 21 KB; this has three.
	// It is a queue too, with Take: its rows are those from First on.
	sealed class Rows<T> where T : struct
	{
		public T[] Items = new T[4];
		public int Count, First;

		public void Add(T item)
		{
			if (Count == Items.Length)
				Array.Resize(ref Items, 2 * Count);

			Items[Count++] = item;
		}

		public T Take()
		{
			T item = Items[First];
			Items[First++] = default(T);

			if (First == Count)
				First = Count = 0;
			else if (First >= 32 && First > Count / 2)
			{
				Count -= First;
				Array.Copy(Items, First, Items, 0, Count);
				Array.Clear(Items, Count, First);
				First = 0;
			}

			return item;
		}

		public void Clear()
		{
			if (Count > 0)
				Array.Clear(Items, 0, Count);

			Count = First = 0;
		}

		public T[] ToArray()
		{
			if (Count == 0)
				return Array.Empty<T>();

			var all = new T[Count];
			Array.Copy(Items, all, Count);
			return all;
		}
	}
}
