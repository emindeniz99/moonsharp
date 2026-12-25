namespace MoonSharp.Interpreter.Tests
{
	static class DumpsInTests
	{
		/// <summary>
		/// For a test whose script loads a dump with load: a script takes no dump from a text by default
		/// (ScriptOptions.BinaryChunks).
		/// </summary>
		public static Script AllowingDumps(this Script script)
		{
			script.Options.BinaryChunks = BinaryChunks.Allowed;
			return script;
		}
	}
}
