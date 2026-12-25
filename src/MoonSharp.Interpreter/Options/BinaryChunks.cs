namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Which dumps (string.dump, Script.Dump) a script and its host load. MoonSharp does not check the code of a
	/// dump, and one that somebody changed on purpose can end the process.
	/// See <see cref="ScriptOptions.BinaryChunks"/>.
	/// </summary>
	public enum BinaryChunks
	{
		/// <summary>
		/// All of them, as in Lua: a script loads what it built itself, and a text that the host gives to DoString
		/// can be a dump.
		/// </summary>
		Allowed,
		/// <summary>
		/// Those that the script loader returns, for require, dofile and loadfile, and those that the host
		/// loads with LoadFile or LoadStream. load and its variants refuse dumps, which a script can build itself, and so
		/// does the host's DoString. This is the default: a text is source, and bytecode comes from where the host
		/// keeps its files.
		/// </summary>
		FromScriptLoader,
		/// <summary>
		/// None, whoever loads it.
		/// </summary>
		Refused,
	}
}
