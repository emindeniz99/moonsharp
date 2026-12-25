using System;
using System.Threading;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	/// <summary>
	/// A pattern taken apart once: one item for each parenthesis, character or class with its suffix, so that the
	/// matcher (<see cref="LuaPatterns"/>) does not read the text of the pattern again at every character of the
	/// subject. A pattern has no alternatives, so which capture is open at an item is known here. A mistake becomes an
	/// item that raises the error, because Lua finds it only when the match comes to it.
	/// </summary>
	internal sealed class LuaPatternCode
	{
		internal const int MaxCaptures = 32;
		// Maximum recursion depth of a match, as Lua's MAXCCALLS.
		internal const int MaxCalls = 200;
		const char Esc = '%';

		// Char and Set are one character of the subject, with a suffix; Text is several characters without one.
		internal enum Kind : byte { Char, Set, Text, Open, OpenPosition, Close, End, Balance, Frontier, Back, Fail, Done }

		// What a set says of characters from 256 on.
		internal enum Far : byte { Outside, Inside, Look }

		internal struct Item
		{
			// Whether the set has each character below 256.
			public bool[] Set;
			// The character, the first one of a text, or those of %b.
			public char First, Second;
			// '?', '*', '+' or '-', or 0
			public char Suffix;
			public Kind Kind;
			public Far Far;
			// Of a parenthesis or %1: the capture. Of a set or a text: where it is in the pattern, up to End.
			public int Index, End;
			// What the item counts for the interrupt handler.
			public int Cost;
			// The item that has to take the character at which the match of this one begins, and the parentheses
			// before it and what they and it cost; -1 when that is not known.
			public int Need, NeedDepth, NeedCost;
		}

		const int ItemBytes = 48, SetBytes = 280;

		internal readonly string Text;
		// Whether a '^' at the start is an anchor: not for gmatch.
		internal readonly bool Anchors;
		internal readonly bool Anchored;
		internal readonly Item[] Items;
		internal readonly int Captures;
		// The error of the item Fail.
		internal readonly string Error;
		// Whether find looks for the text as it is.
		internal readonly bool IsPlain;
		// Whether a match can raise an error of the pattern.
		internal readonly bool CanFail;
		// What this object takes, for the memory limit.
		internal long Bytes { get; private set; }

		[Flags]
		enum Classes : byte { Alpha = 1, Cntrl = 2, Digit = 4, Lower = 8, Punct = 16, Space = 32, Upper = 64, XDigit = 128 }

		// The sets of %a, %d and the others, by letter: of Lua 5.2 and, 128 further, of Lua 5.5. Made when first used.
		static readonly bool[][] s_Classes = new bool[256][];
		static readonly bool[] s_Any = AnyCharacter();

		static readonly char[] s_Specials = "^$*+?.([%-".ToCharArray();

		// Characters of a pattern between two reports of the work, a power of two. A pattern can have a hundred million.
		const int Piece = 1024;

		static void Report(Script script)
		{
			script.TableWork(Piece >> 3);
		}

		internal static bool HasNoSpecials(Script script, string text)
		{
			// Faster by far than a look at each character for its meaning.
			const int Many = 64 * Piece;

			for (int at = 0; ; at += Many)
			{
				int left = text.Length - at;

				if (text.IndexOfAny(s_Specials, at, Math.Min(left, Many)) >= 0)
					return false;
				if (left <= Many)
					return true;

				script.TableWork(Many >> 4);
			}
		}

		static bool[] AnyCharacter()
		{
			var set = new bool[256];

			for (int c = 0; c < set.Length; c++)
				set[c] = true;

			return set;
		}

		static bool IsSuffix(char c)
		{
			return c == '*' || c == '+' || c == '-' || c == '?';
		}

		static bool IsSpecial(char c)
		{
			return IsSuffix(c) || c == '(' || c == ')' || c == '%' || c == '[' || c == '.' || c == '$';
		}

		static bool IsClass(char letter)
		{
			return "acdglpsuwxzACDGLPSUWXZ".IndexOf(letter) >= 0;
		}

		// Lua 5.5 mode has the classes of C's "C" locale: no letter, space or control character above 127.
		static bool InClass(char c, char letter, bool lua55)
		{
			Classes mask;

			switch (letter | 0x20)
			{
				case 'a': mask = Classes.Alpha; break;
				case 'c': mask = Classes.Cntrl; break;
				case 'd': mask = Classes.Digit; break;
				case 'g': mask = Classes.Alpha | Classes.Digit | Classes.Punct; break;
				case 'l': mask = Classes.Lower; break;
				case 'p': mask = Classes.Punct; break;
				case 's': mask = Classes.Space; break;
				case 'u': mask = Classes.Upper; break;
				case 'w': mask = Classes.Alpha | Classes.Digit; break;
				case 'x': mask = Classes.XDigit; break;
				default: return (c == '\0') == (letter == 'z');
			}

			return (c < (lua55 ? 128 : 256) && (ClassesOf(c) & mask) != 0) == (letter >= 'a');
		}

		static Classes ClassesOf(char c)
		{
			Classes f = 0;
			if (char.IsLetter(c)) f |= Classes.Alpha;
			if (char.IsControl(c)) f |= Classes.Cntrl;
			if (c >= '0' && c <= '9') f |= Classes.Digit;
			if (char.IsLower(c)) f |= Classes.Lower;
			if (!char.IsControl(c) && !char.IsWhiteSpace(c) && !char.IsLetterOrDigit(c)) f |= Classes.Punct;
			if (c == ' ' || (c >= '\t' && c <= '\r')) f |= Classes.Space;
			if (char.IsUpper(c)) f |= Classes.Upper;
			if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) f |= Classes.XDigit;
			return f;
		}

		static bool[] ClassSet(char letter, bool lua55)
		{
			int slot = letter + (lua55 ? 128 : 0);
			bool[] set = s_Classes[slot];

			if (set == null)
			{
				set = new bool[256];

				for (int c = 0; c < set.Length; c++)
					set[c] = InClass((char)c, letter, lua55);

				// Two threads can both make it; either is right.
				Volatile.Write(ref s_Classes[slot], set);
			}

			return set;
		}

		/// <summary>
		/// Takes a pattern apart. A mistake in it is no error yet: the matcher raises it.
		/// </summary>
		internal static LuaPatternCode Make(Script script, string text, bool anchors)
		{
			script.PatternBytes = 0;

			try
			{
				return new LuaPatternCode(script, text, anchors);
			}
			finally
			{
				script.PatternBytes = 0; // also when a stop or the memory limit ends it
			}
		}

		/// <param name="script">The script that uses the pattern: it is charged for the memory, and has the classes of its
		/// version of Lua.</param>
		/// <param name="text">The pattern.</param>
		/// <param name="anchors">Whether a '^' at its start is an anchor.</param>
		LuaPatternCode(Script script, string text, bool anchors)
		{
			bool lua55 = script.Lua55;
			var items = new Item[8];
			Text = text;
			Anchors = anchors;
			IsPlain = HasNoSpecials(script, text);
			script.TableWork(Math.Min(text.Length, Piece) >> 3);
			Take(script, 160 + 2L * text.Length + ItemBytes * items.Length);

			int p = 0, n = 0, open = 0, deep = 0, report = Piece;
			// The captures that are open, or closed, or positions: the ones that ')' and %1 look at.
			uint unfinished = 0;

			if (anchors && text.Length > 0 && text[0] == '^')
			{
				Anchored = true;
				p = 1;
			}

			for (; p < text.Length && Error == null; n++)
			{
				if (p >= report)
				{
					Report(script);
					report = p + Piece;
				}

				if (n + 1 == items.Length)
				{
					Take(script, (long)ItemBytes * items.Length);
					var larger = new Item[items.Length * 2];
					Array.Copy(items, larger, items.Length);
					items = larger;
				}

				ref Item item = ref items[n];
				char c = text[p++];
				bool last = p == text.Length;
				item.Cost = 1;

				if (c == '(')
				{
					bool position = !last && text[p] == ')';
					deep++;

					if (position)
						p++;

					if (open == MaxCaptures)
					{
						Error = "too many captures";
						break;
					}

					item.Kind = position ? Kind.OpenPosition : Kind.Open;
					item.Index = open;

					if (!position)
						unfinished |= 1u << open;

					open++;
					continue;
				}

				if (c == ')')
				{
					int level = open - 1;
					deep++;

					while (level >= 0 && (unfinished & 1u << level) == 0)
						level--;

					if (level < 0)
					{
						Error = "invalid pattern capture";
						break;
					}

					item.Kind = Kind.Close;
					item.Index = level;
					unfinished &= ~(1u << level);
					continue;
				}

				if (c == '$' && last)
				{
					item.Kind = Kind.End;
					continue;
				}

				if (c == Esc)
				{
					if (last)
					{
						Error = "malformed pattern (ends with '%')";
						break;
					}

					c = text[p++];

					if (c == 'b')
					{
						if (p >= text.Length - 1)
						{
							Error = "malformed pattern (missing arguments to '%b')";
							break;
						}

						item.Kind = Kind.Balance;
						item.First = text[p];
						item.Second = text[p + 1];
						p += 2;
						continue;
					}

					if (c == 'f')
					{
						if (p == text.Length || text[p] != '[')
						{
							Error = "missing '[' after '%f' in pattern";
							break;
						}

						p = Bracket(script, ref item, p, ref Error);

						if (Error != null)
							break;

						item.Kind = Kind.Frontier;
						Take(script, SetBytes);
						continue;
					}

					if (c >= '0' && c <= '9')
					{
						int level = c - '1';

						if (level < 0 || level >= open || (unfinished & 1u << level) != 0)
						{
							Error = "invalid capture index %" + (level + 1);
							break;
						}

						item.Kind = Kind.Back;
						item.Index = level;
						continue;
					}

					if (IsClass(c))
					{
						item.Kind = Kind.Set;
						item.Set = ClassSet(c, lua55);
						item.Far = InClass((char)256, c, lua55) ? Far.Inside : Far.Outside;
					}
					else
						item.First = c;
				}
				else if (c == '[')
				{
					p = Bracket(script, ref item, p - 1, ref Error);

					if (Error != null)
						break;

					Take(script, SetBytes);
				}
				else if (c == '.')
				{
					item.Kind = Kind.Set;
					item.Set = s_Any;
					item.Far = Far.Inside;
				}
				else
				{
					int end = p;

					// The characters up to the next one that means something, without the last one before a suffix.
					while (end < text.Length && !IsSpecial(text[end]))
					{
						if ((++end & (Piece - 1)) == 0)
							Report(script);
					}

					if (end < text.Length && IsSuffix(text[end]))
						end--;

					item.First = c;

					if (end > p)
					{
						item.Kind = Kind.Text;
						item.Index = p - 1;
						item.End = p = end;
						continue;
					}
				}

				if (p < text.Length && IsSuffix(text[p]))
				{
					item.Suffix = text[p++];
					deep++;
				}
			}

			// The loop leaves at the item with the mistake.
			items[n].Kind = Error != null ? Kind.Fail : Kind.Done;
			items[n].Suffix = '\0';

			Items = items;
			Captures = open;
			CanFail = Error != null || unfinished != 0 || deep >= MaxCalls - 1;

			for (int k = n; k >= 0; k--)
			{
				if ((k & (Piece - 1)) == Piece - 1)
					Report(script);

				ref Item item = ref items[k];

				if (item.Kind <= Kind.Text && (item.Suffix == '\0' || item.Suffix == '+'))
				{
					item.Need = k;
					item.NeedCost = item.Cost;
				}
				else if (item.Kind >= Kind.Open && item.Kind <= Kind.Close && items[k + 1].Need >= 0)
				{
					item.Need = items[k + 1].Need;
					item.NeedDepth = items[k + 1].NeedDepth + 1;
					item.NeedCost = items[k + 1].NeedCost + 1;
				}
				else
					item.Need = -1;
			}
		}

		// Nothing refers to the object yet, so a measurement of the memory gets the bytes from the script.
		void Take(Script script, long bytes)
		{
			script.Charge(bytes);
			Bytes += bytes;
			script.PatternBytes = Bytes;
		}

		// The set whose '[' is at start. Returns the place after its ']'.
		int Bracket(Script script, ref Item item, int start, ref string error)
		{
			bool lua55 = script.Lua55;
			int end = start + 1, report = end + Piece;

			if (end < Text.Length && Text[end] == '^')
				end++;

			// Look for a ']'. The first character is always a member, so "[]]" holds a ']'.
			do
			{
				if (end >= Text.Length || (Text[end++] == Esc && ++end > Text.Length) || end == Text.Length)
				{
					error = "malformed pattern (missing ']')";
					return end;
				}

				if (end >= report)
				{
					Report(script);
					report = end + Piece;
				}
			}
			while (Text[end] != ']');

			item.Kind = Kind.Set;
			item.Index = start;
			item.End = end;
			item.Cost = 1 + ((end - start) >> 3);

			bool negated = Text[start + 1] == '^';
			var set = new bool[256];
			bool far = false;
			int seen = 0;
			script.TableWork(16); // 256 places

			for (int p = negated ? start + 2 : start + 1; p < end; p++)
			{
				if ((++seen & (Piece - 1)) == 0)
					Report(script);

				char from = Text[p], to = from;

				if (from == Esc)
				{
					from = to = Text[++p];

					if (IsClass(from))
					{
						bool[] members = ClassSet(from, lua55);
						script.TableWork(16); // 256 steps of the loop below

						for (int c = 0; c < set.Length; c++)
							set[c] |= members[c];

						far |= InClass((char)256, from, lua55);
						continue;
					}
				}
				else if (Text[p + 1] == '-' && p + 2 < end)
				{
					to = Text[p += 2];
				}

				far |= to >= 256;

				if (to - from >= 64)
					script.TableWork(16);

				for (int c = from; c <= to && c < set.Length; c++)
					set[c] = true;
			}

			if (negated)
				for (int c = 0; c < set.Length; c++)
					set[c] = !set[c];

			item.Set = set;
			item.Far = far ? Far.Look : negated ? Far.Inside : Far.Outside;
			return end + 1;
		}

		/// <summary>
		/// Whether the set <paramref name="item"/> has <paramref name="c"/>, a character from 256 on.
		/// </summary>
		internal bool HasFar(ref Item item, char c, LuaPatterns matcher)
		{
			if (item.Far != Far.Look)
				return item.Far == Far.Inside;

			bool negated = Text[item.Index + 1] == '^';

			for (int p = negated ? item.Index + 2 : item.Index + 1, seen = 1; p < item.End; p++, seen++)
			{
				if ((seen & (Piece - 1)) == 0)
					matcher.Step(Piece >> 3);

				char from = Text[p], to = from;

				if (from == Esc)
				{
					from = to = Text[++p];

					// No such character is in a class: either version of Lua will do.
					if (IsClass(from))
					{
						if (InClass(c, from, false))
							return !negated;

						continue;
					}
				}
				else if (Text[p + 1] == '-' && p + 2 < item.End)
				{
					to = Text[p += 2];
				}

				if (from <= c && c <= to)
					return !negated;
			}

			return negated;
		}
	}
}
