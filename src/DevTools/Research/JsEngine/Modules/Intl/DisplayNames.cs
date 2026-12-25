using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.DisplayNames: the names of languages, regions, scripts, currencies, calendars and parts of a date. Without the file with the names of a language the codes come back.
	sealed partial class IntlLibrary
	{
		sealed class DisplayNames : IntlData
		{
			public string Locale;
			public LocaleData Data;
			public int Style, Type;
			public bool HasFallback, IsStandard;
		}

		static readonly string[] s_NameStyles = { "narrow", "short", "long" }, s_NameTypes = { "language", "region", "script", "currency", "calendar", "dateTimeField" }, s_Fallbacks = { "code", "none" };
		static readonly string[] s_LanguageDisplays = { "dialect", "standard" };
		static readonly string[] s_DateFields = { "era", "year", "quarter", "month", "weekOfYear", "weekday", "day", "dayPeriod", "hour", "minute", "second", "timeZoneName" };

		void SetupDisplayNames()
		{
			JsObject proto;
			Shape shape = null;
			JsObject owner = null;
			JsObject all = Class("DisplayNames", false, (r, at, n, to) =>
			{
				List<string> requested;
				string matcher;
				int fallback, display;
				var d = new DisplayNames();
				Value options = r.Argument(at, n, 1);

				if (!r.ReadPrototype(owner) || !Locales(r.Argument(at, n, 0), out requested))
					return false;

				if (!options.HasProperties)
					return r.FailType("The options of Intl.DisplayNames must be an object");

				if (!Option(options, "localeMatcher", s_Matchers, "best fit", out matcher) || !Option(options, "style", s_NameStyles, 2, out d.Style) || !Option(options, "type", s_NameTypes, -1, out d.Type))
					return false;

				if (d.Type < 0)
					return r.FailType("Required option \"type\" must not be undefined");

				if (!Option(options, "fallback", s_Fallbacks, 0, out fallback) || !Option(options, "languageDisplay", s_LanguageDisplays, 0, out display))
					return false;

				Resolved found = Resolve(requested, Array.Empty<string>(), Array.Empty<string>(), null);
				d.Locale = found.Locale;
				d.Data = found.Data;
				d.HasFallback = fallback == 0;
				d.IsStandard = display == 1;
				return Give(to, shape, d, 100);
			}, out proto, 2);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);
			R.Method(proto, "of", 1, (r, at, n, to) =>
			{
				var self = DataOf<DisplayNames>(r.Stack[at]);
				Value v = r.Argument(at, n, 0);
				string code, name;

				if (self == null)
					return FailThis("DisplayNames.prototype.of", at);

				if ((code = r.ToText(ref v)) == null || !CodeOf(self.Type, ref code))
					return false;

				name = NameFor(self, code) ?? (self.HasFallback ? code : null);
				return name == null ? r.Return(to, Value.Undefined) : r.Return(to, name);
			});
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<DisplayNames>(r.Stack[at]);

				if (self == null)
					return FailThis("DisplayNames.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "style", s_NameStyles[self.Style]);
				Put(o, "type", s_NameTypes[self.Type]);
				Put(o, "fallback", s_Fallbacks[self.HasFallback ? 0 : 1]);

				if (self.Type == 0)
					Put(o, "languageDisplay", s_LanguageDisplays[self.IsStandard ? 1 : 0]);

				return r.Return(to, o);
			});
		}

		// CanonicalCodeForDisplayNames.
		bool CodeOf(int type, ref string code)
		{
			bool isOne;

			if (!RoomForTag(code))
				return false;

			switch (type)
			{
				case 0:
					LanguageTag tag = LanguageTag.Parse(code);
					isOne = tag != null && tag.Extensions.Count == 0 && code.IndexOf("-u-", StringComparison.OrdinalIgnoreCase) < 0;

					if (isOne)
					{
						tag.Canonicalize(m_Languages.Tags);
						code = tag.ToString();
					}

					break;
				case 1:
					isOne = LanguageTag.IsRegion(code);
					code = code.ToUpperInvariant();
					break;
				case 2:
					isOne = LanguageTag.IsScript(code);
					code = isOne ? char.ToUpperInvariant(code[0]) + code.Substring(1).ToLowerInvariant() : code;
					break;
				case 3:
					isOne = IsCurrency(code);
					code = code.ToUpperInvariant();
					break;
				case 4:
					isOne = LanguageTag.IsType(code);
					code = code.ToLowerInvariant();
					break;
				default:
					isOne = Array.IndexOf(s_DateFields, code) >= 0;
					break;
			}

			return isOne || FailRange("Invalid argument to Intl.DisplayNames.prototype.of");
		}

		static string NameFor(DisplayNames d, string code)
		{
			char width = s_NameStyles[d.Style][0];

			switch (d.Type)
			{
				case 0: return LanguageName(d, code);
				case 1: return (width != 'l' ? d.Data.FindName("t." + code + ".short") : null) ?? d.Data.FindName("t." + code);
				case 2: return d.Data.FindName("s." + code);
				case 3:
					string names = d.Data.Find("cn." + code) ?? d.Data.FindName("cn." + code);
					return names?.Split('|')[0];
				case 4: return d.Data.FindName("k." + code) ?? (code == "gregory" ? d.Data.FindName("k.gregorian") : null);
				default: return d.Data.FindName("f.", width, code);
			}
		}

		// "British English", "Chinese (Traditional, Taiwan)".
		static string LanguageName(DisplayNames d, string code)
		{
			LanguageTag tag = LanguageTag.Parse(code);
			string name = null, script = tag.Script, region = tag.Region;
			bool isShort = d.Style < 2;

			if (!d.IsStandard)
			{
				if (script.Length > 0 && region.Length > 0)
				{
					if ((name = Language(d, tag.Language + "-" + script + "-" + region, isShort)) != null)
						script = region = "";
				}
				else if (script.Length > 0 && (name = Language(d, tag.Language + "-" + script, isShort)) != null)
					script = "";
				else if (region.Length > 0 && (name = Language(d, tag.Language + "-" + region, isShort)) != null)
					region = "";
			}

			name = name ?? Language(d, tag.Language, isShort);

			if (name == null)
				return null;

			string[] patterns = d.Data.FindName("locale").Split('|');
			string more = "";

			foreach (string part in new[] { script.Length > 0 ? d.Data.FindName("s." + script) ?? script : "", region.Length > 0 ? (isShort ? d.Data.FindName("t." + region + ".short") : null) ?? d.Data.FindName("t." + region) ?? region : "" })
				if (part.Length > 0)
					more = more.Length == 0 ? part : patterns[1].Replace("{0}", more).Replace("{1}", part);

			foreach (string variant in tag.Variants)
			{
				string part = d.Data.FindName("v." + variant) ?? variant.ToUpperInvariant();
				more = more.Length == 0 ? part : patterns[1].Replace("{0}", more).Replace("{1}", part);
			}

			if (more.Length == 0)
				return name;

			// Brackets within brackets are square ones.
			more = patterns[0].IndexOf('（') >= 0 ? more.Replace('（', '［').Replace('）', '］') : more.Replace('(', '[').Replace(')', ']');
			return patterns[0].Replace("{0}", name).Replace("{1}", more);
		}

		static string Language(DisplayNames d, string code, bool isShort) { return (isShort ? d.Data.FindName("l." + code + ".short") : null) ?? d.Data.FindName("l." + code); }
	}
}
