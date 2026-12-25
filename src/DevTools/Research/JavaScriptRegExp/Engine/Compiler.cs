#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;

namespace JavaScriptRegExp
{
	/// <summary>Nodes to instructions.</summary>
	sealed class Compiler
	{
		readonly bool m_Unicode;
		readonly IntList m_Code = new IntList(), m_Data = new IntList();
		readonly List<CharSet> m_Sets = new List<CharSet>();
		readonly List<int> m_Places = new List<int>();
		int m_Registers;
		bool m_Behind, m_BackReferences;

		internal Compiler(bool unicode, int groups)
		{
			m_Unicode = unicode;
			m_Registers = groups * 2;
		}

		internal int Registers { get { return m_Registers; } }
		internal int[] Code { get { return Trim(m_Code); } }
		internal int[] Data { get { return Trim(m_Data); } }
		internal int StartSet = Op.AnyCharacter, StartChar = -1;
		internal bool Anchored, SkipsRun;
		internal int SecondChar = -1;

		static int[] Trim(IntList list)
		{
			int[] items = new int[list.Count];
			Array.Copy(list.Items, items, items.Length);
			return items;
		}

		internal void Compile(Node node)
		{
			bool transparent;
			CharSet first = node.First(out transparent);
			if (!transparent)
			{
				StartChar = Unit(first);
				if (StartChar < 0)
					StartSet = Place(first);
			}
			Anchored = StartsAtStart(node);
			Emit(node, null);
			m_Code.Add(Op.Match);
			int[] code = m_Code.Items;
			int begin = code[0] == Op.Save ? 2 : 0;
			if (code[begin] == Op.Text && StartChar >= 0)
				SecondChar = code[begin + 3];
			// a+b that failed at one a fails at each a up to the end of the same run, unless something looks back at where it began.
			SkipsRun = code[begin] == Op.GreedyOnly && code[begin + 1] >= 0 && code[begin + 3] == int.MaxValue && !m_BackReferences;
		}

		static bool StartsAtStart(Node node)
		{
			SequenceNode sequence = node as SequenceNode;
			if (sequence != null)
				return sequence.Items.Count != 0 && StartsAtStart(sequence.Items[0]);
			GroupNode group = node as GroupNode;
			if (group != null)
				return StartsAtStart(group.Body);
			AssertNode assertion = node as AssertNode;
			return assertion != null && assertion.Op == Op.Start;
		}

		// A character that is one unit and never a part of a longer one, or -1
		int Unit(CharSet set)
		{
			int c = set.Single;
			return IsUnit(c) ? c : -1;
		}

		bool IsUnit(int c) { return c >= 0 && c <= 0xFFFF && !(m_Unicode && c >= 0xD800 && c < 0xE000); }

		bool Pair(CharSet set, out int a, out int b)
		{
			IntList edges = set.Edges;
			a = b = -1;
			if (edges.Count == 2 && edges.Items[1] - edges.Items[0] <= 2)
			{
				a = edges.Items[0];
				b = edges.Items[1] - 1;
			}
			else if (edges.Count == 4 && edges.Items[1] - edges.Items[0] == 1 && edges.Items[3] - edges.Items[2] == 1)
			{
				a = edges.Items[0];
				b = edges.Items[2];
			}
			return IsUnit(a) && IsUnit(b);
		}

		int Place(CharSet set)
		{
			IntList edges = set.Edges;
			if (edges.Count == 2 && edges.Items[0] == 0 && edges.Items[1] == CharSet.End)
				return Op.AnyCharacter;
			Cost.Add(m_Sets.Count + edges.Count);
			for (int i = 0; i < m_Sets.Count; i++)
			{
				IntList other = m_Sets[i].Edges;
				int k = 0;
				while (k < edges.Count && other.Count == edges.Count && edges.Items[k] == other.Items[k])
					k++;
				if (k == edges.Count && other.Count == edges.Count)
					return m_Places[i];
			}
			// 256 bits, then the number of edges and the edges
			int place = m_Data.Count;
			for (int word = 0; word < 8; word++)
				m_Data.Add(0);
			for (int i = 0; i < edges.Count; i += 2)
				for (int c = edges.Items[i]; c < edges.Items[i + 1] && c < 256; c++)
					m_Data.Items[place + (c >> 5)] |= 1 << (c & 31);
			m_Data.Add(edges.Count);
			for (int i = 0; i < edges.Count; i++)
				m_Data.Add(edges.Items[i]);
			m_Sets.Add(set);
			m_Places.Add(place);
			return place;
		}

		void Emit(int op) { m_Code.Add(op); }
		void Emit(int op, int a) { m_Code.Add(op); m_Code.Add(a); }
		void Emit(int op, int a, int b) { m_Code.Add(op); m_Code.Add(a); m_Code.Add(b); }

		// What can be read after this place, with CharSet.End for the end of the text after $, or null when nobody knows
		static CharSet Follow(Node node, CharSet follow)
		{
			AssertNode assertion = node as AssertNode;
			if (assertion != null && assertion.Op == Op.End)
				return CharSet.Range(CharSet.End, CharSet.End);
			if (assertion != null && assertion.Op == Op.LineEnd)
				return CharSet.Newlines().With(CharSet.End, CharSet.End);
			bool transparent;
			CharSet first = node.First(out transparent);
			return !transparent ? first : follow == null ? null : first.UnionOrAll(follow);
		}

		// The way out of a loop or to the next alternative: returns where its target goes.
		int Test(Node body, CharSet otherwise, bool lazy)
		{
			bool transparent;
			CharSet first = body.First(out transparent);
			if (m_Behind || transparent)
				Emit(lazy ? Op.ForkLazy : Op.Fork, 0);
			else if (otherwise != null && !first.Overlaps(otherwise))
				Emit(Op.Branch, Place(first), 0);
			else if (lazy)
				Emit(Op.ForkLazy, 0);
			else
				Emit(Op.BranchFork, Place(first), 0);
			return m_Code.Count - 1;
		}

		void Here(int target) { m_Code.Items[target] = m_Code.Count; }

		void Emit(Node node, CharSet follow)
		{
			if (node is CharNode)
				EmitSet(((CharNode)node).Set);
			else if (node is RunNode)
			{
				Emit(Op.GreedyOnly, Place(((RunNode)node).Set), 1);
				Emit(int.MaxValue);
			}
			else if (node is SequenceNode)
				EmitSequence(((SequenceNode)node).Items, follow);
			else if (node is ChoiceNode)
				EmitChoice(((ChoiceNode)node).Items, follow);
			else if (node is RepeatNode)
				EmitRepeat((RepeatNode)node, follow);
			else if (node is GroupNode)
			{
				GroupNode group = (GroupNode)node;
				Emit(Op.Save, group.Index * 2 + (m_Behind ? 1 : 0));
				Emit(group.Body, follow);
				Emit(Op.Save, group.Index * 2 + (m_Behind ? 0 : 1));
			}
			else if (node is AssertNode)
				Emit(((AssertNode)node).Op);
			else if (node is LookNode)
				EmitLook((LookNode)node);
			else if (node is StringsNode)
				EmitStrings((StringsNode)node, follow);
			else
			{
				BackReferenceNode reference = (BackReferenceNode)node;
				m_BackReferences = true;
				Emit(Op.BackReference, reference.IgnoreCase ? 1 : 0, m_Behind ? 1 : 0);
				Emit(reference.Groups.Length);
				foreach (int group in reference.Groups)
					Emit(group);
			}
		}

		void EmitSet(CharSet set)
		{
			int a, b;
			if (m_Behind)
				Emit(Op.SetBehind, Place(set));
			else if (Unit(set) >= 0)
				Emit(Op.Char, Unit(set));
			else if (Pair(set, out a, out b))
				Emit(Op.Char2, a, b);
			else
				Emit(Op.Set, Place(set));
		}

		void EmitSequence(List<Node> items, CharSet follow)
		{
			if (m_Behind)
			{
				for (int i = items.Count - 1; i >= 0; i--)
					Emit(items[i], null);
				return;
			}
			CharSet[] follows = new CharSet[items.Count];
			for (int i = items.Count - 1; i >= 0; i--)
			{
				follows[i] = follow;
				follow = Follow(items[i], follow);
			}
			for (int i = 0; i < items.Count; i++)
			{
				int n = 0, a, b;
				bool pairs = false;
				while (i + n < items.Count && items[i + n] is CharNode && Pair(((CharNode)items[i + n]).Set, out a, out b))
				{
					pairs |= a != b;
					n++;
				}
				if (n < 2)
				{
					Emit(items[i], follows[i]);
					continue;
				}
				Emit(pairs ? Op.Text2 : Op.Text, n);
				for (int k = 0; k < n; k++)
				{
					Pair(((CharNode)items[i + k]).Set, out a, out b);
					Emit(a);
					if (pairs)
						Emit(b);
				}
				i += n - 1;
			}
		}

		void EmitChoice(List<Node> items, CharSet follow)
		{
			CharSet[] rest = new CharSet[items.Count];
			rest[items.Count - 1] = Follow(items[items.Count - 1], follow);
			for (int i = items.Count - 2; i > 0; i--)
			{
				CharSet own = Follow(items[i], follow);
				rest[i] = own == null || rest[i + 1] == null ? null : own.UnionOrAll(rest[i + 1]);
			}
			IntList ends = new IntList();
			for (int i = 0; i < items.Count - 1; i++)
			{
				int next = Test(items[i], rest[i + 1], false);
				Emit(items[i], follow);
				Emit(Op.Skip, 0);
				ends.Add(m_Code.Count - 1);
				Here(next);
			}
			Emit(items[items.Count - 1], follow);
			for (int i = 0; i < ends.Count; i++)
				Here(ends.Items[i]);
		}

		void EmitRepeat(RepeatNode repeat, CharSet follow)
		{
			Node body = repeat.Body;
			int min = repeat.Min, max = repeat.Max;
			if (max == 0)
				return;
			if (min == 1 && max == 1)
			{
				Emit(body, follow);
				return;
			}
			CharNode simple = body as CharNode;
			if (simple != null && !m_Behind)
			{
				EmitSimple(simple.Set, min, max, repeat.Lazy, follow);
				return;
			}
			bool transparent, clears = repeat.FirstGroup <= repeat.LastGroup;
			CharSet first = body.First(out transparent), again = max == 1 ? follow : follow == null ? null : first.UnionOrAll(follow);
			int exit, start = m_Code.Count;
			if (min > 1 || (max != int.MaxValue && max != 1) || (min == 1 && transparent))
			{
				int count = m_Registers;
				m_Registers += 2;
				Emit(Op.Zero, count);
				start = m_Code.Count;
				Emit(Op.Loop, count, min);
				Emit(max, repeat.Lazy ? 1 : 0, 0);
				exit = m_Code.Count - 1;
				Emit(Op.Enter, count);
				if (clears)
					Emit(Op.Clear, repeat.FirstGroup * 2, repeat.LastGroup * 2 + 1);
				Emit(body, again);
				Emit(Op.Jump, start);
				Here(exit);
				return;
			}
			if (max == int.MaxValue)
				body = WithRuns(body, follow);
			if (min == 1)
			{
				if (clears)
					Emit(Op.Clear, repeat.FirstGroup * 2, repeat.LastGroup * 2 + 1);
				Emit(body, again);
				exit = Test(body, follow, repeat.Lazy);
				Emit(Op.Jump, start);
				Here(exit);
				return;
			}
			exit = Test(body, follow, repeat.Lazy);
			if (clears && max != 1)
				Emit(Op.Clear, repeat.FirstGroup * 2, repeat.LastGroup * 2 + 1);
			int place = m_Registers;
			if (transparent)
			{
				m_Registers++;
				Emit(Op.Save, place);
			}
			Emit(body, again);
			if (transparent)
				Emit(Op.CheckMoved, place);
			if (max != 1)
				Emit(Op.Jump, start);
			Here(exit);
		}

		// (?:[^"\\]|\\.)*" reads all that [^"\\] takes at once, when neither the other alternatives nor what follows can begin with it.
		Node WithRuns(Node body, CharSet follow)
		{
			ChoiceNode choice = body as ChoiceNode;
			if (choice == null || follow == null || m_Behind)
				return body;
			ChoiceNode result = new ChoiceNode();
			for (int i = 0; i < choice.Items.Count; i++)
			{
				CharNode item = choice.Items[i] as CharNode;
				bool alone = item != null && !item.Set.Overlaps(follow);
				for (int k = 0; k < choice.Items.Count && alone; k++)
				{
					bool transparent;
					alone = k == i || !choice.Items[k].First(out transparent).Overlaps(item.Set);
				}
				result.Items.Add(alone ? new RunNode(item.Set) : choice.Items[i]);
			}
			return result;
		}

		void EmitSimple(CharSet set, int min, int max, bool lazy, CharSet follow)
		{
			int place = Place(set);
			if (min == max || (follow != null && !set.Overlaps(follow)))
			{
				Emit(Op.GreedyOnly, place, min);
				Emit(max);
				return;
			}
			int hint = Op.NoHint;
			if (follow != null)
			{
				hint = Unit(follow);
				if (hint < 0)
				{
					int next = Place(follow);
					hint = next == Op.AnyCharacter ? Op.NoHint : -2 - next;
				}
			}
			Emit(lazy ? Op.Lazy : Op.Greedy, place, min);
			Emit(max, hint);
		}

		void EmitLook(LookNode look)
		{
			bool behind = m_Behind;
			int register = m_Registers, exit = -1;
			m_Registers += 2;
			m_Behind = look.Behind;
			if (look.Negative)
			{
				Emit(Op.LookNot, register, 0);
				exit = m_Code.Count - 1;
			}
			else
				Emit(Op.Look, register);
			Emit(look.Body, null);
			Emit(look.Negative ? Op.LookNotEnd : Op.LookEnd, register);
			if (look.Negative)
				Here(exit);
			m_Behind = behind;
		}

		// Strings as a tree of their first characters. All that fit at one place are beginnings of each other, so a deeper
		// branch before the end of a string is the longest first.
		sealed class Branch
		{
			internal CharSet Set;
			internal bool Ends;
			internal string Key;
			internal readonly List<Branch> Next = new List<Branch>();
		}

		void EmitStrings(StringsNode strings, CharSet follow)
		{
			// The tree is as deep as its longest string.
			bool deep = false;
			foreach (CharSet[] s in strings.Strings)
				deep |= s.Length > 64;
			if (deep)
			{
				EmitInOrder(strings, follow);
				return;
			}
			Branch root = new Branch();
			Dictionary<Branch, Dictionary<int, Branch>> index = new Dictionary<Branch, Dictionary<int, Branch>>();
			foreach (CharSet[] s in strings.Strings)
			{
				Branch at = root;
				Cost.Add(40 * s.Length);
				for (int i = 0; i < s.Length; i++)
					at = Child(index, at, s[m_Behind ? s.Length - 1 - i : i]);
				at.Ends = true;
			}
			Node tree = ToNode(root);
			ChoiceNode choice = tree as ChoiceNode;
			// One character goes after the longer strings and before the empty one.
			if (!strings.Chars.IsEmpty)
			{
				if (choice == null)
				{
					choice = new ChoiceNode();
					choice.Items.Add(tree);
				}
				choice.Items.Insert(choice.Items.Count - (root.Ends ? 1 : 0), new CharNode(strings.Chars));
				tree = choice;
			}
			Emit(tree, follow);
		}

		void EmitInOrder(StringsNode strings, CharSet follow)
		{
			List<CharSet[]> ordered = new List<CharSet[]>(strings.Strings);
			ordered.Sort((a, b) => b.Length.CompareTo(a.Length));
			ChoiceNode choice = new ChoiceNode();
			foreach (CharSet[] s in ordered)
			{
				if (s.Length == 0)
					choice.Items.Add(new CharNode(strings.Chars));
				SequenceNode sequence = new SequenceNode();
				foreach (CharSet set in s)
					sequence.Items.Add(new CharNode(set));
				choice.Items.Add(sequence);
			}
			if (ordered[ordered.Count - 1].Length != 0)
				choice.Items.Add(new CharNode(strings.Chars));
			Emit(choice, follow);
		}

		static Branch Child(Dictionary<Branch, Dictionary<int, Branch>> index, Branch at, CharSet set)
		{
			Dictionary<int, Branch> children;
			if (!index.TryGetValue(at, out children))
				index[at] = children = new Dictionary<int, Branch>();
			Branch child;
			if (!children.TryGetValue(set.Edges.Items[0], out child))
			{
				children[set.Edges.Items[0]] = child = new Branch { Set = set };
				at.Next.Add(child);
			}
			return child;
		}

		Node ToNode(Branch branch)
		{
			// Characters after which the same follows are one set: the five skin tones, for example.
			List<Branch> merged = new List<Branch>();
			Dictionary<string, Branch> same = new Dictionary<string, Branch>();
			List<Node> nodes = new List<Node>();
			foreach (Branch child in branch.Next)
			{
				Branch other;
				string key = KeyOf(child);
				if (same.TryGetValue(key, out other))
					other.Set = other.Set.Union(child.Set);
				else
				{
					same[key] = child;
					merged.Add(child);
				}
			}
			foreach (Branch child in merged)
			{
				Node set = new CharNode(child.Set);
				if (child.Next.Count == 0)
				{
					nodes.Add(set);
					continue;
				}
				SequenceNode sequence = new SequenceNode();
				sequence.Items.Add(m_Behind ? ToNode(child) : set);
				sequence.Items.Add(m_Behind ? set : ToNode(child));
				nodes.Add(sequence);
			}
			if (branch.Ends || nodes.Count == 0)
				nodes.Add(new SequenceNode());
			if (nodes.Count == 1)
				return nodes[0];
			ChoiceNode choice = new ChoiceNode();
			choice.Items.AddRange(nodes);
			return choice;
		}

		static string KeyOf(Branch branch)
		{
			if (branch.Key == null)
			{
				branch.Key = branch.Ends ? "!" : "";
				foreach (Branch child in branch.Next)
					branch.Key += child.Set.Edges.Items[0] + "(" + KeyOf(child) + ")";
			}
			return branch.Key;
		}
	}
}
#endif
