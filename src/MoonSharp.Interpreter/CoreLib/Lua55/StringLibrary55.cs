using System;
using System.Text;
using MoonSharp.Interpreter.CoreLib.StringLib;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// The functions of the string library that take positions and counts, as Lua 5.5 has them: the arguments
	/// are integers, or floats and strings with the value of one, and the results are integers. The pattern
	/// functions are shared with Lua 5.2 (<see cref="LuaPatterns"/>).
	/// </summary>
	internal static class StringLibrary55
	{
		public static void Install(Table strings)
		{
			Library55.Add(strings, "byte", @byte);
			Library55.Add(strings, "char", @char);
			Library55.Add(strings, "rep", rep);
			Library55.Add(strings, "sub", sub);
			Library55.Add(strings, "upper", upper);
			Library55.Add(strings, "lower", lower);
			PackLibrary55.Install(strings);
		}

		// upper and lower change the letters of ASCII and nothing else, as C's "C" locale does: a char above 127
		// can be a byte of UTF-8 text.
		static DynValue upper(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.Result(ChangeCase(executionContext, Library55.String(args, 0, "upper"), 'a'));
		}

		static DynValue lower(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.Result(ChangeCase(executionContext, Library55.String(args, 0, "lower"), 'A'));
		}

		static string ChangeCase(ScriptExecutionContext executionContext, string s, char from)
		{
			if (s.Length > 1 << 20)
				return ChangeCaseOfLong(executionContext, s, from);

			int i = 0;

			while (i < s.Length && (uint)(s[i] - from) > 25)
				i++;

			if (i == s.Length)
				return s;

			executionContext.StringWork(s.Length);
			int k = 0;

			while (k < s.Length && s[k] < 0x80)
				k++;

			try
			{
				// Of ASCII letters alone the invariant culture changes the same ones, without an array in between.
				if (k == s.Length)
					return from == 'a' ? s.ToUpperInvariant() : s.ToLowerInvariant();

				char[] chars = s.ToCharArray();

				for (; i < chars.Length; i++)
				{
					if ((uint)(chars[i] - from) <= 25)
						chars[i] = (char)(chars[i] ^ 0x20);
				}

				return new string(chars);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		// In blocks, so that the limits are asked on the way.
		static string ChangeCaseOfLong(ScriptExecutionContext executionContext, string s, char from)
		{
			executionContext.CheckBuffer(s.Length);

			try
			{
				char[] chars = s.ToCharArray();

				for (int i = 0; i < chars.Length; i++)
				{
					if ((i & 4095) == 0)
						executionContext.LibraryWork(4096 >> 4);

					if ((uint)(chars[i] - from) <= 25)
						chars[i] = (char)(chars[i] ^ 0x20);
				}

				return new string(chars);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		// The start of a range in a string of the given length (posrelatI in lstrlib.c).
		internal static long Start(long position, int length)
		{
			if (position > 0)
				return position;

			return position == 0 || position < -length ? 1 : length + position + 1;
		}

		// The end of a range (getendpos in lstrlib.c).
		static long End(CallbackArguments args, int index, string function, long defaultEnd, int length)
		{
			long position = Library55.IsGiven(args, index) ? Library55.Integer(args, index, function) : defaultEnd;

			if (position > length)
				return length;

			return position >= 0 ? position : position < -length ? 0 : length + position + 1;
		}

		static DynValue sub(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "sub");
			long i = Start(Library55.Integer(args, 1, "sub"), s.Length);
			long j = End(args, 2, "sub", -1, s.Length);

			if (i > j)
				return executionContext.Result("");

			executionContext.StringWork((int)(j - i + 1));
			return executionContext.Result(LongText.Substring(s, (int)i - 1, (int)(j - i + 1)));
		}

		// The error of text that has to be bytes and has a char above 255 at this index.
		internal static ScriptRuntimeException NoByte(int argument, string function, int index)
		{
			return ScriptRuntimeException.BadArgument(argument, function, "contains a character above 255 at position " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
		}

		// The UTF-16 unit, also above 255: string.char(s:byte(1, -1)) is s for every text. Lua 5.2 scripts get 63 there.
		static DynValue @byte(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string s = Library55.String(args, 0, "byte");
			// The end defaults to the position as given (str_byte in lstrlib.c), so a position before the
			// string gives nothing.
			long position = Library55.IsGiven(args, 1) ? Library55.Integer(args, 1, "byte") : 1;
			long i = Start(position, s.Length);
			long j = End(args, 2, "byte", position, s.Length);

			if (i > j)
				return DynValue.Void;

			if (i == j)
				return executionContext.Result(LuaValue.FromInteger(s[(int)i - 1]));

			// Lua fails when the results do not fit on its stack (LUAI_MAXSTACK slots), before it makes them.
			if (j - i >= TableModule.MaxUnpackResults)
				throw new ScriptRuntimeException("stack overflow (string slice too long)");

			int count = (int)(j - i + 1);

			// On the stack of the script that called, as Lua 5.2's string.byte gives them.
			if (executionContext.RunsLibraryFunction && count <= 250)
			{
				int first;
				LuaValue[] results = executionContext.ReserveResults(count, out first);

				for (int k = 0; k < count; k++)
					results[first + k].SetInteger(s[(int)i - 1 + k]);

				return ScriptExecutionContext.ResultInContext;
			}

			executionContext.CheckResults(count);
			DynValue[] codes = new DynValue[count];

			for (int k = 0; k < codes.Length; k++)
				codes[k] = DynValue.NewInteger(s[(int)i - 1 + k]);

			return DynValue.NewTuple(codes);
		}

		static DynValue @char(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 1)
			{
				long one = Library55.Integer(args, 0, "char");

				if (one >= 0 && one <= char.MaxValue)
					return executionContext.Result(LongText.OneCharacter((char)one));
			}

			StringBuilder text = LongText.Rent(executionContext.GetScript());

			for (int i = 0; i < args.Count; i++)
			{
				long code = Library55.Integer(args, i, "char");

				if (code < 0 || code > char.MaxValue)
					throw ScriptRuntimeException.BadArgument(args.NumberInMessage(i), "char", "value out of range");

				text.Append((char)code);
			}

			return executionContext.Result(LongText.Release(executionContext.GetScript(), text));
		}

		static DynValue rep(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaPatterns.CheckString(executionContext, args, 0, "rep"); // the first wrong argument is the one named
			Library55.Integer(args, 1, "rep");
			return StringModule.rep(executionContext, args);
		}
	}
}
