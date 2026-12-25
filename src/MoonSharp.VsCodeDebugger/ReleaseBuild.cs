#if UNITY_5_3_OR_NEWER && !UNITY_EDITOR && !DEVELOPMENT_BUILD && !MOONSHARP_DEBUG_SERVER
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.VsCodeDebugger
{
	/// <summary>
	/// What a release build of a Unity game has in place of the debug server: the same members, which do nothing. So a game that
	/// starts the server compiles, and its players get no code that reads and changes scripts. The scripting define
	/// MOONSHARP_DEBUG_SERVER brings the server back (docs/debugging.md).
	/// </summary>
	public class MoonSharpVsCodeDebugServer : IDisposable
	{
		static bool s_Logged;

		/// <summary>Does nothing in a release build.</summary>
		public MoonSharpVsCodeDebugServer(int port = 41912) { }

		/// <summary>Null, or what was set. Never called in a release build.</summary>
		public Action<string> Logger { get; set; }

		/// <summary>0: a release build does not listen.</summary>
		public int Port { get { return 0; } }

		/// <summary>Opens no port in a release build, and says so once.</summary>
		public MoonSharpVsCodeDebugServer Start()
		{
			if (!s_Logged)
			{
				s_Logged = true;
				UnityEngine.Debug.Log("MoonSharp: the debug server is not in release builds. Make a development build, or add MOONSHARP_DEBUG_SERVER "
					+ "to the scripting define symbols of the player.");
			}

			return this;
		}

		/// <summary>Does nothing in a release build.</summary>
		public void AttachToScript(Script script, string name, Func<SourceCode, string> sourceFinder = null) { }

		/// <summary>Does nothing in a release build.</summary>
		public void ReplaceAttachedScript(Script previousScript, Script newScript, string name = null, Func<SourceCode, string> sourceFinder = null) { }

		/// <summary>Does nothing in a release build.</summary>
		public void Detach(Script script) { }

		/// <summary>Does nothing in a release build.</summary>
		public void RequestPause(Script script) { }

		/// <summary>Empty in a release build.</summary>
		public IEnumerable<KeyValuePair<int, string>> GetAttachedDebuggersByIdAndName() { return new KeyValuePair<int, string>[0]; }

		/// <summary>Does nothing in a release build.</summary>
		public void Dispose() { }
	}
}
#endif
