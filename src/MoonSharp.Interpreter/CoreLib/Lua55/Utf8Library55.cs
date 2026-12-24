using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// The utf8 library of Lua 5.5 (lutf8lib.c). A string here is UTF-16 text, so the library reads a char
	/// below 256 as one byte of UTF-8, which is what <c>utf8.char</c>, <c>string.char</c>, <c>string.pack</c> and
	/// binary input give, and a char from 256 on as one whole code point (two chars for a surrogate pair), which
	/// is what text from C# or a string literal holds (docs/lua-differences.md).
	/// </summary>
	internal static class Utf8Library55
	{
		const uint MaxCode = 0x7FFFFFFF;
		const string Invalid = "invalid UTF-8 code";

		static readonly uint[] s_Limits = { ~0u, 0x80, 0x800, 0x10000, 0x200000, 0x4000000 };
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
			utf8.Set("charpattern", DynValue.NewString("[\0-\x7F\xC2-\xFD][\x80-\xBF]*"));
			globals.Set("utf8", DynValue.NewTable(utf8));
		}

		// A byte that continues a sequence, or the second char of a surrogate pair.
		static bool IsContinuation(string s, int pos)
		{
			if (pos >= s.Length)
				return false;

			return (s[pos] & 0xFFC0) == 0x80 || (pos > 0 && char.IsLowSurrogate(s[pos]) && char.IsHighSurrogate(s[pos - 1]));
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

		// Decodes the code point at pos; returns the position after it, or -1 for an invalid sequence.
		static int Decode(string s, int pos, bool strict, out uint code)
		{
			uint c = s[pos];
			int count = 0;
			code = c;

			if (c >= 0x100)
			{
				// Text, not bytes: a char is a code point, and a surrogate pair is one.
				if (char.IsHighSurrogate(s[pos]) && pos + 1 < s.Length && char.IsLowSurrogate(s[pos + 1]))
				{
					code = (uint)char.ConvertToUtf32(s[pos], s[pos + 1]);
					count = 1;
				}
			}
			else if (c >= 0xFE)
			{
				return -1;
			}
			else if (c >= 0x80)
			{
				code = 0;

				for (; (c & 0x40) != 0; c <<= 1)
				{
					if (!IsContinuation(s, pos + ++count))
						return -1;

					code = (code << 6) | (s[pos + count] & 0x3Fu);
				}

				code |= (c & 0x7F) << (count * 5);

				if (code > MaxCode || code < s_Limits[count])
					return -1;
			}

			if (strict && (code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF)))
				return -1;

			return pos + count + 1;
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
				throw new ScriptRuntimeException("string slice too long");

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
			}

			executionContext.LibraryWork(codes.Count);
			return DynValue.NewTuple(codes.ToArray());
		}

		// The UTF-8 bytes of each code, up to six for a code beyond Unicode, each byte in a char.
		static DynValue @char(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder sb = new StringBuilder();
			char[] buffer = new char[8];

			for (int i = 0; i < args.Count; i++)
			{
				ulong code = (ulong)Library55.Integer(args, i, "char");

				if (code > MaxCode)
					throw ScriptRuntimeException.BadArgument(i, "char", "value out of range");

				uint x = (uint)code;

				if (x < 0x80)
				{
					sb.Append((char)x);
					continue;
				}

				int n = 1;
				uint firstByteMax = 0x3F;

				do
				{
					buffer[8 - n++] = (char)(0x80 | (x & 0x3F));
					x >>= 6;
					firstByteMax >>= 1;
				}
				while (x > firstByteMax);

				buffer[8 - n] = (char)(((~firstByteMax << 1) | x) & 0xFF);
				sb.Append(buffer, 8 - n, n);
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

			if (pos < s.Length && s[pos] >= 0x80 && s[pos] < 0x100)
			{
				if (IsContinuation(s, pos))
					throw new ScriptRuntimeException("initial position is a continuation byte");

				while (IsContinuation(s, last + 1))
					last++;
			}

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
