// Disable warnings about XML documentation
#pragma warning disable 1591

using System;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing math Lua functions 
	/// </summary>
	[MoonSharpModule(Namespace = "math")]
	public class MathModule
	{
		[MoonSharpModuleConstant]
		public const double pi = Math.PI;
		[MoonSharpModuleConstant]
		public const double huge = double.PositiveInfinity;

		private const string RANDOM_KEY = "F61E3AA7247D4D1EB7A45430B0C8C9BB_MATH_RANDOM";

		// A table hashes a string key over its whole length each time it is asked: 44 characters for every number.
		static readonly int s_RandomHash = Table.StringHash(RANDOM_KEY);

		internal static Xoshiro256 GetRandom(Script s)
		{
			// Table.Get would create a DynValue per call.
			Table registry = s.Registry;
			UserData ud = (UserData)registry.EntryValue(registry.FindStringEntry(RANDOM_KEY, s_RandomHash)).Object;
			return ((AnonWrapper<Xoshiro256>)ud.Object).Value;
		}


		public static void MoonSharpInit(Table globalTable, Table ioTable)
		{
			// Without math.randomseed every script gets its own sequence.
			byte[] entropy = Guid.NewGuid().ToByteArray();
			Xoshiro256 random = new Xoshiro256();
			random.Seed(BitConverter.ToUInt64(entropy, 0), BitConverter.ToUInt64(entropy, 8));

			globalTable.OwnerScript.Registry.Set(RANDOM_KEY, UserData.Create(new AnonWrapper<Xoshiro256>(random)));
		}



		// A string in a Lua 5.5 script is read as that version reads a numeral: "0xffffffffffffffff" is -1.
		private static double Argument(ScriptExecutionContext executionContext, CallbackArguments args, int index, string funcName)
		{
			if (executionContext.Lua55 && args.TypeAt(index) == DataType.String)
			{
				Execution.VM.LuaValue v = Lua55.Library55.Number(args, index, funcName);
				return v.Type == Execution.VM.LuaValue.IntegerType ? v.Integer : v.Number;
			}

			return args.AsType(index, funcName, DataType.Number, false).Number;
		}

		private static DynValue exec1(ScriptExecutionContext executionContext, CallbackArguments args, string funcName, Func<double, double> func)
		{
			return executionContext.Result(func(Argument(executionContext, args, 0, funcName)));
		}

		private static DynValue exec2(ScriptExecutionContext executionContext, CallbackArguments args, string funcName, Func<double, double, double> func)
		{
			double x = Argument(executionContext, args, 0, funcName);
			return executionContext.Result(func(x, Argument(executionContext, args, 1, funcName)));
		}
		private static DynValue exec2n(ScriptExecutionContext executionContext, CallbackArguments args, string funcName, double defVal, Func<double, double, double> func)
		{
			double x = Argument(executionContext, args, 0, funcName);
			return executionContext.Result(func(x, args.Count < 2 || args.TypeAt(1) == DataType.Nil ? defVal : Argument(executionContext, args, 1, funcName)));
		}
		private static DynValue execaccum(ScriptExecutionContext executionContext, CallbackArguments args, string funcName, Func<double, double, double> func)
		{
			double accum = double.NaN;

			if (args.Count == 0)
			{
				throw new ScriptRuntimeException("bad argument #1 to '{0}' (number expected, got no value)", funcName);
			}

			for (int i = 0; i < args.Count; i++)
			{
				DynValue arg = args.AsType(i, funcName, DataType.Number, false);

				if (i == 0)
					accum = arg.Number;
				else
					accum = func(accum, arg.Number);
			}

			return executionContext.Result(accum);
		}


		[MoonSharpModuleMethod]
		public static DynValue abs(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "abs", d => Math.Abs(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue acos(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "acos", d => Math.Acos(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue asin(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "asin", d => Math.Asin(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue atan(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "atan", d => Math.Atan(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue atan2(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec2(executionContext, args, "atan2", (d1, d2) => Math.Atan2(d1, d2));
		}

		[MoonSharpModuleMethod]
		public static DynValue ceil(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "ceil", d => Math.Ceiling(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue cos(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "cos", d => Math.Cos(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue cosh(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "cosh", d => Math.Cosh(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue deg(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "deg", d => d / (Math.PI / 180.0)); // lmathlib.c: x / RADIANS_PER_DEGREE
		}

		[MoonSharpModuleMethod]
		public static DynValue exp(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "exp", d => Math.Exp(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue floor(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "floor", d => Math.Floor(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue fmod(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// C's fmod, as Lua 5.2: the remainder of the truncated quotient, with the sign of the dividend. C#'s %
			// on doubles is fmod; Math.IEEERemainder rounds the quotient to nearest (fmod(7, 4) gave -1, not 3).
			return exec2(executionContext, args, "fmod", (d1, d2) => d1 % d2);
		}

		[MoonSharpModuleMethod]
		public static DynValue frexp(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Frexp(executionContext, args.AsType(0, "frexp", DataType.Number, false).Number);
		}

		internal static DynValue Frexp(ScriptExecutionContext executionContext, double d)
		{
			// http://stackoverflow.com/questions/389993/extracting-mantissa-and-exponent-from-double-in-c-sharp

			// C's frexp: zero (with its sign), infinities and nan come back as they are, with exponent 0.
			if (d == 0 || double.IsInfinity(d) || double.IsNaN(d))
				return executionContext.Results(LuaValue.FromNumber(d), LibraryResults.Integer(executionContext, 0));

			// Translate the double into sign, exponent and mantissa.
			long bits = BitConverter.DoubleToInt64Bits(d);
			// Note that the shift is sign-extended, hence the test against -1 not 1
			bool negative = (bits < 0);
			int exponent = (int) ((bits >> 52) & 0x7ffL);
			long mantissa = bits & 0xfffffffffffffL;

			// Subnormal numbers; exponent is effectively one higher,
			// but there's no extra normalisation bit in the mantissa
			if (exponent==0)
			{
				exponent++;
			}
			// Normal numbers; leave exponent as it is but add extra
			// bit to the front of the mantissa
			else
			{
				mantissa = mantissa | (1L<<52);
			}

			// Bias the exponent. It's actually biased by 1023, but we're
			// treating the mantissa as m.0 rather than 0.m, so we need
			// to subtract another 52 from it.
			exponent -= 1075;

			if (mantissa == 0) 
			{
				return DynValue.NewTuple(DynValue.NewNumber(0.0), DynValue.NewNumber(0.0));
			}

			/* Normalize */
			while((mantissa & 1) == 0) 
			{    /*  i.e., Mantissa is even */
				mantissa >>= 1;
				exponent++;
			}

			double m = (double)mantissa;
			while( m >= 1 )
			{
				m /= 2.0;
				exponent++;
			}

			if( negative ) m = -m;

			return executionContext.Results(LuaValue.FromNumber(m), LibraryResults.Integer(executionContext, exponent));
		}

		[MoonSharpModuleMethod]
		public static DynValue ldexp(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (executionContext.Lua55)
				return executionContext.Result(ScaleByPowerOfTwo(Argument(executionContext, args, 0, "ldexp"), unchecked((int)Lua55.Library55.Integer(args, 1, "ldexp"))));

			return exec2(executionContext, args, "ldexp", ScaleByPowerOfTwo);
		}

		// C's ldexp. Lua 5.2 reads the exponent with luaL_checkint, which cuts the fraction.
		private static double ScaleByPowerOfTwo(double m, double exponent)
		{
			if (m == 0)
				return m;

			// 2^2200 takes every double to infinity or 0. 2^exponent itself can be out of range when the result is not:
			// steps of 2^1000 after the rest, so that at most one of them rounds a result that is not 0.
			int e = Math.Max(-2200, Math.Min(2200, Bit32Module.ToInt(exponent)));
			m *= Math.Pow(2, e % 1000);

			for (e /= 1000; e != 0; e -= Math.Sign(e))
				m *= Math.Pow(2, 1000 * Math.Sign(e));

			return m;
		}

		[MoonSharpModuleMethod]
		public static DynValue log(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec2n(executionContext, args, "log", Math.E, (x, b) => b == 10 ? Math.Log10(x) : Math.Log(x) / Math.Log(b));
		}

		// Lua 5.1's function, which Lua 5.2's default build (LUA_COMPAT_ALL) keeps.
		[MoonSharpModuleMethod]
		public static DynValue log10(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "log10", d => Math.Log10(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue max(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// Lua 5.2 keeps a value only when '>' picks it, so a nan after the first argument is skipped;
			// Math.Max returns nan as soon as one argument is nan.
			return execaccum(executionContext, args, "max", (d1, d2) => d2 > d1 ? d2 : d1);
		}

		[MoonSharpModuleMethod]
		public static DynValue min(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return execaccum(executionContext, args, "min", (d1, d2) => d2 < d1 ? d2 : d1);
		}

		[MoonSharpModuleMethod]
		public static DynValue modf(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// C's modf, as Lua 5.2: the integral part truncates toward zero (modf(-3.7) is -3, -0.7), and the
			// fraction keeps the sign of the argument, with 0 for an infinity (-0 for a negative one).
			double d = args.AsType(0, "modf", DataType.Number, false).Number;
			double ip = Math.Truncate(d);
			double fp = double.IsInfinity(d) ? 0.0 : d - ip;

			if (fp == 0 && (d < 0 || (d == 0 && 1 / d < 0)))
				fp = -0.0;

			return executionContext.Results(ip, fp);
		}


		[MoonSharpModuleMethod]
		public static DynValue pow(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec2(executionContext, args, "pow", (d1, d2) => Math.Pow(d1, d2));
		}

		[MoonSharpModuleMethod]
		public static DynValue rad(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "rad", d => d * (Math.PI / 180.0)); // lmathlib.c: x * RADIANS_PER_DEGREE
		}

		[MoonSharpModuleMethod]
		public static DynValue random(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// Lua 5.2's checks: at most two arguments, and a non-empty interval.
			if (args.Count > 2)
				throw new ScriptRuntimeException("wrong number of arguments");

			Xoshiro256 random = GetRandom(executionContext.GetScript());
			double d;

			if (args.Count == 0)
			{
				d = random.NextDouble();
			}
			else
			{
				double m = args.AsType(0, "random", DataType.Number).Number;
				double lower = args.Count == 1 ? 1 : m;
				double upper = args.Count == 1 ? m : args.AsType(1, "random", DataType.Number).Number;

				// Not lower > upper: a nan bound is an empty interval too.
				if (!(lower <= upper))
					throw ScriptRuntimeException.BadArgument(args.Count - 1, "random", "interval is empty");

				d = RandomBetween(random, lower, upper);
			}

			return executionContext.Result(d);
		}

		// lower, lower + 1, ... up to the last one that is not above upper, each with the same probability. An
		// interval of more than 2^53 has numbers in it that a double cannot count to: it is halved until it fits,
		// which leaves every second, fourth, ... number. Halving and doubling are exact, so runtimes agree.
		private static double RandomBetween(Xoshiro256 random, double lower, double upper)
		{
			if (double.IsInfinity(lower))
				return lower;

			if (double.IsInfinity(upper))
				return upper;

			double from = lower, to = upper, step = 1;

			while (to - from > 9007199254740992.0)
			{
				from /= 2;
				to /= 2;
				step *= 2;
			}

			double d = (from + random.NextUpTo((ulong)(to - from))) * step;

			// to - from and the sum are rounded, which can take a bound with a fraction or a huge one past the end.
			return d < lower ? lower : d > upper ? upper : d;
		}

		[MoonSharpModuleMethod]
		public static DynValue randomseed(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue arg = args.AsType(0, "randomseed", DataType.Number, false);
			GetRandom(executionContext.GetScript()).Seed(SeedOf(arg.Number), 0);
			return DynValue.Void;
		}

		// A whole number that fits a 64-bit integer is the seed that Lua 5.4 makes of it. Any other number, which
		// Lua 5.4 refuses, gives the bits of the double. A cast would be different on each processor.
		private static ulong SeedOf(double number)
		{
			if (number >= -9223372036854775808.0 && number < 9223372036854775808.0 && Math.Floor(number) == number)
				return (ulong)(long)number;

			// The sign and payload of a nan depend on the processor.
			if (double.IsNaN(number))
				return 0x7ff8000000000000;

			return (ulong)BitConverter.DoubleToInt64Bits(number);
		}

		[MoonSharpModuleMethod]
		public static DynValue sin(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "sin", d => Math.Sin(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue sinh(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "sinh", d => Math.Sinh(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue sqrt(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "sqrt", d => Math.Sqrt(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue tan(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "tan", d => Math.Tan(d));
		}

		[MoonSharpModuleMethod]
		public static DynValue tanh(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return exec1(executionContext, args, "tanh", d => Math.Tanh(d));
		}


	}
}
