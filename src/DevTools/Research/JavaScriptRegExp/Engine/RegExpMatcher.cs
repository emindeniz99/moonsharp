#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System;

namespace JavaScriptRegExp
{
	enum RegExpResult { NoMatch = 0, Match = 1, OutOfSteps = 2, OutOfMemory = 3 }

	/// <summary>What an engine around the matcher decides while it runs. No script may run in there.</summary>
	interface IRegExpHost
	{
		/// <summary>The steps are used up: true with more of them, or false to stop.</summary>
		bool Continue(ref long steps);

		/// <summary>Whether so many bytes more may be taken for the stack.</summary>
		bool Allow(long bytes);
	}

	/// <summary>
	/// Runs programs by backtracking, on a stack of its own that it keeps: a match allocates nothing once the stack is large
	/// enough. One for each engine or thread.
	/// </summary>
	sealed class RegExpMatcher
	{
		const int FirstStack = 192;
		int[] m_Registers = new int[16];
		// Three numbers for each entry. The first is where to go on, or ~register to put the second back.
		int[] m_Stack = new int[FirstStack];

		/// <summary>How much work is left: about one for each way that was tried or eight characters. A match takes from it.</summary>
		public long Steps = long.MaxValue;

		/// <summary>Asked when the steps are used up and before the stack grows; null: neither.</summary>
		public IRegExpHost Host;

		/// <summary>What the matcher holds, in bytes.</summary>
		public long Bytes { get { return 4L * (m_Stack.Length + m_Registers.Length); } }

		/// <summary>The largest stack, in entries of 12 bytes.</summary>
		public int MaxEntries = 4000000;

		/// <summary>After a match: where a group begins and ends, or -1.</summary>
		public int Start(int group) { return m_Registers[group * 2]; }
		public int End(int group) { return m_Registers[group * 2 + 1]; }

		/// <summary>RegExpBuiltinExec without lastIndex: the first match from <paramref name="index"/> on, or with the flag y at it.</summary>
		public RegExpResult Execute(RegExpProgram program, string input, int index)
		{
			ReadOnlySpan<char> text = input; // its indexer is no call in IL2CPP code, that of a string is one
			if (m_Registers.Length < program.Registers)
				m_Registers = new int[program.Registers + 16];
			if (index > input.Length)
				return RegExpResult.NoMatch;
			bool unicode = program.Unicode;
			if (unicode && index > 0 && index < input.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
				index--;
			bool once = (program.Flags & RegExpFlags.Sticky) != 0;
			if (program.Anchored)
			{
				if (index != 0)
					return RegExpResult.NoMatch;
				once = true;
			}
			while (true)
			{
				if (!once)
				{
					int from = index;
					if (program.StartChar >= 0)
					{
						index = input.IndexOf((char)program.StartChar, index);
						if (program.SecondChar >= 0)
							while (index >= 0 && (index + 1 >= input.Length || text[index + 1] != program.SecondChar))
								index = input.IndexOf((char)program.StartChar, index + 1);
					}
					else if (program.StartSet >= 0)
						index = Find(program.Data, program.StartSet, text, index, unicode);
					if (index < 0)
						index = input.Length + 1;
					Steps -= (index - from) >> 3;
					if (index > input.Length)
						return RegExpResult.NoMatch;
				}
				for (int i = 0; i < program.Registers; i++)
					m_Registers[i] = -1;
				RegExpResult result = Run(program, text, index);
				if (result != RegExpResult.NoMatch)
				{
					m_Registers[0] = index;
					return result;
				}
				if (program.SkipsRun && !once)
				{
					int end = Scan(program.Data, program.Code[program.Code[0] == Op.Save ? 3 : 1], text, index, 0, int.MaxValue, unicode);
					Steps -= (end - index) >> 3;
					index = Math.Max(index, end - 1);
				}
				if (once || ++index > input.Length)
					return RegExpResult.NoMatch;
				if (unicode && index < input.Length && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1]))
					index++;
			}
		}

		static bool High(int[] data, int set, int c)
		{
			int low = set + 9, high = low + data[set + 8], first = low;
			while (low < high)
			{
				int middle = (low + high) >> 1;
				if (data[middle] <= c)
					low = middle + 1;
				else
					high = middle;
			}
			return ((low - first) & 1) != 0;
		}

		static bool Has(int[] data, int set, int c)
		{
			return c < 256 ? ((data[set + (c >> 5)] >> (c & 31)) & 1) != 0 : High(data, set, c);
		}

		static int Find(int[] data, int set, ReadOnlySpan<char> input, int at, bool unicode)
		{
			if (!unicode)
			{
				for (; at < input.Length; at++)
				{
					int c = input[at];
					if (c < 256 ? ((data[set + (c >> 5)] >> (c & 31)) & 1) != 0 : High(data, set, c))
						return at;
				}
				return -1;
			}
			while (at < input.Length)
			{
				int c = input[at], size = 1;
				if ((c & 0xFC00) == 0xD800)
					c = Whole(input, at, out size);
				if (Has(data, set, c))
					return at;
				at += size;
			}
			return -1;
		}

		// The code point at a place, with u and v
		static int Whole(ReadOnlySpan<char> input, int at, out int size)
		{
			int c = input[at];
			size = 1;
			if ((c & 0xFC00) == 0xD800 && at + 1 < input.Length && (input[at + 1] & 0xFC00) == 0xDC00)
			{
				size = 2;
				return 0x10000 + ((c & 0x3FF) << 10) + (input[at + 1] & 0x3FF);
			}
			return c;
		}

		static int WholeBefore(ReadOnlySpan<char> input, int at, out int size)
		{
			int c = input[at - 1];
			size = 1;
			if ((c & 0xFC00) == 0xDC00 && at > 1 && (input[at - 2] & 0xFC00) == 0xD800)
			{
				size = 2;
				return 0x10000 + ((input[at - 2] & 0x3FF) << 10) + (c & 0x3FF);
			}
			return c;
		}

		// The end of up to max characters of a set, or ~end when there are fewer than min
		static int Scan(int[] data, int set, ReadOnlySpan<char> input, int at, int min, int max, bool unicode)
		{
			int left = max;
			if (!unicode)
			{
				int end = input.Length - at < max ? input.Length : at + max, from = at;
				if (set < 0)
					at = end;
				else
					while (at < end)
					{
						int c = input[at];
						if (c < 256 ? ((data[set + (c >> 5)] >> (c & 31)) & 1) == 0 : !High(data, set, c))
							break;
						at++;
					}
				return at - from >= min ? at : ~at;
			}
			while (left > 0 && at < input.Length)
			{
				int c = input[at], size = 1;
				if ((c & 0xFC00) == 0xD800)
					c = Whole(input, at, out size);
				if (set >= 0 && !Has(data, set, c))
					break;
				at += size;
				left--;
			}
			return max - left >= min ? at : ~at;
		}

		// Whether what follows a loop can begin here. hint: a character, or -2 - the place of a set
		static bool Fits(int[] data, int hint, ReadOnlySpan<char> input, int at, bool unicode)
		{
			if (at >= input.Length)
				return hint < 0 && High(data, -2 - hint, CharSet.End);
			int c = input[at], size;
			if (hint >= 0)
				return c == hint;
			if (unicode)
				c = Whole(input, at, out size);
			return Has(data, -2 - hint, c);
		}

		static bool IsWord(ReadOnlySpan<char> input, int at, bool folded)
		{
			if (at < 0 || at >= input.Length)
				return false;
			int c = input[at];
			if (c >= 128)
				return folded && (c == 0x17F || c == 0x212A);
			return (uint)((c | 32) - 'a') < 26 || (uint)(c - '0') < 10 || c == '_';
		}

		static bool IsNewline(char c) { return c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029'; }

		bool Grow()
		{
			long larger = Math.Min((long)m_Stack.Length * 2, (long)MaxEntries * 3);
			if (larger <= m_Stack.Length || (Host != null && !Host.Allow(4 * (larger - m_Stack.Length))))
				return false;
			Array.Resize(ref m_Stack, (int)larger);
			return true;
		}

		bool More(ref long steps) { return Host != null && Host.Continue(ref steps); }

		/// <summary>Gives back a stack that one hostile text made large.</summary>
		public void Shrink()
		{
			if (m_Stack.Length > FirstStack * 64)
				m_Stack = new int[FirstStack];
		}

		// Where the text of a group ends (or begins, behind) when it stands here, or -1
		static int Repeats(ReadOnlySpan<char> input, int at, int start, int end, bool ignoreCase, bool behind, bool unicode)
		{
			int length = end - start, from = behind ? at - length : at;
			if (from < 0 || from + length > input.Length)
				return -1;
			for (int i = 0; i < length; i++)
			{
				int a = input[start + i], b = input[from + i];
				if (a == b && (!ignoreCase || !unicode || (a & 0xF800) != 0xD800))
					continue;
				if (!ignoreCase)
					return -1;
				int size = 1;
				if (unicode && i + 1 < length)
				{
					a = Whole(input, start + i, out size);
					int other;
					b = Whole(input, from + i, out other);
					if (size != other)
						return -1;
				}
				if (CaseRules.Canonical(a, unicode) != CaseRules.Canonical(b, unicode))
					return -1;
				i += size - 1;
			}
			// Half of a pair is no character.
			if (unicode && length > 0 && ((from > 0 && char.IsLowSurrogate(input[from]) && char.IsHighSurrogate(input[from - 1]))
				|| (from + length < input.Length && char.IsLowSurrogate(input[from + length]) && char.IsHighSurrogate(input[from + length - 1]))))
				return -1;
			return behind ? from : from + length;
		}

		RegExpResult Run(RegExpProgram program, ReadOnlySpan<char> input, int at)
		{
			int[] code = program.Code, data = program.Data, registers = m_Registers, stack = m_Stack;
			bool unicode = program.Unicode;
			int pc = 0, top = 0;
			long steps = Steps;
			while (true)
			{
				// Room for the most that one instruction writes; Clear asks for itself.
				if (top + 12 > stack.Length)
				{
					if (!Grow())
					{
						Steps = steps;
						return RegExpResult.OutOfMemory;
					}
					stack = m_Stack;
				}
				switch (code[pc])
				{
					case Op.Match:
						registers[1] = at;
						Steps = steps;
						return RegExpResult.Match;

					case Op.Char:
						if (at >= input.Length || input[at] != code[pc + 1])
							break;
						at++;
						pc += 2;
						continue;

					case Op.Char2:
					{
						if (at >= input.Length)
							break;
						int c = input[at];
						if (c != code[pc + 1] && c != code[pc + 2])
							break;
						at++;
						pc += 3;
						continue;
					}

					case Op.Text:
					{
						int n = code[pc + 1], i = 0;
						if (input.Length - at < n)
							break;
						while (i < n && input[at + i] == code[pc + 2 + i])
							i++;
						if (i < n)
							break;
						at += n;
						pc += 2 + n;
						continue;
					}

					case Op.Text2:
					{
						int n = code[pc + 1], i = 0;
						if (input.Length - at < n)
							break;
						for (int k = pc + 2; i < n; i++, k += 2)
						{
							int c = input[at + i];
							if (c != code[k] && c != code[k + 1])
								break;
						}
						if (i < n)
							break;
						at += n;
						pc += 2 + n * 2;
						continue;
					}

					case Op.Set:
					{
						if (at >= input.Length)
							break;
						int c = input[at], set = code[pc + 1], size = 1;
						if (unicode && (c & 0xFC00) == 0xD800)
							c = Whole(input, at, out size);
						if (set >= 0 && !Has(data, set, c))
							break;
						at += size;
						pc += 2;
						continue;
					}

					case Op.SetBehind:
					{
						if (at <= 0)
							break;
						int c = input[at - 1], set = code[pc + 1], size = 1;
						if (unicode)
							c = WholeBefore(input, at, out size);
						if (set >= 0 && !Has(data, set, c))
							break;
						at -= size;
						pc += 2;
						continue;
					}

					case Op.Jump:
						if (--steps < 0 && !More(ref steps))
							goto NoSteps;
						pc = code[pc + 1];
						continue;

					case Op.Skip:
						pc = code[pc + 1];
						continue;

					case Op.Fork:
						stack[top] = code[pc + 1];
						stack[top + 1] = at;
						stack[top + 2] = -1;
						top += 3;
						pc += 2;
						continue;

					case Op.ForkLazy:
						stack[top] = pc + 2;
						stack[top + 1] = at;
						stack[top + 2] = -1;
						top += 3;
						pc = code[pc + 1];
						continue;

					case Op.Branch:
					case Op.BranchFork:
					{
						int set = code[pc + 1], size;
						bool fits = at < input.Length;
						if (fits && set >= 0)
						{
							int c = input[at];
							if (unicode && (c & 0xFC00) == 0xD800)
								c = Whole(input, at, out size);
							fits = Has(data, set, c);
						}
						if (!fits)
						{
							pc = code[pc + 2];
							continue;
						}
						if (code[pc] == Op.BranchFork)
						{
							stack[top] = code[pc + 2];
							stack[top + 1] = at;
							stack[top + 2] = -1;
							top += 3;
						}
						pc += 3;
						continue;
					}

					case Op.Save:
					{
						int register = code[pc + 1];
						// With an empty stack there is no way back, so nothing to put back either.
						if (top != 0)
						{
							stack[top] = ~register;
							stack[top + 1] = registers[register];
							top += 3;
						}
						registers[register] = at;
						pc += 2;
						continue;
					}

					case Op.CheckMoved:
						if (registers[code[pc + 1]] == at)
							break;
						pc += 2;
						continue;

					case Op.Clear:
					{
						int last = code[pc + 2];
						bool full = false;
						for (int register = code[pc + 1]; register <= last && !full; register++)
						{
							if (registers[register] < 0)
								continue;
							if (top == 0)
							{
								registers[register] = -1;
								continue;
							}
							if (top + 12 > stack.Length)
							{
								if (!Grow())
								{
									full = true;
									break;
								}
								stack = m_Stack;
							}
							stack[top] = ~register;
							stack[top + 1] = registers[register];
							top += 3;
							registers[register] = -1;
						}
						if (full)
						{
							Steps = steps;
							return RegExpResult.OutOfMemory;
						}
						pc += 3;
						continue;
					}

					case Op.Zero:
					{
						int register = code[pc + 1];
						if (top != 0)
						{
							stack[top] = ~register;
							stack[top + 1] = registers[register];
							top += 3;
						}
						registers[register] = 0;
						pc += 2;
						continue;
					}

					case Op.Loop:
					{
						int register = code[pc + 1], count = registers[register], min = code[pc + 2];
						if (count > min && registers[register + 1] == at)
							break;
						if (count >= min)
						{
							if (count == code[pc + 3])
							{
								pc = code[pc + 5];
								continue;
							}
							bool lazy = code[pc + 4] != 0;
							stack[top] = lazy ? pc + 6 : code[pc + 5];
							stack[top + 1] = at;
							stack[top + 2] = -1;
							top += 3;
							if (lazy)
							{
								pc = code[pc + 5];
								continue;
							}
						}
						pc += 6;
						continue;
					}

					case Op.Enter:
					{
						int register = code[pc + 1];
						if (top != 0)
						{
							stack[top] = ~register;
							stack[top + 1] = registers[register];
							stack[top + 3] = ~(register + 1);
							stack[top + 4] = registers[register + 1];
							top += 6;
						}
						// Stays where it is at 2147483647, which stands for no end.
						if (registers[register] != int.MaxValue)
							registers[register]++;
						registers[register + 1] = at;
						pc += 2;
						continue;
					}

					case Op.GreedyOnly:
					{
						int end = Scan(data, code[pc + 1], input, at, code[pc + 2], code[pc + 3], unicode);
						steps -= ((end < 0 ? ~end : end) - at) >> 3;
						if (end < 0)
							break;
						at = end;
						pc += 4;
						continue;
					}

					case Op.Greedy:
					{
						int low = at, min = code[pc + 2], max = code[pc + 3], set = code[pc + 1];
						if (min > 0)
						{
							low = Scan(data, set, input, at, min, min, unicode);
							if (low < 0)
							{
								steps -= (~low - at) >> 3;
								break;
							}
							if (max != int.MaxValue)
								max -= min;
						}
						int end = Scan(data, set, input, low, 0, max, unicode);
						steps -= (end - at) >> 3;
						at = end;
						if (code[pc + 4] != Op.NoHint && !Fits(data, code[pc + 4], input, at, unicode))
						{
							if (at == low)
								break;
							stack[top] = pc;
							stack[top + 1] = at;
							stack[top + 2] = low;
							top += 3;
							break;
						}
						if (at > low)
						{
							stack[top] = pc;
							stack[top + 1] = at;
							stack[top + 2] = low;
							top += 3;
						}
						pc += 5;
						continue;
					}

					case Op.Lazy:
					{
						int min = code[pc + 2], left = code[pc + 3], hint = code[pc + 4];
						if (min > 0)
						{
							int low = Scan(data, code[pc + 1], input, at, min, min, unicode);
							if (low < 0)
								break;
							at = low;
							if (left != int.MaxValue)
								left -= min;
						}
						stack[top] = pc;
						stack[top + 1] = at;
						stack[top + 2] = left;
						top += 3;
						if (hint != Op.NoHint && !Fits(data, hint, input, at, unicode))
							break;
						pc += 5;
						continue;
					}

					case Op.BackReference:
					{
						int n = code[pc + 3], next = at;
						for (int i = 0; i < n; i++)
						{
							int group = code[pc + 4 + i] * 2;
							if (registers[group] < 0 || registers[group + 1] < 0)
								continue;
							next = Repeats(input, at, registers[group], registers[group + 1], code[pc + 1] != 0, code[pc + 2] != 0, unicode);
							steps -= (registers[group + 1] - registers[group]) >> 3;
							break;
						}
						if (next < 0)
							break;
						at = next;
						pc += 4 + n;
						continue;
					}

					case Op.Look:
					case Op.LookNot:
					{
						int register = code[pc + 1];
						stack[top] = ~register;
						stack[top + 1] = registers[register];
						stack[top + 3] = ~(register + 1);
						stack[top + 4] = registers[register + 1];
						top += 6;
						registers[register] = top;
						registers[register + 1] = at;
						if (code[pc] == Op.Look)
						{
							pc += 2;
							continue;
						}
						stack[top] = code[pc + 2];
						stack[top + 1] = at;
						stack[top + 2] = -1;
						top += 3;
						pc += 3;
						continue;
					}

					case Op.LookEnd:
					{
						// Its other ways are gone; what the captures were before stays.
						int register = code[pc + 1], to = registers[register];
						steps -= (top - to) >> 3;
						for (int from = to; from < top; from += 3)
						{
							if (stack[from] >= 0)
								continue;
							stack[to] = stack[from];
							stack[to + 1] = stack[from + 1];
							to += 3;
						}
						top = to;
						at = registers[register + 1];
						pc += 2;
						continue;
					}

					case Op.LookNotEnd:
					{
						int height = registers[code[pc + 1]];
						while (top > height)
						{
							top -= 3;
							if (stack[top] < 0)
								registers[~stack[top]] = stack[top + 1];
						}
						break;
					}

					case Op.Start:
						if (at != 0)
							break;
						pc++;
						continue;

					case Op.End:
						if (at != input.Length)
							break;
						pc++;
						continue;

					case Op.LineStart:
						if (at != 0 && !IsNewline(input[at - 1]))
							break;
						pc++;
						continue;

					case Op.LineEnd:
						if (at != input.Length && !IsNewline(input[at]))
							break;
						pc++;
						continue;

					case Op.Boundary:
					case Op.Inside:
					case Op.FoldedBoundary:
					case Op.FoldedInside:
					{
						bool folded = code[pc] >= Op.FoldedBoundary;
						bool boundary = IsWord(input, at - 1, folded) != IsWord(input, at, folded);
						if (boundary != (code[pc] == Op.Boundary || code[pc] == Op.FoldedBoundary))
							break;
						pc++;
						continue;
					}
				}

				// This way failed: back to the last other one.
				if (--steps < 0 && !More(ref steps))
					goto NoSteps;
				while (true)
				{
					if (top == 0)
					{
						Steps = steps;
						return RegExpResult.NoMatch;
					}
					top -= 3;
					int to = stack[top];
					if (to < 0)
					{
						registers[~to] = stack[top + 1];
						continue;
					}
					at = stack[top + 1];
					int extra = stack[top + 2];
					if (extra < 0)
					{
						pc = to;
						break;
					}
					int hint = code[to + 4], before = at, size;
					if (code[to] == Op.Greedy)
					{
						do
						{
							size = 1;
							if (unicode)
								WholeBefore(input, at, out size);
							at -= size;
						}
						while (at > extra && hint != Op.NoHint && !Fits(data, hint, input, at, unicode));
						steps -= (before - at) >> 3;
						if (at > extra)
						{
							stack[top + 1] = at;
							top += 3;
						}
						else if (hint != Op.NoHint && !Fits(data, hint, input, at, unicode))
							continue;
					}
					else
					{
						int set = code[to + 1];
						bool fits = false;
						while (extra > 0 && at < input.Length)
						{
							int c = input[at];
							size = 1;
							if (unicode && (c & 0xFC00) == 0xD800)
								c = Whole(input, at, out size);
							if (set >= 0 && !Has(data, set, c))
								break;
							at += size;
							if (extra != int.MaxValue)
								extra--;
							if (hint == Op.NoHint || Fits(data, hint, input, at, unicode))
							{
								fits = true;
								break;
							}
						}
						steps -= (at - before) >> 3;
						if (!fits)
							continue;
						stack[top + 1] = at;
						stack[top + 2] = extra;
						top += 3;
					}
					pc = to + 5;
					break;
				}
			}
		NoSteps:
			Steps = 0;
			return RegExpResult.OutOfSteps;
		}
	}
}
#endif
