using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Debugging
{
	/// <summary>
	/// Class representing the source code of a given script
	/// </summary>
	public class SourceCode : IScriptPrivateResource
	{
		/// <summary>
		/// Gets the name of the source code
		/// </summary>
		public string Name { get; private set; }
		/// <summary>
		/// Gets the source code as a string
		/// </summary>
		/// <remarks>
		/// The functions of the chunk hold the text, and so does the <see cref="Script"/> while a debugger is attached.
		/// When nothing does any more it is empty.
		/// </remarks>
		public string Code
		{
			get
			{
				SourceText text = Text;
				return text != null ? text.Code : "";
			}
		}
		/// <summary>
		/// Gets the source code lines. The first one names the chunk, so that the others stand at their line number.
		/// </summary>
		public string[] Lines
		{
			get
			{
				SourceText text = Text;

				if (text == null)
					return new[] { FirstLine, "" };

				string[] lines = Volatile.Read(ref text.Lines);

				if (lines == null)
				{
					// Split when someone asks: a debugger, perhaps on a thread of its own, or a snippet. A load does not.
					lock (text)
					{
						lines = text.Lines ?? SplitLines(text);
						Volatile.Write(ref text.Lines, lines);
					}
				}

				return lines;
			}
		}

		// Either the text or, when others hold it, a weak reference to it.
		private object m_Text;

		internal SourceText Text
		{
			get
			{
				object text = Volatile.Read(ref m_Text);
				return text as SourceText ?? (SourceText)((WeakReference)text).Target;
			}
		}

		/// <summary>
		/// Whether this object keeps the text, which is there when this is set, alive.
		/// </summary>
		internal bool HoldsText
		{
			get { return m_Text is SourceText; }
			set
			{
				SourceText text = Text;
				text.IsHeldBySource = value;
				Volatile.Write(ref m_Text, value ? (object)text : new WeakReference(text));
			}
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		public Script OwnerScript { get; private set; }

		// A library function that is C in Lua and Lua here: require. Its lines are not for a user's eyes.
		internal bool IsLibraryCode;
		/// <summary>
		/// Gets the source identifier inside a script
		/// </summary>
		public int SourceID { get; private set; }

		internal List<SourceRef> Refs
		{
			get
			{
				SourceText text = Text;
				return text != null ? text.Refs : new List<SourceRef>();
			}
		}

		internal SourceCode(string name, string code, int sourceID, Script ownerScript)
		{
			Name = name;
			m_Text = new SourceText { Code = code, IsHeldBySource = true };
			OwnerScript = ownerScript;
			SourceID = sourceID;
		}

		private string FirstLine
		{
			get { return string.Format("-- Begin of chunk : {0} ", Name); }
		}

		private string[] SplitLines(SourceText text)
		{
			string first = FirstLine;
			string code = text.Code;
			int count = 2;

			for (int i = code.IndexOf('\n'); i >= 0; i = code.IndexOf('\n', i + 1))
				count++;

			// Counted before they are made (Script.MemoryLimit): the array, and each line as a string, without
			// the line breaks.
			OwnerScript.ChargeLines(this, text, Execution.VM.MemoryMeter.ArrayBytes + (8L + 24) * count
				+ 2L * (code.Length - (count - 2) + first.Length));

			string[] lines = new string[count];
			lines[0] = first;
			int start = 0;

			for (int n = 1; n < count; n++)
			{
				int end = n == count - 1 ? code.Length : code.IndexOf('\n', start);
				lines[n] = code.Substring(start, end - start);
				start = end + 1;
			}

			return lines;
		}

		/// <summary>
		/// Gets the code snippet represented by a source ref
		/// </summary>
		/// <param name="sourceCodeRef">The source code reference.</param>
		/// <returns></returns>
		public string GetCodeSnippet(SourceRef sourceCodeRef)
		{
			string[] lines = Lines;

			if (sourceCodeRef.ToLine >= lines.Length)
				return ""; // the text is gone

			if (sourceCodeRef.FromLine == sourceCodeRef.ToLine)
			{
				int from = AdjustStrIndex(lines[sourceCodeRef.FromLine], sourceCodeRef.FromChar);
				int to = AdjustStrIndex(lines[sourceCodeRef.FromLine], sourceCodeRef.ToChar);
				return lines[sourceCodeRef.FromLine].Substring(from, to - from);
			}

			StringBuilder sb = new StringBuilder();

			for (int i = sourceCodeRef.FromLine; i <= sourceCodeRef.ToLine; i++)
			{
				if (i == sourceCodeRef.FromLine)
				{
					int from = AdjustStrIndex(lines[i], sourceCodeRef.FromChar);
					sb.Append(lines[i].Substring(from));
				}
				else if (i == sourceCodeRef.ToLine)
				{
					int to = AdjustStrIndex(lines[i], sourceCodeRef.ToChar);
					sb.Append(lines[i].Substring(0, to + 1));
				}
				else
				{
					sb.Append(lines[i]);
				}
			}

			return sb.ToString();
		}

		private int AdjustStrIndex(string str, int loc)
		{
			return Math.Max(Math.Min(str.Length, loc), 0);
		}
	}

	/// <summary>
	/// The text of a chunk and its positions, which can have breakpoints.
	/// </summary>
	internal sealed class SourceText
	{
		internal string Code;
		internal string[] Lines;

		// The code; null while it is made.
		internal ByteCode Chunk;
		internal readonly List<SourceRef> Refs = new List<SourceRef>();

		// What the Script counts for this text (Script.MemoryLimit).
		internal long ChargedBytes;
		internal bool IsHeldBySource;
	}
}
