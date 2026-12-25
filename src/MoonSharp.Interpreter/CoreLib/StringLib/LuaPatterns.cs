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
using System.Runtime.CompilerServices;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	/// <summary>
	/// string.find, match, gmatch and gsub with Lua 5.2 semantics. A pattern item matches one UTF-16 code
	/// unit and compares it whole. Character classes (%a, %d, ...) cover code units below 256, as
	/// classified by .NET, with %p as C's ispunct (printable, not a space, not alphanumeric); other code
	/// units belong to no class. A script keeps the patterns it uses as <see cref="LuaPatternCode"/>, and a match
	/// state with its capture arrays and its output buffer, so a call allocates only its results.
	/// </summary>
	internal sealed class LuaPatterns
	{
		const int CapUnfinished = -1;
		const int CapPosition = -2;
		const char Esc = '%';
		// Calls of Match between two reports to the interrupt handler (ScriptExecutionContext.LibraryWork).
		const int StepBatch = 1024;
		// Characters that a loop over the subject goes over between two looks at the steps.
		const int Piece = 4096;
		// How many patterns a script keeps, a power of two, and the longest one it does.
		const int KeptPatterns = 32, LongestKept = 128;

		string m_Src;
		int m_SrcEnd;
		LuaPatternCode m_Code;
		LuaPatternCode.Item[] m_Items;
		int m_Level;
		int m_Steps = StepBatch;
		Processor m_Processor;
		readonly int[] m_CapInit = new int[LuaPatternCode.MaxCaptures];
		readonly int[] m_CapLen = new int[LuaPatternCode.MaxCaptures];
		readonly LuaValue[] m_Results = new LuaValue[LuaPatternCode.MaxCaptures + 2];
		readonly StringBuilder m_Buffer = new StringBuilder();

		/// <summary>
		/// The pattern taken apart, from the script's last ones when it is among them. A measurement of the memory lets go
		/// of those (Script.Measure), so they count from when they are made to the next one.
		/// </summary>
		internal static LuaPatternCode CodeOf(Processor processor, string pat, bool anchors)
		{
			Script script = processor.GetScript();
			int length = pat.Length;

			if (length == 0 || length > LongestKept)
				return LuaPatternCode.Make(script, pat, anchors);

			// Patterns of a program often begin and end alike.
			int slot = (length + pat[0] + pat[length >> 1] * 3 + pat[length >> 2] * 5 + pat[length - 1] * 7) & (KeptPatterns - 1);
			LuaPatternCode code = script.Patterns != null ? script.Patterns[slot] : null;

			if (code != null && (ReferenceEquals(code.Text, pat) || code.Text == pat) && (code.Anchors == anchors || pat[0] != '^'))
				return code;

			code = LuaPatternCode.Make(script, pat, anchors);

			if (script.Patterns == null)
				script.Patterns = new LuaPatternCode[KeptPatterns];

			return script.Patterns[slot] = code;
		}

		// The state is taken from the script while in use, so a callback of gsub that calls
		// the string library again gets a state of its own. A state lost to an error is not returned.
		internal static LuaPatterns Rent(Processor processor, string src, LuaPatternCode code)
		{
			Script script = processor.GetScript();
			LuaPatterns ms = script.FreePatternState ?? new LuaPatterns();
			script.FreePatternState = null;
			ms.m_Processor = processor;
			processor.LibraryWork(0); // the steps that Release left
			processor.StringWork(code.Text.Length);
			ms.m_Src = src;
			ms.m_SrcEnd = src.Length;
			ms.m_Code = code;
			ms.m_Items = code.Items;
			ms.m_Level = code.Captures; // of a match, which has gone through the whole pattern
			return ms;
		}

		// The interrupt handler does not run here: the result of the function is already in the context, and Lua code
		// could replace it.
		internal void Release()
		{
			m_Processor.AddLibraryWork(StepBatch - m_Steps);
			m_Steps = StepBatch;
			m_Src = null;
			m_Code = null;
			m_Items = null;
			m_Processor.GetScript().FreePatternState = this;
			m_Processor = null; // that of a coroutine, with its stacks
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

		internal static int IndexOfPlain(Processor processor, string s, string p, int start)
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

					processor.LibraryWork((int)(((long)count * p.Length) >> 10));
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

				processor.LibraryWork(p.Length >> 4);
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

			int e;
			LuaPatterns ms;
			int s1 = Search(executionContext.Processor, s, p, null, init, find, find && args.GetLuaValue(3).CastToBool(), out e, out ms);

			if (s1 < 0)
				return DynValue.Nil;

			if (ms == null)
				return executionContext.Results((long)s1 + 1, (long)e);

			DynValue result;

			if (find)
			{
				LuaValue[] values = ms.m_Results;
				values[0].Set(LibraryResults.Integer(executionContext, s1 + 1));
				values[1].Set(LibraryResults.Integer(executionContext, e));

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

		/// <summary>
		/// Where the first match from <paramref name="init"/> on (1 is the first character) begins and ends, or -1. The captures
		/// are in <paramref name="ms"/>, which the caller releases, unless that is null: the text was looked for as it is.
		/// <paramref name="code"/> is the pattern, or null when the caller does not have it.
		/// </summary>
		static int Search(Processor processor, string s, string p, LuaPatternCode code, int init, bool find, bool plain, out int e, out LuaPatterns ms)
		{
			ms = null;

			if (find)
			{
				processor.StringWork(p.Length); // for the look at every character

				if (!plain)
				{
					if (code == null && p.Length <= LongestKept)
						code = CodeOf(processor, p, true);

					plain = code != null ? code.IsPlain : LuaPatternCode.HasNoSpecials(processor.GetScript(), p);
				}

				if (plain)
				{
					// nearly every search is short: no call for those
					int at = ((long)s.Length * p.Length <= MaxPlainWork)
						? s.IndexOf(p, init - 1, StringComparison.Ordinal)
						: IndexOfPlain(processor, s, p, init - 1);
					e = at + p.Length;
					return at;
				}
			}

			ms = Rent(processor, s, code ?? CodeOf(processor, p, true));
			int s1 = init - 1;
			e = ms.FindFrom(ref s1);

			if (e >= 0)
				return s1;

			ms.Release();
			ms = null;
			return -1;
		}

		const int NoLast = -2;

		// The callback of the iterator has its state from its delegate, not from CallbackFunction.AdditionalData: a call through
		// pcall or another C# function runs with that function's execution context. A loop in register code needs no delegate, and
		// so it is made when somebody asks for it (CallbackOf).
		sealed class GMatchState
		{
			public string Src;
			public LuaPatternCode Code;
			public int Pos;
			// The end of the last match: Lua 5.4 and later give no empty match there. NoLast in Lua 5.2.
			public int Last;

			public DynValue Step(ScriptExecutionContext executionContext, CallbackArguments args)
			{
				int s, e;
				LuaPatterns ms = Next(executionContext.Processor, out s, out e);

				if (ms == null)
					return DynValue.Nil;

				DynValue result = ms.GetCaptures(executionContext, s, e);
				ms.Release();
				return result;
			}

			// The state with the next match, or null after the last one.
			LuaPatterns Next(Processor processor, out int s, out int e)
			{
				LuaPatterns ms = Rent(processor, Src, Code);

				for (s = Pos; s <= ms.m_SrcEnd; s++)
				{
					e = ms.FindFrom(ref s);

					if (e < 0)
						break;

					if (e != Last)
					{
						// An empty match moves on by one position.
						Pos = (e == s && Last == NoLast) ? e + 1 : e;

						if (Last != NoLast)
							Last = e;

						return ms;
					}
				}

				e = -1;
				ms.Release();
				return null;
			}

			/// <summary>
			/// A step of a generic for, whose <paramref name="wanted"/> variables are the registers from
			/// <paramref name="to"/> on: 1, 0 at the end, or -1 when the library has to raise an error.
			/// </summary>
			public int StepInto(Processor processor, LuaValue[] items, int to, int wanted)
			{
				if (Code.CanFail)
					return -1;

				int s, e;
				LuaPatterns ms = Next(processor, out s, out e);

				if (ms == null)
					return 0;

				ms.CapturesInto(items, to, wanted, s, e);
				ms.Release();
				return 1;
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

			var state = new GMatchState { Src = s, Code = CodeOf(executionContext.Processor, p, false), Pos = start, Last = last };
			var iterator = new CallbackFunction(state, "gmatch") { BuiltinId = Processor.BuiltinGMatch };
			return executionContext.Result(LuaValue.FromObject(DataType.ClrFunction, iterator));
		}

		/// <summary>
		/// The callback of a function that was made without one, from its <see cref="CallbackFunction.AdditionalData"/>.
		/// </summary>
		internal static Func<ScriptExecutionContext, CallbackArguments, DynValue> CallbackOf(object state)
		{
			GMatchState iterator = state as GMatchState;
			return iterator != null ? iterator.Step : (Func<ScriptExecutionContext, CallbackArguments, DynValue>)null;
		}

		// Also of an iterator that a host gave other data.
		static GMatchState StateOf(CallbackFunction callback)
		{
			return callback.AdditionalData as GMatchState ?? callback.ClrCallback.Target as GMatchState;
		}

		internal static int StepInto(CallbackFunction iterator, Processor processor, LuaValue[] items, int to, int wanted)
		{
			GMatchState state = iterator.AdditionalData as GMatchState;
			return state != null ? state.StepInto(processor, items, to, wanted) : -1;
		}

		/// <summary>
		/// find or match with two strings, for register code: the results go to the <paramref name="wanted"/> registers from
		/// <paramref name="to"/> on. False with nothing done when the library has to raise an error.
		/// </summary>
		internal static bool FindInto(Processor processor, LuaValue[] items, string s, string p, int init, bool find, bool plain, int to, int wanted)
		{
			int ls = s.Length;

			if (init < 0)
				init = (-init > ls) ? 0 : ls + init + 1;
			if (init < 1)
				init = 1;

			LuaPatternCode code = null;

			if (!plain && (p.Length > LongestKept || (code = CodeOf(processor, p, true)).CanFail))
				return false;

			int e = 0, given = 0, s1 = -1;
			LuaPatterns ms = null;

			if (init <= ls + 1)
				s1 = Search(processor, s, p, code, init, find, plain, out e, out ms);

			if (s1 >= 0 && find)
			{
				if (wanted > 0)
					processor.SetWhole(ref items[to], s1 + 1);
				if (wanted > 1)
					processor.SetWhole(ref items[to + 1], e);

				given = 2;
			}

			if (ms != null)
			{
				// find gives no text for a pattern without captures
				if (!find || ms.m_Level > 0)
				{
					ms.CapturesInto(items, to + given, wanted - given, s1, e);
					given = wanted;
				}

				ms.Release();
			}

			for (; given < wanted; given++)
				items[to + given].SetNil();

			return true;
		}

		/// <summary>
		/// The strings that the iterator of gmatch holds: MemoryMeter cannot look into its delegate.
		/// </summary>
		internal static void MeasureIterator(CallbackFunction callback, MemoryMeter meter)
		{
			GMatchState state = StateOf(callback);

			if (state != null)
			{
				meter.Add(state.Src);
				meter.Add(state.Code, state.Code.Bytes);
			}
		}

		/// <summary>
		/// What the state of an iterator of gmatch adds to its function, or 0 for another function.
		/// </summary>
		internal static long IteratorBytes(CallbackFunction callback)
		{
			return callback != null && StateOf(callback) != null ? 24 : 0;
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

			LuaPatterns ms = Rent(executionContext.Processor, src, CodeOf(executionContext.Processor, p, true));
			StringBuilder b = ms.m_Buffer;
			bool anchor = ms.m_Code.Anchored;
			bool plain = replString != null && replString.IndexOf(Esc) < 0;
			int s = 0, n = 0;
			// The end of the last match, where Lua 5.4 and later take no empty one; NoLast in Lua 5.2.
			int last = executionContext != null && executionContext.Lua55 ? -1 : NoLast;
			// src[copied..s) has not been written to the buffer yet: text between matches is copied in
			// one piece, and a subject without matches is returned as it is.
			int copied = 0;

			while (n < maxN)
			{
				int e = ms.FindFrom(ref s);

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
							ms.CheckBuffer(before);

							if (plain)
								b.Append(replString);
							else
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
				CheckBuffer(b.Length);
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
				b.Append(value.Type == DataType.Number && m_Processor.Lua55 ? NumberFormatting.ToLua55String(value.Number) : value.CastToString());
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
			return new ScriptRuntimeException(m_Processor.Lua55 ? "invalid capture index %" + (i + 1) : "invalid capture index");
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
				return Whole(m_CapInit[i] + 1);

			return LuaValue.FromString(LongText.Substring(m_Src, m_CapInit[i], l));
		}

		LuaValue Whole(int n)
		{
			return m_Processor.Lua55 ? LuaValue.FromInteger(n) : LuaValue.FromNumber(n);
		}

		void CheckBuffer(int length)
		{
			if (length > 4096)
				m_Processor.GetScript().CheckBuffer(length);
		}

		// The captures of the match s..e, or its text, as the first of wanted values, and nil for the rest.
		void CapturesInto(LuaValue[] items, int to, int wanted, int s, int e)
		{
			int n = m_Level == 0 ? 1 : m_Level;

			for (int i = 0; i < wanted; i++)
			{
				if (i < n)
				{
					items[to + i].Set(Capture(i, s, e));
					m_Processor.ChargeText(ref items[to + i]);
				}
				else
					items[to + i].SetNil();
			}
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

		// Counts work for the interrupt handler, for 8 characters gone over in a loop as for one step.
		internal void Step(int n)
		{
			if ((m_Steps -= n) <= 0)
				ReportSteps();
		}

		void ReportSteps()
		{
			int steps = StepBatch - m_Steps;
			m_Steps = StepBatch;
			m_Processor.LibraryWork(steps);
			CheckBuffer(m_Buffer.Length);
		}

		// Where s is outside the subject there is no character.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		bool Fits(ref LuaPatternCode.Item item, int s)
		{
			if (s >= m_SrcEnd)
				return false;

			char c = m_Src[s];
			return item.Set == null ? c == item.First : c < 256 ? item.Set[c] : HasFar(ref item, c);
		}

		// A set with characters from 256 on is looked through for each of those; the table answers for the others.
		bool HasFar(ref LuaPatternCode.Item item, char c)
		{
			if (item.Far == LuaPatternCode.Far.Look)
				Step(Math.Min(item.End - item.Index, StepBatch) >> 3); // it reports the rest on the way

			return m_Code.HasFar(ref item, c, this);
		}

		// The first place from s on whose character the item takes, or (want false) does not take, or the end.
		int Skip(int s, ref LuaPatternCode.Item item, bool want, int costOf64)
		{
			string src = m_Src;
			bool[] set = item.Set;

			for (;;)
			{
				int from = s, stop = Math.Min(m_SrcEnd, s + Piece);

				if (set == null)
				{
					char first = item.First;

					// A search looks at a few characters here, and then makes one call: each src[s] is one on il2cpp.
					if (!want && stop - s > 24)
					{
						int near = s + 4;

						while (s < near && src[s] != first)
							s++;

						if (s == near)
						{
							int at = src.IndexOf(first, s, stop - s);
							s = at < 0 ? stop : at;
						}
					}
					else
					{
						while (s < stop && (src[s] == first) == want)
							s++;
					}
				}
				else
				{
					while (s < stop)
					{
						char c = src[s];

						if ((c < 256 ? set[c] : HasFar(ref item, c)) != want)
							break;

						s++;
					}
				}

				if (s - from >= 64 || !want)
					Step((int)((long)(s - from) * costOf64 >> 6));

				if (s < stop || s == m_SrcEnd)
					return s;
			}
		}

		// The end of the first match that begins at s or, without an anchor, after it, and s where it begins; -1 when there
		// is none, with s where the search ended.
		int FindFrom(ref int s)
		{
			ref LuaPatternCode.Item first = ref m_Items[0];
			bool anchored = m_Code.Anchored;

			for (;; s++)
			{
				if (!anchored && first.Need >= 0)
				{
					// No match begins at a character that the first item does not take.
					s = Skip(s, ref m_Items[first.Need], false, 64 * Math.Min(first.NeedCost, StepBatch));

					if (s == m_SrcEnd)
						return -1;
				}

				int e = Match(s, 0, LuaPatternCode.MaxCalls);

				if (e >= 0)
					return e;
				if (anchored || s >= m_SrcEnd)
					return -1;
			}
		}

		// The end of the match of the items from p on at s. No capture needs to be put back after a failure: what a match
		// tries again goes through all the parentheses that come later.
		int Match(int s, int p, int depth)
		{
			if (depth-- == 0)
				throw new ScriptRuntimeException("pattern too complex");

			for (;; p++)
			{
				ref LuaPatternCode.Item item = ref m_Items[p];

				// Every match attempt, every backtracking step and every item of the pattern comes through here:
				// count them, so a long gsub or a pattern that backtracks for minutes can be interrupted.
				if ((m_Steps -= item.Cost) <= 0)
					ReportSteps();

				if (item.Kind <= LuaPatternCode.Kind.Set)
				{
					bool fits = Fits(ref item, s);

					switch (item.Suffix)
					{
						case '\0':
							if (!fits)
								return -1;
							s++;
							continue;

						case '+':
							return fits ? MaxExpand(s, p, depth, 1) : -1;

						case '*':
							if (!fits)
								continue;
							return MaxExpand(s, p, depth, 0);

						case '-':
							if (!fits)
								continue;

							for (;;)
							{
								int end = Match(s, p + 1, depth);

								if (end >= 0)
									return end;
								if (!Fits(ref item, s))
									return -1;
								s++;
							}

						default:
							if (fits)
							{
								int end = Match(s + 1, p + 1, depth);

								if (end >= 0)
									return end;
							}
							continue;
					}
				}

				switch (item.Kind)
				{
					case LuaPatternCode.Kind.Done:
						return s;

					case LuaPatternCode.Kind.Text:
						string literal = m_Code.Text;

						for (int text = item.Index; ;)
						{
							int from = s, stop = Math.Min(item.End, text + Piece);

							while (text < stop && s < m_SrcEnd && m_Src[s] == literal[text])
							{
								s++;
								text++;
							}

							Step(s - from);

							if (text < stop)
								return -1;
							if (text == item.End)
								break;
						}

						continue;

					case LuaPatternCode.Kind.Open:
						m_CapInit[item.Index] = s;
						m_CapLen[item.Index] = CapUnfinished;
						break;

					case LuaPatternCode.Kind.OpenPosition:
						m_CapInit[item.Index] = s;
						m_CapLen[item.Index] = CapPosition;
						break;

					case LuaPatternCode.Kind.Close:
						m_CapLen[item.Index] = s - m_CapInit[item.Index];
						break;

					case LuaPatternCode.Kind.End:
						return s == m_SrcEnd ? s : -1;

					case LuaPatternCode.Kind.Balance:
						s = MatchBalance(s, item.First, item.Second);
						if (s < 0)
							return -1;
						continue;

					case LuaPatternCode.Kind.Frontier:
						if (HasOrEnd(ref item, s - 1) || !HasOrEnd(ref item, s))
							return -1;
						continue;

					case LuaPatternCode.Kind.Back:
						// A position capture has no text and never matches.
						int start = m_CapInit[item.Index], length = m_CapLen[item.Index];
						if (length > 0)
							Step(length >> 4);
						if (length < 0 || m_SrcEnd - s < length || string.CompareOrdinal(m_Src, start, m_Src, s, length) != 0)
							return -1;
						s += length;
						continue;

					default:
						throw new ScriptRuntimeException(m_Code.Error);
				}

				// A parenthesis is one of the calls that Lua counts.
				if (depth-- == 0)
					throw new ScriptRuntimeException("pattern too complex");
			}
		}

		// For %f: the character '\0' stands before and after the subject.
		bool HasOrEnd(ref LuaPatternCode.Item item, int s)
		{
			char c = s < 0 || s >= m_SrcEnd ? '\0' : m_Src[s];
			return c < 256 ? item.Set[c] : HasFar(ref item, c);
		}

		int MatchBalance(int s, char b, char e)
		{
			if (s >= m_SrcEnd || m_Src[s] != b)
				return -1;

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

		// item* and item+ at s, where the item takes the first character.
		int MaxExpand(int s, int p, int depth, int least)
		{
			ref LuaPatternCode.Item item = ref m_Items[p];
			int from = s + least;
			s = Skip(s + 1, ref item, true, item.End > 0 ? 8 * Math.Min(item.End - item.Index + 1, StepBatch) : 16);
			ref LuaPatternCode.Item next = ref m_Items[p + 1];

			if (next.Kind == LuaPatternCode.Kind.Done && depth > 0)
				return s;

			// Try with the most repetitions first, then one fewer each time.
			bool known = next.Need >= 0 && depth > next.NeedDepth;

			for (; s >= from; s--)
			{
				if (known && !Fits(ref m_Items[next.Need], s))
				{
					Step(next.NeedCost);
					continue;
				}

				int end = Match(s, p + 1, depth);

				if (end >= 0)
					return end;
			}

			return -1;
		}
	}
}
