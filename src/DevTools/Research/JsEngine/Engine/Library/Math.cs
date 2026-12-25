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
			Define(math, NameOf("PI", true), Flags.None, Value.Of(Math.PI));
			Define(Global, NameOf("Math", true), Flags.Writable | Flags.Configurable, Value.Of(math));
		}
	}
}
