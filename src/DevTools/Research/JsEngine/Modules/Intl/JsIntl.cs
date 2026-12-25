using System;

namespace JsEngine
{
	/// <summary>
	/// Intl, the numbers, dates and texts of each language: <c>new EngineOptions { Libraries = { JsIntl.Library } }</c>. Behind the typed arrays and the big integers, if a game adds
	/// those too, since their toLocaleString comes from here.
	/// </summary>
	public static class JsIntl
	{
		/// <summary>Intl with English, for scripts that name no other language.</summary>
		public static JsLibrary Library { get { return For("en-US"); } }

		/// <summary>Intl with more languages than English.</summary>
		/// <param name="locale">The player's language, such as "tr-TR": what a script gets that names none.</param>
		/// <param name="files">The texts of the data files that the game brings: tr.txt, and those with names, tr-names.txt and tags.txt.</param>
		public static JsLibrary For(string locale, params string[] files)
		{
			if (locale == null)
				throw new ArgumentNullException(nameof(locale));

			LanguageTag tag = LanguageTag.Parse(locale);

			if (tag == null)
				throw new ArgumentException("\"" + locale + "\" is no language tag such as en-US", nameof(locale));

			foreach (string file in files)
				Languages.KindOf(file);

			return new JsLibrary(runtime => new IntlLibrary(runtime, files).Setup(tag));
		}
	}
}
