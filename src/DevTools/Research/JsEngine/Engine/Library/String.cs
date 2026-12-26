using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using JavaScriptRegExp;

namespace JsEngine
{
	// Texts. localeCompare has the order of ICU's root for ASCII and
	// goes by code units for the rest; toLocaleUpperCase and toLocaleLowerCase know no languages.
	sealed partial class Runtime
	{
		StringBuilder m_Builder; // for the next function that builds a text
		// Those in use, for the memory limit, with the depth of C# calls they belong to: what is as deep as a new one has ended.
		readonly Rows<KeyValuePair<int, StringBuilder>> m_OpenBuilders = new Rows<KeyValuePair<int, StringBuilder>>();
		CharSet m_Cased, m_CaseIgnorable;

		void SetupString()
		{
			// It is a text itself.
			((PlainObject)StringProto).Data = new JsArray(ArrayShape, JsObject.None, 0) { Odd = new OddItems { Rest = Flags.Enumerable, Text = new Boxed { Value = Value.Of("") } } };
			Define(StringProto, NameLength, Flags.None, Value.Of(0.0));

			JsFunction constructor = Constructor("String", 1, StringProto, (r, at, n, to) =>
			{
				string s = "";

				if (r.NewTarget == null && r.Argument(at, n, 0).Is(Tag.Symbol))
					return r.SymbolText((Name)r.Stack[at + 1].Object, to);

				bool boxed = r.NewTarget != null;

				if (n > 0 && (s = r.ToText(ref r.Stack[at + 1])) == null)
					return false;

				if (!boxed)
					return r.Return(to, s);

				PlainObject box = r.Box(Value.Of(s), r.StringProto);
				return box != null && r.Return(to, box);
			});
			PropertiesOf(constructor);
			Method(constructor, "fromCharCode", 1, (r, at, n, to) =>
			{
				if (n == 1 && r.Stack[at + 1].IsNumber)
					return r.Return(to, r.Character(unchecked((char)ToInt32(r.Stack[at + 1].Number))));

				if (!r.RoomForText(n))
					return false;

				var text = new char[n];

				for (int k = 0; k < n; k++)
				{
					double d;

					if (!r.ToNumber(ref r.Stack[at + 1 + k], out d))
						return false;

					text[k] = unchecked((char)ToInt32(d));
				}

				return r.Return(to, new string(text));
			});
			Method(constructor, "fromCodePoint", 1, (r, at, n, to) =>
			{
				if (!r.RoomForText(2 * n))
					return false;

				var text = new StringBuilder(n);

				for (int k = 0; k < n; k++)
				{
					double d;

					if (!r.ToNumber(ref r.Stack[at + 1 + k], out d))
						return false;

					if (!(d >= 0 && d <= 0x10FFFF && d == Math.Floor(d)))
						return r.Fail("RangeError", "Invalid code point " + r.TextOf(r.Stack[at + 1 + k]));

					AppendCodePoint(text, (int)d);
				}

				return r.Return(to, text.ToString());
			});
			Method(constructor, "raw", 1, Raw);

			Method(StringProto, "toString", 0, (r, at, n, to) => Unbox(r.Stack[at]).IsText ? r.Return(to, Unbox(r.Stack[at])) : r.FailType("String.prototype.toString requires that 'this' be a String"));
			Method(StringProto, "valueOf", 0, (r, at, n, to) => Unbox(r.Stack[at]).IsText ? r.Return(to, Unbox(r.Stack[at])) : r.FailType("String.prototype.valueOf requires that 'this' be a String"));

			// ---- characters ----

			Method(StringProto, "charAt", 1, (r, at, n, to) =>
			{
				string s;
				double k;
				return (s = r.ThisText(at)) != null && r.WholeArgument(at, n, 0, 0, out k) && r.Return(to, k >= 0 && k < s.Length ? r.Character(s[(int)k]) : "");
			});
			m_CharCodeAt = Method(StringProto, "charCodeAt", 1, (r, at, n, to) =>
			{
				string s;
				double k;
				return (s = r.ThisText(at)) != null && r.WholeArgument(at, n, 0, 0, out k) && r.Return(to, k >= 0 && k < s.Length ? s[(int)k] : double.NaN);
			});
			Method(StringProto, "codePointAt", 1, (r, at, n, to) =>
			{
				string s;
				double k;

				if ((s = r.ThisText(at)) == null || !r.WholeArgument(at, n, 0, 0, out k))
					return false;

				return r.Return(to, k >= 0 && k < s.Length ? Value.Of((double)CodePointAt(s, (int)k)) : Value.Undefined);
			});
			Method(StringProto, "at", 1, (r, at, n, to) =>
			{
				string s;
				double k;

				if ((s = r.ThisText(at)) == null || !r.WholeArgument(at, n, 0, 0, out k))
					return false;

				if (k < 0)
					k += s.Length;

				return r.Return(to, k >= 0 && k < s.Length ? Value.Of(r.Character(s[(int)k])) : Value.Undefined);
			});

			// ---- parts ----

			Method(StringProto, "substring", 2, (r, at, n, to) =>
			{
				string s;
				int from, end;

				if ((s = r.ThisText(at)) == null || !r.PlaceArgument(at, n, 0, 0, s.Length, false, out from) || !r.PlaceArgument(at, n, 1, s.Length, s.Length, false, out end))
					return false;

				r.Stack[to].SetObject(Tag.String, r.Piece(s, Math.Min(from, end), Math.Max(from, end)));
				return true;
			});
			Method(StringProto, "slice", 2, (r, at, n, to) =>
			{
				string s;
				int from, end;

				if ((s = r.ThisText(at)) == null || !r.PlaceArgument(at, n, 0, 0, s.Length, true, out from) || !r.PlaceArgument(at, n, 1, s.Length, s.Length, true, out end))
					return false;

				r.Stack[to].SetObject(Tag.String, r.Piece(s, from, end));
				return true;
			});
			Method(StringProto, "substr", 2, (r, at, n, to) =>
			{
				string s;
				int from;
				double count;

				if ((s = r.ThisText(at)) == null || !r.PlaceArgument(at, n, 0, 0, s.Length, true, out from) || !r.WholeArgument(at, n, 1, s.Length, out count))
					return false;

				return r.Return(to, r.Piece(s, from, from + (int)Math.Max(0, Math.Min(count, s.Length - from))));
			});
			Method(StringProto, "concat", 1, (r, at, n, to) =>
			{
				string s, other;

				if ((s = r.ThisText(at)) == null)
					return false;

				StringBuilder all = r.TakeBuilder().Append(s);

				for (int k = 0; k < n; k++)
				{
					if ((other = r.ToText(ref r.Stack[at + 1 + k])) == null || !r.AppendPart(all, other, 0, other.Length))
						return false;
				}

				return r.ReturnBuilt(all, to);
			});
			Method(StringProto, "repeat", 1, (r, at, n, to) =>
			{
				string s;
				double count;

				if ((s = r.ThisText(at)) == null || !r.WholeArgument(at, n, 0, 0, out count))
					return false;

				if (count < 0 || double.IsInfinity(count))
					return r.Fail("RangeError", "Invalid count value: " + r.TextOf(r.Argument(at, n, 0)));

				if (s.Length == 0 || count == 0)
					return r.Return(to, "");

				if (s.Length * count > MaxText)
					return r.Fail("RangeError", "Invalid string length");

				int length = s.Length * (int)count;

				if (!r.RoomForText(length) || !r.Work(length >> 4))
					return false;

				return r.Return(to, s.Length == 1 ? new string(s[0], length) : new StringBuilder(length).Insert(0, s, (int)count).ToString());
			});
			Method(StringProto, "padStart", 1, (r, at, n, to) => r.Pad(at, n, to, true));
			Method(StringProto, "padEnd", 1, (r, at, n, to) => r.Pad(at, n, to, false));
			Method(StringProto, "trim", 0, (r, at, n, to) => r.Trim(at, to, true, true));
			JsFunction trimStart = Method(StringProto, "trimStart", 0, (r, at, n, to) => r.Trim(at, to, true, false));
			JsFunction trimEnd = Method(StringProto, "trimEnd", 0, (r, at, n, to) => r.Trim(at, to, false, true));
			Define(StringProto, NameOf("trimLeft", true), Flags.Writable | Flags.Configurable, Value.Of(trimStart));
			Define(StringProto, NameOf("trimRight", true), Flags.Writable | Flags.Configurable, Value.Of(trimEnd));

			// ---- searches ----

			Method(StringProto, "indexOf", 1, (r, at, n, to) =>
			{
				string s, wanted;
				int from, found;
				return (s = r.ThisText(at)) != null && (wanted = r.TextArgument(at, n, 0)) != null && r.PlaceArgument(at, n, 1, 0, s.Length, false, out from) && r.Find(s, wanted, from, out found) && r.Return(to, (double)found);
			});
			Method(StringProto, "includes", 1, (r, at, n, to) =>
			{
				string s, wanted;
				int from, found;
				return (s = r.ThisText(at)) != null && (wanted = r.PlainTextArgument(at, n, "includes")) != null && r.PlaceArgument(at, n, 1, 0, s.Length, false, out from) && r.Find(s, wanted, from, out found) && r.Return(to, found >= 0);
			});
			Method(StringProto, "startsWith", 1, (r, at, n, to) =>
			{
				string s, wanted;
				int from;

				if ((s = r.ThisText(at)) == null || (wanted = r.PlainTextArgument(at, n, "startsWith")) == null || !r.PlaceArgument(at, n, 1, 0, s.Length, false, out from) || !r.Work(wanted.Length >> 3))
					return false;

				return r.Return(to, IsAt(s, wanted, from));
			});
			Method(StringProto, "endsWith", 1, (r, at, n, to) =>
			{
				string s, wanted;
				int end;

				if ((s = r.ThisText(at)) == null || (wanted = r.PlainTextArgument(at, n, "endsWith")) == null || !r.PlaceArgument(at, n, 1, s.Length, s.Length, false, out end) || !r.Work(wanted.Length >> 3))
					return false;

				return r.Return(to, end >= wanted.Length && IsAt(s, wanted, end - wanted.Length));
			});
			Method(StringProto, "lastIndexOf", 1, (r, at, n, to) =>
			{
				string s, wanted;
				double last;

				if ((s = r.ThisText(at)) == null || (wanted = r.TextArgument(at, n, 0)) == null || !r.NumberArgument(at, n, 1, out last))
					return false;

				int k = double.IsNaN(last) || last > s.Length - wanted.Length ? s.Length - wanted.Length : last > 0 ? (int)last : Math.Min(0, s.Length - wanted.Length);

				while (k >= 0 && !IsAt(s, wanted, k))
				{
					k--;

					if (!r.Work(1 + (wanted.Length >> 3)))
						return false;
				}

				return r.Return(to, k < 0 ? -1.0 : k);
			});

			// ---- letters ----

			Method(StringProto, "toUpperCase", 0, (r, at, n, to) => r.ChangeCase(at, to, true));
			Method(StringProto, "toLowerCase", 0, (r, at, n, to) => r.ChangeCase(at, to, false));
			Method(StringProto, "toLocaleUpperCase", 0, (r, at, n, to) => r.ChangeCase(at, to, true));
			Method(StringProto, "toLocaleLowerCase", 0, (r, at, n, to) => r.ChangeCase(at, to, false));
			Method(StringProto, "normalize", 0, Normalize);
			Method(StringProto, "localeCompare", 1, (r, at, n, to) =>
			{
				string s, other;
				return (s = r.ThisText(at)) != null && (other = r.TextArgument(at, n, 0)) != null && r.Work(Math.Min(s.Length, other.Length)) && r.Return(to, (double)CompareTexts(s, other));
			});
			Method(StringProto, "isWellFormed", 0, (r, at, n, to) =>
			{
				string s;
				return (s = r.ThisText(at)) != null && r.Work(s.Length >> 2) && r.Return(to, LoneSurrogate(s, 0) < 0);
			});
			Method(StringProto, "toWellFormed", 0, (r, at, n, to) =>
			{
				string s;

				if ((s = r.ThisText(at)) == null || !r.Work(s.Length >> 2))
					return false;

				int k = LoneSurrogate(s, 0);

				if (k < 0)
					return r.Return(to, s);

				if (!r.RoomForText(s.Length))
					return false;

				char[] text = s.ToCharArray();

				for (; k >= 0; k = LoneSurrogate(s, k + 1))
					text[k] = '\uFFFD';

				return r.Return(to, new string(text));
			});

			// ---- with patterns ----

			Method(StringProto, "match", 1, (r, at, n, to) => r.WithPattern(at, n, to, "match", r.SymbolMatch, ""));
			Method(StringProto, "matchAll", 1, (r, at, n, to) => r.WithPattern(at, n, to, "matchAll", r.SymbolMatchAll, "g"));
			Method(StringProto, "search", 1, (r, at, n, to) => r.WithPattern(at, n, to, "search", r.SymbolSearch, ""));
			Method(StringProto, "replace", 2, (r, at, n, to) => r.Replace(at, n, to, false));
			Method(StringProto, "replaceAll", 2, (r, at, n, to) => r.Replace(at, n, to, true));
			Method(StringProto, "split", 2, Split);

			// ---- Annex B ----

			string[] tags = { "anchor", "a", "name", "big", "big", "", "blink", "blink", "", "bold", "b", "", "fixed", "tt", "", "fontcolor", "font", "color", "fontsize", "font", "size", "italics", "i", "",
				"link", "a", "href", "small", "small", "", "strike", "strike", "", "sub", "sub", "", "sup", "sup", "" };

			for (int k = 0; k < tags.Length; k += 3)
			{
				string tag = tags[k + 1], attribute = tags[k + 2];
				Method(StringProto, tags[k], attribute.Length > 0 ? 1 : 0, (r, at, n, to) =>
				{
					string s, value = "";

					if ((s = r.ThisText(at)) == null || attribute.Length > 0 && (value = r.TextArgument(at, n, 0)) == null || !r.RoomForText(s.Length + 6L * value.Length + 40))
						return false;

					return r.Return(to, "<" + tag + (attribute.Length > 0 ? " " + attribute + "=\"" + value.Replace("\"", "&quot;") + "\"" : "") + ">" + s + "</" + tag + ">");
				});
			}
		}

		// ---- helpers ----

		// ToIntegerOrInfinity of the k-th argument.
		bool WholeArgument(int at, int count, int k, double missing, out double d)
		{
			d = missing;
			return k >= count || Stack[at + 1 + k].IsUndefined || WholeArgument(at, count, k, out d);
		}

		// A text that must not be a regular expression.
		string PlainTextArgument(int at, int count, string method)
		{
			if (count > 0 && Stack[at + 1].HasProperties)
			{
				bool isPattern;

				if (!IsRegExp(Stack[at + 1], out isPattern))
					return null;

				if (isPattern)
				{
					FailType("First argument to String.prototype." + method + " must not be a regular expression");
					return null;
				}
			}

			return TextArgument(at, count, 0);
		}

		StringBuilder TakeBuilder()
		{
			StringBuilder b = m_Builder ?? new StringBuilder();
			m_Builder = null;
			b.Length = 0;
			CloseBuilders();
			m_OpenBuilders.Add(new KeyValuePair<int, StringBuilder>(m_NativeDepth, b));
			return b;
		}

		void CloseBuilders()
		{
			while (m_OpenBuilders.Count > 0 && m_OpenBuilders.Items[m_OpenBuilders.Count - 1].Key >= m_NativeDepth)
				m_OpenBuilders.Items[--m_OpenBuilders.Count] = default(KeyValuePair<int, StringBuilder>);
		}

		bool ReturnBuilt(StringBuilder b, int to)
		{
			if (!RoomForText(b.Length))
				return false;

			string text = b.ToString();
			CloseBuilders();

			if (b.Capacity <= 4096)
				m_Builder = b;

			return Return(to, text);
		}

		bool AppendPart(StringBuilder b, string s, int from, int end)
		{
			int length = end - from;

			if (length <= 0)
				return true;

			if ((long)b.Length + length > MaxText)
				return Fail("RangeError", "Invalid string length");

			b.Append(s, from, length);
			return Room(2 * length) && Work(length >> 4);
		}

		static bool IsAt(string s, string wanted, int at)
		{
			if (at + wanted.Length > s.Length)
				return false;

			// (SequenceEqual of two spans asks IL2CPP for the type of char, a search under a lock, in each call.)
			if (wanted.Length > 32)
				return string.CompareOrdinal(s, at, wanted, 0, wanted.Length) == 0;

			ReadOnlySpan<char> a = s.AsSpan(at, wanted.Length), b = wanted.AsSpan();

			for (int k = 0; k < b.Length; k++)
				if (a[k] != b[k])
					return false;

			return true;
		}

		// The first place of a text in another one from a place on, or -1. Each place where the first character fits is work: a script chooses both texts.
		bool Find(string s, string wanted, int from, out int found)
		{
			found = from;

			if (wanted.Length == 0)
				return true;

			int last = s.Length - wanted.Length, start = from;

			while (true)
			{
				found = found <= last ? s.IndexOf(wanted[0], found, last + 1 - found) : -1;

				if (found < 0 || wanted.Length == 1 || string.CompareOrdinal(s, found, wanted, 0, wanted.Length) == 0)
					return Work((found < 0 ? s.Length : found) - start >> 4);

				found++;

				if (!Work(1 + (wanted.Length >> 4)))
					return false;
			}
		}

		static int CodePointAt(string s, int k)
		{
			return char.IsHighSurrogate(s[k]) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1]) ? char.ConvertToUtf32(s[k], s[k + 1]) : s[k];
		}

		static void AppendCodePoint(StringBuilder b, int c)
		{
			if (c > 0xFFFF)
				b.Append((char)(0xD800 + (c - 0x10000 >> 10))).Append((char)(0xDC00 + (c & 0x3FF)));
			else
				b.Append((char)c);
		}

		static int LoneSurrogate(string s, int from)
		{
			for (int k = from; k < s.Length; k++)
			{
				if (!char.IsSurrogate(s[k]))
					continue;

				if (char.IsHighSurrogate(s[k]) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1]))
					k++;
				else if (!(char.IsLowSurrogate(s[k]) && k > 0 && char.IsHighSurrogate(s[k - 1])))
					return k;
			}

			return -1;
		}

		bool Trim(int at, int to, bool start, bool end)
		{
			string s;

			if ((s = ThisText(at)) == null)
				return false;

			int from = 0, last = s.Length;

			while (start && from < last && IsSpace(s[from])) from++;
			while (end && last > from && IsSpace(s[last - 1])) last--;

			return Work(s.Length - (last - from) >> 2) && Return(to, Piece(s, from, last));
		}

		bool Pad(int at, int count, int to, bool start)
		{
			string s, filler = " ";
			double wanted;

			if ((s = ThisText(at)) == null || !WholeArgument(at, count, 0, 0, out wanted))
				return false;

			if (wanted <= s.Length)
				return Return(to, s);

			if (count > 1 && !Stack[at + 2].IsUndefined && (filler = ToText(ref Stack[at + 2])) == null)
				return false;

			if (filler.Length == 0)
				return Return(to, s);

			if (wanted > MaxText)
				return Fail("RangeError", "Invalid string length");

			int length = (int)wanted, missing = length - s.Length;

			if (!RoomForText(length) || !Work(length >> 3))
				return false;

			char[] text = length <= m_Joined.Length ? m_Joined : new char[length];
			char one = filler[0];

			for (int k = 0, first = start ? 0 : s.Length; k < missing; k++)
				text[first + k] = filler.Length == 1 ? one : filler[k % filler.Length];

			s.CopyTo(0, text, start ? missing : 0, s.Length);
			return Return(to, new string(text, 0, length));
		}

		static bool Raw(Runtime r, int at, int count, int to)
		{
			int c;
			double length;
			string part;

			if (!r.Reserve(1, out c))
				return false;

			Value template = r.Argument(at, count, 0);

			if (template.IsNullish)
				return r.FailType("Cannot convert undefined or null to object");

			if (!r.Get(ref template, r.NameOf("raw", true), c))
				return false;

			Value raw = r.Stack[c];

			if (raw.IsNullish)
				return r.FailType("Cannot convert undefined or null to object");

			if (!r.Get(ref raw, r.NameLength, c) || !r.ToNumber(ref r.Stack[c], out length))
				return false;

			length = length >= 1 ? Math.Floor(length) : 0;

			if (length == 0)
				return r.Return(to, "");

			StringBuilder all = r.TakeBuilder();

			for (int k = 0; k < length; k++)
			{
				Value key = Value.Of((double)k);

				if (!r.ReadElement(ref raw, ref key, c) || (part = r.ToText(ref r.Stack[c])) == null || !r.AppendPart(all, part, 0, part.Length) || !r.Work(4))
					return false;

				if (k + 1 < length && k + 1 < count && ((part = r.ToText(ref r.Stack[at + 2 + k])) == null || !r.AppendPart(all, part, 0, part.Length)))
					return false;
			}

			return r.ReturnBuilt(all, to);
		}

		// ---- upper and lower case, by our own tables: those of .NET differ from version to version ----

		internal bool ChangeCase(int at, int to, bool upper)
		{
			string s;

			if ((s = ThisText(at)) == null)
				return false;

			ReadOnlySpan<char> from = s;
			int k = 0;

			// Most texts are ASCII, and many do not change.
			for (; k < from.Length; k++)
				if (from[k] >= 128 || (upper ? from[k] >= 'a' && from[k] <= 'z' : from[k] >= 'A' && from[k] <= 'Z'))
					break;

			if (k == s.Length)
				return Work(k >> 3) && Return(to, s);

			if (!RoomForText(s.Length) || !Work(s.Length >> 2))
				return false;

			var text = new char[s.Length];

			for (k = 0; k < from.Length && from[k] < 128; k++)
				text[k] = (char)(upper ? from[k] >= 'a' && from[k] <= 'z' ? from[k] - 32 : from[k] : from[k] >= 'A' && from[k] <= 'Z' ? from[k] + 32 : from[k]);

			if (k == s.Length)
				return Return(to, new string(text));

			if (!RoomForText(3L * s.Length) || !Work(8 * (s.Length - k)))
				return false;

			StringBuilder all = TakeBuilder().Append(text, 0, k);

			for (int size; k < s.Length; k += size)
			{
				int c = CodePointAt(s, k);
				size = c > 0xFFFF ? 2 : 1;

				if (!upper && c == 0x130)
					all.Append("i\u0307");
				else if (!upper && c == 0x3A3)
				{
					bool final;

					if (!IsFinalSigma(s, k, out final))
						return false;

					all.Append(final ? '\u03C2' : '\u03C3');
				}
				else if (!upper || !AppendSeveral(all, c))
					AppendCodePoint(all, CaseRules.Look(upper ? CaseMappings.Upper : CaseMappings.Lower, c));
			}

			return ReturnBuilt(all, to);
		}

		static bool AppendSeveral(StringBuilder all, int c)
		{
			string table = CaseMappings.Several;

			if (c < table[0] || c > table[table.Length - 4])
				return false;

			int low = 0, high = table.Length / 4;

			while (low < high)
			{
				int middle = low + high >> 1;

				if (table[4 * middle] < c)
					low = middle + 1;
				else
					high = middle;
			}

			if (table[4 * low] != c)
				return false;

			all.Append(table, 4 * low + 1, table[4 * low + 3] == ' ' ? 2 : 3);
			return true;
		}

		// A game can leave Unicode's tables out. Then .NET knows it, but for a few rare letters.
		bool HasCase(int c)
		{
			if (m_Cased != null)
				return m_Cased.Contains(c);

			UnicodeCategory kind = c < 0xD800 || c > 0xDFFF ? CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(c), 0) : UnicodeCategory.Surrogate;
			return kind == UnicodeCategory.UppercaseLetter || kind == UnicodeCategory.LowercaseLetter || kind == UnicodeCategory.TitlecaseLetter;
		}

		bool IsPassed(int c)
		{
			if (m_CaseIgnorable != null)
				return m_CaseIgnorable.Contains(c);

			UnicodeCategory kind = c < 0xD800 || c > 0xDFFF ? CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(c), 0) : UnicodeCategory.Surrogate;
			return kind == UnicodeCategory.NonSpacingMark || kind == UnicodeCategory.EnclosingMark || kind == UnicodeCategory.Format || kind == UnicodeCategory.ModifierLetter || kind == UnicodeCategory.ModifierSymbol
				|| c == '\'' || c == '.' || c == ':' || c == 0xB7 || c == 0x2019;
		}

		// The last letter of a word: a letter with a case before it, and none after it, with marks and the like passed over.
		bool IsFinalSigma(string s, int at, out bool final)
		{
			if (m_Cased == null && RegExpProgram.Properties != null)
			{
				List<int[]> none;
				RegExpProgram.Properties.Find("Cased", null, false, out m_Cased, out none);
				RegExpProgram.Properties.Find("Case_Ignorable", null, false, out m_CaseIgnorable, out none);
			}

			final = false;
			int k = at - 1;

			for (; k >= 0; k--)
			{
				int c = k > 0 && char.IsLowSurrogate(s[k]) && char.IsHighSurrogate(s[k - 1]) ? char.ConvertToUtf32(s[--k], s[k + 1]) : s[k];

				if (IsPassed(c))
					continue;

				final = HasCase(c);
				break;
			}

			int passed = at - k;

			for (k = at + 1; final && k < s.Length; k++)
			{
				int c = CodePointAt(s, k);

				if (c > 0xFFFF)
					k++;

				if (IsPassed(c))
					continue;

				final = !HasCase(c);
				break;
			}

			return Work(8 * (passed + k - at));
		}

		static bool Normalize(Runtime r, int at, int count, int to)
		{
			string s, form = "NFC";

			if ((s = r.ThisText(at)) == null || count > 0 && !r.Stack[at + 1].IsUndefined && (form = r.ToText(ref r.Stack[at + 1])) == null)
				return false;

			NormalizationForm wanted = form == "NFD" ? NormalizationForm.FormD : form == "NFKC" ? NormalizationForm.FormKC : form == "NFKD" ? NormalizationForm.FormKD : NormalizationForm.FormC;

			if (wanted == NormalizationForm.FormC && form != "NFC")
				return r.Fail("RangeError", "The normalization form should be one of NFC, NFD, NFKC, NFKD.");

			int k = 0;

			while (k < s.Length && s[k] < 128) k++;

			if (k == s.Length)
				return r.Work(k >> 3) && r.Return(to, s);

			if (!r.RoomForText(4L * s.Length) || !r.Work(8 * s.Length))
				return false;

			// .NET refuses half pairs, so each part between them goes alone.
			StringBuilder all = r.TakeBuilder();

			for (int from = 0; from <= s.Length; )
			{
				int lone = LoneSurrogate(s, from), end = lone < 0 ? s.Length : lone;
				string part;

				try { part = s.Substring(from, end - from).Normalize(wanted); }
				catch (ArgumentException) { part = s.Substring(from, end - from); }

				if (!r.AppendPart(all, part, 0, part.Length))
					return false;

				if (lone >= 0)
					all.Append(s[lone]);

				from = end + 1;
			}

			return r.ReturnBuilt(all, to);
		}

		// The order of ICU's root for ASCII: marks, digits, then the letters, a before A. What is left goes by code units after them.
		const string TextOrder = "_-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$0123456789aAbBcCdDeEfFgGhHiIjJkKlLmMnNoOpPqQrRsStTuUvVwWxXyYzZ";

		static int CompareTexts(string a, string b)
		{
			int length = Math.Min(a.Length, b.Length), later = 0;

			for (int k = 0; k < length; k++)
			{
				if (a[k] == b[k])
					continue;

				int x = Weight(a[k]), y = Weight(b[k]);

				// Upper and lower case count only when the rest is equal.
				if (x < 1000 && y < 1000 && (a[k] | 32) == (b[k] | 32) && char.IsLetter(a[k]))
				{
					if (later == 0)
						later = x < y ? -1 : 1;

					continue;
				}

				return x < y ? -1 : 1;
			}

			return a.Length != b.Length ? a.Length < b.Length ? -1 : 1 : later;
		}

		static int Weight(char c) { return c >= 128 ? 1000 + c : IsSpace(c) ? c == ' ' ? 9 : c - 9 : c < 32 || c == 127 ? -1 : 10 + TextOrder.IndexOf(c); }

		// ---- with patterns ----

		// The method of a symbol that the argument has, called with the text: true in done when there was one.
		bool Dispatch(int at, int count, int to, Name symbol, int arguments, out bool done)
		{
			done = false;
			int c;

			if (count == 0 || !Stack[at + 1].HasProperties)
				return true;

			if (!Reserve(4, out c))
				return false;

			Value pattern = Stack[at + 1];

			if (!Get(ref pattern, symbol, c + 3))
				return false;

			if (Stack[c + 3].IsNullish)
				return true;

			if (!Stack[c + 3].IsFunction)
				return FailType(TextOf(Stack[c + 3]) + " is not a function");

			var f = (JsFunction)Stack[c + 3].Object;
			Stack[c].Set(ref pattern);
			Stack[c + 1].Set(ref Stack[at]);

			if (arguments > 1)
				Stack[c + 2] = Argument(at, count, 1);

			done = true;
			return Call(f, c, arguments, c) && Return(to, Stack[c]);
		}

		// match, matchAll, search: with what is no pattern, make one.
		bool WithPattern(int at, int count, int to, string name, Name symbol, string flags)
		{
			bool done;
			string s, source = "";
			Pattern p;

			if (Stack[at].IsNullish)
				return FailType("String.prototype." + name + " called on null or undefined");

			if (flags.Length > 0 && !IsGlobal(at, count, name))
				return false;

			if (!Dispatch(at, count, to, symbol, 1, out done))
				return false;

			if (done)
				return true;

			if ((s = ToText(ref Stack[at])) == null || count > 0 && !Stack[at + 1].IsUndefined && (source = ToText(ref Stack[at + 1])) == null || !MakePattern(source, flags, out p))
				return false;

			JsObject o = MakeRegExp(p);
			Value rx = Value.Of(o);
			int c;

			if (!Reserve(2, out c) || !Get(ref rx, symbol, c + 1))
				return false;

			JsFunction f = Stack[c + 1].IsFunction ? (JsFunction)Stack[c + 1].Object : null;

			if (f == null || !IsUntouched(ref rx) || f != (symbol == SymbolMatch ? m_Match : symbol == SymbolSearch ? m_Search : m_MatchAll) || symbol == SymbolMatchAll && !MakesPlainCopies())
			{
				Stack[c].Set(ref rx);
				Stack[c + 1].SetObject(Tag.String, s);
				return f != null ? Call(f, c, 1, to) : FailType("RegExp.prototype[" + symbol + "] is not a function");
			}

			return symbol == SymbolMatch ? MatchFast(o, s, to) : symbol == SymbolSearch ? SearchFast(o, s, to) : MatchAll(o, s, to);
		}

		// matchAll and replaceAll want a pattern with g.
		bool IsGlobal(int at, int count, string name)
		{
			bool isPattern;
			string flags;
			int c;
			Value v = Argument(at, count, 0);

			if (!IsRegExp(v, out isPattern))
				return false;

			if (!isPattern)
				return true;

			if (!Reserve(1, out c) || !Get(ref v, NameOf("flags", true), c))
				return false;

			if (Stack[c].IsNullish)
				return FailType("String.prototype." + name + " called with an object without flags");

			return (flags = ToText(ref Stack[c])) != null && (flags.IndexOf('g') >= 0 || FailType("String.prototype." + name + " called with a non-global RegExp argument"));
		}

		bool Replace(int at, int count, int to, bool all)
		{
			bool done;
			string s, wanted, template = null;
			int found, last = 0, c = 0;

			if (Stack[at].IsNullish)
				return FailType("String.prototype." + (all ? "replaceAll" : "replace") + " called on null or undefined");

			if (all && !IsGlobal(at, count, "replaceAll") || !Dispatch(at, count, to, SymbolReplace, 2, out done))
				return false;

			if (done)
				return true;

			JsFunction f = Argument(at, count, 1).IsFunction ? (JsFunction)Stack[at + 2].Object : null;

			if ((s = ToText(ref Stack[at])) == null || (wanted = TextArgument(at, count, 0)) == null || f == null && (template = TextArgument(at, count, 1)) == null || !Find(s, wanted, 0, out found))
				return false;

			if (found < 0)
				return Return(to, s);

			if (f != null && !Reserve(4, out c))
				return false;

			if (f == null && !all && s.Length + template.Length <= m_Joined.Length && template.IndexOf('$') < 0)
			{
				// The usual one: a short text for a name in another.
				int rest = found + wanted.Length, end = found + template.Length;
				s.CopyTo(0, m_Joined, 0, found);
				template.CopyTo(0, m_Joined, found, template.Length);
				s.CopyTo(rest, m_Joined, end, s.Length - rest);
				Charge(24 + 2 * s.Length);
				return Return(to, new string(m_Joined, 0, end + s.Length - rest));
			}

			StringBuilder b = TakeBuilder();

			while (found >= 0)
			{
				if (!AppendPart(b, s, last, found))
					return false;

				last = found + wanted.Length;

				if (f != null)
				{
					string text;
					Stack[c].SetEmpty(Tag.Undefined);
					Stack[c + 1].SetObject(Tag.String, wanted);
					Stack[c + 2].SetNumber(found);
					Stack[c + 3].SetObject(Tag.String, s);

					if (!Call(f, c, 3, c) || (text = ToText(ref Stack[c])) == null || !AppendPart(b, text, 0, text.Length))
						return false;
				}
				else if (!AppendTemplate(b, template, s, found, last, None, null, Value.Undefined, c))
					return false;

				if (!all || wanted.Length == 0 && last >= s.Length || !Work(4))
					break;

				if (!Find(s, wanted, wanted.Length == 0 ? last + 1 : last, out found))
					return false;
			}

			return !m_Stopped && AppendPart(b, s, last, s.Length) && ReturnBuilt(b, to);
		}

		static bool Split(Runtime r, int at, int count, int to)
		{
			bool done;
			string s, separator;
			uint limit;

			if (r.Stack[at].IsNullish)
				return r.FailType("String.prototype.split called on null or undefined");

			if (!r.Dispatch(at, count, to, r.SymbolSplit, 2, out done))
				return false;

			if (done)
				return true;

			if ((s = r.ToText(ref r.Stack[at])) == null || !r.LimitArgument(at, count, 1, out limit) || (separator = r.TextArgument(at, count, 0)) == null)
				return false;

			JsArray parts;

			if (!r.Collect(out parts))
				return false;

			if (limit == 0)
				return r.Return(to, parts);

			if (r.Argument(at, count, 0).IsUndefined)
				return r.AddPart(parts, Value.Of(s)) && r.Return(to, parts);

			if (separator.Length == 0)
			{
				int length = (int)Math.Min(limit, (uint)s.Length);

				if (!r.Room(16L * length) || !r.Work(length))
					return false;

				var items = new Value[length];

				for (int k = 0; k < length; k++)
					items[k].SetObject(Tag.String, r.Character(s[k]));

				return r.Return(to, r.MakeArray(items, length));
			}

			for (int last = 0; ; )
			{
				int found;

				if (!r.Find(s, separator, last, out found) || !r.AddPart(parts, Value.Of(r.Piece(s, last, found < 0 ? s.Length : found))))
					return false;

				if (found < 0 || parts.Length >= limit)
					return r.Return(to, parts);

				last = found + separator.Length;
			}
		}

		bool LimitArgument(int at, int count, int k, out uint limit)
		{
			double d;
			limit = uint.MaxValue;

			if (Argument(at, count, k).IsUndefined)
				return true;

			if (!ToNumber(ref Stack[at + 1 + k], out d))
				return false;

			limit = unchecked((uint)ToInt32(d));
			return true;
		}

		// An array for results, in a register where the memory limit sees it.
		bool Collect(out JsArray parts)
		{
			int c;
			parts = null;

			if (!Reserve(1, out c))
				return false;

			Charge(JsArray.Bytes + 64);
			parts = MakeArray(new Value[4], 0);
			Stack[c].SetObject(Tag.Array, parts);
			return true;
		}

		// To an array of Collect, which no script has seen.
		bool AddPart(JsArray parts, Value v)
		{
			if (parts.Length == parts.Items.Length)
				return SetItem(parts, parts.Length, ref v) && Work(2);

			parts.Items[parts.Length++].Set(ref v);
			return Work(2);
		}

		// ---- for texts and patterns ----

		static readonly string[] None = new string[0];

		// White space and line ends, as trim and \s have them.
		static bool IsSpace(char c)
		{
			return c == ' ' || c >= 9 && c <= 13 || c >= 0xA0 && (c == 0xA0 || c == 0x1680 || c >= 0x2000 && c <= 0x200A || c == 0x2028 || c == 0x2029 || c == 0x202F || c == 0x205F || c == 0x3000 || c == 0xFEFF);
		}

		// The last short pieces, by their length and three of their characters. Who takes texts apart gets the same words again and again: then there is
		// nothing to allocate, and a piece that is the name of a property is the very text of the name, which is found at once.
		const int LongestPiece = 12;
		readonly string[] m_Pieces = new string[256];
		int m_PieceLuck, m_PieceTurn; // so often in a row there may be a new one: after that only one of 64 pieces looks, until one is known

		string ShortPiece(string s, int from, int length)
		{
			ReadOnlySpan<char> all = s;
			uint hash = (uint)(((all[from] * 31 + all[from + (length >> 1)]) * 31 + all[from + length - 1]) * 31 + length) * 2654435761;
			ref string known = ref m_Pieces[hash >> 24];

			if (known != null && known.Length == length)
			{
				ReadOnlySpan<char> old = known;
				int k = 0;

				while (k < old.Length && old[k] == all[from + k])
					k++;

				if (k == length)
				{
					m_PieceLuck = 64;
					return known;
				}
			}

			m_PieceLuck--;
			Charge(24 + 2 * length);
			string piece = s.Substring(from, length);
			Name name = NameOf(piece, false);
			return known = name != null ? name.Text : piece;
		}

		// A part of a text as a text, without a copy where there is one.
		string Piece(string s, int from, int end)
		{
			int length = end - from;

			if (length <= 1)
				return length <= 0 ? "" : Character(s[from]);

			if (length == s.Length)
				return s;

			if (length <= LongestPiece && (m_PieceLuck > 0 || (++m_PieceTurn & 63) == 0))
				return ShortPiece(s, from, length);

			Charge(24 + 2 * length);
			return s.Substring(from, length);
		}

		bool GetLength(int of, Name name, int free, out double length)
		{
			Value v = Stack[of];
			length = 0;

			if (!Get(ref v, name, free) || !ToNumber(ref Stack[free], out length))
				return false;

			length = length > 0 ? Math.Min(Math.Floor(length), 9007199254740991) : 0;
			return true;
		}

		// The text of the k-th argument; "undefined" when there is none.
		string TextArgument(int at, int count, int k)
		{
			return k >= count ? "undefined" : ToText(ref Stack[at + 1 + k]);
		}

		// Symbol.match decides, then what it is.
		bool IsRegExp(Value v, out bool result)
		{
			int c;
			result = false;

			if (!v.HasProperties)
				return true;

			if (!Reserve(1, out c) || !Get(ref v, SymbolMatch, c))
				return false;

			result = Stack[c].IsUndefined ? ((JsObject)v.Object).Data is Pattern : Stack[c].Truthy;
			return true;
		}

		// GetSubstitution. The groups are those of the last match of program, or without one an array of texts and an object with the names. free: a register.
		bool AppendTemplate(StringBuilder b, string template, string s, int start, int end, string[] groups, RegExpProgram program, Value names, int free, string matched = null)
		{
			int count = program != null ? program.GroupCount - 1 : groups.Length;

			for (int k = 0; ; )
			{
				int mark = template.IndexOf('$', k);

				if (mark < 0 || mark == template.Length - 1)
					return AppendPart(b, template, k, template.Length);

				if (!AppendPart(b, template, k, mark))
					return false;

				char c = template[mark + 1];
				k = mark + 2;
				bool ok = true;

				if (c == '$')
					ok = AppendPart(b, "$", 0, 1);
				else if (c == '&')
					ok = matched != null ? AppendPart(b, matched, 0, matched.Length) : AppendPart(b, s, start, end);
				else if (c == '`')
					ok = AppendPart(b, s, 0, start);
				else if (c == '\'')
					ok = AppendPart(b, s, Math.Min(end, s.Length), s.Length);
				else if (c >= '0' && c <= '9')
				{
					int group = c - '0';

					if (k < template.Length && template[k] >= '0' && template[k] <= '9')
					{
						if (10 * group + template[k] - '0' <= count)
							group = 10 * group + template[k++] - '0';
					}

					if (group < 1 || group > count)
						ok = AppendPart(b, template, mark, k);
					else if (program == null)
						ok = groups[group - 1] == null || AppendPart(b, groups[group - 1], 0, groups[group - 1].Length);
					else if (m_Matcher.End(group) >= 0)
						ok = AppendPart(b, s, m_Matcher.Start(group), m_Matcher.End(group));
				}
				else
				{
					int close = c == '<' && (program != null ? program.GroupNames.Length > 0 : !names.IsUndefined) ? template.IndexOf('>', k) : -1;

					if (close < 0)
					{
						k = mark + 1;
						ok = AppendPart(b, "$", 0, 1);
					}
					else
					{
						string name = template.Substring(k, close - k), text;
						k = close + 1;

						if (program == null)
						{
							if (!Get(ref names, NameOf(name, true), free))
								return false;

							if (!Stack[free].IsUndefined)
								ok = (text = ToText(ref Stack[free])) != null && AppendPart(b, text, 0, text.Length);
						}
						else
							for (int n = 0; n < program.GroupNames.Length && ok; n++)
								if (program.GroupNames[n] == name && m_Matcher.End(program.GroupNumbers[n]) >= 0)
									ok = AppendPart(b, s, m_Matcher.Start(program.GroupNumbers[n]), m_Matcher.End(program.GroupNumbers[n]));
					}
				}

				if (!ok || !Work(4))
					return false;
			}
		}
	}
}
