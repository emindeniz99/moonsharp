using System;
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
using JsEngine.Debugging;
#endif

namespace JsEngine
{
	public sealed partial class Engine
	{
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
		DebugServer m_Debugger;
		ScriptConsole m_Console;

		// For lines that somebody types while the game runs.
		internal ScriptConsole Console { get { return m_Console ?? (m_Console = new ScriptConsole(this)); } }

		// At the begin of each Tick.
		void LookAtTools()
		{
			if (m_Debugger != null)
				m_Debugger.RunLines();

			if (m_Console != null)
				m_Console.Look();
		}

		// An error that no script caught, for $e.
		internal void NoteError(JsValue error)
		{
			if (m_Console != null)
				m_Console.NoteError(error);
		}


		/// <summary>
		/// Lets a code editor stop the scripts of this engine, step through them and look at their variables: the Debug Adapter Protocol over a socket of this machine. Call it
		/// before the first script is read, and only in development: who can connect can run any code in the game. Until somebody connects, scripts run as fast as without.
		/// While a script is stopped, the thread that called it waits. <see cref="Dispose"/> closes the port. A finished game of Unity has no debugger, and this method
		/// is an exception there, but for the editor, development builds and a tick in Project Settings > JavaScript Engine.
		/// </summary>
		/// <param name="port">The port, 0 for a free one.</param>
		/// <returns>The port.</returns>
		public int StartDebugger(int port = 0)
		{
			Runtime r = Used;

			if (m_Debugger != null)
				throw new InvalidOperationException("the engine has a debugger");

			m_Debugger = new DebugServer(r, port) { Console = Console };
			Print(r);
			return m_Debugger.Port;
		}

		/// <summary>Waits until a code editor has connected and sent its breakpoints, for scripts that run at the start. False: the time is over.</summary>
		public bool WaitForDebugger(int milliseconds) { return m_Debugger != null ? m_Debugger.WaitForClient(milliseconds) : throw new InvalidOperationException("StartDebugger comes first"); }

		internal bool HasDebugger { get { return m_Debugger != null; } }

		// The next engine takes over the server with the editor that is connected, before it reads a script.
		internal void HandDebuggerTo(Engine next)
		{
			if (m_Debugger == null)
				return;

			m_Debugger.Follow(next.Used);
			m_Debugger.Console = next.Console;

			next.m_Debugger = m_Debugger;
			m_Debugger = null;
			next.Print(next.Used);
		}

		bool m_Prints;

		// console.log goes to the editor too.
		void Print(Runtime r)
		{
			if (m_Prints)
				return;

			Action<ConsoleLevel, string> host = r.Console;
			m_Prints = true;

			r.Console = (level, text) =>
			{
				if (host != null)
					host(level, text);

				if (m_Debugger != null)
					m_Debugger.Print(text);
			};
		}

		void CloseDebugger()
		{
			if (m_Debugger != null)
				m_Debugger.Dispose();

			if (m_Console != null)
				m_Console.End();

			m_Debugger = null;
			m_Console = null;
		}
#else
		const string NoTools = "this build has no debugger and no profiler for JavaScript. They are in the editor and in development builds, and with the tick in Project Settings > JavaScript Engine";

		/// <summary>Not in this build.</summary>
		public int StartDebugger(int port = 0)
		{
			throw new NotSupportedException(NoTools);
		}

		/// <summary>Not in this build.</summary>
		public bool WaitForDebugger(int milliseconds) { return false; }

		internal bool HasDebugger { get { return false; } }
		internal void HandDebuggerTo(Engine next) { }
		void CloseDebugger() { }
		void LookAtTools() { }
		internal void NoteError(JsValue error) { }
#endif
	}
}
