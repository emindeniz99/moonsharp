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
				SourceText text = TextOrNull;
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
				SourceText text = TextOrNull;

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

		// Either the text or, when the chunk holds it, a weak reference to it.
		private object m_Text;

		/// <summary>
		/// The text, or null when it went with its chunk. It is there while <see cref="HoldsText"/>.
		/// </summary>
		internal SourceText TextOrNull
		{
			get
			{
				object text = Volatile.Read(ref m_Text);
				return text as SourceText ?? (SourceText)((WeakReference)text).Target;
			}
		}

		internal bool HoldsText
		{
			get { return Volatile.Read(ref m_Text) is SourceText; }
		}

		/// <summary>
		/// Makes this object hold the text, when it still exists, or leaves that to the chunk. A text without a chunk stays
		/// here: it is that of a load that runs, or of a library function that nobody has called yet.
		/// </summary>
		internal void HoldText(bool hold)
		{
			SourceText text = TextOrNull;

			if (text == null || HoldsText == hold || (!hold && text.Chunk == null))
				return;

			text.IsHeldBySource = hold;
			Volatile.Write(ref m_Text, hold ? (object)text : new WeakReference(text));
		}

		/// <summary>
		/// Forgets the text of a chunk that did not compile.
		/// </summary>
		internal void DropText()
		{
			Volatile.Write(ref m_Text, new WeakReference(null));
		}

		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		public Script OwnerScript { get; private set; }

		// A library function that is C in Lua and Lua here: require. Its lines are not for a user's eyes.
		internal bool IsLibraryCode;

		// Read by LoadFile: see Lexer.File.
		internal bool IsFile;
		// The text is what stands for a dump.
		internal bool IsDump;

		/// <summary>
		/// Gets the source identifier inside a script
		/// </summary>
		public int SourceID { get; private set; }

		/// <summary>The places that can have a breakpoint, for a debugger.</summary>
		internal List<SourceRef> Places()
		{
			SourceText text = TextOrNull;
			ByteCode chunk = text != null ? text.Chunk : null;
			return chunk != null ? chunk.Places() : new List<SourceRef>();
		}

		internal SourceCode(string name, string code, int sourceID, Script ownerScript)
		{
			Name = name;
			m_Text = new SourceText(code) { IsHeldBySource = true };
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
		// A string, or its characters as bytes (Pack). A string that was made of them again stays as long as someone has it.
		private object m_Code;
		private WeakReference m_Made;
		private byte[] m_Bytes; // while it is loaded
		private bool m_IsAscii;

		internal SourceText(string code)
		{
			m_Code = code;
		}

		internal string Code
		{
			get
			{
				object code = Volatile.Read(ref m_Code);
				string text = code as string;

				if (text != null)
					return text;

				lock (this) // two threads get the same string: a debugger can ask on its own
				{
					text = m_Made != null ? (string)m_Made.Target : null;

					if (text == null)
					{
						text = Encoding.UTF8.GetString((byte[])code);
						m_Made = new WeakReference(text);
					}

					return text;
				}
			}
		}

		/// <summary>
		/// The text for the lexer (<see cref="ToBytes"/>), until <see cref="Pack"/> or <see cref="DropBytes"/>.
		/// </summary>
		internal byte[] Bytes()
		{
			return m_Bytes = ToBytes((string)m_Code, out m_IsAscii);
		}

		internal void DropBytes()
		{
			m_Bytes = null;
		}

		/// <summary>
		/// Holds a text of ASCII characters as its bytes from now on. After a load only a debugger or a host asks for it.
		/// Returns how many bytes less that is.
		/// </summary>
		internal long Pack()
		{
			byte[] bytes = m_Bytes ?? Bytes(); // no lexer has read the text of bytecode (ScriptCache)
			DropBytes();

			if (!m_IsAscii || bytes.Length < 64)
				return 0;

			Volatile.Write(ref m_Code, bytes);
			return MemoryMeter.StringBytes(bytes.Length) - MemoryMeter.ArrayBytes - bytes.Length;
		}

		/// <summary>
		/// A byte for each character, 128 for one that is not ASCII.
		/// </summary>
		internal static byte[] ToBytes(string code, out bool isAscii)
		{
			byte[] bytes = new byte[code.Length];
			isAscii = true;

			for (int done = 0, end; done < code.Length; done = end)
			{
				// Each part has room for three bytes a character, the most there can be: so one pass is enough to see whether all are
				// ASCII. With two, or with Encoding.ASCII, which is slow on Mono, a load took 1.4 and 2.7% longer.
				int part = Math.Min((code.Length - done) / 3, 4096);
				end = part > 16 ? done + part : code.Length;

				if (part > 16 && Encoding.UTF8.GetBytes(code, done, part, bytes, done) == part)
					continue;

				for (int k = done; k < end; k++)
				{
					char c = code[k];
					isAscii &= c < 128;
					bytes[k] = c < 128 ? (byte)c : (byte)128;
				}
			}

			return bytes;
		}

		internal string[] Lines;

		// The code; null while it is made.
		internal ByteCode Chunk;

		// What the Script counts for this text (Script.MemoryLimit).
		internal long ChargedBytes;
		internal bool IsHeldBySource;
	}
}
