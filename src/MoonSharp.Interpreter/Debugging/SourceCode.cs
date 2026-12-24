using System;
using System.Collections.Generic;
using System.Text;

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
		public string Code { get; private set; }
		/// <summary>
		/// Gets the source code lines.
		/// </summary>
		public string[] Lines
		{
			get
			{
				// Split when someone asks: a debugger or a message with a snippet. A load does not.
				if (m_Lines == null)
				{
					string first = string.Format("-- Begin of chunk : {0} ", Name);
					int count = 2;

					for (int i = Code.IndexOf('\n'); i >= 0; i = Code.IndexOf('\n', i + 1))
						count++;

					// Counted before they are made (Script.MemoryLimit): the array, and each line as a string, without
					// the line breaks.
					OwnerScript.ChargeSource(this, Execution.VM.MemoryMeter.ArrayBytes + (8L + 24) * count
						+ 2L * (Code.Length - (count - 2) + first.Length));

					string[] lines = new string[count];
					lines[0] = first;
					int start = 0;

					for (int n = 1; n < count; n++)
					{
						int end = n == count - 1 ? Code.Length : Code.IndexOf('\n', start);
						lines[n] = Code.Substring(start, end - start);
						start = end + 1;
					}

					m_Lines = lines;
				}

				return m_Lines;
			}
		}

		string[] m_Lines;

		// What the Script counts for this source (Script.MemoryLimit).
		internal long ChargedBytes;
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

		internal List<SourceRef> Refs { get; private set; }

		/// <summary>
		/// Lets go of the positions of a chunk that did not compile. The Script keeps its text.
		/// </summary>
		internal void DropRefs()
		{
			Refs = new List<SourceRef>();
		}

		internal SourceCode(string name, string code, int sourceID, Script ownerScript)
		{
			Refs = new List<SourceRef>();

			Name = name;
			Code = code;

			OwnerScript = ownerScript;
			SourceID = sourceID;
		}

		/// <summary>
		/// Gets the code snippet represented by a source ref
		/// </summary>
		/// <param name="sourceCodeRef">The source code reference.</param>
		/// <returns></returns>
		public string GetCodeSnippet(SourceRef sourceCodeRef)
		{
			if (sourceCodeRef.FromLine == sourceCodeRef.ToLine)
			{
				int from = AdjustStrIndex(Lines[sourceCodeRef.FromLine], sourceCodeRef.FromChar);
				int to = AdjustStrIndex(Lines[sourceCodeRef.FromLine], sourceCodeRef.ToChar);
				return Lines[sourceCodeRef.FromLine].Substring(from, to - from);
			}

			StringBuilder sb = new StringBuilder();

			for (int i = sourceCodeRef.FromLine; i <= sourceCodeRef.ToLine; i++)
			{
				if (i == sourceCodeRef.FromLine)
				{
					int from = AdjustStrIndex(Lines[i], sourceCodeRef.FromChar);
					sb.Append(Lines[i].Substring(from));
				}
				else if (i == sourceCodeRef.ToLine)
				{
					int to = AdjustStrIndex(Lines[i], sourceCodeRef.ToChar);
					sb.Append(Lines[i].Substring(0, to + 1));
				}
				else
				{
					sb.Append(Lines[i]);
				}
			}

			return sb.ToString();
		}

		private int AdjustStrIndex(string str, int loc)
		{
			return Math.Max(Math.Min(str.Length, loc), 0);
		}
	}
}
