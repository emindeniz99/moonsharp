using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Intl.ListFormat: "A, B, and C".
	sealed partial class IntlLibrary
	{
		sealed class ListFormat : IntlData
		{
			public string Locale;
			public int Type, Width;
			public string Two, Start, Middle, End;
			public bool IsSpanish;
		}

		static readonly string[] s_ListTypes = { "conjunction", "disjunction", "unit" }, s_ListNames = { "and", "or", "unit" }, s_Lengths = { "long", "short", "narrow" };

		void SetupListFormat()
		{
			JsObject proto;
			Shape shape = null;
			JsObject owner = null;
			JsObject all = Class("ListFormat", false, (r, at, n, to) =>
			{
				List<string> requested;
				string matcher;
				var f = new ListFormat();
				Value options = r.Argument(at, n, 1);

				if (!r.ReadPrototype(owner) || !Locales(r.Argument(at, n, 0), out requested) || !CheckOptions(options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher)
					|| !Option(options, "type", s_ListTypes, 0, out f.Type) || !Option(options, "style", s_Lengths, 0, out f.Width))
					return false;

				Resolved found = Resolve(requested, Array.Empty<string>(), Array.Empty<string>(), null);
				f.Locale = found.Locale;
				SetPatterns(f, found.Data);
				return Give(to, shape, f, 400);
			}, out proto);
			shape = R.NewRoot(proto);
			owner = proto;
			SupportedLocalesOf(all);
			R.Method(proto, "format", 1, (r, at, n, to) => JoinArgument(at, n, "format") && GiveText(to, m_Output));
			R.Method(proto, "formatToParts", 1, (r, at, n, to) => JoinArgument(at, n, "formatToParts") && GiveParts(to, m_Output));
			R.Method(proto, "resolvedOptions", 0, (r, at, n, to) =>
			{
				var self = DataOf<ListFormat>(r.Stack[at]);

				if (self == null)
					return FailThis("ListFormat.prototype.resolvedOptions", at);

				PlainObject o = NewObject();
				Put(o, "locale", self.Locale);
				Put(o, "type", s_ListTypes[self.Type]);
				Put(o, "style", s_Lengths[self.Width]);
				return r.Return(to, o);
			});
		}

		static void SetPatterns(ListFormat f, LocaleData data)
		{
			string[] parts = data.Find("list.", s_Lengths[f.Width][0], s_ListNames[f.Type]).Split('|');
			f.Two = parts[0];
			f.Start = parts[1];
			f.Middle = parts[2];
			f.End = parts[3];
			f.IsSpanish = data.Name.StartsWith("es", StringComparison.Ordinal);
		}

		bool JoinArgument(int at, int n, string name)
		{
			var self = DataOf<ListFormat>(R.Stack[at]);
			List<string> items;

			if (self == null)
				return FailThis("ListFormat.prototype." + name, at);

			if (!Texts(R.Argument(at, n, 0), out items))
				return false;

			long length = 0;

			foreach (string item in items)
				length += item.Length + 16;

			if (!R.RoomForText(length))
				return false;

			m_Output.Clear();
			Join(self, items, m_Output);
			return true;
		}

		// StringListFromIterable.
		bool Texts(Value given, out List<string> list)
		{
			long held = m_Held;
			bool ok = ReadTexts(given, out list);
			m_Held = held;
			return ok;
		}

		bool ReadTexts(Value given, out List<string> list)
		{
			int own, step;
			list = new List<string>();

			if (given.IsUndefined)
				return true;

			if (!R.Reserve(3, out own))
				return false;

			R.Stack[own].Set(ref given);

			if (!R.OpenIterator(own))
				return false;

			while ((step = R.StepIterator(own, own + 2)) > 0)
			{
				Value v = R.Stack[own + 2];

				if (!v.IsText)
				{
					R.FailType("Iterable yielded " + R.TextOf(v) + " which is not a string");
					return R.CloseIterator(own, true);
				}

				string text = R.ToText(ref v);
				list.Add(text);

				if (!R.Work(8) || !Hold(64 + 2L * text.Length))
					return false;
			}

			return step == 0;
		}

		static void Join(ListFormat f, List<string> items, Output to)
		{
			for (int k = 0; k < items.Count; k++)
			{
				if (k > 0)
					AddBetween(f, items.Count == 2 ? f.Two : k == 1 ? f.Start : k == items.Count - 1 ? f.End : f.Middle, items[k], to);

				to.AddApart(items[k], PartName.Element);
			}
		}

		// What a pattern "{0} and {1}" has between the two. In front of and behind them no language has anything.
		static void AddBetween(ListFormat f, string pattern, string next, Output to)
		{
			string between = pattern.Substring(3, pattern.Length - 6);

			if (f.IsSpanish && next.Length > 0)
			{
				if (between == " y " && SoundsLikeI(next))
					between = " e ";
				else if (between == " o " && SoundsLikeO(next))
					between = " u ";
			}

			to.Add(between, PartName.Literal);
		}

		static bool SoundsLikeI(string s)
		{
			if ((s[0] | 32) == 'i')
				return true;

			return (s[0] | 32) == 'h' && s.Length > 1 && (s[1] | 32) == 'i' && (s.Length == 2 || (s[2] | 32) != 'a' && (s[2] | 32) != 'e');
		}

		// Ocho and once too.
		static bool SoundsLikeO(string s)
		{
			return (s[0] | 32) == 'o' || s[0] == '8' || (s[0] | 32) == 'h' && s.Length > 1 && (s[1] | 32) == 'o' || s[0] == '1' && s.Length > 1 && s[1] == '1' && (s.Length == 2 || s[2] == ' ');
		}
	}
}
