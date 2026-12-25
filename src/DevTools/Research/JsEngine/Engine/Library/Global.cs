namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupGlobal()
		{
			// Called by its name it sees the variables around the call: Compiler.Eval.cs.
			m_Eval = Method(Global, "eval", 1, (r, at, n, to) =>
			{
				Value text = r.Argument(at, n, 0);
				return text.IsText ? r.CanEvaluate() && r.EvaluateInside(Rope.TextOf(text.Object), to) : r.Return(to, text);
			});
			Define(Global, NameOf("NaN", true), Flags.None, Value.Of(double.NaN));
			Define(Global, NameOf("Infinity", true), Flags.None, Value.Of(double.PositiveInfinity));
			Define(Global, NameOf("undefined", true), Flags.None, Value.Undefined);
			Define(Global, NameOf("globalThis", true), Flags.Writable | Flags.Configurable, Value.Of(Global));
		}
	}
}
