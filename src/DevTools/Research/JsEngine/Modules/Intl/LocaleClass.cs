using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.Locale, and Intl.supportedValuesOf.
	sealed partial class IntlLibrary
	{
		Shape m_Locales;

		static readonly string[] s_CaseFirst = { "upper", "lower", "false" }, s_Days = { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };

		void SetupLocale()
		{
			JsObject proto;
			JsObject owner = null;
			Class("Locale", false, (r, at, n, to) => r.ReadPrototype(owner) && NewLocale(r.Argument(at, n, 0), r.Argument(at, n, 1), to), out proto, 1);
			owner = proto;
			m_Locales = R.NewRoot(proto);

			LocaleMethod(proto, "toString", (tag, to) => R.Return(to, tag.ToString()));
			LocaleMethod(proto, "maximize", (tag, to) =>
			{
				tag = LanguageTag.Parse(tag.ToString());
				tag.Maximize(m_Languages.Tags);
				return GiveLocale(tag, to);
			});
			LocaleMethod(proto, "minimize", (tag, to) =>
			{
				tag = LanguageTag.Parse(tag.ToString());
				tag.Minimize(m_Languages.Tags);
				return GiveLocale(tag, to);
			});
			LocaleGetter(proto, "baseName", tag => tag.Start());
			LocaleGetter(proto, "language", tag => tag.Language);
			LocaleGetter(proto, "script", tag => OrNull(tag.Script));
			LocaleGetter(proto, "region", tag => OrNull(tag.Region));
			LocaleGetter(proto, "variants", tag => OrNull(string.Join("-", tag.Variants)));
			LocaleGetter(proto, "calendar", tag => tag.Find("ca"));
			LocaleGetter(proto, "caseFirst", tag => tag.Find("kf"));
			LocaleGetter(proto, "collation", tag => tag.Find("co"));
			LocaleGetter(proto, "firstDayOfWeek", tag => tag.Find("fw"));
			LocaleGetter(proto, "hourCycle", tag => tag.Find("hc"));
			LocaleGetter(proto, "numberingSystem", tag => tag.Find("nu"));
			R.Getter(proto, "numeric", (r, at, n, to) =>
			{
				var tag = DataOf<LanguageTag>(r.Stack[at]);
				return tag != null ? r.Return(to, tag.Find("kn") == "") : FailThis("Locale.prototype.numeric", at);
			});

			LocaleMethod(proto, "getCalendars", (tag, to) => GiveOne(tag.Find("ca") ?? "gregory", to));
			LocaleMethod(proto, "getCollations", (tag, to) => GiveOne(tag.Find("co") ?? "default", to));
			LocaleMethod(proto, "getHourCycles", (tag, to) => GiveOne(tag.Find("hc") ?? (HourLetterFor(tag.Start()) == 'h' ? "h12" : "h23"), to));
			LocaleMethod(proto, "getNumberingSystems", (tag, to) =>
			{
				string found = Available(tag.Start());
				return GiveOne(tag.Find("nu") ?? (found == null ? "latn" : m_Languages.Locales[found].Parts("num")[0]), to);
			});
			LocaleMethod(proto, "getTextInfo", (tag, to) =>
			{
				PlainObject o = NewObject();
				Put(o, "direction", IsRightToLeft(tag) ? "rtl" : "ltr");
				return R.Return(to, o);
			});
			LocaleMethod(proto, "getWeekInfo", (tag, to) =>
			{
				string region = RegionOf(tag), first = tag.Find("fw") ?? "", weekend = m_Languages.GroupOf("weekend.", region) ?? "sat-sun";

				if (Array.IndexOf(s_Days, first) < 0)
					first = m_Languages.GroupOf("first.", region) ?? "mon";

				PlainObject o = NewObject();
				Put(o, "firstDay", Value.Of(Array.IndexOf(s_Days, first) + 1.0));
				int from = Array.IndexOf(s_Days, weekend.Substring(0, 3)) + 1, end = Array.IndexOf(s_Days, weekend.Substring(4)) + 1;
				var days = from == end ? new[] { Value.Of((double)from) } : new[] { Value.Of((double)from), Value.Of((double)end) };
				Put(o, "weekend", Value.Of(R.MakeArray(days, days.Length)));
				return R.Return(to, o);
			});

			R.Method(m_Intl, "supportedValuesOf", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				string key = r.ToText(ref v);
				var all = new List<string>();

				switch (key)
				{
					case null: return false;
					case "calendar":
						all.AddRange(CalendarData.Names);

						if (!m_Languages.HasCalendars)
							all.RemoveRange(2, all.Count - 2);

						break;
					case "collation":
						foreach (string name in new[] { "phonebk", "trad" })
							foreach (LocaleData data in m_Languages.Locales.Values)
								if (m_Languages.Sort != null && !all.Contains(name) && data.Find("sort." + name) != null)
									all.Add(name);

						break;
					case "currency":
						foreach (string currency in m_Languages.Locales["en"].Keys("cn."))
							all.Add(currency);

						break;
					case "numberingSystem":
						foreach (string system in m_Languages.Shared.Find("systems").Split('|'))
							all.Add(system.Substring(0, system.IndexOf(':')));

						break;
					case "timeZone": all.Add("UTC"); m_Zones?.AddNames(all); break;
					case "unit": all.AddRange(Units.Trim().Split(' ')); break;
					default: return FailRange("Invalid key : " + Runtime.Shortened(key));
				}

				all.Sort(string.CompareOrdinal);
				return GiveList(all, to);
			});
		}

		static string OrNull(string s) { return s.Length == 0 ? null : s; }

		void LocaleGetter(JsObject proto, string name, Func<LanguageTag, string> get)
		{
			R.Getter(proto, name, (r, at, n, to) =>
			{
				var tag = DataOf<LanguageTag>(r.Stack[at]);

				if (tag == null)
					return FailThis("Locale.prototype." + name, at);

				string text = get(tag);
				return text == null ? r.Return(to, Value.Undefined) : r.Return(to, text);
			});
		}

		void LocaleMethod(JsObject proto, string name, Func<LanguageTag, int, bool> f)
		{
			R.Method(proto, name, 0, (r, at, n, to) =>
			{
				var tag = DataOf<LanguageTag>(r.Stack[at]);
				return tag != null ? f(tag, to) : FailThis("Locale.prototype." + name, at);
			});
		}

		bool GiveLocale(LanguageTag tag, int to) { return Give(to, m_Locales, tag, 300 + 60 * tag.Attributes.Count + 100 * tag.Keys.Count); }

		bool GiveOne(string text, int to) { return GiveList(new List<string> { text }, to); }

		string RegionOf(LanguageTag tag)
		{
			if (tag.Region.Length > 0)
				return tag.Region;

			var full = new LanguageTag { Language = tag.Language, Script = tag.Script };
			full.Maximize(m_Languages.Tags);
			string found = full.Region.Length > 0 ? null : Available(tag.Start());
			return full.Region.Length > 0 ? full.Region : found != null ? m_Languages.Locales[found].Find("region") : "001";
		}

		const string RightToLeft = " Adlm Arab Aran Avst Chrs Cprt Elym Hatr Hebr Hung Khar Lydi Mand Mani Mend Merc Mero Narb Nbat Nkoo Orkh Ougr Palm Phli Phlp Phnx Prti Rohg Samr Sarb Sogd Sogo Syrc Thaa Yezi ";

		bool IsRightToLeft(LanguageTag tag)
		{
			var full = new LanguageTag { Language = tag.Language, Script = tag.Script, Region = tag.Region };
			full.Maximize(m_Languages.Tags);
			return full.Script.Length > 0 ? RightToLeft.IndexOf(" " + full.Script + " ", StringComparison.Ordinal) >= 0 : tag.Language == "ar" || tag.Language == "he" || tag.Language == "fa" || tag.Language == "ur";
		}

		bool NewLocale(Value given, Value givenOptions, int to)
		{
			Value options;
			string text, language, script, region, variants;

			if (!given.IsText && !given.HasProperties)
				return R.FailType("First argument to Intl.Locale constructor can't be empty or missing");

			LanguageTag tag = DataOf<LanguageTag>(given);

			if (tag != null)
				text = tag.ToString();
			else if ((text = R.ToText(ref given)) == null)
				return false;

			if (!CoerceOptions(givenOptions, out options) || !RoomForTag(text))
				return false;

			if ((tag = LanguageTag.Parse(text)) == null)
				return FailRange("Incorrect locale information provided");

			// The start of the tag first, in the one form that it has, and then what the options say.
			if (!Part(options, "language", LanguageTag.IsLanguage, out language) || !Part(options, "script", LanguageTag.IsScript, out script) || !Part(options, "region", LanguageTag.IsRegion, out region)
				|| !Part(options, "variants", AreVariants, out variants))
				return false;

			tag.Canonicalize(null);

			if (language != null)
				tag.Language = language.ToLowerInvariant();

			if (script != null)
				tag.Script = char.ToUpperInvariant(script[0]) + script.Substring(1).ToLowerInvariant();

			if (region != null)
				tag.Region = region.ToUpperInvariant();

			if (variants != null)
			{
				tag.Variants.Clear();
				tag.Variants.AddRange(variants.ToLowerInvariant().Split('-'));
			}

			tag.Canonicalize(m_Languages.Tags);
			string calendar, collation, day, cycle, first, system;
			int numeric;

			if (!Part(options, "calendar", LanguageTag.IsType, out calendar) || !Part(options, "collation", LanguageTag.IsType, out collation) || !Option(options, "firstDayOfWeek", null, null, out day))
				return false;

			if (day != null)
			{
				if (day.Length == 1 && day[0] >= '0' && day[0] <= '7')
					day = s_Days[(day[0] - '0' + 6) % 7];

				if (!LanguageTag.IsType(day))
					return FailRange("Incorrect locale information provided");
			}

			if (!Option(options, "hourCycle", s_HourCycles, null, out cycle) || !Option(options, "caseFirst", s_CaseFirst, null, out first) || !FlagOption(options, "numeric", out numeric)
				|| !Part(options, "numberingSystem", LanguageTag.IsType, out system))
				return false;

			Set(tag, "ca", calendar);
			Set(tag, "co", collation);
			Set(tag, "fw", day);
			Set(tag, "hc", cycle);
			Set(tag, "kf", first);
			Set(tag, "kn", numeric < 0 ? null : numeric == 1 ? "true" : "false");
			Set(tag, "nu", system);
			return GiveLocale(tag, to);
		}

		void Set(LanguageTag tag, string key, string value)
		{
			if (value != null)
				tag.Set(key, m_Languages.Tags?.Find("u." + key + "." + value.ToLowerInvariant()) ?? value.ToLowerInvariant());
		}

		bool Part(Value options, string name, Func<string, bool> isOne, out string text)
		{
			return Option(options, name, null, null, out text) && (text == null || RoomForTag(text) && isOne(text) || FailRange("Incorrect locale information provided"));
		}

		static bool AreVariants(string s)
		{
			var seen = new List<string>();

			foreach (string variant in s.ToLowerInvariant().Split('-'))
			{
				if (seen.Count == LanguageTag.MostVariants || !LanguageTag.IsVariant(variant) || seen.Contains(variant))
					return false;

				seen.Add(variant);
			}

			return true;
		}
	}
}
