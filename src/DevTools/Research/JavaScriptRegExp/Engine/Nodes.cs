#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System.Collections.Generic;

namespace JavaScriptRegExp
{
	/// <summary>A part of a pattern, after the parser.</summary>
	abstract class Node
	{
		CharSet m_First;
		bool m_Transparent;

		/// <summary>The characters that it can read first (perhaps too many, never too few), and whether it can match without one.</summary>
		internal CharSet First(out bool transparent)
		{
			if (m_First == null)
				m_First = FindFirst(out m_Transparent);
			transparent = m_Transparent;
			return m_First;
		}

		protected abstract CharSet FindFirst(out bool transparent);
	}

	sealed class CharNode : Node
	{
		internal readonly CharSet Set;
		internal CharNode(CharSet set) { Set = set; }
		protected override CharSet FindFirst(out bool transparent) { transparent = false; return Set; }
	}

	/// <summary>All that come of a set, at least one. The compiler makes it where giving some back cannot help.</summary>
	sealed class RunNode : Node
	{
		internal readonly CharSet Set;
		internal RunNode(CharSet set) { Set = set; }
		protected override CharSet FindFirst(out bool transparent) { transparent = false; return Set; }
	}

	/// <summary>Strings of the flag v: the longest that fits goes first.</summary>
	sealed class StringsNode : Node
	{
		internal readonly CharSet Chars;
		internal readonly List<CharSet[]> Strings;
		internal StringsNode(CharSet chars, List<CharSet[]> strings) { Chars = chars; Strings = strings; }

		protected override CharSet FindFirst(out bool transparent)
		{
			transparent = false;
			CharSet first = Chars;
			foreach (CharSet[] s in Strings)
			{
				if (s.Length == 0)
					transparent = true;
				else
					first = first.UnionOrAll(s[0]);
			}
			return first;
		}
	}

	sealed class SequenceNode : Node
	{
		internal readonly List<Node> Items = new List<Node>();

		protected override CharSet FindFirst(out bool transparent)
		{
			CharSet first = new CharSet();
			transparent = true;
			for (int i = 0; i < Items.Count && transparent; i++)
				first = first.UnionOrAll(Items[i].First(out transparent));
			return first;
		}
	}

	sealed class ChoiceNode : Node
	{
		internal readonly List<Node> Items = new List<Node>();

		protected override CharSet FindFirst(out bool transparent)
		{
			CharSet first = new CharSet();
			transparent = false;
			foreach (Node item in Items)
			{
				bool empty;
				first = first.UnionOrAll(item.First(out empty));
				transparent |= empty;
			}
			return first;
		}
	}

	sealed class GroupNode : Node
	{
		internal readonly int Index;
		internal readonly Node Body;
		internal GroupNode(int index, Node body) { Index = index; Body = body; }
		protected override CharSet FindFirst(out bool transparent) { return Body.First(out transparent); }
	}

	sealed class RepeatNode : Node
	{
		internal readonly Node Body;
		internal readonly int Min, Max, FirstGroup, LastGroup;
		internal readonly bool Lazy;

		internal RepeatNode(Node body, int min, int max, bool lazy, int firstGroup, int lastGroup)
		{
			Body = body;
			Min = min;
			Max = max;
			Lazy = lazy;
			FirstGroup = firstGroup;
			LastGroup = lastGroup;
		}

		protected override CharSet FindFirst(out bool transparent)
		{
			CharSet first = Body.First(out transparent);
			transparent |= Min == 0;
			return Max == 0 ? new CharSet() : first;
		}
	}

	sealed class AssertNode : Node
	{
		internal readonly int Op;
		internal AssertNode(int op) { Op = op; }
		protected override CharSet FindFirst(out bool transparent) { transparent = true; return new CharSet(); }
	}

	sealed class LookNode : Node
	{
		internal readonly Node Body;
		internal readonly bool Negative, Behind;
		internal LookNode(Node body, bool negative, bool behind) { Body = body; Negative = negative; Behind = behind; }
		protected override CharSet FindFirst(out bool transparent) { transparent = true; return new CharSet(); }
	}

	sealed class BackReferenceNode : Node
	{
		internal readonly string Name;
		internal int[] Groups;
		internal readonly bool IgnoreCase;
		internal BackReferenceNode(int group, string name, bool ignoreCase) { Groups = new[] { group }; Name = name; IgnoreCase = ignoreCase; }
		protected override CharSet FindFirst(out bool transparent) { transparent = true; return CharSet.All(); }
	}
}
#endif
