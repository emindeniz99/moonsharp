using System;
using System.Collections.Generic;

namespace JsEngine
{
	/// <summary>
	/// Time zones with names, such as Europe/Paris, for the modules that need them: <c>JsTemporal.With(JsZones.Read(zones.text))</c>. Without them there are UTC and fixed offsets. One object can serve
	/// several engines.
	/// </summary>
	public abstract class JsZones
	{
		internal JsZones() { }

		/// <summary>
		/// The zones of <see cref="TimeZoneInfo"/>: for a server with .NET. Not for Unity, where some devices have none: a Mac did not know Europe/Istanbul. .NET rounds offsets to minutes, which matters for some
		/// before 1972.
		/// </summary>
		public static JsZones OfSystem { get { return new SystemZones(); } }

		/// <summary>All zones of the world from zones.txt of this module, the same on every device. An ArgumentException if the text is damaged or of another version.</summary>
		public static JsZones Read(string text)
		{
			if (text == null)
				throw new ArgumentNullException(nameof(text));

			const string first = "JsEngine zones 1 ";
			int at = text.IndexOf('\n') + 1;

			if (at < first.Length + 8 || !text.StartsWith(first, StringComparison.Ordinal))
				throw new ArgumentException("this is no zones.txt of this version", nameof(text));

			// The sum is after the first words, and over what comes after the first line. A new end of the lines would change it.
			uint sum = 2166136261;
			int count = 0;

			for (int k = at; k < text.Length; k++)
			{
				sum = unchecked((sum ^ text[k]) * 16777619);

				if (text[k] == '\n')
					count++;
			}

			if (string.CompareOrdinal(text, first.Length, sum.ToString("x8"), 0, 8) != 0)
				throw new ArgumentException("zones.txt is damaged: its sum is another one", nameof(text));

			var lines = new int[count];

			for (int k = 0; k < count; k++, at = text.IndexOf('\n', at) + 1)
				lines[k] = at;

			return new FileZones(text, lines);
		}

		// The zone with this name in any capitals, or null.
		internal abstract ZoneRules Find(string name);

		// The names of all that are no other name of one of them, for Intl.supportedValuesOf. TimeZoneInfo has no list that is the same everywhere.
		internal virtual void AddNames(List<string> all) { }

		// Behind "The time zone 'x' is not known": why, and what the game can do. zones: what it has given, or null.
		internal static string Advice(JsZones zones)
		{
			if (zones is FileZones)
				return ": zones.txt does not have it";

			return (zones == null ? ": the game has given no zones with names" : ": TimeZoneInfo of this device does not have it") + ". Add the file zones.txt to the game, and JsZones.Read(text) where the engine is made";
		}
	}

	// Two classes, so that a game that never names one of them does not have it.
	sealed class SystemZones : JsZones
	{
		// A name that could be a file somewhere else does not come to the system.
		internal override ZoneRules Find(string name) { return name.Length <= 64 && name.IndexOf('.') < 0 ? SystemZone.Find(ZoneRules.NameOf(name)) : null; }
	}

	sealed class FileZones : JsZones
	{
		readonly string m_Text;
		readonly int[] m_Lines; // where each begins

		public FileZones(string text, int[] lines)
		{
			m_Text = text;
			m_Lines = lines;
		}

		internal override ZoneRules Find(string name)
		{
			int line = LineOf(name, 0, name.Length);

			if (line < 0)
				return null;

			string id = m_Text.Substring(line, name.Length), primary = id;
			int at = line + name.Length, end = m_Text.IndexOf('\n', at);

			if (m_Text[at] == '>')
			{
				primary = m_Text.Substring(at + 1, end - at - 1);
				at = LineOf(primary, 0, primary.Length) + primary.Length;
				end = m_Text.IndexOf('\n', at);
			}

			// Europe/Oslo=@Europe/Berlin
			if (m_Text[at + 1] == '@')
				at = LineOf(m_Text, at + 2, end - at - 2) + end - at - 2;

			return new FileZone(id, primary, m_Text, at + 1);
		}

		internal override void AddNames(List<string> all)
		{
			foreach (int line in m_Lines)
			{
				int end = m_Text.IndexOfAny(s_Ends, line);

				if (m_Text[end] == '=')
					all.Add(m_Text.Substring(line, end - line));
			}
		}

		static readonly char[] s_Ends = { '=', '>' };

		// The line of the name that is in s, or -1. They are in the order of the names in capitals, as OrdinalIgnoreCase compares.
		int LineOf(string s, int start, int length)
		{
			int from = 0, to = m_Lines.Length;

			while (from < to)
			{
				int middle = (from + to) / 2, line = m_Lines[middle], end = line;

				while (m_Text[end] != '=' && m_Text[end] != '>')
					end++;

				int both = Math.Min(end - line, length), order = string.Compare(m_Text, line, s, start, both, StringComparison.OrdinalIgnoreCase);

				if (order == 0)
					order = end - line - length;

				if (order == 0)
					return line;

				if (order < 0)
					from = middle + 1;
				else
					to = middle;
			}

			return -1;
		}
	}
}
