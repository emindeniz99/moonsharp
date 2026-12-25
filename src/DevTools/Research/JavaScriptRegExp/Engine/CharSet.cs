#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System;

namespace JavaScriptRegExp
{
	/// <summary>A list of numbers that grows.</summary>
	sealed class IntList
	{
		internal int[] Items;
		internal int Count;

		internal IntList(int room = 8) { Items = new int[room]; }

		internal void Add(int item)
		{
			if (Count == Items.Length)
				Array.Resize(ref Items, Count * 2);
			Items[Count++] = item;
		}
	}

	/// <summary>
	/// What it costs to compile a pattern, about one for each number that is looked at. A short pattern can ask for sets that take minutes, and no limit
	/// of a script runs in here: at <see cref="Most"/>, a fifth of a second on a PC, the pattern is refused.
	/// </summary>
	static class Cost
	{
		const int Most = 1 << 25;
		[ThreadStatic] static int s_Now;

		internal static int Now { get { return s_Now; } }
		internal static void Start() { s_Now = 0; }

		internal static void Add(int count)
		{
			if ((s_Now += count) > Most)
				throw new RegExpSyntaxException("Regular expression too large");
		}
	}

	/// <summary>
	/// A set of code points: the sorted places where membership changes, so an even index starts a range and an odd one is the
	/// first code point after it.
	/// </summary>
	sealed class CharSet
	{
		internal const int End = 0x110000;
		internal readonly IntList Edges;

		internal CharSet(int room = 4) { Edges = new IntList(room); }

		static readonly int[] s_Space = { 9, 14, 32, 33, 0xA0, 0xA1, 0x1680, 0x1681, 0x2000, 0x200B, 0x2028, 0x202A, 0x202F, 0x2030, 0x205F, 0x2060, 0x3000, 0x3001, 0xFEFF, 0xFF00 };
		static readonly int[] s_Word = { '0', '9' + 1, 'A', 'Z' + 1, '_', '_' + 1, 'a', 'z' + 1 };
		static readonly int[] s_Digit = { '0', '9' + 1 };
		static readonly int[] s_Newline = { 10, 11, 13, 14, 0x2028, 0x202A };

		internal static CharSet Of(int[] edges)
		{
			CharSet set = new CharSet(edges.Length);
			for (int i = 0; i < edges.Length; i++)
				set.Edges.Add(edges[i]);
			return set;
		}

		internal static CharSet Range(int first, int last)
		{
			CharSet set = new CharSet(2);
			set.Edges.Add(first);
			set.Edges.Add(last + 1);
			return set;
		}

		internal static CharSet All() { return Range(0, End - 1); }
		internal static CharSet Digits() { return Of(s_Digit); }
		internal static CharSet Spaces() { return Of(s_Space); }
		internal static CharSet Newlines() { return Of(s_Newline); }

		/// <summary>\w: with the flags i and u (or v) also the two letters that fold into ASCII.</summary>
		internal static CharSet Words(bool folded)
		{
			CharSet set = Of(s_Word);
			return folded ? set.With(0x17F, 0x17F).With(0x212A, 0x212A) : set;
		}

		internal bool IsEmpty { get { return Edges.Count == 0; } }

		/// <summary>The only member, or -1.</summary>
		internal int Single { get { return Edges.Count == 2 && Edges.Items[1] == Edges.Items[0] + 1 ? Edges.Items[0] : -1; } }

		internal int Last { get { return Edges.Items[Edges.Count - 1] - 1; } }

		internal bool Contains(int c)
		{
			int low = 0, high = Edges.Count;
			while (low < high)
			{
				int middle = (low + high) >> 1;
				if (Edges.Items[middle] <= c)
					low = middle + 1;
				else
					high = middle;
			}
			return (low & 1) != 0;
		}

		internal CharSet With(int first, int last)
		{
			// Most sets are written in order.
			if (Edges.Count == 0 || first >= Edges.Items[Edges.Count - 1])
			{
				if (Edges.Count != 0 && first == Edges.Items[Edges.Count - 1])
				{
					Edges.Items[Edges.Count - 1] = last + 1;
					return this;
				}
				Edges.Add(first);
				Edges.Add(last + 1);
				return this;
			}
			return Union(Range(first, last));
		}

		/// <summary>Ranges in any order; it sorts the two lists.</summary>
		internal static CharSet Ranges(IntList first, IntList last)
		{
			CharSet set = new CharSet();
			Array.Sort(first.Items, last.Items, 0, first.Count);
			for (int i = 0; i < first.Count; )
			{
				int from = first.Items[i], to = last.Items[i];
				for (i++; i < first.Count && first.Items[i] <= to + 1; i++)
					to = Math.Max(to, last.Items[i]);
				set.With(from, to);
			}
			return set;
		}

		internal CharSet Union(CharSet other) { return Combine(this, other, 1); }
		internal CharSet Intersect(CharSet other) { return Combine(this, other, 2); }
		internal CharSet Without(CharSet other) { return Combine(this, other.Invert(), 2); }
		internal CharSet Difference(CharSet other) { return Combine(this, other, 3); }

		internal CharSet Invert()
		{
			CharSet set = new CharSet();
			int from = 0;
			if (Edges.Count != 0 && Edges.Items[0] == 0)
				from = 1;
			else
				set.Edges.Add(0);
			for (; from < Edges.Count; from++)
				set.Edges.Add(Edges.Items[from]);
			if (set.Edges.Items[set.Edges.Count - 1] == End)
				set.Edges.Count--;
			else
				set.Edges.Add(End);
			return set;
		}

		internal bool Overlaps(CharSet other) { return !Intersect(other).IsEmpty; }

		/// <summary>For what can come first: a union that grows with the pattern becomes every character, or a long pattern takes time by its square.</summary>
		internal CharSet UnionOrAll(CharSet other)
		{
			CharSet set = Union(other);
			return set.Edges.Count <= 2000 ? set : Range(0, End);
		}

		// how: 1 in one of them, 2 in both, 3 in exactly one
		static CharSet Combine(CharSet a, CharSet b, int how)
		{
			CharSet set = new CharSet();
			int i = 0, k = 0;
			bool inside = false;
			Cost.Add(a.Edges.Count + b.Edges.Count);
			while (i < a.Edges.Count || k < b.Edges.Count)
			{
				int x = i < a.Edges.Count ? a.Edges.Items[i] : int.MaxValue, y = k < b.Edges.Count ? b.Edges.Items[k] : int.MaxValue;
				int at = Math.Min(x, y);
				if (x == at) i++;
				if (y == at) k++;
				int count = (i & 1) + (k & 1);
				bool now = how == 1 ? count != 0 : how == 2 ? count == 2 : count == 1;
				if (now != inside)
				{
					set.Edges.Add(at);
					inside = now;
				}
			}
			return set;
		}
	}

	/// <summary>ECMAScript's Canonicalize: which characters are equal with the flag i.</summary>
	static class CaseRules
	{
		/// <summary>With <paramref name="fold"/> simple case folding (flags u and v), without it the upper case of one unit.</summary>
		internal static int Canonical(int c, bool fold)
		{
			if (c < 128)
				return fold ? (c >= 'A' && c <= 'Z' ? c + 32 : c) : (c >= 'a' && c <= 'z' ? c - 32 : c);
			return Look(fold ? CaseTables.Fold : CaseTables.Upper, c);
		}

		/// <summary>What a table of runs in fours makes of a character.</summary>
		internal static int Look(int[] runs, int c)
		{
			int low = 0, high = runs.Length >> 2;
			while (low < high)
			{
				int middle = (low + high) >> 1;
				if (runs[middle * 4] <= c)
					low = middle + 1;
				else
					high = middle;
			}
			// Two runs of every second character can lie in each other.
			for (int run = low - 1; run >= 0 && run >= low - 2; run--)
			{
				int from = c - runs[run * 4], step = runs[run * 4 + 2];
				if (from < runs[run * 4 + 1] * step && (step == 1 || from % step == 0))
					return c + runs[run * 4 + 3];
			}
			return c;
		}

		/// <summary>The set and everything that is equal to a member of it.</summary>
		internal static CharSet Close(CharSet set, bool fold)
		{
			if (set.IsEmpty)
				return set;
			if (set.Last < 128)
			{
				CharSet more = new CharSet();
				for (int c = 'A'; c <= 'Z'; c++)
					if (set.Contains(c) || set.Contains(c + 32))
						more.With(c, c);
				for (int c = 'a'; c <= 'z'; c++)
					if (set.Contains(c) || set.Contains(c - 32))
						more.With(c, c);
				if (fold && more.Contains('s'))
					more.With(0x17F, 0x17F);
				if (fold && more.Contains('k'))
					more.With(0x212A, 0x212A);
				return more.IsEmpty ? set : set.Union(more);
			}
			CharSet reached = set.Union(Through(set, fold, false));
			return reached.Union(Through(reached, fold, true));
		}

		// The canonical characters of the members, or the characters whose canonical one is a member
		static CharSet Through(CharSet set, bool fold, bool back)
		{
			int[] runs = fold ? CaseTables.Fold : CaseTables.Upper;
			IntList found = new IntList();
			int low = set.Edges.Items[0], high = set.Last;
			Cost.Add(runs.Length >> 2);
			for (int run = 0; run < runs.Length; run += 4)
			{
				// Most sets are one character, or few that are near to each other.
				int first = runs[run] + (back ? runs[run + 3] : 0);
				if (first > high || first + (runs[run + 1] - 1) * runs[run + 2] < low)
					continue;
				Cost.Add(8 * runs[run + 1]);
				for (int k = 0, c = runs[run]; k < runs[run + 1]; k++, c += runs[run + 2])
					if (set.Contains(back ? c + runs[run + 3] : c))
						found.Add(back ? c : c + runs[run + 3]);
			}
			Array.Sort(found.Items, 0, found.Count);
			CharSet result = new CharSet();
			for (int i = 0; i < found.Count; i++)
				if (i == 0 || found.Items[i] != found.Items[i - 1])
					result.With(found.Items[i], found.Items[i]);
			return result;
		}
	}
}
#endif
