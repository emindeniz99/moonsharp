// The matcher is a port of the pattern-matching part of lstrlib.c from Lua 5.2.4, working on string
// indices instead of char pointers.
//
// Lua License
// -----------
// Copyright (C) 1994-2015 Lua.org, PUC-Rio.
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	/// <summary>
	/// string.find, match, gmatch and gsub with Lua 5.2 semantics. A pattern item matches one UTF-16 code
	/// unit and compares it whole. Character classes (%a, %d, ...) cover code units below 256, as
	/// classified by .NET, with %p as C's ispunct (printable, not a space, not alphanumeric); other code
	/// units belong to no class. A match state with its capture arrays, its copy of the pattern and its
	/// output buffer is reused per thread, so a call allocates only its results.
	/// </summary>
	internal sealed class LuaPatterns
	{
		const int MaxCaptures = 32;
		// Maximum recursion depth of Match, as Lua's MAXCCALLS.
		const int MaxCalls = 200;
		const int CapUnfinished = -1;
		const int CapPosition = -2;
		const char Esc = '%';
		// Calls of Match between two reports to the interrupt handler (ScriptExecutionContext.LibraryWork).
		const int StepBatch = 1024;

		const byte Alpha = 1, Cntrl = 2, Digit = 4, Lower = 8, Punct = 16, Space = 32, Upper = 64, XDigit = 128;

		static readonly byte[] s_Classes = BuildClasses(256), s_AsciiClasses = BuildClasses(128);
		static readonly char[] s_Specials = "^$*+?.([%-".ToCharArray();

		[ThreadStatic]
		static LuaPatterns t_Free;

		string m_Src;
		int m_SrcEnd;
		// The pattern, in an array that the state keeps: the matcher reads each of its characters many times,
		// and il2cpp calls a method for a character of a string where a JIT reads memory. m_PatEnd of them
		// are the pattern; what follows is of an earlier one. m_PatText is the string that the array holds: a
		// loop calls with the same one each time, and gmatch for each match.
		char[] m_Pat = new char[32];
		string m_PatText;
		int m_PatEnd;
		int m_Level;
		int m_Depth;
		int m_Steps = StepBatch;
		byte[] m_Classes = s_Classes;
		ScriptExecutionContext m_Context;
		readonly int[] m_CapInit = new int[MaxCaptures];
		readonly int[] m_CapLen = new int[MaxCaptures];
		readonly LuaValue[] m_Results = new LuaValue[MaxCaptures + 2];
		readonly StringBuilder m_Buffer = new StringBuilder();

		static byte[] BuildClasses(int end)
		{
			var classes = new byte[256];

			for (int i = 0; i < end; i++)
			{
				char c = (char)i;
				int f = 0;
				if (char.IsLetter(c)) f |= Alpha;
				if (char.IsControl(c)) f |= Cntrl;
				if (c >= '0' && c <= '9') f |= Digit;
				if (char.IsLower(c)) f |= Lower;
				if (!char.IsControl(c) && !char.IsWhiteSpace(c) && !char.IsLetterOrDigit(c)) f |= Punct;
				if (c == ' ' || (c >= '\t' && c <= '\r')) f |= Space;
				if (char.IsUpper(c)) f |= Upper;
				if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) f |= XDigit;
				classes[i] = (byte)f;
			}

			return classes;
		}

		// The state is taken from the per-thread slot while in use, so a callback of gsub that calls
		// the string library again gets a state of its own. A state lost to an error is not returned.
		static LuaPatterns Rent(ScriptExecutionContext executionContext, string src, string pat)
		{
			LuaPatterns ms = t_Free ?? new LuaPatterns();
			t_Free = null;
			ms.m_Context = executionContext;
			// Lua 5.5 mode has the classes of C's "C" locale: no letter, space or control character above 127.
			ms.m_Classes = executionContext.Lua55 ? s_AsciiClasses : s_Classes;
			executionContext.LibraryWork(0); // the steps that Release left
			executionContext.StringWork(pat.Length);
			ms.m_Src = src;
			ms.m_SrcEnd = src.Length;

			if (!ReferenceEquals(pat, ms.m_PatText))
			{
				if (ms.m_Pat.Length < pat.Length)
					ms.m_Pat = new char[pat.Length];

				pat.CopyTo(0, ms.m_Pat, 0, pat.Length);
				ms.m_PatText = pat;
				ms.m_PatEnd = pat.Length;
			}

			return ms;
		}

		// The state goes to any Script of the thread, its steps stay with this one. The interrupt handler does not run
		// here: the result of the function is already in the context, and Lua code could replace it.
		void Release()
		{
			m_Context.AddLibraryWork(StepBatch - m_Steps);
			m_Steps = StepBatch;
			m_Context = null;
			m_Src = null;

			// A thread does not hold one long pattern for good, as text and as an array.
			if (m_Pat.Length > 1024)
			{
				m_Pat = new char[32];
				m_PatText = null;
			}

			t_Free = this;
		}

		// ---------------------------------------------------------------------------------------
		// Library functions
		// ---------------------------------------------------------------------------------------

		// string.IndexOf can compare much of the pattern at every place: up to n * m steps for a pattern of m
		// characters that nearly matches everywhere, as in Lua, in one call that no time limit can end (0.3 s
		// for 32,000 characters on Mono). A search that could take more than MaxPlainWork steps runs in
		// pieces, and the interrupt handler gets a turn after each.
		const int MaxPlainWork = 1 << 24;
		const int MaxPlainPattern = 1 << 12;

		internal static int IndexOfPlain(ScriptExecutionContext executionContext, string s, string p, int start)
		{
			long places = (long)s.Length - p.Length - start + 1;

			if (places * p.Length <= MaxPlainWork)
				return s.IndexOf(p, start, StringComparison.Ordinal);

			if (p.Length <= MaxPlainPattern)
			{
				// Pieces of at least as many places as the pattern is long: .NET goes over the pattern once
				// for every call.
				int piece = MaxPlainWork / p.Length;

				for (; places > 0; start += piece, places -= piece)
				{
					int count = (int)Math.Min(piece, places);
					int at = s.IndexOf(p, start, count + p.Length - 1, StringComparison.Ordinal);

					if (at >= 0)
						return at;

					executionContext.LibraryWork((int)(((long)count * p.Length) >> 10));
				}

				return -1;
			}

			// A longer pattern is tried here, place by place, where its first character and its last one that
			// differs from the first both fit, as .NET's own search chooses them. A place that fails after
			// that counts as work.
			int last = s.Length - p.Length;
			int other = p.Length - 1;

			while (other > 0 && p[other] == p[0])
				other--;

			for (int i = start; i <= last; i++)
			{
				i = s.IndexOf(p[0], i, last - i + 1);

				if (i < 0)
					break;

				if (s[i + other] != p[other])
					continue;

				if (string.CompareOrdinal(s, i, p, 0, p.Length) == 0)
					return i;

				executionContext.LibraryWork(p.Length >> 4);
			}

			return -1;
		}

		internal static DynValue Find(ScriptExecutionContext executionContext, CallbackArguments args, bool find)
		{
			string name = find ? "find" : "match";
			string s = CheckString(executionContext, args, 0, name);
			string p = CheckString(executionContext, args, 1, name);
			int ls = s.Length;

			int init = OptInt(executionContext, args, 2, name, 1);
			if (init < 0)
				init = (-init > ls) ? 0 : ls + init + 1;
			if (init < 1)
				init = 1;
			else if (init > ls + 1)
				return DynValue.Nil;

			if (find)
				executionContext.StringWork(p.Length); // for the look at every character below

			if (find && (args.GetLuaValue(3).CastToBool() || p.IndexOfAny(s_Specials) < 0))
			{
				// nearly every search is short: no call for those
				int at = ((long)s.Length * p.Length <= MaxPlainWork)
					? s.IndexOf(p, init - 1, StringComparison.Ordinal)
					: IndexOfPlain(executionContext, s, p, init - 1);
				if (at < 0)
					return DynValue.Nil;
				return executionContext.Results((long)at + 1, (long)at + p.Length);
			}

			LuaPatterns ms = Rent(executionContext, s, p);
			bool anchor = p.Length > 0 && p[0] == '^';
			int pstart = anchor ? 1 : 0;
			int s1 = init - 1;

			do
			{
				ms.m_Level = 0;
				ms.m_Depth = MaxCalls;
				int e = ms.Match(s1, pstart);

				if (e >= 0)
				{
					DynValue result;

					if (find)
					{
						LuaValue[] values = ms.m_Results;

						if (executionContext != null && executionContext.Lua55)
						{
							values[0].SetInteger(s1 + 1);
							values[1].SetInteger(e);
						}
						else
						{
							values[0].SetNumber(s1 + 1);
							values[1].SetNumber(e);
						}

						for (int i = 0; i < ms.m_Level; i++)
							values[i + 2] = ms.Capture(i, -1, -1);
						result = executionContext.Results(values, ms.m_Level + 2);
					}
					else
					{
						result = ms.GetCaptures(executionContext, s1, e);
					}

					ms.Release();
					return result;
				}
			}
			while (s1++ < ms.m_SrcEnd && !anchor);

			ms.Release();
			return DynValue.Nil;
		}

		const int NoLast = -2;

		// The iterator's state lives in its delegate, not in CallbackFunction.AdditionalData: a call through
		// pcall or another C# function runs with that function's execution context.
		sealed class GMatchState
		{
			public string Src;
			public string Pat;
			public int Pos;
			// The end of the last match: Lua 5.4 and later give no empty match there. NoLast in Lua 5.2.
			public int Last;

			public DynValue Step(ScriptExecutionContext executionContext, CallbackArguments args)
			{
				LuaPatterns ms = Rent(executionContext, Src, Pat);

				for (int src = Pos; src <= ms.m_SrcEnd; src++)
				{
					ms.m_Level = 0;
					ms.m_Depth = MaxCalls;
					int e = ms.Match(src, 0);

					if (e >= 0 && e != Last)
					{
						// An empty match moves on by one position.
						Pos = (e == src && Last == NoLast) ? e + 1 : e;

						if (Last != NoLast)
							Last = e;

						DynValue result = ms.GetCaptures(executionContext, src, e);
						ms.Release();
						return result;
					}
				}

				ms.Release();
				return DynValue.Nil;
			}
		}

		internal static DynValue GMatch(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = CheckString(executionContext, args, 0, "gmatch");
			string p = CheckString(executionContext, args, 1, "gmatch");
			int start = 0, last = NoLast;

			// Lua 5.4 added the position to start at.
			if (executionContext != null && executionContext.Lua55)
			{
				int init = OptInt(executionContext, args, 2, "gmatch", 1);
				last = -1;
				start = init > 0 ? Math.Min(init - 1, s.Length + 1) : init == 0 || init < -s.Length ? 0 : s.Length + init;
			}

			var state = new GMatchState { Src = s, Pat = p, Pos = start, Last = last };
			return CallbackFunction.NewInternal(state.Step, "gmatch");
		}

		/// <summary>
		/// The strings that the iterator of gmatch holds: MemoryMeter cannot look into its delegate.
		/// </summary>
		internal static void MeasureIterator(CallbackFunction callback, MemoryMeter meter)
		{
			GMatchState state = callback.ClrCallback.Target as GMatchState;

			if (state != null)
			{
				meter.Add(state.Src);
				meter.Add(state.Pat);
			}
		}

		/// <summary>
		/// What the state of an iterator of gmatch adds to its function, or 0 for another function.
		/// </summary>
		internal static long IteratorBytes(CallbackFunction callback)
		{
			return callback != null && callback.ClrCallback.Target is GMatchState ? 24 : 0;
		}

		internal static DynValue GSub(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string src = CheckString(executionContext, args, 0, "gsub");
			string p = CheckString(executionContext, args, 1, "gsub");
			DataType replType = args.TypeAt(2);
			int maxN = OptInt(executionContext, args, 3, "gsub", src.Length + 1);

			// OptInt gives the most negative int for infinity and anything else past 2^63.
			if (maxN == int.MinValue && args[3].CastToNumber() > 0)
				maxN = int.MaxValue;

			// Everything is read from args before the first callback runs: the arguments may be a view
			// of the VM's stack, which a callback reuses.
			string replString = null;
			DynValue repl = null;

			switch (replType)
			{
				case DataType.Number:
				case DataType.String:
					replString = CheckString(executionContext, args, 2, "gsub");
					break;
				case DataType.Table:
				case DataType.Function:
				case DataType.ClrFunction:
					repl = args[2];
					break;
				default:
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(2), "gsub", "string/function/table expected"
						+ (executionContext.Lua55 ? ", got " + (args.Count > 2 ? args[2].Type.ToErrorTypeString() : "no value") : ""));
			}

			LuaPatterns ms = Rent(executionContext, src, p);
			StringBuilder b = ms.m_Buffer;
			bool anchor = p.Length > 0 && p[0] == '^';
			int pstart = anchor ? 1 : 0;
			int s = 0, n = 0;
			// The end of the last match, where Lua 5.4 and later take no empty one; NoLast in Lua 5.2.
			int last = executionContext != null && executionContext.Lua55 ? -1 : NoLast;
			// src[copied..s) has not been written to the buffer yet: text between matches is copied in
			// one piece, and a subject without matches is returned as it is.
			int copied = 0;

			while (n < maxN)
			{
				ms.m_Level = 0;
				ms.m_Depth = MaxCalls;
				int e = ms.Match(s, pstart);

				if (e >= 0 && e != last)
				{
					n++;
					b.Append(src, copied, s - copied);
					copied = e;
					int before = b.Length;

					if (replString != null)
					{
						try
						{
							ms.AddString(b, replString, s, e);
						}
						catch (OutOfMemoryException)
						{
							throw ScriptRuntimeException.NotEnoughMemory();
						}
					}
					else
						ms.AddValue(executionContext, b, repl, s, e);

					ms.Step(1 + ((b.Length - before) >> 4)); // an empty pattern has no step of its own
					LongText.CheckLength(b.Length);

					// Lua 5.4 and later go on from the end of the match, also of an empty one.
					if (last != NoLast)
					{
						s = last = e;

						if (anchor)
							break;

						continue;
					}
				}
				else if (e >= 0)
				{
					e = -1; // Lua 5.4 and later: no match ends where the last one did
				}

				if (e > s)
					s = e;
				else if (s < ms.m_SrcEnd)
					s++;
				else
					break;

				if (anchor)
					break;
			}

			string result;

			if (n == 0)
			{
				result = src;
			}
			else
			{
				b.Append(src, copied, ms.m_SrcEnd - copied);
				result = LongText.ToString(b);
			}

			b.Length = 0;
			if (b.Capacity > 4096)
				b.Capacity = 256;

			ms.Release();
			return executionContext.Results(LuaValue.FromString(result), LibraryResults.Integer(executionContext, n));
		}

		// Strings and numbers are read without creating a DynValue; anything else converts or fails as before.
		internal static string CheckString(ScriptExecutionContext executionContext, CallbackArguments args, int arg, string name)
		{
			LuaValue v = args.GetLuaValue(arg);

			// "2.0", which is "2" in Lua 5.2
			if (v.Type == DataType.Number && executionContext != null && executionContext.Lua55)
				return NumberFormatting.ToLua55String(v.Number);

			return v.Type == DataType.String ? (string)v.Object : args.AsType(arg, name, DataType.String).String;
		}

		internal static int OptInt(ScriptExecutionContext executionContext, CallbackArguments args, int arg, string name, int defaultValue)
		{
			LuaValue v = args.GetLuaValue(arg);

			if (v.Type == DataType.Number)
			{
				// A whole number is its index in every version; anything else is rare and the version decides.
				int index = StringRange.ToIndex(v.Number);
				return index == v.Number ? index : StringRange.ToIndex(executionContext, args, arg, name, ref v);
			}

			if (v.Type == LuaValue.IntegerType)
				return StringRange.ToIndex(executionContext, args, arg, name, ref v);
			if (v.Type == DataType.Nil)
				return defaultValue;

			if (executionContext != null && executionContext.Lua55)
			{
				v = LuaValue.FromInteger(Lua55.Library55.Integer(args, arg, name));
				return StringRange.ToIndex(executionContext, args, arg, name, ref v);
			}

			DynValue d = args.AsType(arg, name, DataType.Number, true);
			return d.IsNil() ? defaultValue : StringRange.ToIndex(d.Number);
		}

		void AddString(StringBuilder b, string news, int s, int e)
		{
			int l = news.Length;
			int i = 0;

			while (i < l)
			{
				m_Context.CheckBuffer(b.Length);
				int esc = news.IndexOf(Esc, i);

				if (esc < 0)
				{
					b.Append(news, i, l - i);
					return;
				}

				b.Append(news, i, esc - i);
				i = esc + 1;
				char c = i < l ? news[i] : '\0';

				if (c < '0' || c > '9')
				{
					if (c != Esc)
						throw new ScriptRuntimeException("invalid use of '%' in replacement string");
					b.Append(c);
				}
				else if (c == '0')
				{
					b.Append(m_Src, s, e - s);
					LongText.CheckLength(b.Length);
					Step(1 + ((e - s) >> 4));
				}
				else
				{
					int k = c - '1';

					if (k < m_Level && m_CapLen[k] >= 0)
						b.Append(m_Src, m_CapInit[k], m_CapLen[k]);
					else if (k == 0 && m_Level == 0)
						b.Append(m_Src, s, e - s);
					else
						b.Append(GetCapture(k, s, e).ToPrintStringPlain());

					// Many captures of a long text: before the next one, not after the whole replacement.
					LongText.CheckLength(b.Length);
					Step(1 + (k < m_Level && m_CapLen[k] >= 0 ? m_CapLen[k] >> 4 : 0));
				}

				i++;
			}
		}

		void AddValue(ScriptExecutionContext executionContext, StringBuilder b, DynValue repl, int s, int e)
		{
			LuaValue value;
			int n = (m_Level == 0) ? 1 : m_Level;

			if (repl.Type == DataType.Table)
			{
				LuaValue key = Capture(0, s, e);
				value = repl.Table.RawGetValue(ref key);

				if (value.Type == DataType.Nil && repl.Table.MetaTable != null)
					value = Index(executionContext, repl, key.ToDynValue()).ToLuaValue();
			}
			else if (repl.Type == DataType.Function && n <= 4)
			{
				value = executionContext.CallFunction(repl.Function, n, Capture(0, s, e),
					n > 1 ? Capture(1, s, e) : LuaValue.Nil,
					n > 2 ? Capture(2, s, e) : LuaValue.Nil,
					n > 3 ? Capture(3, s, e) : LuaValue.Nil).ToScalar();
			}
			else
			{
				var captures = new DynValue[n];
				for (int i = 0; i < n; i++)
					captures[i] = GetCapture(i, s, e);

				value = executionContext.Call(repl, captures).ToLuaValue().ToScalar();
			}

			if (!value.CastToBool())
				b.Append(m_Src, s, e - s);
			else if (value.Type == DataType.String)
				LongText.Append(b, value.String);
			else if (Processor.IsNumber(value.Type))
				b.Append(value.Type == DataType.Number && m_Context.Lua55 ? NumberFormatting.ToLua55String(value.Number) : value.CastToString());
			else
				throw new ScriptRuntimeException("invalid replacement value (a {0})", value.Type.ToErrorTypeString());
		}

		// obj[key] with the __index metamethod, as Lua 5.2's lua_gettable.
		internal static DynValue Index(ScriptExecutionContext executionContext, DynValue obj, DynValue key)
		{
			for (int loop = 0; loop < 100; loop++)
			{
				if (obj.Type == DataType.UserData)
					return obj.UserData.Descriptor.Index(executionContext.GetScript(), obj.UserData.Object, key, true) ?? DynValue.Nil;

				DynValue value = obj.Type == DataType.Table ? obj.Table.Get(key) : DynValue.Nil;

				if (value.IsNotNil())
					return value;

				DynValue h = executionContext.GetMetamethod(obj, "__index");

				if (h == null || h.IsNil())
				{
					if (obj.Type != DataType.Table)
						throw ScriptRuntimeException.IndexType(obj).WithoutLuaPosition();

					return DynValue.Nil;
				}

				if (h.Type == DataType.Function || h.Type == DataType.ClrFunction)
					return executionContext.Call(h, obj, key).ToScalar();

				obj = h;
			}

			throw ScriptRuntimeException.LoopInIndex().WithoutLuaPosition();
		}

		// Lua 5.4 and later name the capture.
		ScriptRuntimeException InvalidCapture(int i)
		{
			return new ScriptRuntimeException(m_Context != null && m_Context.Lua55 ? "invalid capture index %" + (i + 1) : "invalid capture index");
		}

		// Capture i of the current match, or the whole match s..e when the pattern has no captures.
		LuaValue Capture(int i, int s, int e)
		{
			if (i >= m_Level)
			{
				if (i == 0)
					return LuaValue.FromString(LongText.Substring(m_Src, s, e - s));
				throw InvalidCapture(i);
			}

			int l = m_CapLen[i];

			if (l == CapUnfinished)
				throw new ScriptRuntimeException("unfinished capture");
			if (l == CapPosition)
				return LibraryResults.Integer(m_Context, m_CapInit[i] + 1);

			return LuaValue.FromString(LongText.Substring(m_Src, m_CapInit[i], l));
		}

		DynValue GetCapture(int i, int s, int e)
		{
			return LibraryResults.NewValue(Capture(i, s, e));
		}

		DynValue GetCaptures(ScriptExecutionContext executionContext, int s, int e)
		{
			if (m_Level <= 1)
				return executionContext.Result(Capture(0, s, e));

			// Read before any goes to the value stack: a capture can raise an error.
			for (int i = 0; i < m_Level; i++)
				m_Results[i] = Capture(i, s, e);
			return executionContext.Results(m_Results, m_Level);
		}

		// ---------------------------------------------------------------------------------------
		// Matcher. Positions are indices; -1 is no match.
		// ---------------------------------------------------------------------------------------

		int Match(int s, int p)
		{
			if (m_Depth-- == 0)
				throw new ScriptRuntimeException("pattern too complex");

			while (p != m_PatEnd)
			{
				// Every match attempt, every backtracking step and every item of the pattern comes through here:
				// count them, so a long gsub or a pattern that backtracks for minutes can be interrupted.
				Step(1);

				switch (m_Pat[p])
				{
					case '(':
						if (p + 1 < m_PatEnd && m_Pat[p + 1] == ')')
							s = StartCapture(s, p + 2, CapPosition);
						else
							s = StartCapture(s, p + 1, CapUnfinished);
						goto done;

					case ')':
						s = EndCapture(s, p + 1);
						goto done;

					case '$':
						if (p + 1 == m_PatEnd)
						{
							if (s != m_SrcEnd)
								s = -1;
							goto done;
						}
						break;

					case Esc:
						if (p + 1 == m_PatEnd)
							break;

						char next = m_Pat[p + 1];

						if (next == 'b')
						{
							s = MatchBalance(s, p + 2);
							if (s < 0)
								goto done;
							p += 4;
							continue;
						}

						if (next == 'f')
						{
							p += 2;
							if (p == m_PatEnd || m_Pat[p] != '[')
								throw new ScriptRuntimeException("missing '[' after '%f' in pattern");

							int ep = ClassEnd(p);
							char previous = (s == 0) ? '\0' : m_Src[s - 1];
							char current = (s < m_SrcEnd) ? m_Src[s] : '\0';

							if (!MatchBracketClass(previous, p, ep - 1) && MatchBracketClass(current, p, ep - 1))
							{
								p = ep;
								continue;
							}

							s = -1;
							goto done;
						}

						if (next >= '0' && next <= '9')
						{
							s = MatchCapture(s, next);
							if (s < 0)
								goto done;
							p += 2;
							continue;
						}

						break;
				}

				// A single-character class with an optional suffix.
				int end = ClassEnd(p);
				char suffix = (end < m_PatEnd) ? m_Pat[end] : '\0';

				if (!SingleMatch(s, p, end))
				{
					if (suffix == '*' || suffix == '?' || suffix == '-')
					{
						p = end + 1;
						continue;
					}

					s = -1;
					goto done;
				}

				switch (suffix)
				{
					case '?':
						int res = Match(s + 1, end + 1);
						if (res >= 0)
						{
							s = res;
							goto done;
						}
						p = end + 1;
						continue;

					case '+':
						s = MaxExpand(s + 1, p, end);
						goto done;

					case '*':
						s = MaxExpand(s, p, end);
						goto done;

					case '-':
						s = MinExpand(s, p, end);
						goto done;

					default:
						s++;
						p = end;
						continue;
				}
			}

			done:
			m_Depth++;
			return s;
		}

		// Counts work for the interrupt handler, for 8 characters gone over in a loop as for one step.
		void Step(int n)
		{
			if ((m_Steps -= n) <= 0)
				ReportSteps();
		}

		void ReportSteps()
		{
			int steps = StepBatch - m_Steps;
			m_Steps = StepBatch;
			m_Context.LibraryWork(steps);
			m_Context.CheckBuffer(m_Buffer.Length);
		}

		int ClassEnd(int p)
		{
			int start = p;
			char c = m_Pat[p++];

			if (c == Esc)
			{
				if (p == m_PatEnd)
					throw new ScriptRuntimeException("malformed pattern (ends with '%')");
				return p + 1;
			}

			if (c == '[')
			{
				if (p < m_PatEnd && m_Pat[p] == '^')
					p++;

				// Look for a ']'. The first character is always a member, so "[]]" holds a ']'.
				do
				{
					if (p == m_PatEnd)
						throw new ScriptRuntimeException("malformed pattern (missing ']')");
					if (m_Pat[p++] == Esc && p < m_PatEnd)
						p++;
				}
				while (p == m_PatEnd || m_Pat[p] != ']');

				Step((p - start) >> 3);
				return p + 1;
			}

			return p;
		}

		bool MatchClass(char c, char cl)
		{
			int mask;

			switch (cl)
			{
				case 'a': case 'A': mask = Alpha; break;
				case 'c': case 'C': mask = Cntrl; break;
				case 'd': case 'D': mask = Digit; break;
				case 'g': case 'G': mask = Alpha | Digit | Punct; break;
				case 'l': case 'L': mask = Lower; break;
				case 'p': case 'P': mask = Punct; break;
				case 's': case 'S': mask = Space; break;
				case 'u': case 'U': mask = Upper; break;
				case 'w': case 'W': mask = Alpha | Digit; break;
				case 'x': case 'X': mask = XDigit; break;
				case 'z': case 'Z': return (c == '\0') == (cl == 'z');
				default: return cl == c;
			}

			bool res = c < 256 && (m_Classes[c] & mask) != 0;
			return (cl >= 'a') ? res : !res;
		}

		// p is the '[' of the set and ec its ']'.
		bool MatchBracketClass(char c, int p, int ec)
		{
			bool sig = true;

			if (m_Pat[p + 1] == '^')
			{
				sig = false;
				p++;
			}

			while (++p < ec)
			{
				char pc = m_Pat[p];

				if (pc == Esc)
				{
					p++;
					if (MatchClass(c, m_Pat[p]))
						return sig;
				}
				else if (m_Pat[p + 1] == '-' && p + 2 < ec)
				{
					p += 2;
					if (pc <= c && c <= m_Pat[p])
						return sig;
				}
				else if (pc == c)
				{
					return sig;
				}
			}

			return !sig;
		}

		bool SingleMatch(int s, int p, int ep)
		{
			if (s >= m_SrcEnd)
				return false;

			char c = m_Src[s];

			switch (m_Pat[p])
			{
				case '.': return true;
				case Esc: return MatchClass(c, m_Pat[p + 1]);
				case '[': return MatchBracketClass(c, p, ep - 1);
				default: return m_Pat[p] == c;
			}
		}

		int MatchBalance(int s, int p)
		{
			if (p >= m_PatEnd - 1)
				throw new ScriptRuntimeException("malformed pattern (missing arguments to '%b')");

			if (s >= m_SrcEnd || m_Src[s] != m_Pat[p])
				return -1;

			char b = m_Pat[p];
			char e = m_Pat[p + 1];
			int cont = 1;

			while (++s < m_SrcEnd)
			{
				char c = m_Src[s];

				if ((s & 1023) == 0)
					Step(128);

				if (c == e)
				{
					if (--cont == 0)
						return s + 1;
				}
				else if (c == b)
				{
					cont++;
				}
			}

			return -1;
		}

		int MaxExpand(int s, int p, int ep)
		{
			int i = 0;
			while (SingleMatch(s + i, p, ep))
			{
				i++;

				// A long set is looked through for every character.
				if (ep - p > StepBatch)
					Step((ep - p) >> 3);
				else if ((i & 63) == 0)
					Step(8 * (ep - p));
			}

			// Try with the most repetitions first, then one fewer each time.
			while (i >= 0)
			{
				int res = Match(s + i, ep + 1);
				if (res >= 0)
					return res;
				i--;
			}

			return -1;
		}

		int MinExpand(int s, int p, int ep)
		{
			for (;;)
			{
				int res = Match(s, ep + 1);

				if (res >= 0)
					return res;
				if (!SingleMatch(s, p, ep))
					return -1;

				s++;
				Step((ep - p) >> 3);
			}
		}

		int StartCapture(int s, int p, int what)
		{
			if (m_Level >= MaxCaptures)
				throw new ScriptRuntimeException("too many captures");

			m_CapInit[m_Level] = s;
			m_CapLen[m_Level] = what;
			m_Level++;

			int res = Match(s, p);
			if (res < 0)
				m_Level--;
			return res;
		}

		int EndCapture(int s, int p)
		{
			int l = CaptureToClose();
			m_CapLen[l] = s - m_CapInit[l];

			int res = Match(s, p);
			if (res < 0)
				m_CapLen[l] = CapUnfinished;
			return res;
		}

		int CaptureToClose()
		{
			for (int level = m_Level - 1; level >= 0; level--)
				if (m_CapLen[level] == CapUnfinished)
					return level;

			throw new ScriptRuntimeException("invalid pattern capture");
		}

		int MatchCapture(int s, char digit)
		{
			int l = digit - '1';

			if (l < 0 || l >= m_Level || m_CapLen[l] == CapUnfinished)
				throw new ScriptRuntimeException("invalid capture index %" + (l + 1));

			int len = m_CapLen[l];

			if (len > 0)
				Step(len >> 4);

			// A position capture has no text and never matches.
			if (len >= 0 && m_SrcEnd - s >= len && string.CompareOrdinal(m_Src, m_CapInit[l], m_Src, s, len) == 0)
				return s + len;

			return -1;
		}
	}
}
