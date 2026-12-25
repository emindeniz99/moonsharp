using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The lines of one locale, key=value, sorted by their keys. A region has only what differs from its parent.
	sealed class LocaleLines
	{
		readonly string m_Text;
		readonly int m_Start, m_End;
		int[] m_Lines; // where each begins; made when it is first asked for something

		public LocaleLines(string text, int start, int end)
		{
			m_Text = text;
			m_Start = start;
			m_End = end;
		}

		// Null: no such line.
		public string Find(string key)
		{
			if (m_Lines == null)
				m_Lines = Lines();

			int low = 0, high = m_Lines.Length - 1;

			while (low <= high)
			{
				int middle = low + high >> 1, order = Compare(key, m_Lines[middle]);

				if (order == 0)
				{
					int from = m_Lines[middle] + key.Length + 1;
					return m_Text.Substring(from, EndOf(from) - from);
				}

				if (order < 0)
					high = middle - 1;
				else
					low = middle + 1;
			}

			return null;
		}

		int Compare(string key, int line)
		{
			for (int k = 0; ; k++)
			{
				char c = m_Text[line + k];

				if (c == '=')
					return k == key.Length ? 0 : 1;

				if (k == key.Length || key[k] != c)
					return k == key.Length ? -1 : key[k] - c;
			}
		}

		// Without the \r that Git can put there on Windows.
		int EndOf(int from)
		{
			int end = m_Text.IndexOf('\n', from);

			if (end < 0)
				end = m_Text.Length;

			return end > from && m_Text[end - 1] == '\r' ? end - 1 : end;
		}

		int[] Lines()
		{
			int count = 0;

			for (int at = m_Start; at < m_End; at = Next(at))
				if (m_Text[at] > ' ')
					count++;

			var lines = new int[count];
			count = 0;

			for (int at = m_Start; at < m_End; at = Next(at))
				if (m_Text[at] > ' ')
					lines[count++] = at;

			return lines;
		}

		int Next(int at)
		{
			at = m_Text.IndexOf('\n', at);
			return at < 0 ? m_End : at + 1;
		}

		// All keys that begin with start, without it.
		public void Keys(string start, List<string> into)
		{
			if (m_Lines == null)
				m_Lines = Lines();

			foreach (int line in m_Lines)
				if (string.CompareOrdinal(m_Text, line, start, 0, start.Length) == 0)
					into.Add(m_Text.Substring(line + start.Length, m_Text.IndexOf('=', line) - line - start.Length));
		}
	}

	// A locale that there is data for: tr, de-CH.
	sealed class LocaleData
	{
		public readonly string Name;
		public readonly LocaleData Parent;
		public LocaleLines Own, Names, Calendars; // Names and Calendars: of the files with these, null without them

		public LocaleData(string name, LocaleData parent)
		{
			Name = name;
			Parent = parent;
		}

		// Null: there is none. An empty line says that a region does not have what its parent has.
		public string Find(string key)
		{
			for (LocaleData d = this; d != null; d = d.Parent)
			{
				string found = d.Own?.Find(key);

				if (found != null)
					return found.Length == 0 ? null : found;
			}

			return null;
		}

		// All keys that begin with start, without it: those of a region first, then what it has from its parents.
		public List<string> Keys(string start, bool ofCalendars = false)
		{
			var all = new List<string>();
			var seen = new HashSet<string>();
			var own = new List<string>();

			for (LocaleData d = this; d != null; d = d.Parent)
			{
				own.Clear();
				(ofCalendars ? d.Calendars : d.Own)?.Keys(start, own);

				foreach (string key in own)
					if (seen.Add(key) && (ofCalendars ? FindCalendar(start + key) : Find(start + key)) != null)
						all.Add(key);
			}

			return all;
		}

		// The parts between the lines |, or null.
		public string[] Parts(string key) { return Find(key)?.Split('|'); }

		// Of the forms l, s and n of a line the one that is asked for, or the next wider one: a file has each only once.
		public string Find(string before, char width, string after)
		{
			string found = null;

			if (width == 'n')
				found = Find(before + "n." + after);

			if (found == null && width != 'l')
				found = Find(before + "s." + after);

			return found ?? Find(before + "l." + after);
		}

		public string FindCalendar(string key)
		{
			for (LocaleData d = this; d != null; d = d.Parent)
			{
				string found = d.Calendars?.Find(key);

				if (found != null)
					return found.Length == 0 ? null : found;
			}

			return null;
		}

		public string FindName(string key)
		{
			for (LocaleData d = this; d != null; d = d.Parent)
			{
				string found = d.Names?.Find(key);

				if (found != null)
					return found.Length == 0 ? null : found;
			}

			return null;
		}

		public string FindName(string before, char width, string after)
		{
			string found = null;

			if (width == 'n')
				found = FindName(before + "n." + after);

			if (found == null && width != 'l')
				found = FindName(before + "s." + after);

			return found ?? FindName(before + "l." + after);
		}

		// "text|one:..|other:..": the form for a category, or that for "other".
		public static string Form(string forms, string category)
		{
			return Labelled(forms, category) ?? Labelled(forms, "other");
		}

		// What follows "label:" at the start of one of the parts between |, or null.
		public static string Labelled(string parts, string label)
		{
			for (int at = 0; parts != null && at >= 0; at = parts.IndexOf('|', at) + 1)
			{
				if (string.CompareOrdinal(parts, at, label, 0, label.Length) == 0 && at + label.Length < parts.Length && parts[at + label.Length] == ':')
				{
					int from = at + label.Length + 1, end = parts.IndexOf('|', from);
					return parts.Substring(from, (end < 0 ? parts.Length : end) - from);
				}

				if (parts.IndexOf('|', at) < 0)
					break;
			}

			return null;
		}
	}

	// What a language says about one calendar: the lines g. for the Gregorian one, and for another its own ones, then those of all others but the Gregorian one, then those.
	sealed class CalendarData
	{
		public readonly LocaleData Data;
		public readonly string Name;
		readonly LocaleLines m_Iso; // iso8601 has the same patterns in all languages, and they are in the module
		readonly string m_Letter;

		public static readonly string[] Names = { "gregory", "iso8601", "buddhist", "japanese", "roc" };
		// The days since 1970 on which the Japanese eras began, from Meiji on: 1868-10-23, 1912-07-30, 1926-12-25, 1989-01-08 and 2019-05-01.
		static readonly int[] s_Eras = { -36959, -20974, -15713, 6947, 18017 }, s_FirstYears = { 1868, 1912, 1926, 1989, 2019 };

		public CalendarData(LocaleData data, string name, LocaleLines shared)
		{
			Data = data;
			Name = name;
			m_Iso = name == "iso8601" ? shared : null;
			m_Letter = name == "buddhist" ? "b." : name == "japanese" ? "j." : name == "roc" ? "r." : null;
		}

		public static bool Has(LocaleData data, string name) { return Array.IndexOf(Names, name) >= 0 && (name[0] == 'g' || name[0] == 'i' || data.FindCalendar("n.date") != null); }

		// Without the Gregorian ones: a pattern that is not there must not come from another calendar.
		public string FindPattern(string key) { return m_Iso != null ? m_Iso.Find("i." + key) : m_Letter != null ? Data.FindCalendar(m_Letter + key) ?? Data.FindCalendar("n." + key) : Data.Find("g." + key); }

		public string Find(string key) { return FindPattern(key) ?? Data.Find("g." + key); }

		public string[] Parts(string key) { return Find(key)?.Split('|'); }

		public List<string> Keys(string start)
		{
			if (m_Letter == null && m_Iso == null)
				return Data.Keys("g." + start);

			var all = new List<string>();

			if (m_Iso != null)
			{
				m_Iso.Keys("i." + start, all);
				return all;
			}

			all = Data.Keys("n." + start, true);

			foreach (string key in Data.Keys(m_Letter + start, true))
				if (!all.Contains(key))
					all.Add(key);

			return all;
		}

		// The name of an era, whose number and year CountYear gave.
		public string EraName(string width, int era)
		{
			if (Name != "japanese")
				return Parts("G" + width)[Name == "buddhist" ? 0 : era];

			return era < 2 ? Data.Parts("g.G" + width)[era] : Parts("G" + width)[era - 2];
		}

		// From a year of the Gregorian calendar, where 0 is the one before 1. Before Meiji there are its eras in Japan too.
		public int CountYear(int year, int days, out int era)
		{
			switch (Name)
			{
				case "buddhist":
					era = 0;
					return year + 543;
				case "roc":
					era = year > 1911 ? 1 : 0;
					return era == 1 ? year - 1911 : 1912 - year;
				case "japanese":
					for (int k = s_Eras.Length - 1; k >= 0; k--)
						if (days >= s_Eras[k])
						{
							era = k + 2;
							return year - s_FirstYears[k] + 1;
						}

					break;
			}

			era = year > 0 ? 1 : 0;
			return year > 0 ? year : 1 - year;
		}

		// In Japanese a year of an era is written without zeros and in usual digits, and the first one has a name: 令和元年.
		public bool HasFirstYear(string pattern) { return Name == "japanese" && pattern.IndexOf('年') >= 0 && (Data.Name == "ja" || Data.Name.StartsWith("ja-", StringComparison.Ordinal)); }
	}

	// All files that a game gave, with English and with what belongs to no language.
	sealed class Languages
	{
		public readonly Dictionary<string, LocaleData> Locales = new Dictionary<string, LocaleData>();
		public readonly LocaleLines Shared = new LocaleLines(SharedData.Text, 0, SharedData.Text.Length);
		public LocaleLines Tags, Zones; // null without tags.txt and zone-names.txt
		public bool HasCalendars;

		public const string Head = "JsIntl 1 ";

		// The host gives them once: what is wrong with one is its mistake and an exception.
		public Languages(string[] files)
		{
			Read(EnglishData.Text);

			foreach (string file in files)
				if (KindOf(file) == "language")
					Read(file);

			foreach (string file in files)
			{
				string kind = KindOf(file);

				if (kind == "names" || kind == "calendars")
					Read(file);
				else if (kind == "tags")
					Tags = LinesOf(file);
				else if (kind == "zones")
					Zones = LinesOf(file);
			}
		}

		// Those of a file that belongs to no language.
		static LocaleLines LinesOf(string file) { return new LocaleLines(file, Math.Max(file.IndexOf("\n\n", StringComparison.Ordinal), file.IndexOf("\n\r\n", StringComparison.Ordinal)) + 2, file.Length); }

		public static string KindOf(string file)
		{
			if (file != null && file.StartsWith("// " + Head, StringComparison.Ordinal))
				return "script";

			if (file == null || !file.StartsWith(Head, StringComparison.Ordinal))
				throw new ArgumentException("This is no data file of this version of Intl: it has to begin with \"" + Head + "\"");

			int end = file.IndexOfAny(s_Ends, Head.Length);
			return end < 0 ? "" : file.Substring(Head.Length, end - Head.Length);
		}

		// Of the texts in TypeScript, Script/shared.ts.
		public static bool IsShared(string script) { return script.StartsWith("// " + Head + "shared", StringComparison.Ordinal); }

		static readonly char[] s_Ends = { ' ', '\r', '\n' };

		// The first lines: "JsIntl 1 language tr", the copyright and "=PARENT=NAME NAME", names of locales that are as PARENT. Then the lines of the language, and
		// after "[NAME PARENT]" those of a region.
		void Read(string text)
		{
			LocaleData current = null;
			string kind = KindOf(text);
			int from = -1;
			List<string> same = null;

			for (int at = 0, next; at < text.Length; at = next)
			{
				next = text.IndexOf('\n', at);
				next = next < 0 ? text.Length : next + 1;
				char c = text[at];

				if (at == 0)
				{
					string name = LineAt(text, at, next);
					name = name.Substring(name.LastIndexOf(' ') + 1);

					if (!Locales.TryGetValue(name, out current))
					{
						if (kind != "language")
							throw new ArgumentException("Intl got the " + kind + " of " + name + ", and needs the language file " + name + ".txt too");

						Locales[name] = current = new LocaleData(name, null);
					}
				}
				else if (c == '=')
					(same = same ?? new List<string>()).Add(LineAt(text, at + 1, next));
				else if (from < 0 && (c == '\n' || c == '\r'))
					from = next;
				else if (c == '[')
				{
					Finish(current, text, from, at, kind);
					string line = LineAt(text, at + 1, next);
					int space = line.IndexOf(' ');
					string name = line.Substring(0, space);
					LocaleData parent;

					if (!Locales.TryGetValue(line.Substring(space + 1, line.Length - space - 2), out parent))
						throw new ArgumentException("The data file of Intl is damaged at " + line);

					if (kind == "language" || !Locales.TryGetValue(name, out current))
						Locales[name] = current = new LocaleData(name, parent);

					from = next;
				}
			}

			if (from < 0)
				throw new ArgumentException("The data file of Intl is damaged: it has no lines");

			Finish(current, text, from, text.Length, kind);

			for (int k = 0; same != null && k < same.Count; k++)
			{
				int equals = same[k].IndexOf('=');
				LocaleData parent = Locales[same[k].Substring(0, equals)];

				foreach (string name in same[k].Substring(equals + 1).Split(' '))
					Locales[name] = parent;
			}
		}

		void Finish(LocaleData data, string text, int from, int to, string kind)
		{
			var lines = new LocaleLines(text, from, to);

			if (kind == "names")
				data.Names = lines;
			else if (kind == "calendars")
			{
				data.Calendars = lines;
				HasCalendars = true;
			}
			else
				data.Own = lines;
		}

		static string LineAt(string text, int from, int next)
		{
			while (next > from && text[next - 1] <= ' ')
				next--;

			return text.Substring(from, next - from);
		}

		// Which of the lines "prefix.VALUE=A B C" has the word: VALUE, or null.
		public string GroupOf(string prefix, string word)
		{
			List<string> groups;

			if (!m_Groups.TryGetValue(prefix, out groups))
				Shared.Keys(prefix, m_Groups[prefix] = groups = new List<string>());

			foreach (string group in groups)
				if (HasWord(Shared.Find(prefix + group), word))
					return group;

			return null;
		}

		readonly Dictionary<string, List<string>> m_Groups = new Dictionary<string, List<string>>();

		static bool HasWord(string words, string word)
		{
			for (int at = words.IndexOf(word, StringComparison.Ordinal); at >= 0; at = words.IndexOf(word, at + 1, StringComparison.Ordinal))
				if ((at == 0 || words[at - 1] == ' ') && (at + word.Length == words.Length || words[at + word.Length] == ' '))
					return true;

			return false;
		}
	}
}
