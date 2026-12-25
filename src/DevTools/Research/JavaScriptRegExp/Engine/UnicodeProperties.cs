#if !JSENGINE_NO_UNICODE_PATTERNS && !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;

namespace JavaScriptRegExp
{
	/// <summary>The part for \p{...}: an engine without this file and UnicodeTables.cs refuses it.</summary>
	static class RegExpUnicode
	{
		/// <summary>Call it once, before the first pattern.</summary>
		public static void Use() { RegExpProgram.Properties = new UnicodeProperties(); }
	}

	/// <summary>\p{...} from the tables of make-tables.mjs.</summary>
	sealed class UnicodeProperties : IUnicodeProperties
	{
		readonly Dictionary<string, CharSet> m_Known = new Dictionary<string, CharSet>();

		// All engines of the process share the tables, and two threads can ask.
		public bool Find(string name, string value, bool withStrings, out CharSet set, out List<int[]> strings)
		{
			lock (m_Known)
				return Look(name, value, withStrings, out set, out strings);
		}

		bool Look(string name, string value, bool withStrings, out CharSet set, out List<int[]> strings)
		{
			strings = null;
			if (value == null)
			{
				set = Named('g', name) ?? Named('b', name);
				if (set == null && withStrings)
					strings = Sequences(name, out set);
				return set != null;
			}
			set = null;
			if (name == "General_Category" || name == "gc")
				set = Named('g', value);
			else if (name == "Script" || name == "sc")
				set = Named('s', value);
			else if (name == "Script_Extensions" || name == "scx")
			{
				string script;
				set = Named('s', value, out script);
				if (set != null)
				{
					CharSet more = Named('x', script);
					set = more == null ? set : set.Difference(more);
				}
			}
			return set != null;
		}

		CharSet Named(char kind, string name)
		{
			string last;
			return Named(kind, name, out last);
		}

		// An entry is kind:alias|alias|name=place
		CharSet Named(char kind, string name, out string last)
		{
			string names = UnicodeTables.Names;
			last = null;
			if (name.Length == 0 || name.IndexOfAny(new[] { '|', ';', ':' }) >= 0)
				return null;
			for (int at = 0; (at = names.IndexOf(name, at, StringComparison.Ordinal)) >= 0; at++)
			{
				int end = at + name.Length;
				if (at == 0 || end == names.Length)
					continue;
				char before = names[at - 1], after = names[end];
				if ((after != '|' && after != '=') || (before != '|' && before != ':'))
					continue;
				int start = names.LastIndexOf(';', at) + 1, equals = names.IndexOf('=', at), next = names.IndexOf(';', at);
				if (names[start] != kind)
					continue;
				last = names.Substring(start, equals - start);
				last = last.Substring(last.LastIndexOfAny(new[] { '|', ':' }) + 1);
				string place = names.Substring(equals + 1, (next < 0 ? names.Length : next) - equals - 1), key = kind + last;
				CharSet set;
				if (!m_Known.TryGetValue(key, out set))
					m_Known[key] = set = place.Length == 0 ? Composite(last) : Read(int.Parse(place));
				return set;
			}
			return null;
		}

		static CharSet Read(int at)
		{
			CharSet set = new CharSet();
			int ranges = Number(ref at), c = 0;
			for (int i = 0; i < ranges; i++)
			{
				c += Number(ref at);
				int size = Number(ref at);
				set.Edges.Add(c);
				set.Edges.Add(c += size + 1);
			}
			return set;
		}

		static int Number(ref int at)
		{
			int value = 0;
			for (int shift = 0; ; shift += 7)
			{
				int b = UnicodeTables.Ranges[at++];
				value |= (b & 127) << shift;
				if (b < 128)
					return value;
			}
		}

		CharSet Categories(string names)
		{
			CharSet set = new CharSet();
			foreach (string name in names.Split(' '))
				set = set.Union(Named('g', name));
			return set;
		}

		CharSet Composite(string name)
		{
			switch (name)
			{
				case "Any": return CharSet.All();
				case "ASCII": return CharSet.Range(0, 127);
				case "Letter": return Categories("Lu Ll Lt Lm Lo");
				case "Cased_Letter": return Categories("Lu Ll Lt");
				case "Mark": return Categories("Mn Mc Me");
				case "Number": return Categories("Nd Nl No");
				case "Punctuation": return Categories("Pc Pd Ps Pe Pi Pf Po");
				case "Symbol": return Categories("Sm Sc Sk So");
				case "Separator": return Categories("Zs Zl Zp");
				case "Assigned": return Categories("L M N P S Z Cc Cf Cs Co");
				case "Unassigned": return Named('b', "Assigned").Invert();
				default: return Categories("Cc Cf Cn Co Cs"); // Other
			}
		}

		// The properties of strings; null when it is none of them
		List<int[]> Sequences(string name, out CharSet set)
		{
			List<int[]> found = new List<int[]>();
			set = new CharSet();
			bool all = name == "RGI_Emoji";
			if (all || name == "Basic_Emoji")
			{
				set = Named('b', "Emoji_Presentation").Without(Named('b', "Regional_Indicator"));
				CharSet marked = Named('q', "Basic_Emoji");
				for (int i = 0; i < marked.Edges.Count; i += 2)
					for (int c = marked.Edges.Items[i]; c < marked.Edges.Items[i + 1]; c++)
						found.Add(new[] { c, 0xFE0F });
			}
			if (all || name == "Emoji_Keycap_Sequence")
				foreach (char c in "0123456789#*")
					found.Add(new[] { c, 0xFE0F, 0x20E3 });
			if (all || name == "RGI_Emoji_Modifier_Sequence")
			{
				CharSet bases = Named('b', "Emoji_Modifier_Base");
				for (int i = 0; i < bases.Edges.Count; i += 2)
					for (int c = bases.Edges.Items[i]; c < bases.Edges.Items[i + 1]; c++)
						for (int tone = 0x1F3FB; tone <= 0x1F3FF; tone++)
							found.Add(new[] { c, tone });
			}
			if (all || name == "RGI_Emoji_Flag_Sequence")
				for (int i = 0; i < UnicodeTables.Flags.Length; i += 2)
					found.Add(new[] { UnicodeTables.Flags[i] - 'A' + 0x1F1E6, UnicodeTables.Flags[i + 1] - 'A' + 0x1F1E6 });
			if (all || name == "RGI_Emoji_Tag_Sequence")
				foreach (string tag in UnicodeTables.Tags.Split(' '))
				{
					int[] sequence = new int[tag.Length + 2];
					sequence[0] = 0x1F3F4;
					for (int i = 0; i < tag.Length; i++)
						sequence[i + 1] = 0xE0000 + tag[i];
					sequence[tag.Length + 1] = 0xE007F;
					found.Add(sequence);
				}
			if (all || name == "RGI_Emoji_ZWJ_Sequence")
				Joined(found);
			if (found.Count != 0)
				return found;
			set = null;
			return null;
		}

		static void Joined(List<int[]> found)
		{
			IntList text = new IntList();
			foreach (byte b in UnicodeTables.Joined)
			{
				if (b != 0)
				{
					text.Add(UnicodeTables.JoinedLetters[b - 1]);
					continue;
				}
				Tones(found, text, 0);
				text.Count = 0;
			}
		}

		// The letter 1 stands for each of the five skin tones.
		static void Tones(List<int[]> found, IntList text, int from)
		{
			while (from < text.Count && text.Items[from] != 1)
				from++;
			if (from == text.Count)
			{
				int[] sequence = new int[from];
				Array.Copy(text.Items, sequence, from);
				found.Add(sequence);
				return;
			}
			for (int tone = 0x1F3FB; tone <= 0x1F3FF; tone++)
			{
				text.Items[from] = tone;
				Tones(found, text, from + 1);
			}
			text.Items[from] = 1;
		}
	}
}
#else // left out
namespace JavaScriptRegExp
{
	static class RegExpUnicode
	{
		public static void Use() { }
	}
}
#endif
