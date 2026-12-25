using System.Collections.Generic;
using System.Diagnostics;

namespace JsEngine
{
	// What a script holds, for the memory limit: everything that can be reached from the stack, the frames and the globals. It runs when the
	// count of what was allocated passes what was left, so its cost is spread over those allocations.
	sealed class MemoryMeter
	{
		readonly HashSet<object> m_Seen = new HashSet<object>(ByReference.Comparer);
		readonly Stack<object> m_Open = new Stack<object>();
		long m_Bytes, m_Deadline;
		bool m_IsLate;
		public bool HasOldNames; // the table of names has not all of them
		readonly HeapWalk m_Walk; // null: only the bytes are wanted

		public MemoryMeter(HeapWalk walk = null) { m_Walk = walk; }

		public bool IsForLimit { get { return m_Walk == null; } }

		// The bytes of one object, without those that it holds: they come to HeapWalk.Found.
		public long Weigh(object one)
		{
			m_Bytes = 0;

			if (one is Runtime all)
				all.Visit(this);
			else
				Follow(one);

			return m_Bytes;
		}

		// False when the deadline comes first: a walk over 100 MB takes a tenth of a second and more.
		public bool Measure(Runtime runtime, long deadline, out long bytes)
		{
			m_Deadline = deadline;
			runtime.Visit(this);

			while (m_Open.Count > 0 && !m_IsLate)
				Follow(m_Open.Pop());

			bytes = m_Bytes;
			return !m_IsLate;
		}

		public void Count(long bytes) { m_Bytes += bytes; }

		public void Add(object o)
		{
			if (m_Walk != null)
			{
				if (o != null)
					m_Walk.Found(o);

				return;
			}

			if (o == null || m_IsLate || !m_Seen.Add(o))
				return;

			m_Open.Push(o);

			if ((m_Seen.Count & 4095) == 0)
				m_IsLate = Stopwatch.GetTimestamp() > m_Deadline;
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
					Add(o.Items, o.Near);
					Add(o.Odd);
					AddFields(o);
					break;
				case Name name:
					m_Bytes += Name.Bytes;
					Add(name.Text);
					Add(name.Description);
					Add(name.Entries);
					break;
				case Shape shape:
					m_Bytes += Shape.Bytes + (shape.IsOwn ? 80 * shape.Count : 0);
					shape.Visit(this);
					break;
				case FarItems far:
					m_Bytes += 60L * far.Count;

					foreach (Cell cell in far.Cells)
						Add(cell);

					break;
				case JsFunction f:
					m_Bytes += JsFunction.Bytes;
					AddFields(f);
					Add(f.Code);
					Add(f.Home);
					Add(f.Instance);

					if (f.Code != null)
						m_Bytes += f.Code.CopiedBytes;

					if (f.Values != null)
						Add(f.Values, f.Values.Length);

					if (f.Native != null)
						Add(f.Native.Target as IHeld);

					if (f.Cells != null)
						foreach (Cell cell in f.Cells)
							Add(cell);

					break;
				case FunctionCode code:
					code.Visit(this);
					break;
				case Cell cell:
					m_Bytes += 40;
					Add(cell.Value.Object);
					break;
				case Accessor pair:
					m_Bytes += 32;
					Add(pair.Getter);
					Add(pair.Setter);
					Add(pair.Cell);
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
