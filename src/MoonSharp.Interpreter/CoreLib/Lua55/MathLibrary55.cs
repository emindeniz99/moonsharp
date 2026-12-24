using System;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib.Lua55
{
	/// <summary>
	/// What the math library of a Lua 5.5 script has and a Lua 5.2 one has not: the functions that tell integers
	/// from floats, and those that keep or give integers. Installed over <see cref="MathModule"/>.
	/// </summary>
	internal static class MathLibrary55
	{
		public static void Install(Table math)
		{
			foreach (string gone in new string[] { "atan2", "cosh", "sinh", "tanh", "pow", "log10" })
				math.Set(gone, DynValue.Nil);

			math.Set("maxinteger", DynValue.NewInteger(long.MaxValue));
			math.Set("mininteger", DynValue.NewInteger(long.MinValue));

			Library55.Add(math, "type", type);
			Library55.Add(math, "tointeger", tointeger);
			Library55.Add(math, "ult", ult);
			Library55.Add(math, "abs", abs);
			Library55.Add(math, "floor", floor);
			Library55.Add(math, "ceil", ceil);
			Library55.Add(math, "max", max);
			Library55.Add(math, "min", min);
			Library55.Add(math, "fmod", fmod);
			Library55.Add(math, "modf", modf);
			Library55.Add(math, "atan", atan);
			Library55.Add(math, "log", log);
			Library55.Add(math, "deg", deg);
			Library55.Add(math, "random", random);
			Library55.Add(math, "randomseed", randomseed);

			if (math.RawGetValue("frexp").Type != DataType.Nil)
				Library55.Add(math, "frexp", frexp);
		}

		static DynValue type(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, "type");

			DynValue v = args[0];

			if (v.Type != DataType.Number)
				return DynValue.Nil;

			return executionContext.Result(v.IsInteger ? "integer" : "float");
		}

		static DynValue tointeger(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, "tointeger");

			LuaValue v = args.GetLuaValue(0);
			long i;

			if (v.Type == DataType.String && !LuaInteger.TryParseNumber(v.String, out v))
				return DynValue.Nil;

			return Library55.TryInteger(ref v, out i) ? executionContext.Result(LuaValue.FromInteger(i)) : DynValue.Nil;
		}

		static DynValue ult(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.Result((ulong)Library55.Integer(args, 0, "ult") < (ulong)Library55.Integer(args, 1, "ult"));
		}

		static DynValue abs(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Operand(args, 0, "abs");

			if (v.Type == LuaValue.IntegerType)
				return executionContext.Result(LuaValue.FromInteger(v.Integer < 0 ? unchecked(-v.Integer) : v.Integer));

			return executionContext.Result(Math.Abs(v.Number));
		}

		// A float with the value of an integer becomes one; a float beyond the integers stays a float.
		static DynValue Rounded(ScriptExecutionContext executionContext, LuaValue v, double rounded)
		{
			long i;

			if (v.Type == LuaValue.IntegerType)
				return executionContext.Result(v);

			return LuaInteger.TryFromDouble(rounded, out i) ? executionContext.Result(LuaValue.FromInteger(i)) : executionContext.Result(rounded);
		}

		static DynValue floor(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Operand(args, 0, "floor");
			return Rounded(executionContext, v, Math.Floor(v.Number));
		}

		static DynValue ceil(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Operand(args, 0, "ceil");
			return Rounded(executionContext, v, Math.Ceiling(v.Number));
		}

		// max and min compare their arguments as '<' does, whatever they are (lua_compare).
		static DynValue Extreme(ScriptExecutionContext executionContext, CallbackArguments args, bool max)
		{
			string name = max ? "max" : "min";

			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgumentValueExpected(0, name);

			LuaValue best = args.GetLuaValue(0);

			for (int i = 1; i < args.Count; i++)
			{
				LuaValue v = args.GetLuaValue(i);
				LuaValue l = max ? best : v, r = max ? v : best;
				bool less;

				if (l.Type == DataType.String && r.Type == DataType.String)
					less = string.CompareOrdinal((string)l.Object, (string)r.Object) < 0;
				else
					less = TableModule.LessThanOther(executionContext, l, r);

				if (less)
					best = v;
			}

			return executionContext.Result(best);
		}

		static DynValue max(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Extreme(executionContext, args, true);
		}

		static DynValue min(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return Extreme(executionContext, args, false);
		}

		// The exponent is an integer.
		static DynValue frexp(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			// Without the context the results come as a tuple, not on the stack of the call.
			LuaValue v = Library55.Number(args, 0, "frexp");
			DynValue[] parts = MathModule.frexp(null, new CallbackArguments(new DynValue[] { DynValue.NewNumber(Library55.Float(ref v)) }, false)).Tuple;
			return DynValue.NewTuple(parts[0], DynValue.NewInteger((long)parts[1].Number));
		}

		// randomseed([n1 [, n2]]): integers, or a seed of the moment; gives back the two parts of the seed.
		static DynValue randomseed(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Xoshiro256 random = MathModule.GetRandom(executionContext.GetScript());
			long n1, n2;

			if (args.Count == 0)
			{
				n1 = DateTime.UtcNow.Ticks;
				n2 = (long)random.Next();
			}
			else
			{
				n1 = Library55.Integer(args, 0, "randomseed");
				n2 = args.Count > 1 && args.TypeAt(1) != DataType.Nil ? Library55.Integer(args, 1, "randomseed") : 0;
			}

			random.Seed((ulong)n1, (ulong)n2);
			return DynValue.NewTuple(DynValue.NewInteger(n1), DynValue.NewInteger(n2));
		}

		// A number for a function that keeps integers: a string is read as a float (lua_isinteger is false for it).
		static LuaValue Operand(CallbackArguments args, int index, string function)
		{
			LuaValue v = Library55.Number(args, index, function);

			if (v.Type == LuaValue.IntegerType && args.TypeAt(index) == DataType.String)
				v = LuaValue.FromNumber(v.Integer);

			return v;
		}

		static DynValue fmod(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue a = Operand(args, 0, "fmod");
			LuaValue b = Operand(args, 1, "fmod");

			if (a.Type == LuaValue.IntegerType && b.Type == LuaValue.IntegerType)
			{
				if (b.Integer == 0)
					throw ScriptRuntimeException.BadArgument(1, "fmod", "zero");

				// The CLR raises an overflow for the smallest integer and -1; the remainder of any integer and -1 is 0.
				return executionContext.Result(LuaValue.FromInteger(b.Integer == -1 ? 0 : a.Integer % b.Integer));
			}

			return executionContext.Result(Library55.Float(ref a) % Library55.Float(ref b));
		}

		static DynValue modf(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Operand(args, 0, "modf");

			if (v.Type == LuaValue.IntegerType)
				return DynValue.NewTuple(DynValue.NewInteger(v.Integer), DynValue.NewNumber(0.0));

			double d = v.Number;
			double whole = d < 0 ? Math.Ceiling(d) : Math.Floor(d);
			double fraction = double.IsInfinity(d) ? 0.0 : d - whole;
			long i;

			return DynValue.NewTuple(
				LuaInteger.TryFromDouble(whole, out i) ? DynValue.NewInteger(i) : DynValue.NewNumber(whole),
				DynValue.NewNumber(fraction));
		}

		static DynValue atan(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue y = Library55.Number(args, 0, "atan");
			LuaValue x = args.Count > 1 && !args[1].IsNil() ? Library55.Number(args, 1, "atan") : LuaValue.FromNumber(1);

			return executionContext.Result(Math.Atan2(Library55.Float(ref y), Library55.Float(ref x)));
		}

		// Lua 5.2 divides by the factor of the other direction.
		static DynValue deg(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Library55.Number(args, 0, "deg");
			return executionContext.Result(Library55.Float(ref v) * (180.0 / Math.PI));
		}

		static DynValue log(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Library55.Number(args, 0, "log");
			double x = Library55.Float(ref v);

			if (args.Count < 2 || args.TypeAt(1) == DataType.Nil)
				return executionContext.Result(Math.Log(x));

			v = Library55.Number(args, 1, "log");
			double b = Library55.Float(ref v);
			return executionContext.Result(b == 2 ? Log2(x) : b == 10 ? Math.Log10(x) : Math.Log(x) / Math.Log(b));
		}

		// C's log2, which .NET Standard 2.0 has not: exact for a power of two.
		static double Log2(double x)
		{
			if (!(x > 0) || double.IsInfinity(x))
				return Math.Log(x);

			int exponent = 0;

			if (x < 2.2250738585072014E-308)
			{
				x *= 4503599627370496.0; // 2^52: a subnormal number has no exponent of its own
				exponent = -52;
			}

			long bits = BitConverter.DoubleToInt64Bits(x);
			exponent += (int)(bits >> 52) - 1023;
			double m = BitConverter.Int64BitsToDouble((bits & 0xFFFFFFFFFFFFF) | 0x3FF0000000000000);

			// Around 1, so that the two parts have the same sign or one of them is 0.
			if (m > 1.4142135623730951)
			{
				m /= 2;
				exponent++;
			}

			return exponent + Math.Log(m) * 1.4426950408889634;
		}

		static DynValue random(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Xoshiro256 random = MathModule.GetRandom(executionContext.GetScript());
			long low = 1, high;

			switch (args.Count)
			{
				case 0:
					return executionContext.Result(random.NextDouble());
				case 1:
					high = Library55.Integer(args, 0, "random");

					// All 64 bits.
					if (high == 0)
						return executionContext.Result(LuaValue.FromInteger((long)random.Next()));
					break;
				case 2:
					low = Library55.Integer(args, 0, "random");
					high = Library55.Integer(args, 1, "random");
					break;
				default:
					throw new ScriptRuntimeException("wrong number of arguments");
			}

			if (low > high)
				throw ScriptRuntimeException.BadArgument(0, "random", "interval is empty");

			return executionContext.Result(LuaValue.FromInteger(unchecked(low + (long)random.NextUpTo((ulong)high - (ulong)low))));
		}
	}
}
