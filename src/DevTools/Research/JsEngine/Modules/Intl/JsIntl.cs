using System;

namespace JsEngine
{
	/// <summary>
	/// Intl, the numbers, dates and texts of each language: <c>new EngineOptions { Libraries = { JsIntl.Library } }</c>. Behind the typed arrays, the big integers and Temporal, if a
	/// game adds those too, since their toLocaleString comes from here.
	/// </summary>
	public static class JsIntl
	{
		/// <summary>Intl with English, for scripts that name no other language.</summary>
		public static JsLibrary Library { get { return For("en-US"); } }

		/// <summary>Intl with more languages than English.</summary>
		/// <param name="locale">The player's language, such as "tr-TR": what a script gets that names none.</param>
		/// <param name="files">The texts of the data files that the game brings: tr.txt, and those that few need, tr-names.txt, tr-calendars.txt, tags.txt and zone-names.txt.</param>
		public static JsLibrary For(string locale, params string[] files) { return For(locale, null, null, files); }

		/// <summary>Intl with more languages, and with time zones that have names, such as Europe/Istanbul. Without them it knows UTC and offsets such as +03:00.</summary>
		/// <param name="locale">The player's language.</param>
		/// <param name="zones">Those of zones.txt or of the system: an object that Temporal has too, if the game has both.</param>
		/// <param name="here">The name of the player's zone, for dates that name none. Null: the offset <see cref="EngineOptions.TimeZoneMinutes"/>. One that nobody knows is an ArgumentException when the engine is made.</param>
		/// <param name="files">The texts of the data files.</param>
		public static JsLibrary For(string locale, JsZones zones, string here, params string[] files)
		{
			if (locale == null)
				throw new ArgumentNullException(nameof(locale));

			LanguageTag tag = LanguageTag.Parse(locale);

			if (tag == null)
				throw new ArgumentException("\"" + locale + "\" is no language tag such as en-US", nameof(locale));

			foreach (string file in files)
				Languages.KindOf(file);

			return new JsLibrary(runtime => new IntlLibrary(runtime, zones, files).Setup(tag, here));
		}
	}
}
