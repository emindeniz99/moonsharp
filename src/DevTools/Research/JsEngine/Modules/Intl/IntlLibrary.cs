using System;
using System.Collections.Generic;

namespace JsEngine
{
	// What is behind an object of Intl, for the memory limit.
	class IntlData : IHeld
	{
		public int Bytes;
		public JsFunction Bound; // what the getter format gives

		public void Visit(MemoryMeter meter)
		{
			meter.Count(Bytes);
			meter.Add(Bound);
		}
	}

	// Intl, by https://tc39.es/ecma402/ : the operations here have the names of that text where they do the same.
	sealed partial class IntlLibrary : IHeld
	{
		readonly Runtime R;
		readonly Languages m_Languages;
		readonly Output m_Output = new Output();
		readonly Digits m_Digits = new Digits(), m_End = new Digits();
		readonly Dictionary<string, PluralRules> m_Cardinal = new Dictionary<string, PluralRules>(), m_Ordinal = new Dictionary<string, PluralRules>();
		readonly Name m_Fallback; // where a NumberFormat is that was made without new for an object that is one by its prototype
		JsObject m_Intl;
		Shape m_Plain; // of the objects that scripts get
		string m_Default;
		long m_Held; // bytes of texts that a function here has only in C# while it calls scripts. It puts back what was here before when it ends.

		public IntlLibrary(Runtime runtime, JsZones zones, string[] files)
		{
			R = runtime;
			m_Zones = zones;
			m_Languages = new Languages(files);
			m_Fallback = R.NewSymbol("IntlLegacyConstructedSymbol");
		}

		// here: the name of the player's zone, or null.
		public void Setup(LanguageTag locale, string here)
		{
			if (here != null && (m_Here = FindZone(here)) == null)
				throw new ArgumentException("The time zone '" + here + "' is not known" + JsZones.Advice(m_Zones), nameof(here));

			locale.Canonicalize(m_Languages.Tags);
			// Without its extensions: they are wishes for one formatter.
			string start = locale.Start(), found = Available(start);
			m_Default = found == null ? "en-US" : start.Length > found.Length && m_Languages.Locales.ContainsKey(start) ? start : found;
			m_Plain = R.NewRoot(R.ObjectProto);
			m_Intl = R.NewProto();
			R.Define(R.Global, R.NameOf("Intl", true), Hidden, Value.Of(m_Intl));
			R.Define(m_Intl, R.SymbolToStringTag, Flags.Configurable, Value.Of("Intl"));
			R.Method(m_Intl, "getCanonicalLocales", 1, (r, at, n, to) =>
			{
				List<string> locales;
				return Locales(r.Argument(at, n, 0), out locales) && GiveList(locales, to);
			});
			SetupNumberFormat();
			SetupPluralRules();
			SetupListFormat();
			SetupRelativeTimeFormat();
			SetupDateTimeFormat();
			SetupLocale();
			SetupDisplayNames();
			SetupDurationFormat();
			SetupCollator();
			SetupSegmenter();
			SetupTexts();
			SetupTemporal();
		}

		// The target of most functions of Intl, which the meter finds behind them.
		public void Visit(MemoryMeter meter)
		{
			meter.Count(m_Held + m_Output.Bytes + m_Digits.Bytes + m_End.Bytes + (m_LetterForms != null ? LetterForms.Bytes : 0) + (m_Breaks != null ? m_Breaks.Bytes : 0));

			foreach (LetterOrder order in m_Orders.Values)
				meter.Count(order.Bytes);
		}

		bool Hold(long bytes)
		{
			m_Held += bytes;
			return R.Room(bytes);
		}

		const Flags Hidden = Flags.Writable | Flags.Configurable;

		// ---- classes ----

		// Intl.NumberFormat and the like. make gets a call without new too when isOld.
		JsObject Class(string name, bool isOld, Native make, out JsObject proto, int length = 0)
		{
			proto = R.NewProto();
			JsFunction f = R.Method(m_Intl, name, length, (r, at, n, to) => isOld || r.NewTarget != null ? make(r, at, n, to) : r.FailType("Constructor Intl." + name + " requires 'new'"));
			f.Constructs = true;
			JsObject all = R.PropertiesOf(f);
			R.Define(all, R.NameOf("prototype", true), Flags.None, Value.Of(proto));
			R.Define(proto, R.NameOf("constructor", true), Hidden, Value.Of(f));
			R.Define(proto, R.SymbolToStringTag, Flags.Configurable, Value.Of("Intl." + name));
			return all;
		}

		void SupportedLocalesOf(JsObject all)
		{
			R.Method(all, "supportedLocalesOf", 1, (r, at, n, to) =>
			{
				List<string> locales;
				Value options;
				string matcher;

				if (!Locales(r.Argument(at, n, 0), out locales) || !CoerceOptions(r.Argument(at, n, 1), out options) || !Option(options, "localeMatcher", s_Matchers, "best fit", out matcher))
					return false;

				for (int k = locales.Count - 1; k >= 0; k--)
					if (Available(WithoutExtensions(locales[k])) == null)
						locales.RemoveAt(k);

				return GiveList(locales, to);
			});
		}

		static readonly string[] s_Matchers = { "lookup", "best fit" };

		static T DataOf<T>(Value v) where T : class { return v.IsObject ? ((PlainObject)v.Object).Data as T : null; }

		bool FailThis(string name, int at) { return R.FailType("Method Intl." + name + " called on incompatible receiver " + R.TextOf(R.Stack[at])); }

		bool Give(int to, Shape shape, IntlData data, int bytes)
		{
			data.Bytes = bytes;
			R.Charge(PlainObject.Bytes + bytes);
			return R.Return(to, new PlainObject(shape) { Data = data });
		}

		// ---- results ----

		bool GiveText(int to, Output text)
		{
			R.Charge(24 + 2 * text.Length);
			return R.Work(text.Length) && R.Return(to, text.ToString());
		}

		bool GiveList(List<string> list, int to)
		{
			var items = new Value[list.Count];

			for (int k = 0; k < items.Length; k++)
				items[k] = Value.Of(list[k]);

			return R.Work(8 * items.Length) && R.Room(JsArray.Bytes + 80 * items.Length) && R.Return(to, R.MakeArray(items, items.Length));
		}

		PlainObject NewObject()
		{
			R.Charge(PlainObject.Bytes);
			return new PlainObject(m_Plain);
		}

		void Put(JsObject o, string name, Value v) { R.Define(o, R.NameOf(name, true), Flags.All, v); }

		void Put(JsObject o, string name, string text)
		{
			if (text != null)
				Put(o, name, Value.Of(text));
		}

		static readonly string[] s_Sources = { "shared", "startRange", "endRange" };

		// The array of formatToParts. source: with where each part of a range comes from.
		bool GiveParts(int to, Output text, bool source = false, string unitName = null)
		{
			int count = text.Marks.Count, from = 0;

			if (!R.Room(JsArray.Bytes + count * (16L + PlainObject.Bytes + 40) + 2 * text.Length) || !R.Work(8 * count))
				return false;

			var items = new Value[count];

			for (int k = 0; k < count; k++)
			{
				Mark m = text.Marks.Items[k];
				var o = new PlainObject(m_Plain);
				Put(o, "type", Output.NameOf(m.PartName));
				Put(o, "value", new string(text.Text, from, m.End - from));

				if (source)
					Put(o, "source", s_Sources[m.Source]);

				if (unitName != null && m.Unit != null)
					Put(o, unitName, m.Unit);

				items[k] = Value.Of(o);
				from = m.End;
			}

			return R.Return(to, R.MakeArray(items, count));
		}

		// ---- options ----

		bool FailRange(string message) { return R.Fail("RangeError", message); }

		// v.name. A script can run.
		bool Get(Value v, Name name, out Value field)
		{
			int own, before;
			field = Value.Undefined;

			if (!R.Hold(1, out own, out before))
				return false;

			bool ok = R.Get(ref v, name, own);

			if (ok)
				field = R.Stack[own];

			R.m_NativeTop = before;
			return ok;
		}

		bool Get(Value v, string name, out Value field) { return Get(v, R.NameOf(name, true), out field); }

		// CoerceOptionsToObject, where undefined stays: none of the operations below asks that.
		bool CoerceOptions(Value given, out Value options)
		{
			JsObject o;
			options = given;

			if (given.IsUndefined || given.HasProperties)
				return true;

			if (!R.ToObject(given, out o))
				return false;

			options = Value.Of(o);
			return true;
		}

		// GetOptionsObject.
		bool CheckOptions(Value given) { return given.IsUndefined || given.HasProperties || R.FailType("The options must be an object or undefined"); }

		// GetOption for a text. allowed: null for any.
		bool Option(Value options, string key, string[] allowed, string missing, out string text)
		{
			Value v = Value.Undefined;
			text = missing;

			if (!options.IsUndefined && !Get(options, key, out v))
				return false;

			if (v.IsUndefined)
				return true;

			if ((text = R.ToText(ref v)) == null)
				return false;

			return allowed == null || Array.IndexOf(allowed, text) >= 0 || FailRange("Value " + Runtime.Shortened(text) + " out of range for Intl options property " + key);
		}

		// The place in allowed.
		bool Option(Value options, string key, string[] allowed, int missing, out int which)
		{
			string text;
			bool ok = Option(options, key, allowed, missing < 0 ? null : allowed[missing], out text);
			which = text == null ? -1 : Array.IndexOf(allowed, text);
			return ok;
		}

		// GetOption for true or false: -1 for none.
		bool FlagOption(Value options, string key, out int flag)
		{
			Value v = Value.Undefined;
			flag = -1;

			if (!options.IsUndefined && !Get(options, key, out v))
				return false;

			if (!v.IsUndefined)
				flag = v.Truthy ? 1 : 0;

			return true;
		}

		// DefaultNumberOption.
		bool Whole(Value v, string key, int least, int most, int missing, out int n)
		{
			double d;
			n = missing;

			if (v.IsUndefined)
				return true;

			if (!R.ToNumber(ref v, out d))
				return false;

			if (!(d >= least && d <= most))
				return FailRange(key + " value is out of range.");

			n = (int)Math.Floor(d);
			return true;
		}

		bool NumberOption(Value options, string key, int least, int most, int missing, out int n)
		{
			Value v = Value.Undefined;
			n = missing;
			return (options.IsUndefined || Get(options, key, out v)) && Whole(v, key, least, most, missing, out n);
		}

		// ---- languages ----

		// CanonicalizeLocaleList.
		bool Locales(Value given, out List<string> list)
		{
			long held = m_Held;
			bool ok = ReadLocales(given, out list);
			m_Held = held;
			return ok;
		}

		bool ReadLocales(Value given, out List<string> list)
		{
			list = new List<string>();

			if (given.IsUndefined)
				return true;

			if (given.IsText || DataOf<LanguageTag>(given) != null)
				return AddLocale(given, list);

			JsObject o;
			Value length;
			double count;

			if (!R.ToObject(given, out o))
				return false;

			Value all = Value.Of(o);

			if (!Get(all, "length", out length) || !R.ToNumber(ref length, out count))
				return false;

			count = double.IsNaN(count) ? 0 : Math.Min(Math.Floor(count), 9007199254740991);

			for (double k = 0; k < count; k++)
			{
				bool has;
				Value v, key = Value.Of(k);
				int place;
				Name name;

				if (!R.Work(8) || !R.KeyOf(ref key, true, out place, out name) || !R.HasKey(o, place, name, out has))
					return false;

				if (!has)
					continue;

				if (!Get(all, place, name, out v))
					return false;

				if (!v.IsText && !v.HasProperties)
					return R.FailType("Incorrect locale information provided");

				if (!AddLocale(v, list))
					return false;
			}

			return true;
		}

		bool Get(Value v, int place, Name name, out Value field)
		{
			if (place < 0)
				return Get(v, name, out field);

			int own, before;
			field = Value.Undefined;

			if (!R.Hold(1, out own, out before))
				return false;

			Value key = Value.Of((double)place);
			bool ok = R.ReadElement(ref v, ref key, own);

			if (ok)
				field = R.Stack[own];

			R.m_NativeTop = before;
			return ok;
		}

		bool AddLocale(Value v, List<string> list)
		{
			LanguageTag tag = DataOf<LanguageTag>(v);
			string text = tag != null ? tag.ToString() : null;

			if (text == null && !CanonicalTag(v, out text) || !R.Work(list.Count) || !Hold(64 + 2L * text.Length))
				return false;

			if (!list.Contains(text))
				list.Add(text);

			return true;
		}

		// Its parts are texts of their own for a moment.
		bool RoomForTag(string text) { return R.Work(text.Length) && R.Room(32L * text.Length); }

		bool CanonicalTag(Value v, out string canonical)
		{
			string text = R.ToText(ref v);
			canonical = null;

			if (text == null || !RoomForTag(text))
				return false;

			LanguageTag tag = LanguageTag.Parse(text);

			if (tag == null)
				return FailRange("Incorrect locale information provided: " + Runtime.Shortened(text));

			tag.Canonicalize(m_Languages.Tags);
			canonical = tag.ToString();
			return true;
		}

		static string WithoutExtensions(string locale)
		{
			for (int k = 0; k + 2 < locale.Length; k++)
				if (locale[k] == '-' && locale[k + 2] == '-')
					return locale.Substring(0, k);

			return locale;
		}

		// BestAvailableLocale: null for none.
		string Available(string locale)
		{
			while (!m_Languages.Locales.ContainsKey(locale))
			{
				int end = locale.LastIndexOf('-');

				if (end < 0)
					return null;

				locale = locale.Substring(0, end);
			}

			return locale;
		}

		// What a constructor found out about its language.
		struct Resolved
		{
			public LocaleData Data;
			public string Locale; // with the wishes of the tag that count
			public string[] Values; // for each of the keys
		}

		// Whether a language can do what a tag or an option asks for: nu and arab. A null value asks for the usual one.
		delegate bool Knows(LocaleData data, string key, ref string value);

		// ResolveLocale. options: for each key what the options say, null for nothing.
		Resolved Resolve(List<string> requested, string[] keys, string[] options, Knows knows)
		{
			var result = new Resolved { Values = new string[keys.Length] };
			string found = null;
			LanguageTag tag = null;

			foreach (string locale in requested)
				if ((found = Available(WithoutExtensions(locale))) != null)
				{
					tag = locale.Length > found.Length ? LanguageTag.Parse(locale) : null;
					break;
				}

			found = found ?? m_Default;
			result.Data = m_Languages.Locales[found];
			string extension = "";

			for (int k = 0; k < keys.Length; k++)
			{
				string value = null, wanted = tag?.Find(keys[k]), more = "";
				knows(result.Data, keys[k], ref value);

				if (wanted != null)
				{
					string asked = wanted.Length == 0 ? "true" : wanted;

					if (knows(result.Data, keys[k], ref asked))
					{
						value = asked;
						more = "-" + keys[k] + (wanted.Length > 0 ? "-" + wanted : "");
					}
				}

				string option = options[k];

				if (option != null && option != value && knows(result.Data, keys[k], ref option) && option != value)
				{
					value = option;
					more = "";
				}

				result.Values[k] = value;
				extension += more;
			}

			result.Locale = extension.Length > 0 ? found + "-u" + extension : found;
			return result;
		}

		static readonly string[] s_NumberKeys = { "nu" };

		bool KnowsNumbers(LocaleData data, string key, ref string value)
		{
			if (value == null)
				value = data.Find("num").Split('|')[0];

			return NumberFormatter.DigitsOf(m_Languages, value) != null;
		}

		// An option such as numberingSystem, which has the form of a value in a tag, in the one form that it has.
		bool TypeOption(Value options, string name, string key, out string value)
		{
			if (!Option(options, name, null, null, out value))
				return false;

			if (value == null)
				return true;

			if (!RoomForTag(value))
				return false;

			if (!LanguageTag.IsType(value))
				return FailRange("Invalid " + name + " : " + Runtime.Shortened(value));

			value = value.ToLowerInvariant();
			value = m_Languages.Tags?.Find("u." + key + "." + value) ?? value;
			return true;
		}

		PluralRules RulesFor(LocaleData data, bool isOrdinal)
		{
			PluralRules rules;
			Dictionary<string, PluralRules> all = isOrdinal ? m_Ordinal : m_Cardinal;

			if (!all.TryGetValue(data.Name, out rules))
				all[data.Name] = rules = new PluralRules(data, isOrdinal);

			return rules;
		}
	}
}
