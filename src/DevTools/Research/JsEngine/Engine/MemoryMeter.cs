using System.Collections.Generic;

namespace JsEngine
{
	// What a script holds, for the memory limit: everything that can be reached from the stack, the frames and the globals. It runs when the
	// count of what was allocated passes what was left, so its cost is spread over those allocations.
	sealed class MemoryMeter
	{
		readonly HashSet<object> m_Seen = new HashSet<object>(ByReference.Comparer);
		readonly Stack<object> m_Open = new Stack<object>();
		long m_Bytes;

		public long Measure(Runtime runtime)
		{
			runtime.Visit(this);

			while (m_Open.Count > 0)
				Follow(m_Open.Pop());

			return m_Bytes;
		}

		public void Count(long bytes) { m_Bytes += bytes; }

		public void Add(object o)
		{
			if (o != null && m_Seen.Add(o))
				m_Open.Push(o);
		}

		public void Add(Value[] values, int count)
		{
			m_Bytes += 24 + 16L * values.Length;

			for (int k = 0; k < count && k < values.Length; k++)
				if (values[k].Object != null)
					Add(values[k].Object);
		}

		void AddFields(JsObject o)
		{
			if (o.Slots.Length > 0)
				Add(o.Slots, o.Slots.Length);

			Add(o.Data);
			Add(o.Shape);
		}

		void Follow(object one)
		{
			switch (one)
			{
				case string s:
					m_Bytes += 24 + 2L * s.Length;
					break;
				case PlainObject o:
					m_Bytes += PlainObject.Bytes;

					for (int k = 0; k < PlainObject.Inline; k++)
						Add(o.At(k).Object);

					AddFields(o);
					break;
				case JsArray o:
					m_Bytes += JsArray.Bytes;
					Add(o.Items, o.Length);
					Add(o.Odd);
					AddFields(o);
					break;
				case Name name:
					m_Bytes += Name.Bytes;
					Add(name.Text);
					Add(name.Entries);
					break;
				case Shape shape:
					m_Bytes += Shape.Bytes + (shape.IsOwn ? 80 * shape.Count : 0);
					shape.Visit(this);
					break;
				case Dictionary<int, Value> far:
					m_Bytes += 40L * far.Count;

					foreach (Value v in far.Values)
						Add(v.Object);

					break;
				case JsFunction f:
					m_Bytes += JsFunction.Bytes;
					AddFields(f);
					Add(f.Home);
					Add(f.Instance);

					if (f.Values != null)
						Add(f.Values, f.Values.Length);

					if (f.Native != null)
						Add(f.Native.Target as IHeld);

					if (f.Cells != null)
						foreach (Cell cell in f.Cells)
							Add(cell);

					break;
				case Cell cell:
					m_Bytes += 40;
					Add(cell.Value.Object);
					break;
				case Accessor pair:
					m_Bytes += 32;
					Add(pair.Getter);
					Add(pair.Setter);
					break;
				case IHeld held:
					held.Visit(this);
					break;
				case Rope rope:
					m_Bytes += 40;
					rope.Visit(this);
					break;
			}
		}
	}
}
