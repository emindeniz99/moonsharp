using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	// A small backtracking matcher: characters, sets, ., groups, |, ^ $ \b, and the quantifiers, greedy or not. No back references, no look around,
	// no names, no flags but g and m. System.Text.RegularExpressions has other rules ('\s', '$', captures in loops) and is several times slower.
	sealed class RegExpProgram
	{
		enum Op { Char, Set, Loop, Split, Jump, Save, Clear, Start, End, Border, NoBorder, Mark, Progress, Match }

		struct Node
		{
			public Op Op;
			public int A, B, C;
			public Set Set;
		}

		sealed class Set
		{
			public ulong Low, High; // the first 128 characters
			public List<int> Ranges = new List<int>(); // the others: from, to
			public bool Not;

			public void Add(int from, int to)
			{
				for (int c = from; c <= to && c < 128; c++)
					if (c < 64) Low |= 1UL << c; else High |= 1UL << (c - 64);

				if (to >= 128)
				{
					Ranges.Add(Math.Max(from, 128));
					Ranges.Add(to);
				}
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public bool Has(char c) { return c < 128 ? (((c < 64 ? Low : High) >> (c & 63) & 1) != 0) != Not : HasOther(c); }

			bool HasOther(char c)
			{
				bool found = false;

				for (int k = 0; k < Ranges.Count && !found; k += 2)
					found = c >= Ranges[k] && c <= Ranges[k + 1];

				return found != Not;
			}

			// The first place from at on, before last, whose character is not in the set.
			public int Skip(ReadOnlySpan<char> s, int at, int last)
			{
				ulong low = Not ? ~Low : Low, high = Not ? ~High : High;

				for (; at < last; at++)
				{
					char c = s[at];

					if (c < 128 ? ((c < 64 ? low : high) >> (c & 63) & 1) == 0 : !HasOther(c))
						break;
				}

				return at;
			}
		}

		public readonly bool Global;
		public int Groups = 1;
		readonly bool m_Lines;
		readonly string m_Text;
		int m_At, m_Marks;
		Node[] m_Code;
		int[] m_Places;
		// What to do when it goes no further: triples.
		int[] m_Stack = new int[48];

		public RegExpProgram(string text, string flags)
		{
			foreach (char c in flags)
			{
				if (c == 'g') Global = true;
				else if (c == 'm') m_Lines = true;
				else throw new JsError("this trial has no flag " + c);
			}

			m_Text = text;
			var code = new List<Node>();
			Either(code);

			if (m_At < text.Length)
				throw new JsError("SyntaxError: Invalid regular expression");

			code.Add(new Node { Op = Op.Match });
			m_Code = code.ToArray();
			m_Places = new int[2 * Groups + m_Marks];
		}

		bool More { get { return m_At < m_Text.Length; } }

		void Either(List<Node> code)
		{
			int start = code.Count;
			Sequence(code);

			if (More && m_Text[m_At] == '|')
			{
				m_At++;
				var other = new List<Node>();
				int first = code.Count - start;
				code.Insert(start, new Node { Op = Op.Split, A = 1, B = first + 2 });
				Either(other);
				code.Add(new Node { Op = Op.Jump, A = other.Count + 1 });
				code.AddRange(other);
			}
		}

		void Sequence(List<Node> code)
		{
			while (More && m_Text[m_At] != '|' && m_Text[m_At] != ')')
			{
				var one = new List<Node>();
				int group = Groups;
				Atom(one);
				int min = 1, max = 1;

				if (More)
				{
					char c = m_Text[m_At];

					if (c == '*') { min = 0; max = int.MaxValue; m_At++; }
					else if (c == '+') { max = int.MaxValue; m_At++; }
					else if (c == '?') { min = 0; m_At++; }
					else if (c == '{')
					{
						m_At++;
						min = max = Count();

						if (m_Text[m_At] == ',')
						{
							m_At++;
							max = m_Text[m_At] == '}' ? int.MaxValue : Count();
						}

						m_At++;
					}
				}

				bool lazy = (min != 1 || max != 1) && More && m_Text[m_At] == '?';

				if (lazy)
					m_At++;

				if (min == 1 && max == 1)
					code.AddRange(one);
				else if (!lazy && one.Count == 1 && (one[0].Op == Op.Char || one[0].Op == Op.Set))
					code.Add(new Node { Op = Op.Loop, A = min, B = max, C = one[0].Op == Op.Char ? one[0].A : -1, Set = one[0].Set });
				else
					Repeat(code, one, min, max, lazy, group);
			}
		}

		void Repeat(List<Node> code, List<Node> one, int min, int max, bool lazy, int group)
		{
			// The groups inside begin anew with each round.
			if (Groups > group)
				one.Insert(0, new Node { Op = Op.Clear, A = 2 * group, B = 2 * Groups });

			for (int k = 0; k < min; k++)
				code.AddRange(one);

			if (max == int.MaxValue)
			{
				int mark = m_Marks++;
				int length = one.Count + 4;
				code.Add(new Node { Op = Op.Split, A = lazy ? length : 1, B = lazy ? 1 : length });
				code.Add(new Node { Op = Op.Mark, A = mark });
				code.AddRange(one);
				code.Add(new Node { Op = Op.Progress, A = mark });
				code.Add(new Node { Op = Op.Jump, A = -(one.Count + 3) });
				return;
			}

			// A round that is not needed and takes no character is none.
			int marks = m_Marks++;

			for (int k = min; k < max; k++)
			{
				int rest = (max - k) * (one.Count + 3);
				code.Add(new Node { Op = Op.Split, A = lazy ? rest : 1, B = lazy ? 1 : rest });
				code.Add(new Node { Op = Op.Mark, A = marks });
				code.AddRange(one);
				code.Add(new Node { Op = Op.Progress, A = marks });
			}
		}

		int Count()
		{
			int n = 0;

			while (m_Text[m_At] >= '0' && m_Text[m_At] <= '9')
				n = 10 * n + m_Text[m_At++] - '0';

			return n;
		}

		void Atom(List<Node> code)
		{
			char c = m_Text[m_At++];

			if (c == '(')
			{
				int group = -1;

				if (m_Text[m_At] != '?')
					group = Groups++;
				else if (m_Text[m_At + 1] == ':')
					m_At += 2;
				else
					throw new JsError("this trial has no such group in a regular expression");

				if (group >= 0)
					code.Add(new Node { Op = Op.Save, A = 2 * group });

				Either(code);
				m_At++;

				if (group >= 0)
					code.Add(new Node { Op = Op.Save, A = 2 * group + 1 });
			}
			else if (c == '^' || c == '$')
				code.Add(new Node { Op = c == '^' ? Op.Start : Op.End });
			else if (c == '\\' && (m_Text[m_At] == 'b' || m_Text[m_At] == 'B'))
				code.Add(new Node { Op = m_Text[m_At++] == 'b' ? Op.Border : Op.NoBorder });
			else if (c == '.')
			{
				var set = new Set { Not = true };
				set.Add('\n', '\n');
				set.Add('\r', '\r');
				set.Add(0x2028, 0x2029);
				code.Add(new Node { Op = Op.Set, Set = set });
			}
			else if (c == '[')
				code.Add(new Node { Op = Op.Set, Set = Class() });
			else if (c == '\\')
			{
				var set = new Set();
				int one = Escape(set);
				code.Add(one >= 0 ? new Node { Op = Op.Char, A = one } : new Node { Op = Op.Set, Set = set });
			}
			else
				code.Add(new Node { Op = Op.Char, A = c });
		}

		Set Class()
		{
			var set = new Set();

			if (m_Text[m_At] == '^')
			{
				set.Not = true;
				m_At++;
			}

			while (m_Text[m_At] != ']')
			{
				int from = m_Text[m_At++];

				if (from == '\\')
					from = m_Text[m_At] == 'b' ? '\b' + 0 * m_At++ : Escape(set);

				if (from >= 0 && m_Text[m_At] == '-' && m_Text[m_At + 1] != ']')
				{
					m_At++;
					int to = m_Text[m_At++];

					if (to == '\\')
						to = Escape(set);

					set.Add(from, to);
				}
				else if (from >= 0)
					set.Add(from, from);
			}

			m_At++;
			return set;
		}

		// One character, or -1 after \d, \w, \s and their opposites, which are added to the set.
		int Escape(Set set)
		{
			char c = m_Text[m_At++];

			switch (c)
			{
				case 'n': return '\n';
				case 'r': return '\r';
				case 't': return '\t';
				case 'v': return '\v';
				case 'f': return '\f';
				case '0': return 0;
				case 'u': m_At += 4; return Convert.ToInt32(m_Text.Substring(m_At - 4, 4), 16);
				case 'x': m_At += 2; return Convert.ToInt32(m_Text.Substring(m_At - 2, 2), 16);
				case 'd': set.Add('0', '9'); return -1;
				case 'D': set.Add(0, '0' - 1); set.Add('9' + 1, 0xFFFF); return -1;
				case 'w': set.Add('0', '9'); set.Add('A', 'Z'); set.Add('_', '_'); set.Add('a', 'z'); return -1;
				case 'W': set.Add(0, '0' - 1); set.Add('9' + 1, 'A' - 1); set.Add('Z' + 1, '_' - 1); set.Add('`', '`'); set.Add('z' + 1, 0xFFFF); return -1;
				case 's':
				case 'S':
					{
						int from = 0;

						foreach (int space in new[] { 9, 10, 11, 12, 13, 32, 0xA0, 0x1680, 0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007, 0x2008, 0x2009, 0x200A, 0x2028, 0x2029, 0x202F, 0x205F, 0x3000, 0xFEFF })
						{
							if (c == 's')
								set.Add(space, space);
							else if (space > from)
								set.Add(from, space - 1);

							from = space + 1;
						}

						if (c == 'S')
							set.Add(from, 0xFFFF);
					}
					return -1;
				default:
					if (c >= '1' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
						throw new JsError("this trial has no \\" + c + " in a regular expression");

					return c;
			}
		}

		static bool IsWord(string s, int at)
		{
			return at >= 0 && at < s.Length && (s[at] >= '0' && s[at] <= '9' || s[at] >= 'a' && s[at] <= 'z' || s[at] >= 'A' && s[at] <= 'Z' || s[at] == '_');
		}

		// Where the match and its groups begin and end, -1 for a group that took no part. The array is used again by the next match.
		// False: a limit was reached, or it goes back too often.
		public bool Match(Runtime runtime, string s, int from, out int[] places)
		{
			places = null;
			int start = from;

			for (; from <= s.Length; from++)
			{
				ref Node first = ref m_Code[0];

				// Most positions fail at the first character.
				if (first.Op == Op.Char && (from == s.Length || s[from] != first.A))
					continue;

				int found = Run(runtime, s, from);

				if (found < 0)
					return false;

				if (found > 0)
				{
					places = m_Places;
					break;
				}
			}

			return runtime.Work(1 + (from - start >> 3));
		}

		void Push(ref int top, int kind, int a, int b)
		{
			if (top + 3 > m_Stack.Length)
				Array.Resize(ref m_Stack, 2 * m_Stack.Length);

			m_Stack[top] = kind;
			m_Stack[top + 1] = a;
			m_Stack[top + 2] = b;
			top += 3;
		}

		// 1: found, 0: not here, -1: an error. steps counts what the countdown of the runtime hears of from time to time.
		int Run(Runtime runtime, string s, int at)
		{
			ReadOnlySpan<char> text = s;
			int[] places = m_Places;
			Node[] code = m_Code;
			int pc = 0, top = 0, steps = 0;

			for (int k = 0; k < places.Length; k++)
				places[k] = -1;

			places[0] = at;

			while (true)
			{
				ref Node n = ref code[pc];
				bool ok = true;

				switch (n.Op)
				{
					case Op.Char:
						ok = at < text.Length && text[at] == n.A;
						at++;
						pc++;
						break;
					case Op.Set:
						ok = at < text.Length && n.Set.Has(text[at]);
						at++;
						pc++;
						break;
					case Op.Loop:
						{
							int start = at, last = n.B < text.Length - at ? at + n.B : text.Length;

							if (n.Set == null)
								while (at < last && text[at] == n.C) at++;
							else
								at = n.Set.Skip(text, at, last);

							ok = at - start >= n.A;
							steps += at - start >> 3;

							// Give back one after the other, down to the least: kind 1 has the place it is at, kind -least the instruction.
							if (ok && at > start + n.A && !NeverShorter(code, pc))
								Push(ref top, -1 - (start + n.A), pc, at);

							pc++;
						}
						break;
					case Op.Split:
						Push(ref top, 1, pc + n.B, at);
						pc += n.A;
						break;
					case Op.Jump:
						pc += n.A;
						break;
					case Op.Save:
						Push(ref top, 2, n.A, places[n.A]);
						places[n.A] = at;
						pc++;
						break;
					case Op.Mark:
						Push(ref top, 2, 2 * Groups + n.A, places[2 * Groups + n.A]);
						places[2 * Groups + n.A] = at;
						pc++;
						break;
					case Op.Progress:
						ok = places[2 * Groups + n.A] != at;
						pc++;
						break;
					case Op.Clear:
						for (int k = n.A; k < n.B; k++)
						{
							Push(ref top, 2, k, places[k]);
							places[k] = -1;
						}

						pc++;
						break;
					case Op.Start:
						ok = at == 0 || m_Lines && (s[at - 1] == '\n' || s[at - 1] == '\r');
						pc++;
						break;
					case Op.End:
						ok = at == s.Length || m_Lines && (s[at] == '\n' || s[at] == '\r');
						pc++;
						break;
					case Op.Border:
					case Op.NoBorder:
						ok = (IsWord(s, at - 1) != IsWord(s, at)) == (n.Op == Op.Border);
						pc++;
						break;
					case Op.Match:
						places[1] = at;
						return runtime.Work(steps >> 1) ? 1 : -1;
				}

				if (++steps >= 8192)
				{
					int work = steps >> 1;
					steps = 0;

					if (top > 3000000)
					{
						runtime.Fail("RangeError", "a regular expression goes back too often");
						return -1;
					}

					if (!runtime.Work(work))
						return -1;
				}

				while (!ok)
				{
					if (top == 0)
						return runtime.Work(steps >> 1) ? 0 : -1;

					top -= 3;
					int kind = m_Stack[top], a = m_Stack[top + 1], b = m_Stack[top + 2];

					if (kind == 2)
					{
						places[a] = b;
						continue;
					}

					ok = true;

					if (kind == 1)
					{
						pc = a;
						at = b;
					}
					else
					{
						at = b - 1;
						pc = a + 1;

						if (at > -1 - kind)
							Push(ref top, kind, a, at);
					}
				}
			}
		}

		// A run of characters that what comes next cannot begin with, or the end of the program: shorter would never help.
		static bool NeverShorter(Node[] code, int pc)
		{
			Node loop = code[pc];

			for (int k = pc + 1; ; k++)
			{
				if (code[k].Op == Op.Match)
					return true;

				if (code[k].Op == Op.Char)
					return loop.Set == null ? loop.C != code[k].A : !loop.Set.Has((char)code[k].A);

				if (code[k].Op != Op.Save)
					return false;
			}
		}
	}
}
