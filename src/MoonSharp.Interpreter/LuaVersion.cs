namespace MoonSharp.Interpreter
{
	/// <summary>
	/// The version of the Lua language a <see cref="Script"/> runs (<see cref="ScriptOptions.LanguageVersion"/>).
	/// </summary>
	public enum LuaVersion
	{
		/// <summary>
		/// Lua 5.2, the only version until the fork's 3.0: every number is a double.
		/// </summary>
		Lua52 = 52,
		/// <summary>
		/// Lua 5.5, the default: numbers are 64-bit integers or doubles, with the operators, the syntax and the libraries
		/// that Lua 5.3, 5.4 and 5.5 added.
		/// </summary>
		Lua55 = 55,
	}
}
