using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The elements that are far behind the others. An array with such ones is sparse: JsArray.Length is more than Items has, every place of Items is an element
	// or a hole, and Data has the rest by place. Odd is not null then, so the loop writes with SetElement. A place from 1e9 on is a name (Runtime.IndexOf), but it
	// makes the length of an array longer all the same.
	sealed class FarItems
	{
		readonly Dictionary<int, Cell> m_Items = new Dictionary<int, Cell>();
		int[] m_Places; // the smallest first; null after a change

		public int Count { get { return m_Items.Count; } }

		public Dictionary<int, Cell>.ValueCollection Cells { get { return m_Items.Values; } }

		public bool TryGet(int at, out Cell cell) { return m_Items.TryGetValue(at, out cell); }

		public void Put(int at, ref Value value)
		{
			Cell cell;

			if (m_Items.TryGetValue(at, out cell))
			{
				cell.Value.Set(ref value);
				return;
			}

			m_Items[at] = new Cell { Value = value };
			m_Places = null;
		}

		public void Remove(int at)
		{
			if (m_Items.Remove(at))
				m_Places = null;
		}

		public int[] Places()
		{
			if (m_Places == null)
			{
				m_Places = new int[m_Items.Count];
				m_Items.Keys.CopyTo(m_Places, 0);
				Array.Sort(m_Places);
			}

			return m_Places;
		}
	}

	sealed partial class Runtime
	{
		const double MostPlaces = 4294967295; // a length is not more than this
		const int MostGap = 1 << 20, MostEmpty = 1 << 22; // holes that an array has room for before a write behind them, and that a new length or new Array(n) makes

		// The place that a name from 1e9 on has in an array, or -1.
		static double FarPlaceOf(Name name)
		{
			string text = name.Text;
			long place = 0;

			if (text == null || text.Length != 10 || text[0] == '0')
				return -1;

			for (int k = 0; k < 10; k++)
			{
				if (text[k] < '0' || text[k] > '9')
					return -1;

				place = 10 * place + (text[k] - '0');
			}

			return place < MostPlaces ? place : -1;
		}

		// Before an array gets a name: one that is a place makes it longer. False: its length cannot change.
		static bool Reach(JsObject o, Name name)
		{
			var array = o as JsArray;
			double place = array != null ? FarPlaceOf(name) : -1;

			if (place < 0 || place < array.Size)
				return true;

			if (array.Odd != null && array.Odd.LengthIsFixed)
				return false;

			MakeSparse(array);
			array.Length = (int)(uint)(place + 1);
			return true;
		}

		static void MakeSparse(JsArray o)
		{
			for (int k = o.Near; k < o.Items.Length; k++)
				o.Items[k].SetEmpty(Tag.Hole);

			o.Data = o.Data ?? new FarItems();
			o.Odd = o.Odd ?? new OddItems();
		}

		// Items reaches the length again.
		static void EndSparse(JsArray o)
		{
			o.Data = null;

			if (o.Odd != null && o.Odd.IsPlain)
				o.Odd = null;
		}

		// Items has become longer: what is near now comes out of the far ones.
		static void TakeNear(JsArray o, int from)
		{
			var far = (FarItems)o.Data;

			for (int k = from; k < o.Items.Length; k++)
				o.Items[k].SetEmpty(Tag.Hole);

			foreach (int at in far.Places())
			{
				Cell cell;

				if (at >= o.Items.Length)
					break;

				far.TryGet(at, out cell);
				o.Items[at].Set(ref cell.Value);
				far.Remove(at);
			}

			if (o.Size <= o.Items.Length)
				EndSparse(o);
		}

		// The items from a length on go. Whether they may is asked before.
		bool Shorten(JsArray o, double length)
		{
			int near = o.Near, work = near - (int)Math.Min(length, near) >> 3;
			var far = o.Data as FarItems;

			for (int k = (int)Math.Min(length, near); k < near; k++)
				o.Items[k].SetEmpty(o.Size > o.Items.Length ? Tag.Hole : Tag.Undefined);

			if (far != null)
			{
				m_Deletes++; // for (k in list) sees a hole among the near places by itself, and not that a far one is gone
				work += far.Count + (o.Size > 1e9 ? o.Shape.Count : 0);

				if (o.Size - length < far.Count)
					for (double k = Math.Max(length, near); k < Math.Min(o.Size, int.MaxValue); k++)
						far.Remove((int)k);
				else
					foreach (int at in far.Places())
						if (at >= length)
							far.Remove(at);

				if (o.Size > 1e9)
					for (int slot = o.Shape.Count - 1; slot >= 0; slot--)
						if (FarPlaceOf(o.Shape.KeyOf(slot)) >= length)
							Rebuild(o, o.Shape.Proto, slot, true, 0);
			}

			o.Length = (int)(uint)length;

			if (far != null && length <= o.Items.Length)
				EndSparse(o);

			return Work(work);
		}

		// The value of an item of a result, at a place that can be a name.
		bool PutItem(JsArray o, double at, ref Value value)
		{
			return at < 1e9 ? SetItem(o, (int)at, ref value) : at < MostPlaces ? CreateProperty(o, Value.Of(at), value) : Fail("RangeError", "Invalid array length");
		}

		// Whether Stack[at] is a sparse array in which a hole is only a hole.
		bool IsSparse(int at) { return Stack[at].IsArray && ((JsArray)Stack[at].Object).Data is FarItems && !HasProtoItems((JsArray)Stack[at].Object); }

		// k, or the next place after it, or before it, that has something, if this is a sparse array: nobody has the time to look at each of its holes.
		double NextPlace(int at, double k, bool back = false)
		{
			if (!Stack[at].IsArray)
				return k;

			var o = (JsArray)Stack[at].Object;
			var far = o.Data as FarItems;
			Cell cell;

			if (far == null || k < o.Near || k < 1e9 && far.TryGet((int)k, out cell) || HasProtoItems(o))
				return k;

			int[] places = far.Places();
			int found = k < int.MaxValue ? Array.BinarySearch(places, (int)k) : ~places.Length;
			found = back ? ~found - 1 : ~found;
			double next = found >= 0 && found < places.Length ? places[found] : back ? o.Near - 1 : MostPlaces;

			if (o.Odd != null)
				foreach (int place in o.Odd.Accessors)
					next = Nearer(place, k, next, back);

			for (int slot = 0; o.Size > 1e9 && slot < o.Shape.Count; slot++)
				next = Nearer(FarPlaceOf(o.Shape.KeyOf(slot)), k, next, back);

			return next;
		}

		static double Nearer(double place, double k, double next, bool back)
		{
			return place >= 0 && (back ? place <= k && place > next : place >= k && place < next) ? place : next;
		}

		// The items of a sparse array as an array without holes, and their places.
		bool TakeItems(int at, Rows<double> places, out JsArray items)
		{
			int c, own;
			double length = ((JsArray)Stack[at].Object).Size;
			items = MakeArray(JsObject.None, 0);

			if (!Reserve(2, out own) || !Return(own, items))
				return false;

			c = own + 1;

			for (double k = NextPlace(at, 0); k < length; k = NextPlace(at, k + 1))
			{
				bool there;

				if (!Work(4) || !HasAt(at, k, c, out there) || there && (!Room(24) || !GetAt(at, k, c) || !SetItem(items, items.Length, ref Stack[c])))
					return false;

				if (there)
					places.Add(k);
			}

			return true;
		}

		// Item k of a sparse array goes from places[k] to `to`(k), or nowhere if that is negative.
		bool PlaceItems(int at, Rows<double> places, JsArray items, double[] to)
		{
			int c;

			if (!Reserve(1, out c))
				return false;

			for (int k = 0; k < places.Count; k++)
				if (to[k] != places.Items[k] && !DeleteAt(at, places.Items[k], c))
					return false;

			for (int k = 0; k < places.Count; k++)
				if (to[k] >= 0 && to[k] != places.Items[k] && !(Work(2) && PutAt(at, to[k], items.Items[k])))
					return false;

			return true;
		}

		// For splice, shift and unshift: the items behind `from` + count are at `from` + added then.
		bool MoveSparse(int at, double from, double count, double added)
		{
			var places = new Rows<double>();
			JsArray items;

			if (!TakeItems(at, places, out items))
				return false;

			var to = new double[places.Count];

			for (int k = 0; k < to.Length; k++)
				to[k] = places.Items[k] < from ? places.Items[k] : places.Items[k] < from + count ? -1 : places.Items[k] - count + added;

			return PlaceItems(at, places, items, to);
		}
	}
}
