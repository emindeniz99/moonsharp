using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupMath()
		{
			var math = new PlainObject(ObjectShape);
			Method(math, "floor", 1, (r, at, n, to) =>
			{
				double d;

				if (!r.NumberArgument(at, n, 0, out d))
					return false;

				r.Stack[to].SetNumber(Math.Floor(d));
				return true;
			});
			Method(math, "pow", 2, (r, at, n, to) =>
			{
				Value a = r.Argument(at, n, 0), b = r.Argument(at, n, 1);
				double x, y;
				return r.ToNumber(ref a, out x) && r.ToNumber(ref b, out y) && r.Return(to, Value.Of(Power(x, y)));
			});
			Define(math, NameOf("PI", true), Flags.None, Value.Of(Math.PI));
			Define(Global, NameOf("Math", true), Flags.Writable | Flags.Configurable, Value.Of(math));
		}
	}
}
