using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// A language tag, en-US-u-hc-h12, in its parts and in the one form that the standard wants. https://unicode.org/reports/tr35/#Unicode_locale_identifier
	sealed class LanguageTag : IntlData
	{
		public string Language, Script = "", Region = "";
		public List<string> Variants = new List<string>();
		public List<string> Extensions = new List<string>(); // without that for u: "t-en-m0-true", "x-private"
		public List<string> Attributes = new List<string>();
		public List<string> Keys = new List<string>(), Values = new List<string>(); // of u: ca, gregory
		bool m_HasUnicode;

		// Each of them is compared with all others, and no real tag has more than two. ICU has a limit too, near thirty.
		public const int MostVariants = 32;

		// Null: this is no tag.
		public static LanguageTag Parse(string s)
		{
			if (s.Length < 2)
				return null;

			foreach (char c in s)
				if (!IsLetter(c) && !IsDigit(c) && c != '-')
					return null;

			var tag = new LanguageTag();
			string[] parts = s.ToLowerInvariant().Split('-');
			int at = 0;

			if (!tag.ReadStart(parts, ref at))
				return null;

			var singletons = "";

			while (at < parts.Length)
			{
				string single = parts[at];

				if (single.Length != 1 || singletons.IndexOf(single[0]) >= 0)
					return null;

				singletons += single;
				int from = at++;

				if (single == "u" ? !tag.ReadUnicode(parts, ref at) : single == "t" ? !ReadTransform(parts, ref at) : !ReadOther(parts, ref at, single == "x"))
					return null;

				if (single != "u")
					tag.Extensions.Add(string.Join("-", parts, from, at - from));
			}

			return tag;
		}

		static bool IsLetter(char c) { return (c | 32) >= 'a' && (c | 32) <= 'z'; }
		static bool IsDigit(char c) { return c >= '0' && c <= '9'; }

		static bool AreLetters(string s, int least, int most)
		{
			if (s.Length < least || s.Length > most)
				return false;

			foreach (char c in s)
				if (!IsLetter(c))
					return false;

			return true;
		}

		public static bool IsLanguage(string s) { return AreLetters(s, 2, 3) || AreLetters(s, 5, 8); }
		public static bool IsScript(string s) { return AreLetters(s, 4, 4); }
		public static bool IsRegion(string s) { return AreLetters(s, 2, 2) || s.Length == 3 && IsDigit(s[0]) && IsDigit(s[1]) && IsDigit(s[2]); }

		public static bool IsVariant(string s)
		{
			if (s.Length < 4 || s.Length > 8 || s.Length == 4 && !IsDigit(s[0]))
				return false;

			foreach (char c in s)
				if (!IsLetter(c) && !IsDigit(c))
					return false;

			return true;
		}

		// (3*8alphanum) *("-" (3*8alphanum)), as a value of a keyword is.
		public static bool IsType(string s)
		{
			foreach (string part in s.Split('-'))
			{
				if (part.Length < 3 || part.Length > 8)
					return false;

				foreach (char c in part)
					if (!IsLetter(c) && !IsDigit(c))
						return false;
			}

			return true;
		}

		bool ReadStart(string[] parts, ref int at)
		{
			if (at >= parts.Length || !IsLanguage(parts[at]))
				return false;

			Language = parts[at++];

			if (at < parts.Length && IsScript(parts[at]))
				Script = char.ToUpperInvariant(parts[at][0]) + parts[at++].Substring(1);

			if (at < parts.Length && IsRegion(parts[at]))
				Region = parts[at++].ToUpperInvariant();

			for (; at < parts.Length && IsVariant(parts[at]); at++)
			{
				if (Variants.Count == MostVariants || Variants.Contains(parts[at]))
					return false;

				Variants.Add(parts[at]);
			}

			return true;
		}

		bool ReadUnicode(string[] parts, ref int at)
		{
			int from = at;
			m_HasUnicode = true;

			for (; at < parts.Length && parts[at].Length > 2; at++)
			{
				if (parts[at].Length > 8)
					return false;

				Attributes.Add(parts[at]);
			}

			while (at < parts.Length && parts[at].Length == 2)
			{
				string key = parts[at++];

				if (!IsLetter(key[1]))
					return false;

				string value = ReadValue(parts, ref at);

				if (value == null)
					return false;

				// The first one counts.
				if (!Keys.Contains(key))
				{
					Keys.Add(key);
					Values.Add(value);
				}
			}

			return at > from;
		}

		// The parts with three to eight characters, "" for none.
		static string ReadValue(string[] parts, ref int at)
		{
			int from = at;

			for (; at < parts.Length && parts[at].Length > 2; at++)
				if (parts[at].Length > 8)
					return null;

			return string.Join("-", parts, from, at - from);
		}

		static bool ReadTransform(string[] parts, ref int at)
		{
			int from = at;

			if (at < parts.Length && IsLanguage(parts[at]) && !new LanguageTag().ReadStart(parts, ref at))
				return false;

			while (at < parts.Length && parts[at].Length == 2 && IsLetter(parts[at][0]) && IsDigit(parts[at][1]))
			{
				at++;

				if (string.IsNullOrEmpty(ReadValue(parts, ref at)))
					return false;
			}

			return at > from;
		}

		static bool ReadOther(string[] parts, ref int at, bool isPrivate)
		{
			int from = at;

			while (at < parts.Length && parts[at].Length > (isPrivate ? 0 : 1) && parts[at].Length <= 8)
				at++;

			return at > from;
		}

		// ---- the one form ----

		// tags: old names and their successors, or null.
		public void Canonicalize(LocaleLines tags)
		{
			Variants.Sort(string.CompareOrdinal);

			if (tags != null)
				Rename(tags);

			for (int k = 0; k < Keys.Count; k++)
				Values[k] = NameOf(tags, "u.", Keys[k], Values[k]);

			SortKeys();
			SortAttributes();

			for (int k = 0; k < Extensions.Count; k++)
				if (Extensions[k][0] == 't')
					Extensions[k] = Transform(Extensions[k], tags);

			Extensions.Sort((a, b) => a[0] == 'x' ? b[0] == 'x' ? 0 : 1 : b[0] == 'x' ? -1 : a[0] - b[0]);
		}

		static string NameOf(LocaleLines tags, string letter, string key, string value)
		{
			string now = value.Length > 0 && tags != null ? tags.Find(letter + key + "." + value) : null;

			if (now == null && (key == "rg" || key == "sd") && letter == "u." && tags != null)
			{
				now = tags.Find("d." + value);

				if (now != null)
				{
					int space = now.IndexOf(' ');
					now = (space < 0 ? now : now.Substring(0, space)).ToLowerInvariant();

					if (now.Length == 2)
						now += "zzzz";
				}
			}

			value = now ?? value;
			return value == "true" && letter == "u." ? "" : value;
		}

		// Each of them once.
		void SortAttributes()
		{
			int count = 0;
			Attributes.Sort(string.CompareOrdinal);

			for (int k = 0; k < Attributes.Count; k++)
				if (k == 0 || Attributes[k] != Attributes[k - 1])
					Attributes[count++] = Attributes[k];

			Attributes.RemoveRange(count, Attributes.Count - count);
		}

		void SortKeys()
		{
			for (int k = 1; k < Keys.Count; k++)
				for (int n = k; n > 0 && string.CompareOrdinal(Keys[n], Keys[n - 1]) < 0; n--)
				{
					string key = Keys[n], value = Values[n];
					Keys[n] = Keys[n - 1];
					Values[n] = Values[n - 1];
					Keys[n - 1] = key;
					Values[n - 1] = value;
				}
		}

		string Transform(string extension, LocaleLines tags)
		{
			string[] parts = extension.Split('-');
			int at = 1;
			var start = new LanguageTag();
			var fields = new List<string>();
			var text = new StringBuilder("t");

			if (IsLanguage(parts[1]))
			{
				start.ReadStart(parts, ref at);
				start.Canonicalize(tags);
				text.Append('-').Append(start.Start().ToLowerInvariant());
			}

			while (at < parts.Length)
			{
				string key = parts[at++];
				fields.Add(key + "-" + NameOf(tags, "t.", key, ReadValue(parts, ref at)));
			}

			fields.Sort(string.CompareOrdinal);

			foreach (string field in fields)
				text.Append('-').Append(field);

			return text.ToString();
		}

		void Rename(LocaleLines tags)
		{
			// One name can lead to the next.
			for (int k = 0; k < 8 && RenameOnce(tags); k++) { }

			string now;

			if (Script.Length > 0 && (now = tags.Find("s." + Script)) != null)
				Script = now;

			if (Region.Length > 0 && (now = tags.Find("t." + Region)) != null)
				Region = now.IndexOf(' ') < 0 ? now : OneOf(now, tags);

			for (int k = 0; k < Variants.Count; k++)
				if ((now = tags.Find("v." + Variants[k])) != null)
				{
					Variants.RemoveAt(k);

					if (!Variants.Contains(now))
						Variants.Add(now);

					Variants.Sort(string.CompareOrdinal);
					k = -1;
				}
		}

		bool RenameOnce(LocaleLines tags)
		{
			string now;

			// The names with variants: all pairs of them, then each alone.
			for (int k = 0; k < Variants.Count; k++)
				for (int n = Variants.Count; n > k; n--)
				{
					string name = Variants[k] + (n < Variants.Count ? "-" + Variants[n] : "");

					if ((now = tags.Find("l." + Language + "-" + name) ?? (Language == "und" ? null : tags.Find("l.und-" + name))) == null)
						continue;

					if (n < Variants.Count)
						Variants.RemoveAt(n);

					Variants.RemoveAt(k);
					return Take(now);
				}

			if (Region.Length > 0 && (now = tags.Find("l." + Language + "-" + Region)) != null)
			{
				Region = "";
				return Take(now);
			}

			return (now = tags.Find("l." + Language)) != null && Take(now);
		}

		// What the new name says; what the tag says itself stays.
		bool Take(string now)
		{
			LanguageTag other = Parse(now);

			if (other.Language != "und")
				Language = other.Language;

			if (Script.Length == 0)
				Script = other.Script;

			if (Region.Length == 0)
				Region = other.Region;

			foreach (string variant in other.Variants)
				if (!Variants.Contains(variant))
					Variants.Add(variant);

			Variants.Sort(string.CompareOrdinal);
			return true;
		}

		// A region that became several: the one where the language is mostly spoken, or the first.
		string OneOf(string regions, LocaleLines tags)
		{
			var likely = new LanguageTag { Language = Language, Script = Script };
			string[] all = regions.Split(' ');
			return likely.Maximize(tags) && Array.IndexOf(all, likely.Region) >= 0 ? likely.Region : all[0];
		}

		// Adds the script and the region that the tag most likely means. False: nothing is known.
		public bool Maximize(LocaleLines tags)
		{
			if (tags == null)
				return false;

			if (Language != "und" && Script.Length > 0 && Region.Length > 0)
				return true;

			string script = Script.Length > 0 ? "-" + Script : "", region = Region.Length > 0 ? "-" + Region : "";
			string found = tags.Find("likely." + Language + script + region);

			if (found == null && region.Length > 0)
				found = tags.Find("likely." + Language + region);

			if (found == null && script.Length > 0)
				found = tags.Find("likely." + Language + script);

			if (found == null)
				found = tags.Find("likely." + Language);

			if (found == null && script.Length > 0)
				found = tags.Find("likely.und" + script);

			if (found == null)
				return false;

			string[] parts = found.Split('-');

			if (Language == "und")
				Language = parts[0];

			if (Script.Length == 0)
				Script = parts[1];

			if (Region.Length == 0)
				Region = parts[2];

			return true;
		}

		public void Minimize(LocaleLines tags)
		{
			if (!Maximize(tags))
				return;

			for (int k = 0; k < 3; k++)
			{
				var less = new LanguageTag { Language = Language, Region = k == 1 ? Region : "", Script = k == 2 ? Script : "" };
				string script = less.Script, region = less.Region;
				less.Maximize(tags);

				if (less.Language == Language && less.Script == Script && less.Region == Region)
				{
					Script = script;
					Region = region;
					return;
				}
			}
		}

		// ---- the text ----

		public string Start()
		{
			string s = Language;

			if (Script.Length > 0)
				s += "-" + Script;

			if (Region.Length > 0)
				s += "-" + Region;

			foreach (string variant in Variants)
				s += "-" + variant;

			return s;
		}

		public string Find(string key)
		{
			int k = Keys.IndexOf(key);
			return k < 0 ? null : Values[k];
		}

		public void Set(string key, string value)
		{
			int k = Keys.IndexOf(key);
			m_HasUnicode = true;

			if (value == "true")
				value = "";

			if (k >= 0)
				Values[k] = value;
			else
			{
				Keys.Add(key);
				Values.Add(value);
				SortKeys();
			}
		}

		public override string ToString()
		{
			var s = new StringBuilder(Start());
			bool isLeft = m_HasUnicode;

			foreach (string extension in Extensions)
			{
				if (isLeft && (extension[0] > 'u' || extension[0] == 'x'))
				{
					AddUnicode(s);
					isLeft = false;
				}

				s.Append('-').Append(extension);
			}

			if (isLeft)
				AddUnicode(s);

			return s.ToString();
		}

		void AddUnicode(StringBuilder s)
		{
			s.Append("-u");

			foreach (string attribute in Attributes)
				s.Append('-').Append(attribute);

			for (int k = 0; k < Keys.Count; k++)
			{
				s.Append('-').Append(Keys[k]);

				if (Values[k].Length > 0)
					s.Append('-').Append(Values[k]);
			}
		}
	}
}
