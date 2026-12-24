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
			Library55.Add(math, "random", random);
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

			LuaValue v = args[0].ToLuaValue();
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
			LuaValue v = Library55.Number(args, 0, "abs");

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
			LuaValue v = Library55.Number(args, 0, "floor");
			return Rounded(executionContext, v, Math.Floor(v.Number));
		}

		static DynValue ceil(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue v = Library55.Number(args, 0, "ceil");
			return Rounded(executionContext, v, Math.Ceiling(v.Number));
		}

		static DynValue max(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue best = Library55.Number(args, 0, "max");

			for (int i = 1; i < args.Count; i++)
			{
				LuaValue v = Library55.Number(args, i, "max");

				if (Library55.Less(ref best, ref v))
					best = v;
			}

			return executionContext.Result(best);
		}

		static DynValue min(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue best = Library55.Number(args, 0, "min");

			for (int i = 1; i < args.Count; i++)
			{
				LuaValue v = Library55.Number(args, i, "min");

				if (Library55.Less(ref v, ref best))
					best = v;
			}

			return executionContext.Result(best);
		}

		static DynValue fmod(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			LuaValue a = Library55.Number(args, 0, "fmod");
			LuaValue b = Library55.Number(args, 1, "fmod");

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
			LuaValue v = Library55.Number(args, 0, "modf");

			if (v.Type == LuaValue.IntegerType)
				return DynValue.NewTuple(DynValue.NewInteger(v.Integer), DynValue.NewNumber(0));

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
				throw ScriptRuntimeException.BadArgument(args.Count - 1, "random", "interval is empty");

			return executionContext.Result(LuaValue.FromInteger(unchecked(low + (long)random.NextUpTo((ulong)high - (ulong)low))));
		}
	}
}
