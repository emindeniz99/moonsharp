using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// What other parts of the language get from Intl: upper and lower case of a language, and toLocaleString of arrays and big integers.
	sealed partial class IntlLibrary
	{
		readonly Many<JsObject> m_Joining = new Many<JsObject>(); // arrays whose toLocaleString runs now: one in itself is empty

		void SetupTexts()
		{
			R.Method(R.StringProto, "toLocaleUpperCase", 0, (r, at, n, to) => ChangeCase(at, n, to, true));
			R.Method(R.StringProto, "toLocaleLowerCase", 0, (r, at, n, to) => ChangeCase(at, n, to, false));
			R.Method(R.ArrayProto, "toLocaleString", 0, (r, at, n, to) => JoinLocale(at, n, to));

			JsObject proto = PrototypeOf("Int8Array");

			if (proto != null && R.PrototypeOf(proto, out proto))
				R.Method(proto, "toLocaleString", 0, (r, at, n, to) => r.Stack[at].IsObject && ((JsObject)r.Stack[at].Object).Kind == ObjectKind.View ? JoinLocale(at, n, to) : r.FailType("this is not a typed array."));

			if ((proto = PrototypeOf("BigInt")) != null)
				R.Method(proto, "toLocaleString", 0, (r, at, n, to) =>
				{
					NumberFormatter f;
					Value self = Runtime.Unbox(r.Stack[at]);

					if (!self.Is(Tag.BigInt))
						return r.FailType("BigInt.prototype.toLocaleString requires that 'this' be a BigInt");

					return LocaleNumber(at, n, out f) && ToNumeric(self, m_Digits) && FormatNumber(f, to);
				});
		}

		// Of a class that the host added before Intl, or null.
		JsObject PrototypeOf(string name)
		{
			Value v;

			if (!Get(Value.Of(R.Global), name, out v) || !v.IsFunction || !Get(v, "prototype", out v))
				return null;

			return (JsObject)v.Object;
		}

		bool JoinLocale(int at, int n, int to)
		{
			JsObject o;
			Value length, locales = R.Argument(at, n, 0), options = R.Argument(at, n, 1);
			double count;
			int c;

			if (!R.ToObject(R.Stack[at], out o))
				return false;

			Value self = Value.Of(o);

			if (!Get(self, "length", out length) || !R.ToNumber(ref length, out count) || !R.Reserve(3, out c))
				return false;

			if (m_Joining.IndexOf(o) >= 0)
				return R.Return(to, "");

			var b = new StringBuilder();
			long held = m_Held;
			int joining = m_Joining.Count;
			bool ok = true;
			m_Joining.Add(o);

			for (double k = 0; k < count && ok; k++)
			{
				Value item = Value.Undefined, f, key = Value.Of(k);
				string one = null;
				int place;
				Name name;
				ok = R.Work(8) && Hold(2) && R.KeyOf(ref key, true, out place, out name) && Get(self, place, name, out item);

				if (ok && k > 0)
					b.Append(',');

				if (!ok)
					break;

				if (item.IsNullish)
					continue;

				ok = Get(item, "toLocaleString", out f) && (f.IsFunction || R.FailType("toLocaleString is not a function"));

				if (!ok)
					break;

				R.Stack[c].Set(ref item);
				R.Stack[c + 1].Set(ref locales);
				R.Stack[c + 2].Set(ref options);
				ok = R.Call((JsFunction)f.Object, c, 2, c);

				if (ok)
				{
					item = R.Stack[c];
					ok = (one = R.ToText(ref item)) != null && Hold(2L * one.Length) && (b.Length < 1 << 28 || R.RoomForText((long)b.Length + one.Length));
				}

				if (ok)
					b.Append(one);
			}

			m_Joining.Cut(joining);
			m_Held = held;
			return ok && R.RoomForText(b.Length) && R.Return(to, b.ToString());
		}

		// ---- upper and lower case ----

		// Turkish and Azeri have an i with a dot and one without, and Lithuanian keeps the dot of an i under an accent: https://www.unicode.org/Public/17.0.0/ucd/SpecialCasing.txt
		bool ChangeCase(int at, int n, int to, bool isUpper)
		{
			List<string> locales;
			Value self = R.Stack[at];
			string s;

			if (self.IsNullish)
				return R.FailType("String.prototype.toLocale" + (isUpper ? "Upper" : "Lower") + "Case called on null or undefined");

			if ((s = R.ToText(ref self)) == null || !Locales(R.Argument(at, n, 0), out locales))
				return false;

			string locale = locales.Count > 0 ? locales[0] : m_Default;
			int end = locale.IndexOf('-');
			string language = end < 0 ? locale : locale.Substring(0, end);

			if (language == "tr" || language == "az" || language == "lt")
			{
				if (!R.Work(s.Length) || !R.RoomForText(2L * s.Length))
					return false;

				s = language == "lt" ? isUpper ? LithuanianUpper(s) : LithuanianLower(s) : isUpper ? s.Replace('i', '\u0130') : TurkishLower(s);
			}

			R.Stack[at].SetObject(Tag.String, s);
			return R.ChangeCase(at, to, isUpper);
		}

		static string TurkishLower(string s)
		{
			var b = new StringBuilder(s.Length);

			for (int k = 0; k < s.Length; k++)
			{
				char c = s[k];
				int dot;

				if (c == '\u0130')
					b.Append('i');
				else if (c != 'I')
					b.Append(c);
				else if ((dot = MarkAfter(s, k, true)) < 0)
					b.Append('\u0131');
				else
				{
					// I and a dot above are one letter.
					b.Append('i').Append(s, k + 1, dot - k - 1);
					k = dot;
				}
			}

			return b.ToString();
		}

		static string LithuanianUpper(string s)
		{
			var b = new StringBuilder(s.Length);

			for (int k = 0; k < s.Length; k++)
			{
				int dot = HasSoftDot(s[k]) ? MarkAfter(s, k, true) : -1;
				b.Append(s[k]);

				if (dot < 0)
					continue;

				b.Append(s, k + 1, dot - k - 1);
				k = dot;
			}

			return b.ToString();
		}

		static string LithuanianLower(string s)
		{
			var b = new StringBuilder(s.Length + 8);

			for (int k = 0; k < s.Length; k++)
				switch (s[k])
				{
					case '\u00cc': b.Append("i\u0307\u0300"); break;
					case '\u00cd': b.Append("i\u0307\u0301"); break;
					case '\u0128': b.Append("i\u0307\u0303"); break;
					case 'I':
					case 'J':
					case '\u012e':
						b.Append(s[k] == 'I' ? 'i' : s[k] == 'J' ? 'j' : '\u012f');

						if (MarkAfter(s, k, false) >= 0)
							b.Append('\u0307');

						break;
					default: b.Append(s[k]); break;
				}

			return b.ToString();
		}

		static bool HasSoftDot(char c)
		{
			return c == 'i' || c == 'j' || c == '\u012f' || c == '\u0249' || c == '\u0268' || c == '\u029d' || c == '\u02b2' || c == '\u03f3' || c == '\u0456' || c == '\u0458' || c == '\u1d62' || c == '\u1d96' || c == '\u1da4' || c == '\u1da8'
				|| c == '\u1e2d' || c == '\u1ecb' || c == '\u2071' || c == '\u2148' || c == '\u2149' || c == '\u2c7c';
		}

		// The place of a mark above the letter at k, with only marks below it in between, or -1. dot: only U+0307 will do.
		static int MarkAfter(string s, int k, bool dot)
		{
			for (k++; k < s.Length; k++)
			{
				char c = s[k];

				if (c == '\u0307' || !dot && (c >= '\u0300' && c <= '\u0314' || c >= '\u033d' && c <= '\u0344' || c == '\u0346' || c >= '\u034a' && c <= '\u034c' || c >= '\u0350' && c <= '\u0352' || c == '\u0357' || c >= '\u0363' && c <= '\u036f'))
					return k;

				bool isBelow = c >= '\u0316' && c <= '\u0319' || c >= '\u031b' && c <= '\u0333' || c >= '\u0339' && c <= '\u033c' || c == '\u0345' || c >= '\u0347' && c <= '\u0349' || c >= '\u034d' && c <= '\u034e' || c >= '\u0353' && c <= '\u0356';

				// U+101FD and U+1D165 are outside of the first 65,536 characters.
				if (!isBelow && k + 1 < s.Length && (c == '\ud800' && s[k + 1] == '\uddfd' || c == '\ud834' && s[k + 1] == '\udd65'))
				{
					isBelow = true;
					k++;
				}

				if (!isBelow)
					return -1;
			}

			return -1;
		}
	}
}
