using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The parts of Intl that are written in TypeScript, Script/*.ts: they run when a script reads Intl the first time. Such a text is a function that gets find and keys, for the lines of
	// the data files, and gives an object with classes for Intl.
	sealed partial class IntlLibrary
	{
		// Until the first touch Intl is a getter. An assignment puts the value there, as for any other global.
		void OfferScripts()
		{
			Name key = R.NameOf("Intl", true);
			var pair = new Accessor
			{
				Getter = new JsFunction { Name = "Intl", Native = (r, at, n, to) => RunScripts() && Return(to, key) },
				Setter = new JsFunction
				{
					Name = "Intl", Length = 1, Native = (r, at, n, to) =>
					{
						r.Define(r.Global, key, Hidden, r.Argument(at, n, 0));
						return r.Return(to, Value.Undefined);
					}
				}
			};
			R.Define(R.Global, key, Flags.Configurable | Flags.Accessor, Value.Of(Tag.Literal, pair));
		}

		bool Return(int to, Name key)
		{
			R.Define(R.Global, key, Hidden, Value.Of(m_Intl));
			return R.Return(to, m_Intl);
		}

		bool RunScripts()
		{
			PlainObject own = NewObject();

			foreach (JsFunction f in new[]
			{
				new JsFunction { Name = "find", Length = 2, Native = Find }, new JsFunction { Name = "keys", Length = 2, Native = FindKeys }, new JsFunction { Name = "zone", Length = 1, Native = Zone },
				new JsFunction { Name = "temporal", Length = 1, Native = Temporal }
			})
				Put(own, f.Name, Value.Of(f));

			// What the others have in common comes first.
			foreach (bool isShared in new[] { true, false })
				foreach (string text in m_Scripts)
					if (Languages.IsShared(text) == isShared && !RunScript(text, own, isShared ? own : m_Intl))
						return false;

			return true;
		}

		// into: gets what the text gives.
		bool RunScript(string text, PlainObject own, JsObject into)
		{
			int c;

			if (!R.MayCompile(text) || !R.Reserve(2, out c))
				return false;

			try
			{
				R.Stack[c] = Value.Of(R.Global);

				if (!R.Call(Compiler.CompileScript(R, text, true, false, "Intl"), c, 0, c))
					return false;
			}
			catch (JsError e)
			{
				return !R.IsStopped && R.FailRefused(e);
			}

			// The text sees the Intl of C# without the getter.
			R.Define(R.Global, R.NameOf("Intl", true), Hidden, Value.Of(m_Intl));
			var f = (JsFunction)R.Stack[c].Object;
			R.Stack[c] = Value.Undefined;
			R.Stack[c + 1] = Value.Of(own);

			if (!R.Call(f, c, 1, c))
				return false;

			var made = (PlainObject)R.Stack[c].Object;

			for (int k = 0; k < made.Shape.Count; k++)
				R.Define(into, made.Shape.KeyOf(k), Hidden, made.Slot(k));

			return true;
		}

		LocaleData DataOf(ref Value locale) { return m_Languages.Locales[Available(WithoutExtensions(R.ToText(ref locale))) ?? m_Default]; }

		// "ca.n.date" and the like: which file a line is in, by what stands in front of its key (Script/types/own.d.ts). '\0' for that of the language.
		static char FileOf(ref string key)
		{
			if (key.Length < 3 || key[2] != '.' || !(key[0] == 'c' && key[1] == 'a' || key[0] == 'n' && key[1] == 'a' || key[0] == 's' && key[1] == 'h'))
				return '\0';

			char file = key[0];
			key = key.Substring(3);
			return file;
		}

		// The rest of all keys that begin with a text.
		bool FindKeys(Runtime r, int at, int n, int to)
		{
			Value locale = r.Argument(at, n, 0), start = r.Argument(at, n, 1);
			string text = r.ToText(ref start);
			char file = FileOf(ref text);

			if (file != 's')
				return GiveList(DataOf(ref locale).Keys(text, file == 'c'), to);

			var all = new List<string>();
			m_Languages.Shared.Keys(text, all);
			return GiveList(all, to);
		}

		// (), (name), (name, time) and (name, time, letter, isLong, locale): Script/date-time-format.ts.
		bool Zone(Runtime r, int at, int n, int to)
		{
			Value name = r.Argument(at, n, 0), time = r.Argument(at, n, 1), letter = r.Argument(at, n, 2), isLong = r.Argument(at, n, 3), locale = r.Argument(at, n, 4);

			if (name.IsUndefined)
				return m_Here == null ? r.Return(to, Value.Undefined) : r.Return(to, m_Here.Id);

			DateZone zone;

			if (!FindZone(r.ToText(ref name), out zone))
				return false;

			if (n < 2)
				return r.Return(to, zone.Id);

			double t = time.Number;

			if (n < 3)
				return r.Return(to, Value.Of((double)zone.OffsetAt(t)));

			string tag = r.ToText(ref locale);
			LocaleData data = DataOf(ref locale);
			string found = r.ToText(ref letter) == "z" ? zone.NameAt(t, data, isLong.IsJustTrue, FindZone) : zone.GenericNameAt(t, data, RegionOf(LanguageTag.Parse(WithoutExtensions(tag))), isLong.IsJustTrue, FindZone);
			return found == null ? r.Return(to, Value.Undefined) : r.Return(to, found);
		}

		// The kind, the milliseconds, the calendar and the zone of a value of Temporal, or undefined.
		bool Temporal(Runtime r, int at, int n, int to)
		{
			ITemporalValue value = TemporalOf(r.Argument(at, n, 0));

			if (value == null)
				return r.Return(to, Value.Undefined);

			bool hasCalendar = value.Kind != TemporalKind.Time && value.Kind != TemporalKind.Instant;
			var all = new[] { Value.Of((double)(int)value.Kind), Value.Of(value.Milliseconds), hasCalendar ? Value.Of(value.Calendar) : Value.Undefined, value.ZoneId == null ? Value.Undefined : Value.Of(value.ZoneId) };
			return r.Room(200) && r.Return(to, r.MakeArray(all, all.Length));
		}

		bool Find(Runtime r, int at, int n, int to)
		{
			Value locale = r.Argument(at, n, 0), key = r.Argument(at, n, 1);
			string text = r.ToText(ref key), found;
			char file = FileOf(ref text);
			LocaleData data = DataOf(ref locale);
			found = file == 'c' ? data.FindCalendar(text) : file == 'n' ? data.FindName(text) : file == 's' ? m_Languages.Shared.Find(text) : data.Find(text);
			return found == null ? r.Return(to, Value.Undefined) : r.Return(to, found);
		}
	}
}
