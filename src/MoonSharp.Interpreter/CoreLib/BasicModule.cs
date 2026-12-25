// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing basic Lua functions (print, type, tostring, etc) as a MoonSharp module.
	/// </summary>
	[MoonSharpModule]
	public class BasicModule
	{
		//type (v)
		//----------------------------------------------------------------------------------------------------------------
		//Returns the type of its only argument, coded as a string. The possible results of this function are "nil"
		//(a string, not the value nil), "number", "string", "boolean", "table", "function", "thread", and "userdata".
		[MoonSharpModuleMethod]
		public static DynValue type(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count < 1) throw ScriptRuntimeException.BadArgumentValueExpected(0, "type");

			DynValue v = args[0];
			return executionContext.Result(v.Type.ToLuaTypeString());
		}



		//assert (v [, message])
		//----------------------------------------------------------------------------------------------------------------
		//Issues an error when the value of its argument v is false (i.e., nil or false);
		//otherwise, returns all its arguments. message is an error message; when absent, it defaults to "assertion failed!"
		[MoonSharpModuleMethod]
		public static DynValue assert(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue v = args[0];
			DynValue message = args[1];

			if (!v.CastToBool())
			{
				if (message.IsNil())
					return executionContext.Raise(new ScriptRuntimeException("assertion failed!")); // { DoNotDecorateMessage = true };
				else
					return executionContext.Raise(new ScriptRuntimeException(args.AsType(1, "assert", DataType.String, false).String)); // { DoNotDecorateMessage = true };
			}

			return DynValue.NewTupleNested(args.GetArray());
		}

		static readonly string[] s_GcOptions = { "stop", "restart", "collect", "count", "step", "setpause", "setstepmul",
			"setmajorinc", "isrunning", "generational", "incremental" };

		// collectgarbage  ([opt [, arg]])
		// ----------------------------------------------------------------------------------------------------------------
		// Lua 5.2's options, results and argument errors over the CLR collector, which a script can neither stop
		// nor tune (docs/MIGRATING.md):
		// - "collect" (the default) asks for an optimized, non-blocking collection of every generation, which the
		//   runtime may skip, and returns 0; in a script that has weak tables, one that blocks when an entry of
		//   them is in question (Script.CollectWeakTablesBlocking);
		// - "count" returns the managed heap of the whole process (GC.GetTotalMemory), not of this Script: the KB
		//   as a float and the bytes past the last whole KB, as Lua 5.2's two results;
		// - "step" does nothing and returns true (a cycle ended), so loops that wait for one end;
		// - "isrunning" returns true;
		// - "stop", "restart", "generational" and "incremental" do nothing and return 0;
		// - "setpause", "setstepmul" and "setmajorinc" do nothing and return 200, Lua's default for each.
		[MoonSharpModuleMethod]
		public static DynValue collectgarbage(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			string opt = args[0].IsNil() ? "collect" : args.AsType(0, "collectgarbage", DataType.String, false).String;

			if (Array.IndexOf(s_GcOptions, opt) < 0)
				throw ScriptRuntimeException.BadArgument(0, "collectgarbage", "invalid option '" + opt + "'");

			// luaL_optint: Lua 5.2 reads the second argument for every option.
			if (!args[1].IsNil())
				args.AsType(1, "collectgarbage", DataType.Number, false);

			switch (opt)
			{
				case "collect":
					Collect(executionContext);
					return executionContext.Whole(0);
				case "count":
					long bytes = GC.GetTotalMemory(false);
					return DynValue.NewTuple(DynValue.NewNumber(bytes / 1024.0), executionContext.Whole(bytes % 1024));
				case "step":
				case "isrunning":
					return DynValue.True;
				case "setpause":
				case "setstepmul":
				case "setmajorinc":
					return executionContext.Whole(200);
				default:
					return executionContext.Whole(0);
			}
		}

		internal static void Collect(ScriptExecutionContext executionContext)
		{
			executionContext.LibraryWork(10000); // work that grows with the heap: ask the interrupt handler each time

			Script script = executionContext.GetScript();

			if (!script.HasWeakTables || script.CollectWeakTables() < 0)
				GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
		}

		// error (message [, level])
		// ----------------------------------------------------------------------------------------------------------------
		// Terminates the last protected function called and returns message as the error message. Function error never returns.
		// Usually, error adds some information about the error position at the beginning of the message.
		// The level argument specifies how to get the error position.
		// With level 1 (the default), the error position is where the error function was called.
		// Level 2 points the error to where the function that called error was called; and so on.
		// Passing a level 0 avoids the addition of error position information to the message.
		[MoonSharpModuleMethod]
		public static DynValue error(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue value = args[0];
			int level;

			if (executionContext.Lua55)
			{
				level = unchecked((int)Lua55.Library55.Optional(args, 1, "error", 1));
			}
			else
			{
				DynValue vlevel = args.AsType(1, "error", DataType.Number, true);
				level = vlevel.IsNil() ? 1 : Bit32Module.ToInt(vlevel.Number);
			}

			// As in Lua 5.2, only a string gets a position, and a number with a level above 0, which becomes a
			// string (since Lua 5.4 a number stays a number). Every other value is the error value as it is.
			if (value.Type != DataType.String && (value.Type != DataType.Number || executionContext.Lua55 || level <= 0))
			{
				// Lua 5.5: an error is never nil.
				if (value.IsNil())
					value = executionContext.Lua55 ? DynValue.NewString("<no error object>") : DynValue.Nil;

				return executionContext.Raise(new ScriptRuntimeException(value));
			}

			DynValue message = args.AsType(0, "error", DataType.String, false);

			Coroutine cor = executionContext.GetCallingCoroutine();

			WatchItem[] stacktrace = cor.GetStackTrace(0, executionContext.CallingLocation);
			executionContext.LibraryWork(stacktrace.Length);

			var e = new ScriptRuntimeException(message.String);

			// The frame of the level. pcall calls error without a frame, so level 1, the caller, is on top then.
			int frame = level - (executionContext.LentByProcessor ? 0 : 1);

			// A function that ended in a tail call has no frame in Lua: "return raise(msg)" with error(msg, 2)
			// in raise names the caller of the function that says so, not that function. A tail call of a C function
			// keeps the frame, in Lua too.
			for (int i = 1; i <= frame && i < stacktrace.Length; i++)
			{
				if (stacktrace[i].FrameIndex >= 0 && stacktrace[i].Address >= 0 && cor.CalledAsTailCall(stacktrace[i - 1]))
					frame++;
			}

			WatchItem wi = level > 0 && frame < stacktrace.Length ? stacktrace[frame] : null;

			// The location of a C# function (address -1) is the call of it, which is not where the error is.
			if (wi != null && wi.Location != null && (wi.Address >= 0 || wi.Location.IsClrLocation))
				e.DecorateMessage(executionContext.GetScript(), wi.Location);
			else
				e.DoNotDecorateMessage = true;

			return executionContext.Raise(e);
		}


		// tostring (v)
		// ----------------------------------------------------------------------------------------------------------------
		// Receives a value of any type and converts it to a string in a reasonable format. (For complete control of how
		// numbers are converted, use string.format.)
		//
		// If the metatable of v has a "__tostring" field, then tostring calls the corresponding value with v as argument,
		// and uses the result of the call as its result.
		[MoonSharpModuleMethod]
		public static DynValue tostring(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count < 1) throw ScriptRuntimeException.BadArgumentValueExpected(0, "tostring");

			DynValue v = args[0];
			DynValue meta = executionContext.GetMetamethod(v, "__tostring");

			// Before the call is prepared: its array of arguments would be garbage for every number.
			if (meta == null)
				return executionContext.Result(v.ToPrintStringPlain(executionContext.GetScript()));

			DynValue tail = DynValue.NewTailCallReq(meta, v);
			tail.TailCallData.Continuation = s_FirstResult;

			return tail;
		}

		// The one result of __tostring: any value, a number as its string (luaL_tolstring).
		private static readonly CallbackFunction s_FirstResult = new CallbackFunction((executionContext, args) =>
		{
			DynValue v = args[0];

			if (v.Type == DataType.Number)
				return DynValue.NewString(v.ToPrintStringPlain());

			if (v.Type != DataType.String && executionContext.Lua55)
				throw new ScriptRuntimeException("'__tostring' must return a string").WithoutLuaPosition();

			return v.IsVoid() ? DynValue.Nil : v;
		}, "__tostring");

		// select (index, ...)
		// -----------------------------------------------------------------------------
		// If index is a number, returns all arguments after argument number index; a negative number indexes from
		// the end (-1 is the last argument). Otherwise, index must be the string "#", and select returns the total
		// number of extra arguments it received.
		[MoonSharpModuleMethod]
		public static DynValue select(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args[0].Type == DataType.String && args[0].String.StartsWith("#", StringComparison.Ordinal))
			{
				if (args[args.Count - 1].Type == DataType.Tuple)
				{
					return executionContext.Result(args.Count - 1 + args[args.Count - 1].Tuple.Length);
				}
				else
				{
					return executionContext.Result(args.Count - 1);
				}
			}

			DynValue v_num = args.AsType(0, "select", DataType.Number, false);
			int num = Interop.Converters.NumericConversions.TruncateToInt32(v_num.Number);

			// The arguments from num on, in place.
			if (num > 0 && num < args.Count && args.Count - num <= 250 && executionContext != null && executionContext.RunsLibraryFunction)
			{
				int first;
				LuaValue[] results = executionContext.ReserveResults(args.Count - num, out first);

				for (int i = num; i < args.Count; i++)
					results[first + i - num].Set(args.GetLuaValue(i));

				return ScriptExecutionContext.ResultInContext;
			}

			List<DynValue> values = new List<DynValue>();

			if (num > 0)
			{
				for (int i = num; i < args.Count; i++)
					values.Add(args[i]);
			}
			else if (num < 0)
			{
				num = args.Count + num;

				if (num < 1)
					throw ScriptRuntimeException.BadArgumentIndexOutOfRange("select", 0);

				for (int i = num; i < args.Count; i++)
					values.Add(args[i]);
			}
			else
			{
				throw ScriptRuntimeException.BadArgumentIndexOutOfRange("select", 0);
			}

			return DynValue.NewTupleNested(values.ToArray());
		}




		// tonumber (e [, base])
		// ----------------------------------------------------------------------------------------------------------------
		// When called with no base, tonumber tries to convert its argument to a number. If the argument is already
		// a number or a string convertible to a number (see §3.4.2), then tonumber returns this number; otherwise,
		// it returns nil.
		//
		// When called with base, then e should be a string to be interpreted as an integer numeral in that base.
		// The base may be any integer between 2 and 36, inclusive. In bases above 10, the letter 'A' (in either
		// upper or lower case) represents 10, 'B' represents 11, and so forth, with 'Z' representing 35. If the
		// string e is not a valid numeral in the given base, the function returns nil.
		[MoonSharpModuleMethod]
		public static DynValue tonumber(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count < 1) throw ScriptRuntimeException.BadArgumentValueExpected(0, "tonumber");

			DynValue e = args[0];
			DynValue b = args.AsType(1, "tonumber", DataType.Number, true);

			if (b.IsNil())
			{
				if (e.Type == DataType.Number)
					return e;

				if (e.Type != DataType.String)
					return DynValue.Nil;

				if (executionContext.Lua55)
				{
					Execution.VM.LuaValue number;
					return Execution.VM.LuaInteger.TryParseNumber(e.String, out number) ? executionContext.Result(number) : DynValue.Nil;
				}

				double d;
				if (TryParseLuaNumber(e.String, out d))
				{
					return executionContext.Result(d);
				}
				return DynValue.Nil;
			}
			else
			{
				DynValue ee;
				long bb = executionContext.Lua55 ? Lua55.Library55.Integer(args, 1, "tonumber") : (int)b.Number;

				if (args[0].Type != DataType.Number)
					ee = args.AsType(0, "tonumber", DataType.String, false);
				else if (executionContext.Lua55)
					throw ScriptRuntimeException.BadArgument(0, "tonumber", DataType.String, DataType.Number, false);
				else
					ee = DynValue.NewString(NumberFormatting.ToLua52String(args[0].Number));

				if (bb < 2 || bb > 36)
					throw new ScriptRuntimeException("bad argument #2 to 'tonumber' (base out of range)");

				return StringToNumberInBase(executionContext, ee.String, (int)bb);
			}
		}

		/// <summary>
		/// Converts a string to a number as Lua 5.2 does (luaO_str2d): a decimal numeral, or a
		/// hexadecimal one with an optional fraction and binary exponent ("0x1.8p3"), with an
		/// optional sign and surrounding whitespace. A numeral that is too large is infinity.
		/// "inf" and "nan" are not numerals. Literals, tonumber and arithmetic on strings all use it.
		/// </summary>
		internal static bool TryParseLuaNumber(string s, out double result)
		{
			result = 0.0;

			if (s == null)
				return false;

			int i = 0, n = s.Length;

			// c is the character at i, or 0 at the end, and is read once: il2cpp calls a method for it.
			char c = n > 0 ? s[0] : '\0';

			while (IsLuaSpace(c))
				c = ++i < n ? s[i] : '\0';

			bool neg = c == '-';

			if (neg || c == '+')
				c = ++i < n ? s[i] : '\0';

			char x = c == '0' && i + 1 < n ? s[i + 1] : '\0';
			bool hex = x == 'x' || x == 'X';

			if (hex)
			{
				i += 2;
				c = i < n ? s[i] : '\0';
			}

			// The value of a hexadecimal numeral is mantissa * 2^exponent. The mantissa has room for at
			// least 15 significant digits, 7 bits more than a double. A digit after them only sets the
			// lowest bit, which is enough to round to the nearest double.
			long mantissa = 0;
			int exponent = 0;
			int digits = 0;
			bool fraction = false;
			int start = i;

			for (; i < n; c = ++i < n ? s[i] : '\0')
			{
				if (c == '.' && !fraction)
				{
					fraction = true;
					continue;
				}

				if (hex ? !LexerUtils.CharIsHexDigit(c) : !LexerUtils.CharIsDigit(c))
					break;

				digits++;

				if (!hex)
					continue;

				int digit = LexerUtils.HexDigit2Value(c);

				if (mantissa < 1L << 59)
				{
					mantissa = mantissa * 16 + digit;
					exponent -= fraction ? 4 : 0;
				}
				else
				{
					mantissa |= digit != 0 ? 1L : 0L;
					exponent += fraction ? 0 : 4;
				}
			}

			if (digits == 0)
				return false;

			int end = i;

			if (hex ? c == 'p' || c == 'P' : c == 'e' || c == 'E')
			{
				c = ++i < n ? s[i] : '\0';
				bool expNeg = c == '-';

				if (expNeg || c == '+')
					c = ++i < n ? s[i] : '\0';

				if (!LexerUtils.CharIsDigit(c))
					return false;

				int exp = 0;

				for (; LexerUtils.CharIsDigit(c); c = ++i < n ? s[i] : '\0')
					exp = Math.Min(exp * 10 + (c - '0'), 100000000);

				exponent += expNeg ? -exp : exp;
			}

			while (IsLuaSpace(c))
				c = ++i < n ? s[i] : '\0';

			if (i != n)
				return false;

			if (hex)
			{
				// Below 2^-1022 a double has fewer bits: the mantissa is rounded to them (a half to the even one)
				// here, because rounding it to a double and then the result again can go the wrong way.
				int extra = -1074 - exponent;

				if (extra > 0 && extra < 64 && mantissa >> extra < 1L << 52)
				{
					ulong unit = 1UL << extra, rest = (ulong)mantissa & (unit - 1);
					bool up = rest > unit / 2 || (rest == unit / 2 && ((ulong)mantissa & unit) != 0);
					mantissa = (mantissa >> extra) + (up ? 1 : 0);
					exponent = -1074;
				}

				// in two steps, because 2^exponent alone can be too small for a double when the result is not
				if (mantissa != 0)
					result = mantissa * Math.Pow(2, exponent / 2) * Math.Pow(2, exponent - exponent / 2);
			}
			else if (!double.TryParse(Math.Abs(exponent) > 999 ? MoveExponent(s, start, end, exponent) : s, NumberStyles.Float, CultureInfo.InvariantCulture, out result))
			{
				result = double.PositiveInfinity; // Mono and .NET Framework refuse a numeral that is too large
			}

			result = neg ? -Math.Abs(result) : result; // and they drop the sign of a zero
			return true;
		}

		// .NET takes a numeral for 0 or infinity when its exponent alone is too far out, also when hundreds of digits
		// bring it back ("1000...e-2000"). The same number as ".1...e5", with the exponent that counts.
		private static string MoveExponent(string s, int start, int end, int exponent)
		{
			StringBuilder text = new StringBuilder(".", end - start + 12);
			bool fraction = false;

			for (int i = start; i < end; i++)
			{
				if (s[i] == '.')
				{
					fraction = true;
				}
				else if (s[i] != '0' || text.Length > 1)
				{
					text.Append(s[i]);
					exponent += fraction ? 0 : 1;
				}
				else
				{
					exponent -= fraction ? 1 : 0;
				}
			}

			return text.Length == 1 ? "0" : text.Append('e').Append(exponent.ToString(CultureInfo.InvariantCulture)).ToString();
		}

		// isspace in the C locale, which Lua uses
		internal static bool IsLuaSpace(char c)
		{
			return c == ' ' || (c >= '\t' && c <= '\r');
		}

		// Integer numeral parsing for tonumber(e, base), following standard Lua semantics:
		// optional surrounding whitespace, an optional '-' or '+' sign, then one or more digits
		// (0-9, a-z/A-Z for 10-35) all below the base. Any other input yields nil — never
		// a CLR exception, which would escape the interpreter as a non-Lua error.
		private static DynValue StringToNumberInBase(ScriptExecutionContext executionContext, string str, int numBase)
		{
			// A string DynValue can wrap a null (e.g. host-created DynValue.NewString(null));
			// treat it as unparseable rather than dereferencing it into a NullReferenceException.
			if (str == null)
				return DynValue.Nil;

			string s = str.Trim(' ', '\t', '\n', '\v', '\f', '\r');
			int i = 0;
			bool neg = false;

			if (i < s.Length && (s[i] == '-' || s[i] == '+'))
			{
				neg = s[i] == '-';
				i++;
			}

			if (i >= s.Length)
				return DynValue.Nil;

			double value = 0.0;
			long integer = 0;

			for (; i < s.Length; i++)
			{
				char c = s[i];
				int digit;

				if (c >= '0' && c <= '9')
					digit = c - '0';
				else if (c >= 'a' && c <= 'z')
					digit = c - 'a' + 10;
				else if (c >= 'A' && c <= 'Z')
					digit = c - 'A' + 10;
				else
					return DynValue.Nil;

				if (digit >= numBase)
					return DynValue.Nil;

				value = value * numBase + digit;
				integer = unchecked(integer * numBase + digit);
			}

			// Lua 5.3 and later give an integer, which wraps around.
			if (executionContext.Lua55)
				return executionContext.Result(Execution.VM.LuaValue.FromInteger(neg ? unchecked(-integer) : integer));

			return executionContext.Result(neg ? -value : value);
		}

		[MoonSharpModuleMethod]
		public static DynValue print(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			StringBuilder sb = new StringBuilder();

			for (int i = 0; i < args.Count; i++)
			{
				if (args[i].IsVoid())
					break;

				if (i != 0)
					sb.Append('\t');

				sb.Append(args.AsStringUsingMeta(executionContext, i, "print"));
				executionContext.CheckBuffer(sb.Length);
			}

			executionContext.StringWork(sb.Length); // a text of __tostring is no argument
			executionContext.GetScript().Options.DebugPrint(sb.ToString());

			return DynValue.Void;
		}
	}
}
