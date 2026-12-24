using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// The call stack of a script as lines of a C# stack trace: "  at name () (at chunk:line)". Unity's console makes
	/// a link of the part in the last parentheses.
	/// </summary>
	internal static class ScriptStackTrace
	{
		const int EDGE = 50; // of a longer stack, the first and the last frames: a recursion can have 65,000

		/// <summary>
		/// The lines, or null if there are none. <paramref name="first"/> is the place of an error in a chunk that did not
		/// run, or null.
		/// </summary>
		internal static string Format(Script script, SourceRef first, IList<WatchItem> frames)
		{
			var sb = new StringBuilder();

			if (first != null)
				Append(sb, script, null, first, true);

			for (int i = 0; frames != null && i < frames.Count; i++)
			{
				if (i == EDGE && frames.Count > 2 * EDGE)
				{
					sb.Append("  ... ").Append(frames.Count - 2 * EDGE).Append(" more\n");
					i = frames.Count - EDGE;
				}

				if (frames[i].FrameIndex >= 0) // not a continuation
					Append(sb, script, frames[i].Name, frames[i].Location, frames[i].Address >= 0);
			}

			return sb.Length > 0 ? sb.ToString() : null;
		}

		private static void Append(StringBuilder sb, Script script, string name, SourceRef location, bool isLua)
		{
			// A C# function has the location of its call, and the library's own Lua code is of no use to anyone.
			string at = isLua && location != null && !location.IsClrLocation && location.SourceIdx >= 0
				&& !script.GetSourceCode(location.SourceIdx).IsLibraryCode ? location.FormatLocation(script, true) : null;

			if (isLua && at == null)
				return;

			// "f (local)" is the name of a local function.
			int kind = name != null && name.Length > 0 && name[0] != '<' ? name.IndexOf(" (", System.StringComparison.Ordinal) : -1;
			sb.Append("  at ").Append(kind > 0 ? name.Substring(0, kind) : name ?? "main chunk").Append(" ()");

			if (at != null)
				sb.Append(" (at ").Append(at).Append(')');

			sb.Append('\n');
		}
	}
}
