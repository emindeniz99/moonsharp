namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Which dumps (string.dump, Script.Dump) the functions of a script load. The code of every dump is checked
	/// when it is loaded, and one that the compiler could not have written is refused with "bad binary format"
	/// (docs/safe-scripts.md says what the check covers). A host that needs no dumps from its scripts still
	/// refuses them here: what is not loaded needs no check.
	/// See <see cref="ScriptOptions.BinaryChunks"/>.
	/// </summary>
	public enum BinaryChunks
	{
		/// <summary>
		/// All of them, as in Lua. This is the default.
		/// </summary>
		Allowed,
		/// <summary>
		/// Those that the script loader returns, for require, dofile and loadfile. load and its variants refuse
		/// dumps, which a script can build itself. For hosts whose scripts cannot write the files of the loader.
		/// </summary>
		FromScriptLoader,
		/// <summary>
		/// None.
		/// </summary>
		Refused,
	}
}
