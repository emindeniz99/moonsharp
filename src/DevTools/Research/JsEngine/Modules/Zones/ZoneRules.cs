using System;

namespace JsEngine
{
	// A time zone with a name, for Temporal and Intl. All times are whole seconds since 1970 in UTC, and offsets seconds east of Greenwich.
	abstract class ZoneRules
	{
		public readonly string Id; // with the capitals that it has in the database
		public readonly string Primary; // the same for names that mean the same zone: Asia/Kolkata for Asia/Calcutta. Without data each name is its own

		protected ZoneRules(string id, string primary)
		{
			Id = id;
			Primary = primary;
		}

		// What it takes in memory.
		public virtual int Bytes { get { return 100; } }

		public abstract int OffsetAt(long second);

		// The first change of the offset after this second, or the last one that is not after it. at: the first second with the new offset.
		public abstract bool FindChange(long second, bool isNext, out long at);

		// ---- names ----

		// The words in names of zones that are not written like Paris. A - or _ or / is between two of them, and digits belong to none.
		const string OddWords = " of au es GMT UTC UCT GB NZ CHAT PRC ROC ROK US ACT NSW LHI IN SU EST EDT CST CDT MST MDT PST PDT HST EET CET MET WET McMurdo DumontDUrville ComodRivadavia DeNoronha EasterIsland BajaNorte BajaSur ";
		static readonly string[] s_UtcNames = { "UTC", "GMT", "UCT", "Universal", "Zulu", "Greenwich", "GMT0", "GMT+0", "GMT-0" };

		// europe/PARIS as Europe/Paris: the files of the database have their names in one form, and a script can write another one.
		public static string NameOf(string name)
		{
			char[] text = name.ToLowerInvariant().ToCharArray();

			for (int k = 0; k < text.Length; k++)
			{
				int start = k;

				while (k < text.Length && text[k] >= 'a' && text[k] <= 'z')
					k++;

				if (k == start)
					continue;

				int odd = OddWords.IndexOf(" " + new string(text, start, k - start) + " ", StringComparison.OrdinalIgnoreCase);

				if (odd >= 0)
					OddWords.CopyTo(odd + 1, text, start, k - start);
				else
					text[start] -= (char)32;
			}

			return new string(text);
		}

		// UTC and its other names, which need no data, or null.
		public static ZoneRules OfUtc(string name)
		{
			string id = NameOf(name);
			return Array.IndexOf(s_UtcNames, id.StartsWith("Etc/", StringComparison.Ordinal) ? id.Substring(4) : id) >= 0 ? new UtcZone(id) : null;
		}

		sealed class UtcZone : ZoneRules
		{
			public UtcZone(string id) : base(id, "UTC") { }

			public override int OffsetAt(long second) { return 0; }

			public override bool FindChange(long second, bool isNext, out long at)
			{
				at = 0;
				return false;
			}
		}
	}
}
