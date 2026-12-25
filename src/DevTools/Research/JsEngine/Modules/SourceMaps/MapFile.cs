using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// A source map: https://tc39.es/ecma426. Its text stays as it is, and what a search needs is read from it: a map can have a million places, of which an error asks for ten.
	sealed class MapFile : SourceMap
	{
		const int Apart = 64; // places between two marks
		const int MostNames = 10000000; // letters in the names of all files: a long sourceRoot stands before each

		// One of the maps that a map consists of; most have one.
		sealed class Part
		{
			public int Line, Column; // where it begins in the code that runs
			public int FirstFile, FileCount;
			public int[] Names, Contents; // where the strings are in the JSON, -1 for none
			public string Text; // with the mappings
			public int From; // where they begin in it
			public readonly Rows<Cursor> Marks = new Rows<Cursor>(); // what is known before each 64th place
		}

		// A walk through the mappings: each place says how much further each number is than in the place before.
		struct Cursor
		{
			public int At; // -1: the text is broken
			public int Line, Column, File, FileLine, FileColumn, Name; // from 0
			public bool HasFile, HasName;
			bool m_IsOpen; // a comma has to come before the next one

			// False at the end.
			public bool Next(string s)
			{
				for (; ; At++)
				{
					char c = s[At];

					if (c == '"')
						return false;

					if (c == ';')
					{
						Line++;
						Column = 0;
						m_IsOpen = false;
					}
					else if (c == ',')
						m_IsOpen = false;
					else
						break;
				}

				int n = m_IsOpen ? -1 : 0;

				if (n == 0 && Add(s, ref Column) && ++n == 1 && Add(s, ref File) && ++n == 2 && Add(s, ref FileLine) && ++n == 3 && Add(s, ref FileColumn) && ++n == 4 && Add(s, ref Name))
					n = 5;

				HasFile = n >= 4;
				HasName = n == 5;
				m_IsOpen = true;

				if (At >= 0 && (n == 1 || n >= 4) && Column >= 0)
					return true;

				At = -1;
				return false;
			}

			// The next number, in 5 bits a letter. False if there is none.
			bool Add(string s, ref int to)
			{
				int n = 0;

				for (int shift = 0; ; shift += 5)
				{
					int digit = At >= 0 ? Digit(s[At]) : -1;

					if (digit < 0 || shift > 30)
					{
						if (shift > 0)
							At = -1;

						return false;
					}

					At++;
					n |= (digit & 31) << shift;

					if (digit < 32)
						break;
				}

				to = unchecked(to + ((n & 1) != 0 ? -(int)((uint)n >> 1) : (int)((uint)n >> 1)));
				return true;
			}

			static int Digit(char c)
			{
				return c >= 'A' && c <= 'Z' ? c - 'A' : c >= 'a' && c <= 'z' ? c - 'a' + 26 : c >= '0' && c <= '9' ? c - '0' + 52 : c == '+' ? 62 : c == '/' ? 63 : -1;
			}
		}

		readonly string m_Json;
		readonly List<Part> m_Parts = new List<Part>();
		int m_Names; // letters
		readonly Rows<int> m_Lines = new Rows<int>(); // where each line of the code begins

		MapFile(string json, string code)
		{
			m_Json = json;
			m_Lines.Add(0);

			// The lines as Places.LineOf counts them.
			for (int k = 0; k < code.Length; k++)
			{
				char c = code[k];

				if (c == '\n' || c == '\u2028' || c == '\u2029' || c == '\r' && !(k + 1 < code.Length && code[k + 1] == '\n'))
					m_Lines.Add(k + 1);
			}
		}

		public override bool Find(int position, out int file, out int line, out int column, out string name)
		{
			file = line = column = 0;
			name = null;
			int from = 0, to = m_Lines.Count;

			while (to - from > 1)
			{
				int middle = (from + to) / 2;

				if (m_Lines.Items[middle] <= position)
					from = middle;
				else
					to = middle;
			}

			int l = from, c = position - m_Lines.Items[from], k = m_Parts.Count - 1;

			while (k >= 0 && (m_Parts[k].Line > l || m_Parts[k].Line == l && m_Parts[k].Column > c))
				k--;

			if (k < 0)
				return false;

			Part part = m_Parts[k];

			if (l == part.Line)
				c -= part.Column;

			l -= part.Line;
			from = 0;
			to = part.Marks.Count;

			// The last place that is not after this one: from a mark on.
			while (to - from > 1)
			{
				int middle = (from + to) / 2;
				Cursor next = part.Marks.Items[middle];
				next.Next(part.Text);

				if (next.Line < l || next.Line == l && next.Column <= c)
					from = middle;
				else
					to = middle;
			}

			Cursor at = part.Marks.Items[from], best = default(Cursor);
			bool isFound = false;

			for (int n = 0; n < Apart && at.Next(part.Text) && (at.Line < l || at.Line == l && at.Column <= c); n++)
				if (at.Line == l)
				{
					best = at;
					isFound = true;
				}

			if (!isFound || !best.HasFile || best.File < 0 || best.File >= part.FileCount || Files[part.FirstFile + best.File] == null || best.FileLine < 0 || best.FileColumn < 0)
				return false;

			file = part.FirstFile + best.File;
			line = best.FileLine + 1;
			column = best.FileColumn + 1;

			if (best.HasName && best.Name >= 0 && best.Name < part.Names.Length && part.Names[best.Name] >= 0)
				name = new Json(m_Json, part.Names[best.Name]).Text();

			if (name != null && name.Length == 0)
				name = null;

			return true;
		}

		public override string TextOf(int file)
		{
			foreach (Part part in m_Parts)
				if (file >= part.FirstFile && file < part.FirstFile + part.FileCount)
				{
					int k = file - part.FirstFile;
					return k < part.Contents.Length && part.Contents[k] >= 0 ? new Json(m_Json, part.Contents[k]).Text() : null;
				}

			return null;
		}

		// ---- reading ----

		// Null for a text that is no source map. from: the name of the file that the sources are beside.
		public static MapFile Read(string text, string code, string from)
		{
			var map = new MapFile(text, code);
			var files = new List<string>();
			// ")]}'" in the first line keeps a page of the web from running the map as a script.
			int start = text.StartsWith(")]}'", StringComparison.Ordinal) ? text.IndexOf('\n') : text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;

			if (start < 0 || !map.ReadPart(start, 0, 0, from, files, true))
				return null;

			map.Files = files.ToArray();
			return map;
		}

		bool ReadPart(int start, int line, int column, string from, List<string> files, bool isWhole)
		{
			int mappings = -1, sources = -1, contents = -1, names = -1, sections = -1;
			string key, root = "";
			var json = new Json(m_Json, start);

			if (!json.Enter('{'))
				return false;

			while (json.NextKey(out key))
			{
				int value = json.At;

				if (key == "mappings") mappings = value;
				else if (key == "sources") sources = value;
				else if (key == "sourcesContent") contents = value;
				else if (key == "names") names = value;
				else if (key == "sections") sections = value;
				else if (key == "sourceRoot") root = json.Text() ?? "";

				json.At = value;
				json.Skip();
			}

			if (json.IsBroken)
				return false;

			if (sections >= 0)
				return isWhole && ReadSections(sections, from, files);

			if (mappings < 0 || sources < 0 || m_Json[mappings] != '"')
				return false;

			int[] all = Strings(sources);
			var part = new Part { Line = line, Column = column, FirstFile = files.Count, FileCount = all.Length, Names = Strings(names), Contents = Strings(contents), Text = m_Json, From = mappings + 1 };

			foreach (int at in all)
			{
				string name = at >= 0 ? NameOf(new Json(m_Json, at).Text(), root, from) : null;
				files.Add(name);

				if ((m_Names += (name ?? "").Length + root.Length) > MostNames)
					return false;
			}

			// "\/" is a slash too.
			int end = m_Json.IndexOf('"', part.From), slash = m_Json.IndexOf('\\', part.From, end - part.From);

			if (slash >= 0)
			{
				part.Text = new Json(m_Json, mappings).Text() + "\"";
				part.From = 0;
			}

			var cursor = new Cursor { At = part.From };
			Cursor before = cursor;

			for (int k = 0; cursor.Next(part.Text); k++)
			{
				if (k % Apart == 0)
					part.Marks.Add(before);

				before = cursor;
			}

			if (cursor.At < 0)
				return false;

			if (part.Marks.Count > 0)
				m_Parts.Add(part);

			return true;
		}

		bool ReadSections(int start, string from, List<string> files)
		{
			var json = new Json(m_Json, start);

			if (!json.Enter('['))
				return false;

			while (json.NextItem())
			{
				int item = json.At, line = 0, column = 0, map = -1;
				string key;

				if (!json.Enter('{'))
					return false;

				while (json.NextKey(out key))
				{
					int value = json.At;

					if (key == "map")
						map = value;
					else if (key == "offset" && json.Enter('{'))
						while (json.NextKey(out key))
						{
							int number = json.At;

							if (key == "line") line = json.Number();
							else if (key == "column") column = json.Number();

							json.At = number;
							json.Skip();
						}

					json.At = value;
					json.Skip();
				}

				Part last = m_Parts.Count > 0 ? m_Parts[m_Parts.Count - 1] : null;

				if (json.IsBroken || map < 0 || line < 0 || column < 0 || last != null && (line < last.Line || line == last.Line && column < last.Column) || !ReadPart(map, line, column, from, files, false))
					return false;

				json.At = item;
				json.Skip();
			}

			return !json.IsBroken;
		}

		// Where the strings of an array are, -1 for what is no string.
		int[] Strings(int start)
		{
			var all = new Rows<int>();
			var json = new Json(m_Json, start);

			if (start >= 0 && json.Enter('['))
				while (json.NextItem())
				{
					all.Add(m_Json[json.At] == '"' ? json.At : -1);
					json.Skip();
				}

			return all.ToArray();
		}

		// ---- the names of files ----

		static string NameOf(string source, string root, string from)
		{
			if (root.Length > 0)
				source = root.TrimEnd('/') + "/" + source;

			// webpack://project/./src/enemy.ts is from the folder of the project.
			if (source.StartsWith("webpack://", StringComparison.Ordinal))
			{
				int slash = source.IndexOf('/', "webpack://".Length);
				return Join("", source.Substring(slash + 1));
			}

			return Join(from, source);
		}

		// What url means in the file with the name `from`: "dist/game.js" and "../src/enemy.ts" are "src/enemy.ts".
		public static string Join(string from, string url)
		{
			from = from.Replace('\\', '/');
			url = url.Replace('\\', '/');

			if (url.StartsWith("file:///", StringComparison.Ordinal))
				return Unescape(url.Substring(url.Length > 9 && url[9] == ':' ? 8 : 7));

			if (url.StartsWith("/", StringComparison.Ordinal) || url.IndexOf(':') >= 0)
				return url;

			string whole = from.Substring(0, from.LastIndexOf('/') + 1) + url, start = "";
			int host = whole.IndexOf("://", StringComparison.Ordinal);

			if (host >= 0)
				start = whole.Substring(0, host + 3);
			else if (whole.StartsWith("/", StringComparison.Ordinal))
				start = "/";

			var parts = new List<string>();

			foreach (string part in whole.Substring(start.Length).Split('/'))
				if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..")
					parts.RemoveAt(parts.Count - 1);
				else if (part != "." && part.Length > 0 && !(part == ".." && start.Length > 0))
					parts.Add(part);

			return start + string.Join("/", parts);
		}

		// ---- the line in the script ----

		// The last one in it: what a bundler takes in can have its own. Null if nothing but blanks and comments may come after it and something does.
		public static string UrlIn(string code)
		{
			const string Mark = "# sourceMappingURL=";
			int at = code.LastIndexOf(Mark, StringComparison.Ordinal);

			if (at < 2 || code[at - 2] != '/' || code[at - 1] != '/' && code[at - 1] != '*')
				return null;

			int from = at + Mark.Length, to = from;

			while (to < code.Length && code[to] > ' ' && code[to] != '"' && code[to] != '\'' && code[to] != '`' && !(code[to] == '*' && to + 1 < code.Length && code[to + 1] == '/'))
				to++;

			if (to == from)
				return null;

			int next = code[at - 1] == '/' ? to : code.IndexOf("*/", to, StringComparison.Ordinal) + 2;

			// The rest of the line, and lines that are blank or a comment.
			for (int k = next; k < code.Length; k++)
				if (code[k] == '/' && k + 1 < code.Length && code[k + 1] == '/')
				{
					k = code.IndexOf('\n', k);

					if (k < 0)
						break;
				}
				else if (code[k] > ' ')
					return null;

			return code.Substring(from, to - from);
		}

		// The text of data:application/json;base64,.. or null.
		public static string TextOfData(string url)
		{
			int comma = url.IndexOf(',');

			if (comma < 0)
				return null;

			bool isBase64 = url.Substring(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
			url = url.Substring(comma + 1);

			try { return !isBase64 ? Unescape(url) : Encoding.UTF8.GetString(Convert.FromBase64String(url)); }
			catch (FormatException) { return null; }
		}

		// %20 is a blank. Not with Uri, which brings 70 KB into a game that has no other use for it.
		static string Unescape(string s)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(s);
			int length = 0;

			for (int k = 0; k < bytes.Length; k++, length++)
			{
				int high = bytes[k] == '%' && k + 2 < bytes.Length ? "0123456789ABCDEF".IndexOf((char)(bytes[k + 1] & ~(bytes[k + 1] >> 1 & 32))) : -1;
				int low = high >= 0 ? "0123456789ABCDEF".IndexOf((char)(bytes[k + 2] & ~(bytes[k + 2] >> 1 & 32))) : -1;
				bytes[length] = low >= 0 ? (byte)(16 * high + low) : bytes[k];

				if (low >= 0)
					k += 2;
			}

			return Encoding.UTF8.GetString(bytes, 0, length);
		}

		// ---- JSON, without an object for each value ----

		struct Json
		{
			readonly string m_Text;
			public int At;
			public bool IsBroken;

			public Json(string text, int at) { m_Text = text; At = at; IsBroken = false; }

			char Peek()
			{
				while (At < m_Text.Length && (m_Text[At] == ' ' || m_Text[At] == '\n' || m_Text[At] == '\r' || m_Text[At] == '\t'))
					At++;

				return At < m_Text.Length ? m_Text[At] : '\0';
			}

			bool Break()
			{
				IsBroken = true;
				return false;
			}

			// Into an object or an array. False if there is none.
			public bool Enter(char open)
			{
				if (Peek() != open)
					return false;

				At++;
				return true;
			}

			// To the next value of an array, or false at its end. The one before has been skipped.
			public bool NextItem()
			{
				char c = Peek();

				if (IsBroken || c == ']')
					return false;

				if (c == ',')
				{
					At++;
					c = Peek();
				}

				return c != '\0' || Break();
			}

			public bool NextKey(out string key)
			{
				key = null;
				char c = Peek();

				if (IsBroken || c == '}')
					return false;

				if (c == ',')
				{
					At++;
					c = Peek();
				}

				int start = At;

				if (c != '"' || !Skip() || Peek() != ':')
					return Break();

				key = new Json(m_Text, start).Text();
				At++;
				return Peek() != '\0' || Break();
			}

			// Over a value, however deep it is.
			public bool Skip()
			{
				int depth = 0;

				do
				{
					char c = Peek();

					if (c == '"')
					{
						for (At++; At < m_Text.Length && m_Text[At] != '"'; At++)
							if (m_Text[At] == '\\')
								At++;

						if (At++ >= m_Text.Length)
							return Break();
					}
					else if (c == '{' || c == '[')
					{
						depth++;
						At++;
					}
					else if (depth > 0 && (c == '}' || c == ']'))
					{
						depth--;
						At++;
					}
					else if (depth > 0 && (c == ',' || c == ':'))
						At++;
					else
					{
						int start = At;

						while (At < m_Text.Length && (char.IsLetterOrDigit(m_Text[At]) || m_Text[At] == '-' || m_Text[At] == '+' || m_Text[At] == '.'))
							At++;

						if (At == start)
							return Break();
					}
				}
				while (depth > 0);

				return true;
			}

			// The number here if it is a whole one from 0 on, else -1.
			public int Number()
			{
				int n = 0, k = At;

				for (; k < m_Text.Length && m_Text[k] >= '0' && m_Text[k] <= '9'; k++)
				{
					if (n > 100000000)
						return -1;

					n = 10 * n + m_Text[k] - '0';
				}

				return k > At ? n : -1;
			}

			// The string here, or null if it is none. It is whole: Skip has been over it.
			public string Text()
			{
				if (At >= m_Text.Length || m_Text[At] != '"')
					return null;

				int from = At + 1, k = from;

				while (k < m_Text.Length && m_Text[k] != '"' && m_Text[k] != '\\')
					k++;

				if (k < m_Text.Length && m_Text[k] == '"')
					return m_Text.Substring(from, k - from);

				var text = new StringBuilder();

				for (k = from; k < m_Text.Length && m_Text[k] != '"'; k++)
				{
					char c = m_Text[k];
					int code;

					if (c != '\\' || k + 1 >= m_Text.Length)
						text.Append(c);
					else if ((c = m_Text[++k]) != 'u')
						text.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c == 'b' ? '\b' : c == 'f' ? '\f' : c);
					else if (k + 4 < m_Text.Length && int.TryParse(m_Text.Substring(k + 1, 4), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out code))
					{
						text.Append((char)code);
						k += 4;
					}
				}

				return text.ToString();
			}
		}
	}
}
