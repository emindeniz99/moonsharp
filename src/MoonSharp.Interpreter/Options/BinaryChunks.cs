namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Which dumps (string.dump, Script.Dump) a script and its host load. The code of every dump is checked
	/// when it is loaded, and one that the compiler could not have written is refused with "bad binary format"
	/// (docs/safe-scripts.md says what the check covers). A host that needs no dumps still refuses them here:
	/// what is not loaded needs no check.
	/// See <see cref="ScriptOptions.BinaryChunks"/>.
	/// </summary>
	public enum BinaryChunks
	{
		/// <summary>
		/// All of them, as in Lua. This is the default.
		/// </summary>
		Allowed,
		/// <summary>
		/// Those that the script loader returns, for require, dofile and loadfile, and those that the host
		/// loads with LoadFile or LoadStream. load and its variants refuse dumps, which a script can build itself, and so
		/// does the host's DoString. For hosts that ship bytecode, and whose scripts cannot write the files of the loader.
		/// </summary>
		FromScriptLoader,
		/// <summary>
		/// None, whoever loads it.
		/// </summary>
		Refused,
	}
}
