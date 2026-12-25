using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.PluralRules.
	sealed partial class IntlLibrary
	{
		sealed class PluralFormat : DigitOptions
		{
			public string Locale;
			public LocaleData Data;
			public bool IsOrdinal, IsLong;
			public PluralRules Rules;
			public NumberFormatter Compact; // for notation: "compact", which has to find the exponent
		}

		static readonly string[] s_PluralTypes = { "cardinal", "ordinal" };

		void SetupPluralRules()
		{
			JsObject proto;
			Shape shape = null;
			JsObject owner = null;
			JsObject all = Class("PluralRules", false, (r, at, n, to) =>
			{
				List<string> requested;
				Value options;
				string matcher;
				int type, notation, compact;
				var p = new PluralFormat();

				if (!r.ReadPrototype(owner) || !Locales(r.Argument(at, n, 0), out requested) || !CoerceOptions(r.Argument(at, n, 1), out options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher)
					|| !Option(options, "type", s_PluralTypes, 0, out type) || !Option(options, "notation", s_Notations, 0, out notation))
					return false;

				p.Notation = (Notation)notation;

				if (!Option(options, "compactDisplay", s_CompactDisplays, 0, out compact) || !SetDigitOptions(options, p, 0, 3))
					return false;

				Resolved found = Resolve(requested, Array.Empty<string>(), Array.Empty<string>(), null);
				p.IsOrdinal = type == 1;
				p.IsLong = compact == 1;
				p.Locale = found.Locale;
				p.Data = found.Data;
				p.Rules = RulesFor(found.Data, p.IsOrdinal);

				if (notation != 0)
				{
					p.Compact = new NumberFormatter(found.Data, RulesFor(found.Data, false))
					{
						System = "latn", LeastWhole = p.LeastWhole, LeastDecimals = p.LeastDecimals, MostDecimals = p.MostDecimals, LeastDigits = p.LeastDigits, MostDigits = p.MostDigits, HasDecimals = p.HasDecimals,
						Increment = p.Increment, Mode = p.Mode, Priority = p.Priority, StripsZeros = p.StripsZeros, Notation = p.Notation, IsLong = p.IsLong
					};
					p.Compact.Prepare(m_Languages);
				}

				return Give(to, shape, p, p.Compact != null ? 1300 : 200);
			}, out proto);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);

			R.Method(proto, "select", 1, (r, at, n, to) =>
			{
				var self = DataOf<PluralFormat>(r.Stack[at]);
				return (self != null || FailThis("PluralRules.prototype.select", at)) && ToNumber(r.Argument(at, n, 0), m_Digits) && r.Return(to, Select(self, m_Digits));
			});
			R.Method(proto, "selectRange", 2, (r, at, n, to) =>
			{
				var self = DataOf<PluralFormat>(r.Stack[at]);

				if (self == null)
					return FailThis("PluralRules.prototype.selectRange", at);

				Value from = r.Argument(at, n, 0), end = r.Argument(at, n, 1);

				if (from.IsUndefined || end.IsUndefined)
					return r.FailType((from.IsUndefined ? "start" : "end") + " is undefined");

				if (!ToNumber(from, m_Digits) || !ToNumber(end, m_End))
					return false;

				if (m_Digits.IsNaN || m_End.IsNaN)
					return FailRange("Invalid argument: a range has no NaN");

				string first = Select(self, m_Digits), last = Select(self, m_End);
				return r.Return(to, NumberFormatter.RangeForm(self.Data, first, last));
			});
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<PluralFormat>(r.Stack[at]);

				if (self == null)
					return FailThis("PluralRules.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "type", s_PluralTypes[self.IsOrdinal ? 1 : 0]);
				Put(o, "notation", s_Notations[(int)self.Notation]);

				if (self.Notation == Notation.Compact)
					Put(o, "compactDisplay", s_CompactDisplays[self.IsLong ? 1 : 0]);

				PutDigits(o, self);
				var categories = new List<string>();

				for (int k = 0; k < PluralRule.Categories.Length; k++)
					if (self.Rules.Has(k))
						categories.Add(PluralRule.Categories[k]);

				if (!GiveList(categories, to))
					return false;

				Put(o, "pluralCategories", r.Stack[to]);
				PutRounding(o, self);
				return r.Return(to, o);
			});
		}

		// Like ToNumeric, but a big integer is an error and a text loses what a number cannot hold.
		bool ToNumber(Value v, Digits d)
		{
			double number;

			if (!R.ToNumber(ref v, out number))
				return false;

			d.Set(number);
			return true;
		}

		static string Select(PluralFormat p, Digits d)
		{
			if (!d.IsFinite)
				return "other";

			Operands o;

			if (p.Compact != null)
			{
				NumberFormatter.Rounded r = p.Compact.Prepare(d);
				o = d.Operands(r.Decimals, r.Exponent);
			}
			else
				o = d.Operands(p.Round(d), 0);

			return p.Rules.Select(ref o);
		}
	}
}
