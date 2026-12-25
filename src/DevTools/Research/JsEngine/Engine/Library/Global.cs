namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupGlobal()
		{
			// eval called by its name is another thing, which sees the variables around it: the compiler refuses that so far.
			Method(Global, "eval", 1, (r, at, n, to) =>
			{
				Value text = r.Argument(at, n, 0);
				return text.IsText ? r.EvaluateInside(Rope.TextOf(text.Object), to) : r.Return(to, text);
			});
			Define(Global, NameOf("NaN", true), Flags.None, Value.Of(double.NaN));
			Define(Global, NameOf("Infinity", true), Flags.None, Value.Of(double.PositiveInfinity));
			Define(Global, NameOf("undefined", true), Flags.None, Value.Undefined);
			Define(Global, NameOf("globalThis", true), Flags.Writable | Flags.Configurable, Value.Of(Global));
		}
	}
}
