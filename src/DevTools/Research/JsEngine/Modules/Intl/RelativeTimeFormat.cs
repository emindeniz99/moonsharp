using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.RelativeTimeFormat: "in 3 days", "yesterday".
	sealed partial class IntlLibrary
	{
		sealed class RelativeTimeFormat : IntlData
		{
			public string Locale;
			public LocaleData Data;
			public int Width;
			public bool IsAuto; // numeric: "auto"
			public NumberFormatter Numbers;
		}

		static readonly string[] s_Numeric = { "always", "auto" }, s_RelativeUnits = { "second", "minute", "hour", "day", "week", "month", "quarter", "year" };

		void SetupRelativeTimeFormat()
		{
			JsObject proto;
			Shape shape = null;
			JsObject owner = null;
			JsObject all = Class("RelativeTimeFormat", false, (r, at, n, to) =>
			{
				List<string> requested;
				string matcher, system;
				int numeric;
				Value options;
				var f = new RelativeTimeFormat();

				if (!r.ReadPrototype(owner) || !Locales(r.Argument(at, n, 0), out requested) || !CoerceOptions(r.Argument(at, n, 1), out options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher)
					|| !TypeOption(options, "numberingSystem", "nu", out system) || !Option(options, "style", s_Lengths, 0, out f.Width) || !Option(options, "numeric", s_Numeric, 0, out numeric))
					return false;

				Resolved found = Resolve(requested, s_NumberKeys, new[] { system }, KnowsNumbers);
				f.Locale = found.Locale;
				f.Data = found.Data;
				f.IsAuto = numeric == 1;
				f.Numbers = new NumberFormatter(found.Data, RulesFor(found.Data, false)) { System = found.Values[0] };
				f.Numbers.Prepare(m_Languages);
				return Give(to, shape, f, 1200);
			}, out proto);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);
			R.Method(proto, "format", 2, (r, at, n, to) => FormatRelative(at, n, "format") && GiveText(to, m_Output));
			R.Method(proto, "formatToParts", 2, (r, at, n, to) => FormatRelative(at, n, "formatToParts") && GiveParts(to, m_Output, false, "unit"));
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<RelativeTimeFormat>(r.Stack[at]);

				if (self == null)
					return FailThis("RelativeTimeFormat.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "style", s_Lengths[self.Width]);
				Put(o, "numeric", s_Numeric[self.IsAuto ? 1 : 0]);
				Put(o, "numberingSystem", self.Numbers.System);
				return r.Return(to, o);
			});
		}

		bool FormatRelative(int at, int n, string name)
		{
			var self = DataOf<RelativeTimeFormat>(R.Stack[at]);
			double value;
			string text;

			if (self == null)
				return FailThis("RelativeTimeFormat.prototype." + name, at);

			Value v = R.Argument(at, n, 0), given = R.Argument(at, n, 1);

			if (!R.ToNumber(ref v, out value) || (text = R.ToText(ref given)) == null)
				return false;

			string unit = text.EndsWith("s", StringComparison.Ordinal) ? text.Substring(0, text.Length - 1) : text;

			if (Array.IndexOf(s_RelativeUnits, unit) < 0)
				return FailRange("Invalid unit argument for " + name + "() '" + Runtime.Shortened(text) + "'");

			if (double.IsNaN(value) || double.IsInfinity(value))
				return FailRange("Value need to be finite number for Intl.RelativeTimeFormat.prototype." + name + "()");

			m_Output.Clear();
			char width = s_Lengths[self.Width][0];

			if (self.IsAuto && Math.Abs(value) <= 2 && Math.Floor(value) == value)
			{
				string word = LocaleData.Labelled(self.Data.Find("r.", width, unit), R.NumberText(value));

				if (word != null)
				{
					m_Output.Add(word, PartName.Literal);
					return true;
				}
			}

			bool isPast = value < 0 || value == 0 && 1 / value < 0;
			m_Digits.Set(Math.Abs(value));
			NumberFormatter.Rounded r = self.Numbers.Prepare(m_Digits);
			string pattern = LocaleData.Form(self.Data.Find("r.", width, unit + (isPast ? ".past" : ".future")), self.Numbers.CategoryOf(m_Digits, r));
			int place = pattern.IndexOf("{0}", StringComparison.Ordinal);

			if (place < 0)
			{
				m_Output.Add(pattern, PartName.Literal);
				return true;
			}

			m_Output.Add(pattern, 0, place, PartName.Literal);
			m_Output.Unit = unit;
			self.Numbers.Write(m_Digits, r, m_Output);
			m_Output.Unit = null;
			m_Output.Add(pattern, place + 3, pattern.Length - place - 3, PartName.Literal);
			return true;
		}
	}
}
