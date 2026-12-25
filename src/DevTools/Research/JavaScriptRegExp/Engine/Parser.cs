#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Runtime.CompilerServices;

namespace JavaScriptRegExp
{
	/// <summary>A pattern or flags that ECMAScript does not allow: a SyntaxError for a script.</summary>
	sealed class RegExpSyntaxException : Exception
	{
		public RegExpSyntaxException(string message) : base(message) { }
	}

	[Flags]
	enum RegExpFlags { None = 0, Indices = 1, Global = 2, IgnoreCase = 4, Multiline = 8, DotAll = 16, Unicode = 32, UnicodeSets = 64, Sticky = 128 }

	/// <summary>
	/// Patterns of ECMAScript 2025 with Annex B, as nodes. The first error is noted and nothing is thrown, because a script can catch it and IL2CPP takes 10 to 30 us for a .NET
	/// exception: <see cref="Wrong"/> goes to the end of the pattern, where every method finds nothing more, and each loop that wants a sign at its end asks for the error.
	/// </summary>
	sealed class Parser
	{
		// A level takes about 450 bytes of the stack on .NET 10.
		const int MaxDepth = 250;
		const string Reserved = "&-!#%,:;<=>@`~", Doubles = "&!#$%*+,.:;<=>?@^`~", Syntax = "^$\\.*+?()[]{}|/";

		/// <summary>What a class of the flag v can hold.</summary>
		struct ClassContents
		{
			internal CharSet Chars;
			internal Dictionary<string, CharSet[]> Strings;
			internal bool MayHoldStrings;
		}

		sealed class Place { internal int Choice, Item; } // never changed

		sealed class Property
		{
			internal CharSet Set;
			internal Dictionary<string, CharSet[]> Strings;
		}

		readonly string m_Source, m_FlagText;
		readonly bool m_Unicode, m_Sets;
		readonly RegExpFlags m_Flags;
		bool m_IgnoreCase, m_Multiline, m_DotAll, m_HasNames;
		int m_At, m_Depth, m_Total, m_Choices;
		readonly List<Place> m_Path = new List<Place>();
		// These four are null until a group has a name: the first List of each type costs IL2CPP 0.2 million instructions.
		List<Place[]> m_NamePaths;
		List<BackReferenceNode> m_ByName;
		Dictionary<string, Property> m_Properties; // each \p{...} that was there, by its text and what changes the set

		internal int Groups = 1;
		internal List<string> Names;
		internal List<int> NameGroups;

		/// <summary>Null, or why the pattern or its flags are wrong.</summary>
		internal string Error { get; private set; }
		internal Node Root { get; private set; }
		internal string Source { get { return m_Source; } }
		internal RegExpFlags Flags { get { return m_Flags; } }

		internal static Parser Read(string source, string flags)
		{
			Cost.Start();
			RegExpFlags all;
			bool areRight = ReadFlags(flags, out all);
			Parser parser = new Parser(source, all);
			if (areRight)
				parser.Parse();
			else
				parser.Error = "Invalid regular expression flags";
			return parser;
		}

		Parser(string source, RegExpFlags flags)
		{
			m_Source = source;
			m_Flags = flags;
			m_FlagText = "";
			for (int k = 0; k < 8; k++)
				if (((int)flags & 1 << k) != 0)
					m_FlagText += "dgimsuvy"[k];
			m_Sets = (flags & RegExpFlags.UnicodeSets) != 0;
			m_Unicode = m_Sets || (flags & RegExpFlags.Unicode) != 0;
			m_IgnoreCase = (flags & RegExpFlags.IgnoreCase) != 0;
			m_Multiline = (flags & RegExpFlags.Multiline) != 0;
			m_DotAll = (flags & RegExpFlags.DotAll) != 0;
		}

		static bool ReadFlags(string text, out RegExpFlags flags)
		{
			flags = 0;
			foreach (char c in text)
			{
				int bit = "dgimsuvy".IndexOf(c);
				if (bit < 0 || ((int)flags & (1 << bit)) != 0)
					return false;
				flags |= (RegExpFlags)(1 << bit);
			}
			return (flags & RegExpFlags.Unicode) == 0 || (flags & RegExpFlags.UnicodeSets) == 0;
		}

		void Parse()
		{
			CountGroups();
			Root = Choice();
			if (m_At < m_Source.Length)
				Wrong("Unmatched ')'");
			for (int k = 0; Error == null && m_ByName != null && k < m_ByName.Count; k++)
			{
				BackReferenceNode reference = m_ByName[k];
				List<int> groups = new List<int>();
				Cost.Add(Names != null ? Names.Count : 0);
				for (int i = 0; Names != null && i < Names.Count; i++)
					if (Names[i] == reference.Name)
						groups.Add(NameGroups[i]);
				if (groups.Count == 0)
					Wrong("Invalid named reference");
				reference.Groups = groups.ToArray();
			}
		}

		// The words of V8. False, for a method that says whether something was there.
		bool Wrong(string message)
		{
			Error = Error ?? "Invalid regular expression: /" + m_Source + "/" + m_FlagText + ": " + message;
			m_At = m_Source.Length;
			return false;
		}

		int Peek(int ahead = 0) { return m_At + ahead < m_Source.Length ? m_Source[m_At + ahead] : -1; }

		bool Take(char c)
		{
			if (Peek() != c)
				return false;
			m_At++;
			return true;
		}

		bool Take(string s)
		{
			if (string.CompareOrdinal(m_Source, m_At, s, 0, s.Length) != 0)
				return false;
			m_At += s.Length;
			return true;
		}

		void Deeper()
		{
			if (++m_Depth > MaxDepth || (m_Depth & 15) == 0 && !RuntimeHelpers.TryEnsureSufficientExecutionStack())
				Wrong("Regular expression too large");
		}

		/// <summary>One character of the pattern: with u and v a pair of surrogates is one.</summary>
		int Next(bool pairs)
		{
			if (m_At >= m_Source.Length)
				return 0; // after an error
			char c = m_Source[m_At++];
			if (pairs && char.IsHighSurrogate(c) && m_At < m_Source.Length && char.IsLowSurrogate(m_Source[m_At]))
				return char.ConvertToUtf32(c, m_Source[m_At++]);
			return c;
		}

		// \1 and \k mean something else when the pattern has fewer groups or no names, also when those come later.
		void CountGroups()
		{
			int inClass = 0;
			for (int i = 0; i < m_Source.Length; i++)
			{
				char c = m_Source[i];
				if (c == '\\')
					i++;
				else if (c == '[' && (inClass == 0 || m_Sets))
					inClass++;
				else if (c == ']' && inClass > 0)
					inClass--;
				else if (c == '(' && inClass == 0)
				{
					if (i + 1 >= m_Source.Length || m_Source[i + 1] != '?')
						m_Total++;
					else if (i + 3 < m_Source.Length && m_Source[i + 2] == '<' && m_Source[i + 3] != '=' && m_Source[i + 3] != '!')
					{
						m_Total++;
						m_HasNames = true;
					}
				}
			}
			m_HasNames |= m_Unicode;
		}

		Node Choice()
		{
			Deeper();
			ChoiceNode choice = null;
			int number = m_Choices++;
			m_Path.Add(new Place { Choice = number });
			Node node = Sequence();
			while (Take('|'))
			{
				if (choice == null)
				{
					choice = new ChoiceNode();
					choice.Items.Add(node);
					node = choice;
				}
				m_Path[m_Path.Count - 1] = new Place { Choice = number, Item = choice.Items.Count };
				choice.Items.Add(Sequence());
			}
			m_Path.RemoveAt(m_Path.Count - 1);
			m_Depth--;
			return node;
		}

		Node Sequence()
		{
			SequenceNode sequence = new SequenceNode();
			while (m_At < m_Source.Length && m_Source[m_At] != '|' && m_Source[m_At] != ')')
			{
				int firstGroup = Groups;
				bool repeats;
				Node node = Term(out repeats);
				if (node == null)
					continue;
				int min, max;
				if (repeats && Quantifier(out min, out max))
				{
					bool lazy = Take('?');
					node = new RepeatNode(node, min, max, lazy, firstGroup, Groups - 1);
				}
				sequence.Items.Add(node);
			}
			return sequence.Items.Count == 1 ? sequence.Items[0] : sequence;
		}

		bool Quantifier(out int min, out int max)
		{
			min = 0;
			max = int.MaxValue;
			switch (Peek())
			{
				case '*':
					m_At++;
					return true;
				case '+':
					m_At++;
					min = 1;
					return true;
				case '?':
					m_At++;
					max = 1;
					return true;
				case '{':
					if (Braces(out min, out max))
						return true;
					if (m_Unicode)
						return Wrong("Incomplete quantifier");
					return false;
				default:
					return false;
			}
		}

		bool Braces(out int min, out int max)
		{
			int start = m_At++;
			double low = 0, high = double.PositiveInfinity;
			min = 0;
			max = int.MaxValue;
			if (!Number(ref low))
			{
				m_At = start;
				return false;
			}
			if (!Take(','))
				high = low;
			else
				Number(ref high);
			if (!Take('}'))
			{
				m_At = start;
				return false;
			}
			if (low > high)
				return Wrong("numbers out of order in {} quantifier");
			min = low >= int.MaxValue ? int.MaxValue : (int)low;
			max = high >= int.MaxValue ? int.MaxValue : (int)high;
			return true;
		}

		bool Number(ref double value)
		{
			if (!IsDigit(Peek()))
				return false;
			for (value = 0; IsDigit(Peek()); m_At++)
				value = value * 10 + (m_Source[m_At] - '0');
			return true;
		}

		static bool IsDigit(int c) { return c >= '0' && c <= '9'; }
		static bool IsLetter(int c) { return (c | 32) >= 'a' && (c | 32) <= 'z'; }

		Node Term(out bool repeats)
		{
			repeats = false;
			char c = m_Source[m_At];
			switch (c)
			{
				case '^':
					m_At++;
					return new AssertNode(m_Multiline ? Op.LineStart : Op.Start);
				case '$':
					m_At++;
					return new AssertNode(m_Multiline ? Op.LineEnd : Op.End);
				case '(':
					m_At++;
					return Group(out repeats);
				case '*': case '+': case '?':
					Wrong("Nothing to repeat");
					return null;
				case '{':
					int min, max;
					if (m_Unicode || Braces(out min, out max))
					{
						Wrong("Nothing to repeat");
						return null;
					}
					break;
				case '}': case ']':
					if (m_Unicode)
					{
						Wrong("Lone quantifier brackets");
						return null;
					}
					break;
				case '.':
					m_At++;
					repeats = true;
					return new CharNode(m_DotAll ? CharSet.All() : CharSet.Newlines().Invert());
				case '[':
					m_At++;
					repeats = true;
					return m_Sets ? ToNode(SetClass()) : new CharNode(Class());
				case '\\':
					m_At++;
					return Escape(out repeats);
			}
			repeats = true;
			return Literal(Next(m_Unicode));
		}

		Node Literal(int c) { return new CharNode(Closed(CharSet.Range(c, c))); }
		CharSet Closed(CharSet set) { return m_IgnoreCase ? CaseRules.Close(set, m_Unicode) : set; }

		Node Group(out bool repeats)
		{
			repeats = true;
			if (!Take('?'))
				return Capture(null);
			if (Take(':'))
				return Closing(Choice());
			if (Take('='))
				return Look(false, false, out repeats);
			if (Take('!'))
				return Look(true, false, out repeats);
			if (Take('<'))
			{
				if (Take('='))
					return Look(false, true, out repeats);
				if (Take('!'))
					return Look(true, true, out repeats);
				return Capture(Name());
			}
			return Modifiers();
		}

		Node Closing(Node node)
		{
			if (!Take(')'))
				Wrong("Unterminated group");
			return node;
		}

		Node Capture(string name)
		{
			int index = Groups++;
			if (name != null)
			{
				Place[] path = m_Path.ToArray();
				if (Names == null)
				{
					Names = new List<string>();
					NameGroups = new List<int>();
					m_NamePaths = new List<Place[]>();
				}

				Cost.Add(Names.Count);
				for (int i = 0; i < Names.Count; i++)
					if (Names[i] == name && !Apart(path, m_NamePaths[i]))
						Wrong("Duplicate capture group name");
				Names.Add(name);
				NameGroups.Add(index);
				m_NamePaths.Add(path);
			}
			return new GroupNode(index, Closing(Choice()));
		}

		// In two alternatives of one choice, so never both in one match
		static bool Apart(Place[] a, Place[] b)
		{
			for (int i = 0; i < a.Length && i < b.Length && a[i].Choice == b[i].Choice; i++)
				if (a[i].Item != b[i].Item)
					return true;
			return false;
		}

		Node Look(bool negative, bool behind, out bool repeats)
		{
			repeats = !m_Unicode && !behind;
			return new LookNode(Closing(Choice()), negative, behind);
		}

		Node Modifiers()
		{
			bool i = m_IgnoreCase, m = m_Multiline, s = m_DotAll, on = true;
			string seen = "";
			while (!Take(':'))
			{
				int c = Peek();
				if (c == '-' && on)
					on = false;
				else if ((c == 'i' || c == 'm' || c == 's') && seen.IndexOf((char)c) < 0)
				{
					seen += (char)c;
					if (c == 'i') m_IgnoreCase = on;
					else if (c == 'm') m_Multiline = on;
					else m_DotAll = on;
				}
				else
				{
					Wrong("Invalid group");
					return null;
				}
				m_At++;
			}
			if (seen.Length == 0)
			{
				Wrong("Invalid group");
				return null;
			}
			Node node = Closing(Choice());
			m_IgnoreCase = i;
			m_Multiline = m;
			m_DotAll = s;
			return node;
		}

		// After "<"
		string Name()
		{
			StringBuilder name = new StringBuilder();
			while (!Take('>'))
			{
				if (m_At >= m_Source.Length)
				{
					Wrong("Invalid capture group name");
					return "";
				}
				int c = Next(true);
				if (c == '\\' && (!Take('u') || !UnicodeEscape(true, out c)))
				{
					Wrong("Invalid capture group name");
					return "";
				}
				if (!IsNamePart(c, name.Length == 0))
				{
					Wrong("Invalid capture group name");
					return "";
				}
				Append(name, c);
			}
			if (name.Length == 0)
			{
				Wrong("Invalid capture group name");
				return "";
			}
			return name.ToString();
		}

		static void Append(StringBuilder text, int c)
		{
			if (c > 0xFFFF)
				text.Append(char.ConvertFromUtf32(c));
			else
				text.Append((char)c);
		}

		static bool IsNamePart(int c, bool first)
		{
			if (c < 128)
				return IsLetter(c) || c == '_' || c == '$' || (!first && IsDigit(c));
			if (c >= 0xD800 && c < 0xE000)
				return false;
			switch (CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(c), 0))
			{
				case UnicodeCategory.UppercaseLetter: case UnicodeCategory.LowercaseLetter: case UnicodeCategory.TitlecaseLetter:
				case UnicodeCategory.ModifierLetter: case UnicodeCategory.OtherLetter: case UnicodeCategory.LetterNumber:
					return c != 0x2E2F;
				case UnicodeCategory.NonSpacingMark: case UnicodeCategory.SpacingCombiningMark:
				case UnicodeCategory.DecimalDigitNumber: case UnicodeCategory.ConnectorPunctuation:
					return !first || c == 0x1885 || c == 0x1886;
			}
			// Other_ID_Start and Other_ID_Continue
			return c == 0x2118 || c == 0x212E || c == 0x309B || c == 0x309C
				|| (!first && (c == 0xB7 || c == 0x387 || (c >= 0x1369 && c <= 0x1371) || c == 0x19DA || c == 0x200C || c == 0x200D || c == 0x30FB || c == 0xFF65));
		}

		static int Hex(int c)
		{
			if (IsDigit(c))
				return c - '0';
			c |= 32;
			return c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
		}

		bool HexDigits(int count, out int value)
		{
			value = 0;
			for (int i = 0; i < count; i++)
			{
				int digit = Hex(Peek(i));
				if (digit < 0)
					return false;
				value = value * 16 + digit;
			}
			m_At += count;
			return true;
		}

		// After "\u". Does not move when it is not one.
		bool UnicodeEscape(bool unicode, out int c)
		{
			int start = m_At;
			if (unicode && Take('{'))
			{
				c = 0;
				int digits = 0;
				for (; Hex(Peek()) >= 0; m_At++, digits++)
				{
					c = c * 16 + Hex(Peek());
					if (c >= CharSet.End)
						return false;
				}
				return digits > 0 && Take('}');
			}
			if (!HexDigits(4, out c))
				return false;
			if (unicode && c >= 0xD800 && c < 0xDC00)
			{
				int low, before = m_At;
				if (Take("\\u") && HexDigits(4, out low) && low >= 0xDC00 && low < 0xE000)
					c = char.ConvertToUtf32((char)c, (char)low);
				else
					m_At = before;
			}
			return m_At > start;
		}

		/// <summary>\d \D \s \S \w \W and, with u and v, \p and \P. After the backslash; null when it is none of them.</summary>
		CharSet ClassEscape(out Dictionary<string, CharSet[]> strings)
		{
			strings = null;
			int c = Peek();
			CharSet set;
			switch (c)
			{
				case 'd': case 'D':
					set = CharSet.Digits();
					break;
				case 's': case 'S':
					set = CharSet.Spaces();
					break;
				case 'w': case 'W':
					set = CharSet.Words(m_Unicode && m_IgnoreCase);
					break;
				case 'p': case 'P':
					if (!m_Unicode)
						return null;
					m_At++;
					Property known = Known(c == 'P');
					strings = known.Strings;
					return known.Set;
				default:
					return null;
			}
			m_At++;
			return (c & 32) != 0 ? set : set.Invert();
		}

		// After \p or \P. The set is the same object each time.
		Property Known(bool inverted)
		{
			int close = Peek() == '{' ? m_Source.IndexOf('}', m_At) : -1;
			if (close < 0)
			{
				Wrong("Invalid property name");
				return new Property { Set = new CharSet() };
			}
			string text = m_Source.Substring(m_At + 1, close - m_At - 1);
			m_At = close + 1;
			Property known;
			string key = (inverted ? "P" : "p") + (m_IgnoreCase ? "i" : "") + "{" + text;
			if (m_Properties == null)
				m_Properties = new Dictionary<string, Property>();
			else if (m_Properties.TryGetValue(key, out known))
				return known;
			IUnicodeProperties properties = RegExpProgram.Properties;
			if (properties == null)
			{
#if JSENGINE_NO_UNICODE_PATTERNS
				Wrong(JsEngine.LeftOut.Why("\\p{..}", JsEngine.LeftOut.UnicodePatterns));
#else
				Wrong("Unicode properties are not in this build");
#endif
				return new Property { Set = new CharSet() };
			}
			int equals = text.IndexOf('=');
			CharSet set;
			List<int[]> sequences;
			if (!properties.Find(equals < 0 ? text : text.Substring(0, equals), equals < 0 ? null : text.Substring(equals + 1), m_Sets, out set, out sequences))
			{
				Wrong("Invalid property name");
				return new Property { Set = new CharSet() };
			}
			m_Properties[key] = known = new Property();
			if (sequences != null)
			{
				if (inverted)
				{
					Wrong("Invalid property name");
					return new Property { Set = new CharSet() };
				}
				known.Strings = new Dictionary<string, CharSet[]>();
				foreach (int[] sequence in sequences)
					AddString(known.Strings, sequence, sequence.Length);
			}
			// The flag v folds before the complement, u after it.
			known.Set = !inverted ? Closed(set) : m_Sets ? Closed(set).Invert() : Closed(set.Invert());
			return known;
		}

		Node Escape(out bool repeats)
		{
			repeats = true;
			if (m_At >= m_Source.Length)
			{
				Wrong("\\ at end of pattern");
				return null;
			}
			char c = m_Source[m_At];
			if (c == 'b' || c == 'B')
			{
				m_At++;
				repeats = false;
				bool folded = m_Unicode && m_IgnoreCase;
				return new AssertNode(c == 'b' ? (folded ? Op.FoldedBoundary : Op.Boundary) : folded ? Op.FoldedInside : Op.Inside);
			}
			if (c == 'k' && m_HasNames)
			{
				m_At++;
				if (!Take('<'))
				{
					Wrong("Invalid named reference");
					return null;
				}
				BackReferenceNode node = new BackReferenceNode(0, Name(), m_IgnoreCase);
				(m_ByName = m_ByName ?? new List<BackReferenceNode>()).Add(node);
				return node;
			}
			if (c >= '1' && c <= '9')
			{
				int start = m_At;
				double number = 0;
				Number(ref number);
				if (number <= m_Total)
					return new BackReferenceNode((int)number, null, m_IgnoreCase);
				if (m_Unicode)
				{
					Wrong("Invalid escape");
					return null;
				}
				m_At = start;
			}
			Dictionary<string, CharSet[]> strings;
			CharSet set = ClassEscape(out strings);
			if (set != null)
				return strings == null ? new CharNode(set) : ToNode(new ClassContents { Chars = set, Strings = strings });
			return Literal(CharacterEscape(false));
		}

		/// <summary>One character. After the backslash.</summary>
		int CharacterEscape(bool inClass)
		{
			if (m_At >= m_Source.Length)
			{
				Wrong("\\ at end of pattern");
				return 0;
			}
			int c = Next(m_Unicode), value;
			switch (c)
			{
				case 'f': return 12;
				case 'n': return 10;
				case 'r': return 13;
				case 't': return 9;
				case 'v': return 11;
				case 'c':
					int control = Peek();
					if (IsLetter(control) || (inClass && !m_Unicode && (IsDigit(control) || control == '_')))
					{
						m_At++;
						return control & 31;
					}
					if (m_Unicode)
					{
						Wrong("Invalid Unicode escape");
						return 0;
					}
					// Annex B: the backslash stands for itself, and the c is read again.
					m_At--;
					return '\\';
				case 'x':
					if (HexDigits(2, out value))
						return value;
					break;
				case 'u':
					int at = m_At;
					if (UnicodeEscape(m_Unicode, out value))
						return value;
					m_At = at;
					if (m_Unicode)
					{
						Wrong("Invalid Unicode escape");
						return 0;
					}
					break;
				case '0':
					if (!IsDigit(Peek()))
						return 0;
					break;
				case 'k':
					if (m_HasNames)
					{
						Wrong("Invalid escape");
						return 0;
					}
					break;
			}
			if (m_Unicode)
			{
				if (c < 128 && (Syntax.IndexOf((char)c) >= 0 || (c == '-' && inClass) || (m_Sets && inClass && Reserved.IndexOf((char)c) >= 0)))
					return c;
			{
				Wrong("Invalid escape");
				return 0;
			}
			}
			if (c >= '0' && c <= '7')
			{
				value = c - '0';
				for (int i = 0; i < 2 && Peek() >= '0' && Peek() <= '7' && value * 8 + Peek() - '0' <= 255; i++)
					value = value * 8 + (m_Source[m_At++] - '0');
				return value;
			}
			return c;
		}

		// Without the flag v. After "[".
		CharSet Class()
		{
			bool negative = Take('^');
			CharSet all = new CharSet();
			IntList first = null, last = null; // the ranges that did not come in order
			while (!Take(']'))
			{
				CharSet set, right = null;
				int from = ClassAtom(out set), to = 0;
				if (Error != null)
					return all;
				if (Peek() != '-' || Peek(1) == ']' || Peek(1) < 0)
				{
					if (set != null)
						all = all.Union(set);
					else
						AddRange(all, from, from, ref first, ref last);
					continue;
				}
				m_At++;
				to = ClassAtom(out right);
				if (Error != null)
					return all;
				if (set != null || right != null)
				{
					if (m_Unicode)
					{
						Wrong("Invalid character class");
						return all;
					}
					all = all.With('-', '-').Union(set ?? CharSet.Range(from, from)).Union(right ?? CharSet.Range(to, to));
					continue;
				}
				if (from > to)
				{
					Wrong("Range out of order in character class");
					return all;
				}
				AddRange(all, from, to, ref first, ref last);
			}
			if (first != null)
				all = all.Union(CharSet.Ranges(first, last));
			all = Closed(all);
			return negative ? all.Invert() : all;
		}

		static void AddRange(CharSet all, int from, int to, ref IntList first, ref IntList last)
		{
			if (all.Edges.Count == 0 || from >= all.Edges.Items[all.Edges.Count - 1])
			{
				all.With(from, to);
				return;
			}
			if (first == null)
			{
				first = new IntList();
				last = new IntList();
			}
			first.Add(from);
			last.Add(to);
		}

		int ClassAtom(out CharSet set)
		{
			set = null;
			if (m_At >= m_Source.Length)
			{
				Wrong("Unterminated character class");
				return 0;
			}
			if (!Take('\\'))
				return Next(m_Unicode);
			Dictionary<string, CharSet[]> strings;
			set = ClassEscape(out strings);
			if (set != null)
				return 0;
			return Take('b') ? 8 : CharacterEscape(true);
		}

		// With the flag v. After "[".
		ClassContents SetClass()
		{
			Deeper();
			bool negative = Take('^');
			ClassContents all;
			all.Chars = new CharSet();
			all.Strings = null;
			all.MayHoldStrings = false;
			int count = 0;
			char how = '\0';
			IntList first = null, last = null; // small sets that go to all.Chars at the end
			while (true)
			{
				if (m_At >= m_Source.Length)
				{
					Wrong("Unterminated character class");
					return all;
				}
				if (Take(']'))
					break;
				if (count > 0)
				{
					char now = Take("&&") ? '&' : Take("--") ? '-' : 'u';
					if (how != '\0' && how != now)
					{
						Wrong("Invalid set operation in character class");
						return all;
					}
					how = now;
					if (now == '&' && Peek() == '&')
					{
						Wrong("Invalid character in character class");
						return all;
					}
				}
				int single;
				ClassContents item = SetOperand(out single);
				count++;
				if (single >= 0 && Peek() == '-' && Peek(1) != '-')
				{
					if (how == '&' || how == '-')
					{
						Wrong("Invalid set operation in character class");
						return all;
					}
					how = 'u';
					m_At++;
					int to;
					SetOperand(out to);
					if (to < 0)
					{
						Wrong("Invalid character class");
						return all;
					}
					if (single > to)
					{
						Wrong("Range out of order in character class");
						return all;
					}
					item.Chars = Closed(CharSet.Range(single, to));
				}
				if (count == 1)
				{
					all = item;
					continue;
				}
				if (how == '&')
				{
					all.Chars = all.Chars.Intersect(item.Chars);
					all.MayHoldStrings &= item.MayHoldStrings;
				}
				else if (how == '-')
					all.Chars = all.Chars.Without(item.Chars);
				else
				{
					IntList edges = item.Chars.Edges;
					if (edges.Count > 4)
						all.Chars = all.Chars.Union(item.Chars);
					else
					{
						if (first == null)
						{
							first = new IntList();
							last = new IntList();
						}
						for (int i = 0; i < edges.Count; i += 2)
						{
							first.Add(edges.Items[i]);
							last.Add(edges.Items[i + 1] - 1);
						}
					}
					all.MayHoldStrings |= item.MayHoldStrings;
				}
				all.Strings = Combine(all.Strings, item.Strings, how);
			}
			m_Depth--;
			if (first != null)
				all.Chars = all.Chars.Union(CharSet.Ranges(first, last));
			if (!negative)
				return all;
			if (all.MayHoldStrings)
			{
				Wrong("Negated character class may contain strings");
				return all;
			}
			all.Chars = all.Chars.Invert();
			all.Strings = null;
			return all;
		}

		static Dictionary<string, CharSet[]> Combine(Dictionary<string, CharSet[]> a, Dictionary<string, CharSet[]> b, char how)
		{
			if (a == null || b == null)
				return how == '&' ? null : how == '-' ? a : a ?? b;
			Dictionary<string, CharSet[]> result = new Dictionary<string, CharSet[]>();
			foreach (KeyValuePair<string, CharSet[]> pair in a)
				if (how == 'u' || b.ContainsKey(pair.Key) == (how == '&'))
					result[pair.Key] = pair.Value;
			if (how == 'u')
				foreach (KeyValuePair<string, CharSet[]> pair in b)
					result[pair.Key] = pair.Value;
			return result;
		}

		ClassContents SetOperand(out int single)
		{
			ClassContents item;
			item.Chars = null;
			item.Strings = null;
			item.MayHoldStrings = false;
			single = -1;
			if (Take('['))
				return SetClass();
			if (m_At >= m_Source.Length)
			{
				Wrong("Unterminated character class");
				item.Chars = new CharSet();
				return item;
			}
			if (Take("\\q{"))
				return Quoted();
			int at = m_At;
			if (Take('\\'))
			{
				item.Chars = ClassEscape(out item.Strings);
				item.MayHoldStrings = item.Strings != null;
				if (item.Chars != null)
					return item;
				m_At = at;
			}
			single = SetCharacter();
			item.Chars = Closed(CharSet.Range(single, single));
			return item;
		}

		int SetCharacter()
		{
			if (m_At >= m_Source.Length)
			{
				Wrong("Unterminated character class");
				return 0;
			}
			if (Take('\\'))
				return Take('b') ? 8 : CharacterEscape(true);
			int c = Peek();
			if ("()[]{}/-|".IndexOf((char)c) >= 0 || (Peek(1) == c && Doubles.IndexOf((char)c) >= 0))
			{
				Wrong("Invalid character in character class");
				return 0;
			}
			return Next(true);
		}

		// \q{one|two}, after the brace
		ClassContents Quoted()
		{
			ClassContents item;
			item.Chars = new CharSet();
			item.Strings = new Dictionary<string, CharSet[]>();
			item.MayHoldStrings = false;
			IntList text = new IntList();
			while (true)
			{
				bool end = Take('}');
				if (!end && !Take('|'))
				{
					text.Add(SetCharacter());
					if (Error != null)
						return item;
					continue;
				}
				if (text.Count == 1)
					item.Chars = item.Chars.Union(Closed(CharSet.Range(text.Items[0], text.Items[0])));
				else
				{
					item.MayHoldStrings = true;
					AddString(item.Strings, text.Items, text.Count);
				}
				text.Count = 0;
				if (end)
					return item;
			}
		}

		// Two strings that are equal with the flag i have one key.
		void AddString(Dictionary<string, CharSet[]> strings, int[] text, int length)
		{
			StringBuilder key = new StringBuilder();
			CharSet[] sets = new CharSet[length];
			for (int i = 0; i < length; i++)
			{
				Append(key, m_IgnoreCase ? CaseRules.Canonical(text[i], true) : text[i]);
				sets[i] = Closed(CharSet.Range(text[i], text[i]));
			}
			strings[key.ToString()] = sets;
		}

		static Node ToNode(ClassContents contents)
		{
			if (contents.Strings == null || contents.Strings.Count == 0)
				return new CharNode(contents.Chars);
			return new StringsNode(contents.Chars, new List<CharSet[]>(contents.Strings.Values));
		}
	}
}
#endif
