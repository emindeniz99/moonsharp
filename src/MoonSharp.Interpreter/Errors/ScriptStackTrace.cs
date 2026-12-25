using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// The call stack of a script as a list, and as lines of a C# stack trace: "  at name () (at chunk:line)". Unity's console
	/// makes a link of the part in the last parentheses.
	/// </summary>
	internal static class ScriptStackTrace
	{
		const int EDGE = 50; // of a longer stack, the first and the last frames: a recursion can have 65,000

		/// <summary>
		/// The calls that a user knows. <paramref name="first"/> is the place of an error in a chunk that did not run, or null.
		/// </summary>
		internal static ScriptStackFrame[] Frames(Script script, ScriptStackFrame first, IList<WatchItem> calls)
		{
			var frames = new List<ScriptStackFrame>();

			if (first != null)
				frames.Add(first);

			for (int i = 0; calls != null && i < calls.Count; i++)
			{
				WatchItem call = calls[i];
				bool isLua = call.Address >= 0;

				// Not a continuation, and the library's own Lua code is of no use to anyone.
				if (call.FrameIndex < 0 || (isLua && !IsUserCode(script, call.Location)))
					continue;

				// A C# function has the location of its call.
				frames.Add(new ScriptStackFrame(FunctionName(call.Name), script, isLua ? call.Location : null));
			}

			return frames.ToArray();
		}

		/// <summary>The name for people: "f (local)" is that of a local function, and only a chunk from a dump gives its name.</summary>
		internal static string FunctionName(string name)
		{
			if (string.IsNullOrEmpty(name) || name[0] == '<')
				return name == Tree.Statements.ChunkStatement.ROOT_NAME ? null : name;

			int kind = name.IndexOf(" (", System.StringComparison.Ordinal);
			return kind > 0 ? name.Substring(0, kind) : name;
		}

		/// <summary>Whether a location is in a chunk of the script, and not in C#, the library or a dynamic expression.</summary>
		internal static bool IsUserCode(Script script, SourceRef location)
		{
			return location != null && !location.IsClrLocation && location.SourceIdx >= 0 && !script.GetSourceCode(location.SourceIdx).IsLibraryCode;
		}

		/// <summary>
		/// The lines, or null if there are none.
		/// </summary>
		internal static string Format(Script script, IReadOnlyList<ScriptStackFrame> frames)
		{
			var sb = new StringBuilder();

			for (int i = 0; i < frames.Count; i++)
			{
				if (i == EDGE && frames.Count > 2 * EDGE)
				{
					sb.Append("  ... ").Append(frames.Count - 2 * EDGE).Append(" more\n");
					i = frames.Count - EDGE;
				}

				string chunk = frames[i].ChunkName;
				sb.Append("  at ").Append(frames[i].ToString(chunk == null ? null : SourceRef.ShownName(script, chunk))).Append('\n');
			}

			return sb.Length > 0 ? sb.ToString() : null;
		}
	}
}
