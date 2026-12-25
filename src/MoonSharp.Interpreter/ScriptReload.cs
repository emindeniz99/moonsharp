using System;
using System.Collections.Generic;
using System.Text;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// What <see cref="Script.Reload(string)"/> did. docs/script-reload.md says what stays and what changes.
	/// </summary>
	public sealed class ScriptReload
	{
		readonly List<string> m_Kept = new List<string>();

		internal ScriptReload(string file)
		{
			File = file;
		}

		/// <summary>
		/// The name of the file.
		/// </summary>
		public string File { get; private set; }

		/// <summary>
		/// How many functions have another text now.
		/// </summary>
		public int Functions { get; internal set; }

		/// <summary>
		/// How many statements at the top of the file ran.
		/// </summary>
		public int Statements { get; internal set; }

		/// <summary>
		/// How many fields were set in tables that were there.
		/// </summary>
		public int Fields { get; internal set; }

		/// <summary>
		/// What stays as the old text had it, one line each with the place in the file. Empty when nothing does.
		/// </summary>
		public IReadOnlyList<string> Kept { get { return m_Kept; } }

		internal void Keep(string note)
		{
			if (!m_Kept.Contains(note))
				m_Kept.Add(note);
		}

		/// <summary>
		/// "enemy.lua: 2 functions, 1 statement and 0 fields changed", and a line for each of <see cref="Kept"/>.
		/// </summary>
		public override string ToString()
		{
			StringBuilder text = new StringBuilder(File).Append(": ").Append(Count(Functions, "function")).Append(", ").Append(Count(Statements, "statement"))
				.Append(" and ").Append(Count(Fields, "field")).Append(" changed");

			foreach (string note in m_Kept)
				text.Append('\n').Append(note);

			return text.ToString();
		}

		static string Count(int count, string what)
		{
			return count.ToString() + " " + what + (count == 1 ? "" : "s");
		}

		/// <summary>
		/// The scripts that have loaded a file with <see cref="ScriptOptions.HotReload"/> and are alive, for a tool that sees that a file
		/// was saved. None in a build without this feature.
		/// </summary>
		public static Script[] GetScripts()
		{
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
			return Execution.Reload.HotFiles.Scripts;
#else
			return new Script[0];
#endif
		}

		/// <summary>
		/// The names of the files of <paramref name="script"/> that <see cref="Script.Reload(string)"/> takes.
		/// </summary>
		public static string[] GetFiles(Script script)
		{
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
			return script.HotFiles != null ? script.HotFiles.Names : new string[0];
#else
			return new string[0];
#endif
		}
	}
}
