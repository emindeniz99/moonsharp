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
		public LocaleLines Own, Names; // Names: of the file with the names, null without it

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
		public List<string> Keys(string start)
		{
			var all = new List<string>();
			var seen = new HashSet<string>();
			var own = new List<string>();

			for (LocaleData d = this; d != null; d = d.Parent)
			{
				own.Clear();
				d.Own?.Keys(start, own);

				foreach (string key in own)
					if (seen.Add(key) && Find(start + key) != null)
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

	// All files that a game gave, with English and with what belongs to no language.
	sealed class Languages
	{
		public readonly Dictionary<string, LocaleData> Locales = new Dictionary<string, LocaleData>();
		public readonly LocaleLines Shared = new LocaleLines(SharedData.Text, 0, SharedData.Text.Length);
		public LocaleLines Tags; // null without tags.txt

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

				if (kind == "names")
					Read(file);
				else if (kind == "tags")
					Tags = new LocaleLines(file, Math.Max(file.IndexOf("\n\n", StringComparison.Ordinal), file.IndexOf("\n\r\n", StringComparison.Ordinal)) + 2, file.Length);
			}
		}

		public static string KindOf(string file)
		{
			if (file != null && file.StartsWith("// " + Head, StringComparison.Ordinal))
				return "script";

			if (file == null || !file.StartsWith(Head, StringComparison.Ordinal))
				throw new ArgumentException("This is no data file of this version of Intl: it has to begin with \"" + Head + "\"");

			int end = file.IndexOfAny(s_Ends, Head.Length);
			return end < 0 ? "" : file.Substring(Head.Length, end - Head.Length);
		}

		static readonly char[] s_Ends = { ' ', '\r', '\n' };

		// The first lines: "JsIntl 1 language tr", the copyright and "=PARENT=NAME NAME", names of locales that are as PARENT. Then the lines of the language, and
		// after "[NAME PARENT]" those of a region.
		void Read(string text)
		{
			LocaleData current = null;
			bool isNames = KindOf(text) == "names";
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
						Locales[name] = current = new LocaleData(name, null);
				}
				else if (c == '=')
					(same = same ?? new List<string>()).Add(LineAt(text, at + 1, next));
				else if (from < 0 && (c == '\n' || c == '\r'))
					from = next;
				else if (c == '[')
				{
					Finish(current, text, from, at, isNames);
					string line = LineAt(text, at + 1, next);
					int space = line.IndexOf(' ');
					string name = line.Substring(0, space);
					LocaleData parent;

					if (!Locales.TryGetValue(line.Substring(space + 1, line.Length - space - 2), out parent))
						throw new ArgumentException("The data file of Intl is damaged at " + line);

					if (!isNames || !Locales.TryGetValue(name, out current))
						Locales[name] = current = new LocaleData(name, parent);

					from = next;
				}
			}

			if (from < 0)
				throw new ArgumentException("The data file of Intl is damaged: it has no lines");

			Finish(current, text, from, text.Length, isNames);

			for (int k = 0; same != null && k < same.Count; k++)
			{
				int equals = same[k].IndexOf('=');
				LocaleData parent = Locales[same[k].Substring(0, equals)];

				foreach (string name in same[k].Substring(equals + 1).Split(' '))
					Locales[name] = parent;
			}
		}

		static void Finish(LocaleData data, string text, int from, int to, bool isNames)
		{
			if (isNames)
				data.Names = new LocaleLines(text, from, to);
			else
				data.Own = new LocaleLines(text, from, to);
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
