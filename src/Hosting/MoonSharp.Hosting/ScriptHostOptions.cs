using MoonSharp.Interpreter;

namespace MoonSharp.Hosting
{
	/// <summary>
	/// What a <see cref="ScriptHost"/> is created with and keeps for its whole life. Its limits can change: they are
	/// properties of the host.
	/// </summary>
	public sealed class ScriptHostOptions
	{
		/// <summary>The version of the language. Lua 5.5 by default, whatever <see cref="Script.DefaultOptions"/> says.</summary>
		public LuaVersion LanguageVersion { get; set; } = LuaVersion.Lua55;

		/// <summary>The standard library: <see cref="ScriptHost.PortableModules"/> by default.</summary>
		public CoreModules Modules { get; set; } = ScriptHost.PortableModules;

		/// <summary>
		/// Adds the int64 and uint64 modules (docs/int64.md), which only a Lua 5.2 context has: with Lua 5.5 the
		/// host is not created.
		/// </summary>
		public bool Int64 { get; set; }

		/// <summary>Whether scripts can use Luau's syntax (docs/lua-differences.md).</summary>
		public bool Luau { get; set; }

		/// <summary>
		/// Whether validate, load and run take a dump as text (docs/hosting.md, "Precompiled scripts") in place of
		/// source. False by default: nothing checks the code of a dump, and a changed one can end the process, so
		/// a host that passes on text from other people must not set it. A script's own load refuses dumps
		/// either way.
		/// </summary>
		public bool AllowBytecode { get; set; }
	}
}
