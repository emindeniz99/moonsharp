#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace JsEngine.Debugging
{
	// The messages of the protocol: a Fields, a List<object>, string, double, int, bool or null. The engine's own JSON makes values of a runtime, and only the thread of its
	// script may touch those.
	sealed class Fields : Dictionary<string, object>
	{
		public string Text(string name) { return TryGetValue(name, out object v) ? v as string : null; }
		public int Int(string name, int other = 0) { return TryGetValue(name, out object v) && v is double d && d >= int.MinValue && d <= int.MaxValue ? (int)d : other; }
		public bool Bool(string name, bool other) { return TryGetValue(name, out object v) && v is bool b ? b : other; }
		public Fields Object(string name) { return TryGetValue(name, out object v) && v is Fields o ? o : new Fields(); }
		public List<object> List(string name) { return TryGetValue(name, out object v) && v is List<object> l ? l : new List<object>(); }
	}

	static class Json
	{
		const int MostDepth = 100;

		public static string Write(object v)
		{
			var b = new StringBuilder();
			Write(b, v);
			return b.ToString();
		}

		static void Write(StringBuilder b, object v)
		{
			switch (v)
			{
				case null: b.Append("null"); break;
				case bool t: b.Append(t ? "true" : "false"); break;
				case int n: b.Append(n.ToString(CultureInfo.InvariantCulture)); break;
				case double d: b.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
				case string s: Write(b, s); break;
				case Fields o:
					{
						string before = "{";

						foreach (KeyValuePair<string, object> one in o)
						{
							b.Append(before);
							Write(b, one.Key);
							b.Append(':');
							Write(b, one.Value);
							before = ",";
						}

						b.Append(o.Count == 0 ? "{}" : "}");
					}
					break;
				case List<object> l:
					b.Append('[');

					for (int k = 0; k < l.Count; k++)
					{
						b.Append(k > 0 ? "," : "");
						Write(b, l[k]);
					}

					b.Append(']');
					break;
				default: throw new ArgumentException(v.GetType().Name);
			}
		}

		static void Write(StringBuilder b, string s)
		{
			b.Append('"');

			for (int k = 0; k < s.Length; k++)
			{
				char c = s[k];
				bool half = char.IsSurrogate(c) && !(k + 1 < s.Length && char.IsSurrogatePair(c, s[k + 1])) && !(k > 0 && char.IsSurrogatePair(s[k - 1], c));

				if (c == '"' || c == '\\')
					b.Append('\\').Append(c);
				else if (c < ' ' || half) // UTF-8 has no half characters
					b.Append("\\u").Append(((int)c).ToString("x4"));
				else
					b.Append(c);
			}

			b.Append('"');
		}

		// Throws a FormatException for what is no JSON.
		public static object Read(string s)
		{
			int at = 0;
			object v = Read(s, ref at, 0);
			Skip(s, ref at);
			return at == s.Length ? v : throw new FormatException("text after the end");
		}

		static void Skip(string s, ref int at)
		{
			while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\r' || s[at] == '\t')) at++;
		}

		static bool Take(string s, ref int at, char c)
		{
			Skip(s, ref at);

			if (at >= s.Length || s[at] != c)
				return false;

			at++;
			return true;
		}

		static object Word(string s, ref int at, string word, object v)
		{
			if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0)
				throw new FormatException("an unknown word");

			at += word.Length;
			return v;
		}

		static object Read(string s, ref int at, int depth)
		{
			Skip(s, ref at);

			if (at >= s.Length || depth > MostDepth)
				throw new FormatException("the end is missing");

			switch (s[at])
			{
				case '{':
					{
						at++;
						var o = new Fields();

						if (Take(s, ref at, '}'))
							return o;

						do
						{
							Skip(s, ref at);
							string name = Text(s, ref at);

							if (!Take(s, ref at, ':'))
								throw new FormatException("a : is missing");

							o[name] = Read(s, ref at, depth + 1);
						}
						while (Take(s, ref at, ','));

						return Take(s, ref at, '}') ? o : throw new FormatException("a } is missing");
					}
				case '[':
					{
						at++;
						var l = new List<object>();

						if (Take(s, ref at, ']'))
							return l;

						do
							l.Add(Read(s, ref at, depth + 1));
						while (Take(s, ref at, ','));

						return Take(s, ref at, ']') ? l : throw new FormatException("a ] is missing");
					}
				case '"': return Text(s, ref at);
				case 't': return Word(s, ref at, "true", true);
				case 'f': return Word(s, ref at, "false", false);
				case 'n': return Word(s, ref at, "null", null);
			}

			int from = at;

			while (at < s.Length && (s[at] >= '0' && s[at] <= '9' || s[at] == '-' || s[at] == '+' || s[at] == '.' || s[at] == 'e' || s[at] == 'E')) at++;

			return double.Parse(s.Substring(from, at - from), NumberStyles.Float, CultureInfo.InvariantCulture);
		}

		static string Text(string s, ref int at)
		{
			if (at >= s.Length || s[at] != '"')
				throw new FormatException("a text is missing");

			var b = new StringBuilder();

			for (at++; at < s.Length; at++)
			{
				char c = s[at];

				if (c == '"')
				{
					at++;
					return b.ToString();
				}

				if (c != '\\')
				{
					b.Append(c);
					continue;
				}

				if (++at >= s.Length)
					break;

				switch (s[at])
				{
					case 'n': b.Append('\n'); break;
					case 'r': b.Append('\r'); break;
					case 't': b.Append('\t'); break;
					case 'b': b.Append('\b'); break;
					case 'f': b.Append('\f'); break;
					case 'u':
						if (at + 4 >= s.Length)
							throw new FormatException("the end is missing");

						b.Append((char)int.Parse(s.Substring(at + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
						at += 4;
						break;
					default: b.Append(s[at]); break;
				}
			}

			throw new FormatException("the end is missing");
		}
	}
}
#endif
