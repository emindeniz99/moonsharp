namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupGlobal()
		{
			Define(Global, NameOf("NaN", true), Flags.None, Value.Of(double.NaN));
			Define(Global, NameOf("Infinity", true), Flags.None, Value.Of(double.PositiveInfinity));
			Define(Global, NameOf("undefined", true), Flags.None, Value.Undefined);
			Define(Global, NameOf("globalThis", true), Flags.Writable | Flags.Configurable, Value.Of(Global));
		}
	}
}
