using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.Collator and localeCompare. Script/collator.ts is the same.
	sealed partial class IntlLibrary
	{
		const int Base = 0, Accent = 1, Case = 2;

		sealed class Collator : IntlData
		{
			public IntlLibrary Library;
			public string Locale, Collation;
			public bool IsSearch, IgnoresMarks, IsNumeric;
			public int Sensitivity, CaseFirst; // the places in the lists below
			public LetterOrder Order;
			public JsFunction Bound;

			// The function that the getter compare gives. It is one of this object, so that the meter finds the object behind it.
			public bool Compare(Runtime r, int at, int n, int to)
			{
				Value a = r.Argument(at, n, 0), b = r.Argument(at, n, 1);
				string x = r.ToText(ref a), y;

				if (x == null)
					return false;

				Library.m_Held += 2L * x.Length;
				y = r.ToText(ref b);
				Library.m_Held -= 2L * x.Length;
				return y != null && Library.Compare(this, x, y, to);
			}
		}

		static readonly string[] s_Usages = { "sort", "search" }, s_Sensitivities = { "base", "accent", "case", "variant" }, s_CaseFirsts = { "upper", "lower", "false" }, s_CollatorKeys = { "co", "kf", "kn" };

		LetterForms m_LetterForms;
		readonly Dictionary<string, LetterOrder> m_Orders = new Dictionary<string, LetterOrder>(); // by their rules
		readonly Rows<long> m_WeightsA = new Rows<long>(), m_WeightsB = new Rows<long>();
		JsObject m_CollatorProto;
		Shape m_Collators;
		Collator m_LastCollator; // of localeCompare without options: a game sorts many names in one language
		string m_LastCollatorLocale;

		void SetupCollator()
		{
			JsObject all = Class("Collator", true, (r, at, n, to) =>
			{
				Collator c;
				return (r.NewTarget == null || r.ReadPrototype(m_CollatorProto)) && NewCollator(r.Argument(at, n, 0), r.Argument(at, n, 1), out c) && Give(to, m_Collators, c, 250);
			}, out m_CollatorProto);
			m_Collators = R.NewRoot(m_CollatorProto);
			SupportedLocalesOf(all);
			R.Method(m_CollatorProto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var c = DataOf<Collator>(r.Stack[at]);

				if (c == null)
					return FailThis("Collator.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", c.Locale);
				Put(o, "usage", s_Usages[c.IsSearch ? 1 : 0]);
				Put(o, "sensitivity", s_Sensitivities[c.Sensitivity]);
				Put(o, "ignorePunctuation", Value.Of(c.IgnoresMarks));
				Put(o, "collation", c.Collation);
				Put(o, "numeric", Value.Of(c.IsNumeric));
				Put(o, "caseFirst", s_CaseFirsts[c.CaseFirst]);
				return r.Return(to, o);
			});
			R.Getter(m_CollatorProto, "compare", (r, at, n, to) =>
			{
				var c = DataOf<Collator>(r.Stack[at]);

				if (c == null)
					return FailThis("Collator.prototype.compare", at);

				if (c.Bound == null)
				{
					r.Charge(JsFunction.Bytes + 64);
					c.Bound = new JsFunction { Name = "", Length = 2, Native = c.Compare };
				}

				return r.Return(to, c.Bound);
			});

			if (m_Languages.Sort != null)
				R.Method(R.StringProto, "localeCompare", 1, LocaleCompare);
		}

		bool LocaleCompare(Runtime r, int at, int n, int to)
		{
			Value self = r.Stack[at], that = r.Argument(at, n, 0), locales = r.Argument(at, n, 1), options = r.Argument(at, n, 2);

			if (self.IsNullish)
				return r.FailType("String.prototype.localeCompare called on null or undefined");

			string a = r.ToText(ref self), b;

			if (a == null)
				return false;

			long held = m_Held;
			m_Held += 2L * a.Length;
			Collator c = null;

			if ((b = r.ToText(ref that)) != null)
			{
				m_Held += 2L * b.Length;
				string name = locales.IsUndefined ? "" : locales.IsString ? (string)locales.Object : null;

				if (options.IsUndefined && name != null && m_LastCollatorLocale == name)
					c = m_LastCollator;
				else if (NewCollator(locales, options, out c) && options.IsUndefined && name != null)
				{
					m_LastCollator = c;
					m_LastCollatorLocale = name;
				}
			}

			m_Held = held;
			return c != null && Compare(c, a, b, to);
		}

		bool NewCollator(Value locales, Value given, out Collator c)
		{
			List<string> requested;
			Value options;
			string matcher, collation;
			int usage, numeric, first, marks;
			c = null;
			var made = new Collator { Library = this };

			if (!Locales(locales, out requested) || !CoerceOptions(given, out options) || !Option(options, "usage", s_Usages, 0, out usage) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher)
				|| !TypeOption(options, "collation", "co", out collation) || !FlagOption(options, "numeric", out numeric) || !Option(options, "caseFirst", s_CaseFirsts, -1, out first))
				return false;

			made.IsSearch = usage == 1;
			Resolved found = Resolve(requested, s_CollatorKeys, new[] { made.IsSearch ? null : collation, first < 0 ? null : s_CaseFirsts[first], numeric < 0 ? null : numeric > 0 ? "true" : "false" }, made.IsSearch ? KnowsSearch : (Knows)KnowsCollation);

			if (m_Languages.Sort == null)
				return FailRange("Intl.Collator needs the order of the letters: add the file sort.txt to the game");

			made.Locale = found.Locale;
			made.Collation = found.Values[0];
			made.CaseFirst = Array.IndexOf(s_CaseFirsts, found.Values[1]);
			made.IsNumeric = found.Values[2] == "true";
			string rules = (made.IsSearch ? found.Data.Find("sort.search") : made.Collation == "default" ? null : found.Data.Find("sort." + made.Collation)) ?? found.Data.Find("sort") ?? "";

			if (!OrderFor(rules, out made.Order) || !Option(options, "sensitivity", s_Sensitivities, 3, out made.Sensitivity) || !FlagOption(options, "ignorePunctuation", out marks))
				return false;

			made.IgnoresMarks = marks < 0 ? made.Order.IsShifted : marks > 0;
			c = made;
			return true;
		}

		bool KnowsCollation(LocaleData data, string key, ref string value)
		{
			value = value ?? (key == "co" ? "default" : "false");
			return key == "co" ? value != "search" && data.Find("sort." + value) != null : key == "kf" ? Array.IndexOf(s_CaseFirsts, value) >= 0 : value == "true" || value == "false";
		}

		// To search there is one order for each language.
		bool KnowsSearch(LocaleData data, string key, ref string value)
		{
			bool isKnown = KnowsCollation(data, key, ref value);
			return isKnown && key != "co";
		}

		bool OrderFor(string rules, out LetterOrder order)
		{
			if (m_Orders.TryGetValue(rules, out order))
				return true;

			// About 1 ms, and 150 KB.
			if (!R.Work(50000) || !R.Room(LetterForms.Bytes + 200000))
				return false;

			if (m_LetterForms == null)
			{
				m_LetterForms = new LetterForms(m_Languages.Sort);
				R.Charge(LetterForms.Bytes);
			}

			m_Orders[rules] = order = new LetterOrder(m_LetterForms, rules);
			R.Charge(order.Bytes);
			return true;
		}

		// ---- comparing ----

		bool Compare(Collator c, string a, string b, int to)
		{
			if (a == b)
				return R.Work(a.Length >> 3) && R.Return(to, 0.0);

			long count = (long)a.Length + b.Length;

			if (!R.Work((int)Math.Min(4 * count, int.MaxValue)) || count > 1000 && !R.Room(40 * count))
				return false;

			Rows<long> x = m_WeightsA, y = m_WeightsB;
			ReadWeights(c, a, x);
			ReadWeights(c, b, y);
			int order = Compare(c, x, y);

			// Not kept for one long text.
			if (count > 1000)
				x.Items = y.Items = new long[64];

			return R.Return(to, (double)order);
		}

		static void ReadWeights(Collator c, string text, Rows<long> all)
		{
			all.Count = 0;
			c.Order.Add(text, all, c.IsNumeric);

			if (!c.IgnoresMarks)
				return;

			// Punctuation does not count, and neither do marks on it.
			int count = 0;
			bool isOut = false;

			for (int k = 0; k < all.Count; k++)
			{
				long w = all.Items[k];
				isOut = w < c.Order.AfterMarks && (w >= LetterOrder.Primary || isOut);

				if (!isOut)
					all.Items[count++] = w;
			}

			all.Count = count;
		}

		// The levels at which two texts can differ: letters, whether they are small, marks, and forms of a letter.
		enum Level { Letter, Case, Mark, Form }

		static int Compare(Collator c, Rows<long> x, Rows<long> y)
		{
			int order = ByLevel(c, x, y, Level.Letter);

			if (order != 0 || c.Sensitivity == Base)
				return order;

			if (c.Sensitivity == Case)
				return ByLevel(c, x, y, Level.Case);

			order = ByLevel(c, x, y, Level.Mark, c.Order.IsBackwards);
			return order != 0 || c.Sensitivity == Accent ? order : ByLevel(c, x, y, Level.Form);
		}

		// The first place where the two are not the same at one level. What has nothing there does not count.
		static int ByLevel(Collator c, Rows<long> x, Rows<long> y, Level level, bool isBackwards = false)
		{
			int i = 0, j = 0;

			while (true)
			{
				long v = 0, w = 0;

				while (i < x.Count && v == 0)
					v = Part(c, x.Items[isBackwards ? x.Count - ++i : i++], level);

				while (j < y.Count && w == 0)
					w = Part(c, y.Items[isBackwards ? y.Count - ++j : j++], level);

				if (v != w)
					return v < w ? -1 : 1;

				if (v == 0)
					return 0;
			}
		}

		static long Part(Collator c, long w, Level level)
		{
			switch (level)
			{
				case Level.Letter: return w / LetterOrder.Primary;
				case Level.Mark: return LetterOrder.SecondaryOf(w);
				case Level.Case: return w < LetterOrder.Primary ? 0 : 1 + CaseOf(c, w);
				default:
					int form = LetterOrder.TertiaryOf(w);
					return form == 0 || c.CaseFirst == 2 ? form : form + 2048 * (w < LetterOrder.Primary ? 3 : CaseOf(c, w));
			}
		}

		static int CaseOf(Collator c, long w) { return c.CaseFirst == 0 ? 2 - (int)(w & 3) : (int)(w & 3); }
	}
}
