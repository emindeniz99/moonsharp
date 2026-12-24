using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// The utf8 library of Lua 5.5 (lutf8lib.c) on text. A string here is UTF-16, as a literal, a text from C# and
	/// <c>utf8.char</c> give it: a code point is one char or a surrogate pair, and the second char of a pair is what
	/// a continuation byte is in Lua. Positions count chars. UTF-8 bytes that a script holds, one in each char, are
	/// not decoded: the host gives text (docs/lua-differences.md).
	/// </summary>
	internal static class Utf8Library55
	{
		const string Invalid = "invalid UTF-8 code";

		static readonly DynValue s_StrictIterator = Iterator((c, a) => Next(c, a, true));
		static readonly DynValue s_LaxIterator = Iterator((c, a) => Next(c, a, false));

		public static void Install(Table globals)
		{
			Table utf8 = new Table(globals.OwnerScript);
			Library55.Add(utf8, "char", @char);
			Library55.Add(utf8, "codepoint", codepoint);
			Library55.Add(utf8, "codes", codes);
			Library55.Add(utf8, "len", len);
			Library55.Add(utf8, "offset", offset);
			// [^\uDC00-\uDFFF][\uDC00-\uDFFF]* made of chars: il2cpp keeps a string of the code as UTF-8, which has no half of a pair.
			utf8.Set("charpattern", DynValue.NewString(new string(new[] { '[', '^', '\uDC00', '-', '\uDFFF', ']', '[', '\uDC00', '-', '\uDFFF', ']', '*' })));
			globals.Set("utf8", DynValue.NewTable(utf8));
		}

		// The second char of a surrogate pair.
		static bool IsContinuation(string s, int pos)
		{
			return pos > 0 && pos < s.Length && char.IsLowSurrogate(s[pos]) && char.IsHighSurrogate(s[pos - 1]);
		}

		// A relative position: negative counts from the end (u_posrelat).
		static long Position(long pos, int length)
		{
			if (pos >= 0)
				return pos;

			return -pos > length ? 0 : length + pos + 1;
		}

		static long OptionalInteger(CallbackArguments args, int index, string function, long defaultValue)
		{
			return args.Count > index && args.TypeAt(index) != DataType.Nil ? Library55.Integer(args, index, function) : defaultValue;
		}

		// Decodes the code point at pos; returns the position after it, or -1 for a surrogate without its pair.
		static int Decode(string s, int pos, bool strict, out uint code)
		{
			code = s[pos];

			if (IsContinuation(s, pos + 1))
			{
				code = (uint)char.ConvertToUtf32(s[pos], s[pos + 1]);
				return pos + 2;
			}

			return strict && char.IsSurrogate(s[pos]) ? -1 : pos + 1;
		}

		static DynValue len(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "len");
			long posi = Position(OptionalInteger(args, 1, "len", 1), s.Length);
			long posj = Position(OptionalInteger(args, 2, "len", -1), s.Length);
			bool lax = args[3].CastToBool();
			long n = 0;

			if (posi < 1 || --posi > s.Length)
				throw ScriptRuntimeException.BadArgument(1, "len", "initial position out of bounds");

			if (--posj >= s.Length)
				throw ScriptRuntimeException.BadArgument(2, "len", "final position out of bounds");

			while (posi <= posj)
			{
				uint code;
				int next = Decode(s, (int)posi, !lax, out code);

				if (next < 0)
					return executionContext.Results(LuaValue.Nil, LuaValue.FromInteger(posi + 1));

				posi = next;
				n++;
			}

			executionContext.LibraryWork(s.Length >> 4);
			return executionContext.Result(n);
		}

		static DynValue codepoint(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "codepoint");
			long posi = Position(OptionalInteger(args, 1, "codepoint", 1), s.Length);
			long pose = Position(OptionalInteger(args, 2, "codepoint", posi), s.Length);
			bool lax = args[3].CastToBool();

			if (posi < 1)
				throw ScriptRuntimeException.BadArgument(1, "codepoint", "out of bounds");

			if (pose > s.Length)
				throw ScriptRuntimeException.BadArgument(2, "codepoint", "out of bounds");

			if (posi > pose)
				return DynValue.Void;

			if (pose - posi >= TableModule.MaxUnpackResults)
				throw new ScriptRuntimeException("stack overflow (string slice too long)");

			executionContext.LibraryWork((int)(pose - posi));
			List<DynValue> codes = null;

			for (int pos = (int)posi - 1; pos < pose;)
			{
				uint code;
				pos = Decode(s, pos, !lax, out code);

				if (pos < 0)
					throw new ScriptRuntimeException(Invalid);

				if (codes == null && pos >= pose)
				{
					executionContext.LibraryWork(1);
					return executionContext.Result(LuaValue.FromInteger(code));
				}

				codes = codes ?? new List<DynValue>();
				codes.Add(DynValue.NewInteger(code));
				executionContext.CheckResults(codes.Count);
			}

			return DynValue.NewTuple(codes.ToArray());
		}

		// The character of each code; a surrogate alone too, as Lua writes its three bytes.
		static DynValue @char(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder sb = new StringBuilder();

			for (int i = 0; i < args.Count; i++)
			{
				ulong code = (ulong)Library55.Integer(args, i, "char");

				if (code > 0x10FFFF)
					throw ScriptRuntimeException.BadArgument(i, "char", "value out of range");

				if (code < 0x10000)
					sb.Append((char)code);
				else
					sb.Append(char.ConvertFromUtf32((int)code));
			}

			executionContext.LibraryWork(args.Count);
			return executionContext.Result(sb.ToString());
		}

		static DynValue offset(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "offset");
			long n = Library55.Integer(args, 1, "offset");
			long posi = Position(OptionalInteger(args, 2, "offset", n >= 0 ? 1 : s.Length + 1), s.Length);

			if (posi < 1 || --posi > s.Length)
				throw ScriptRuntimeException.BadArgument(2, "offset", "position out of bounds");

			int pos = (int)posi;

			if (n == 0)
			{
				while (pos > 0 && IsContinuation(s, pos))
					pos--;
			}
			else
			{
				if (IsContinuation(s, pos))
					throw new ScriptRuntimeException("initial position is a continuation byte");

				if (n < 0)
				{
					while (n < 0 && pos > 0)
					{
						do
						{
							pos--;
						}
						while (pos > 0 && IsContinuation(s, pos));

						n++;
					}
				}
				else
				{
					n--;

					while (n > 0 && pos < s.Length)
					{
						do
						{
							pos++;
						}
						while (IsContinuation(s, pos));

						n--;
					}
				}
			}

			if (n != 0)
				return DynValue.Nil;

			int last = pos;

			if (IsContinuation(s, pos))
				throw new ScriptRuntimeException("initial position is a continuation byte");

			if (IsContinuation(s, pos + 1))
				last++;

			executionContext.LibraryWork(s.Length >> 4);
			return executionContext.Results(LuaValue.FromInteger(pos + 1), LuaValue.FromInteger(last + 1));
		}

		// As the functions of the library: no copy of the arguments, the results on the value stack.
		static DynValue Iterator(Func<ScriptExecutionContext, CallbackArguments, DynValue> next)
		{
			DynValue v = CallbackFunction.NewInternal(next, "codes");
			v.Callback.ReadsArgumentsInPlace = true;
			return v;
		}

		static DynValue Next(ScriptExecutionContext executionContext, CallbackArguments args, bool strict)
		{
			string s = Library55.String(args, 0, "codes");
			LuaValue control = args.GetLuaValue(1);
			long start;
			ulong n = Library55.TryInteger(ref control, out start) ? (ulong)start : 0;

			while (n < (ulong)s.Length && IsContinuation(s, (int)n))
				n++;

			if (n >= (ulong)s.Length)
				return DynValue.Void;

			uint code;
			int next = Decode(s, (int)n, strict, out code);

			if (next < 0 || IsContinuation(s, next))
				throw new ScriptRuntimeException(Invalid);

			return executionContext.Results(LuaValue.FromInteger((long)n + 1), LuaValue.FromInteger(code));
		}

		static DynValue codes(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "codes");

			if (IsContinuation(s, 0))
				throw ScriptRuntimeException.BadArgument(0, "codes", Invalid);

			return executionContext.Results((args.GetLuaValue(1).CastToBool() ? s_LaxIterator : s_StrictIterator).ToLuaValue(), LuaValue.FromString(s), LuaValue.FromInteger(0));
		}
	}
}
