#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
using System;
using System.Collections.Generic;
using System.Text;
using JsEngine.Generated;

namespace JsEngine
{
	/// <summary>The objects of one kind that were made at one place.</summary>
	public sealed class JsHeapLine
	{
		internal JsHeapLine(string kind, string place) { Kind = kind; Place = place; }

		/// <summary>The class of the objects, <c>function name</c> or <c>class Name</c>; with <c> (C#)</c> behind it for objects of C#, and in brackets what scripts do not see as objects.</summary>
		public string Kind { get; }

		/// <summary>The function and the line that made them, as <c>spawn (enemy.ts:14)</c>. Empty if that is not known: see <see cref="Engine.RecordHeap"/>.</summary>
		public string Place { get; }

		/// <summary>How many there are; how many more, in a difference.</summary>
		public int Count { get; internal set; }

		/// <summary>About how many bytes they take themselves, without the objects that they hold.</summary>
		public long Bytes { get; internal set; }

		/// <summary><c>10 Enemy made at spawn (enemy.ts:14), 1,280 bytes</c></summary>
		public override string ToString()
		{
			return Count + " " + Kind + (Place.Length > 0 ? " made at " + Place : "") + ", " + Number(Bytes) + " bytes";
		}

		internal static string Number(long n) { return n.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture); }
	}

	/// <summary>What lived in an engine at one time, from <see cref="Engine.CountHeap"/>, or the difference of two such times. It holds no object.</summary>
	public sealed class JsHeap
	{
		readonly JsHeapLine[] m_Lines;
		readonly bool m_IsDifference;

		internal JsHeap(JsHeapLine[] lines, bool isDifference)
		{
			m_Lines = lines;
			m_IsDifference = isDifference;

			foreach (JsHeapLine line in lines)
				Bytes += line.Bytes;

			Array.Sort(lines, (a, b) =>
			{
				int order = Math.Abs(b.Bytes).CompareTo(Math.Abs(a.Bytes));
				order = order != 0 ? order : string.CompareOrdinal(a.Kind, b.Kind);
				return order != 0 ? order : string.CompareOrdinal(a.Place, b.Place);
			});
		}

		/// <summary>About how many bytes there are in all.</summary>
		public long Bytes { get; }

		/// <summary>Each kind of object with each place that made some, the most bytes first.</summary>
		public IReadOnlyList<JsHeapLine> Lines { get { return m_Lines; } }

		/// <summary>What came since an earlier count, and with a number below 0 what went. A line whose objects only grew has a count of 0.</summary>
		public JsHeap Since(JsHeap before)
		{
			if (before == null)
				throw new ArgumentNullException(nameof(before));

			var lines = new Dictionary<string, JsHeapLine>();

			for (int sign = 1; sign >= -1; sign -= 2)
				foreach (JsHeapLine line in (sign > 0 ? this : before).m_Lines)
				{
					JsHeapLine sum;
					string key = line.Kind + "\n" + line.Place;

					if (!lines.TryGetValue(key, out sum))
						lines.Add(key, sum = new JsHeapLine(line.Kind, line.Place));

					sum.Count += sign * line.Count;
					sum.Bytes += sign * line.Bytes;
				}

			var all = new List<JsHeapLine>();

			foreach (JsHeapLine line in lines.Values)
				if (line.Count != 0 || line.Bytes != 0) // one array can be the leak
					all.Add(line);

			return new JsHeap(all.ToArray(), true);
		}

		/// <summary>The 20 lines with the most bytes, as a table for a log.</summary>
		public override string ToString() { return ToString(20); }

		/// <summary>A table of the lines with the most bytes.</summary>
		public string ToString(int count)
		{
			string sign = m_IsDifference && Bytes >= 0 ? "+" : "";
			var text = new StringBuilder().Append(sign).Append(JsHeapLine.Number(Bytes)).Append(" bytes\n     bytes    count  kind");

			for (int k = 0; k < m_Lines.Length && k < count; k++)
			{
				JsHeapLine line = m_Lines[k];
				text.Append('\n').Append(Signed(line.Bytes).PadLeft(10)).Append(' ').Append(Signed(line.Count).PadLeft(8)).Append("  ").Append(line.Kind);

				if (line.Place.Length > 0)
					text.Append(" made at ").Append(line.Place);
			}

			return m_Lines.Length > count ? text.Append("\n           and ").Append(m_Lines.Length - count).Append(" other lines").ToString() : text.ToString();
		}

		string Signed(long n) { return (m_IsDifference && n > 0 ? "+" : "") + JsHeapLine.Number(n); }
	}

	public sealed partial class Engine
	{
		/// <summary>
		/// From now on the engine notes where each object is made, for <see cref="JsHeapLine.Place"/>. Call it before the first script is read, and only in development: scripts that make many
		/// objects run slower. It also finds the objects that only a <see cref="JsValue"/> of C# holds.
		/// </summary>
		public void RecordHeap()
		{
			Runtime r = Used;

			if (r.HeapRecorder == null)
				r.HeapRecorder = new HeapPlaces(r);
		}

		/// <summary>
		/// Counts everything that lives in this engine, by its kind and, after <see cref="RecordHeap"/>, by the place that made it. It runs the garbage collector first and looks at each object, so it
		/// takes a while. Weak references hold nothing. A program that calls neither this nor <see cref="WhoKeeps(JsValue)"/> does not contain the code.
		/// </summary>
		public JsHeap CountHeap() { return Look(heap => new JsHeap(heap.Lines(), false)); }

		/// <summary>
		/// The shortest way on which something keeps this object of a script alive: <c>globalThis.listeners[3] -> function onHit (hud.ts:20) -> enemy = Enemy</c>. It starts with <c>C#</c> if no
		/// script reaches the object.
		/// </summary>
		public string WhoKeeps(JsValue value)
		{
			object o = value.For(this).Object;
			return o is JsObject ? Look(heap => heap.WayTo(o)) ?? "C#" : throw new ArgumentException("the value is not an object", nameof(value));
		}

		/// <summary>The same for an object of C# that scripts can have. Null if no script holds it.</summary>
		public string WhoKeeps(object exported)
		{
			if (exported == null)
				throw new ArgumentNullException(nameof(exported));

			object o = m_Registry != null ? m_Registry.Known(exported) : null;
			return o != null ? Look(heap => heap.WayTo(o)) : null;
		}

		/// <summary>The ways to all objects of a kind, as <see cref="JsHeapLine.Kind"/> has it. Ways that differ only in an index or a key are one line, and the line with the most objects comes first.</summary>
		/// <param name="kind">The kind; with <c> made at </c> and <see cref="JsHeapLine.Place"/> behind it only the objects of that place.</param>
		/// <param name="count">So many lines at most.</param>
		public string WhoKeepsAll(string kind, int count = 10)
		{
			if (kind == null)
				throw new ArgumentNullException(nameof(kind));

			return Look(heap => heap.WaysTo(kind, count));
		}

		/// <summary>
		/// Writes everything that lives in this engine, and who holds whom, as a .heapsnapshot: the page Memory of Chrome's developer tools loads it and shows what each object keeps alive altogether.
		/// The places of <see cref="RecordHeap"/> are not in it.
		/// </summary>
		public void WriteHeapSnapshot(System.IO.TextWriter to)
		{
			if (to == null)
				throw new ArgumentNullException(nameof(to));

			Look<object>(heap => { heap.Write(to); return null; });
		}

		T Look<T>(Func<Runtime.Heap, T> question) where T : class
		{
			Hold();

			try { return question(new Runtime.Heap(Used, m_Registry)); }
			finally { LetGo(); }
		}
	}
}
#endif
