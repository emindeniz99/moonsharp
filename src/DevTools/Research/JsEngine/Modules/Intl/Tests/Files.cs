using System;
using System.IO;
using JsEngine;

// What a game gives: files that are not there, damaged or alone.
static class Files
{
	static int s_Bad;

	static string Text(string name) { return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Languages", name + ".txt")); }

	static void Gives(string script, string expected, params string[] names)
	{
		var files = Array.ConvertAll(names, Text);
		using var engine = new Engine(new EngineOptions { Libraries = { JsIntl.For("en-US", files) } });
		string got = engine.Run(script).ToString();

		if (got == expected)
			return;

		s_Bad++;
		Console.WriteLine("FILES: " + script + " with " + string.Join(", ", names) + " gives " + got + " and not " + expected);
	}

	static void IsRefused(string what, string message, params string[] files)
	{
		try
		{
			using var engine = new Engine(new EngineOptions { Libraries = { JsIntl.For("en-US", files) } });
			engine.Run("1");
		}
		catch (ArgumentException e) when (e.Message.Contains(message))
		{
			return;
		}

		s_Bad++;
		Console.WriteLine("FILES: " + what + " is not refused with \"" + message + "\"");
	}

	// The other kind: text is that of ../Script/build.mjs. Its data are in it as JSON.
	static void InTypeScript(string text)
	{
		// Each case from the text, and from a cache that the first of them fills: then a function is read from bytecode at its first call.
		var files = new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>();
		var cache = new JsCache("1", key => files.TryGetValue(key, out byte[] bytes) ? bytes : null, (key, bytes) => files[key] = bytes);

		using (var first = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsPackage.Global("Intl", () => text) }, Cache = cache }))
		{
			first.Run("Intl");
			first.Tick();
		}

		for (int wait = 0; files.Count == 0 && wait < 1000; wait++)
			System.Threading.Thread.Sleep(20);

		void Is(string script, string expected, string intl)
		{
			With(null, script, expected, intl);
			With(cache, script, expected, intl);
		}

		void With(JsCache kept, string script, string expected, string intl)
		{
			string got;

			try
			{
				using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsPackage.Global("Intl", () => intl) }, TimeZoneMinutes = 60, Cache = kept });
				got = engine.Run(script).ToString().Replace('\u202f', ' ').Replace('\u00a0', ' ');
			}
			catch (JsException e)
			{
				got = e.Message;
			}

			if (got.Contains(expected))
				return;

			s_Bad++;
			Console.WriteLine("FILES: in TypeScript " + script.Substring(0, Math.Min(script.Length, 100)) + " gives " + got.Substring(0, Math.Min(got.Length, 200)) + " and not " + expected);
		}

		const string Player = "new Intl.NumberFormat().resolvedOptions().locale + ' ' + new Intl.DateTimeFormat().resolvedOptions().timeZone + ' ' + new Date(1.8e12).toLocaleTimeString()";
		Is(Player, "en-US +01:00 9:00:00 AM", text);
		Is("intlPlayer = { locale: 'tr-TR', timeZone: 'europe/ISTANBUL' }; " + Player, "tr-TR Europe/Istanbul 11:00:00", text);
		Is("intlPlayer = { locale: 'xx' }; " + Player, "en-US +01:00", text);
		Is("intlPlayer = { locale: '?' }; Intl", "\"?\" is no language tag such as en-US", text);
		Is("intlPlayer = { timeZone: 'Europe/Nowhere' }; Intl", "Invalid time zone specified: Europe/Nowhere: zones.txt does not have it", text);
		Is("Intl", "This is no data file of this version of Intl", text.Replace("JsIntl 1 language tr\\n", "JsIntl 0 language tr\\n"));
		Is("Intl", "Intl got the calendars of ja, and needs the language file ja.txt too", text.Replace("JsIntl 1 language ja\\n", "JsIntl 1 language jq\\n"));
		Is("Intl", "The data file of Intl is damaged at tr-CY qq", text.Replace("[tr-CY tr]", "[tr-CY qq]"));
		Is("Intl", "this is no zones.txt of this version", text.Replace("zoneText: \"JsEngine zones 1 ", "zoneText: \"JsEngine zones 2 "));
		string[] noSort = text.Split(new[] { "\"JsIntl 1 sort" }, StringSplitOptions.None);
		Is("try { new Intl.Collator() } catch (e) { e.message + 'a'.localeCompare('B') }", "Intl.Collator needs the order of the letters: add the file sort.txt to the game-1", noSort[0] + "\"JsIntl 1 sorts" + noSort[1]);
		// A script that breaks the library does not break the text, whether it does it before the first touch or after. What the engine itself calls stays: ../../Package/README.md.
		const string Break = "{ const all = [], keep = {}; for (const key of ['constructor', 'length', 'exec', 'set', 'add', 'join', 'toString', 'valueOf', 'flags', 'call', 'apply', '__proto__', 'toLocaleString', 'toLocaleUpperCase']) keep['$' + key] = true; "
			+ "for (const type of [Array, String, Number, RegExp, Map, WeakMap, Set, Date, Function, Object, Math]) for (const key of Object.getOwnPropertyNames(type.prototype ?? type)) if (!keep['$' + key]) all.push([type.prototype ?? type, key]); "
			+ "for (let k = 0; k < all.length; k++) try { all[k][0][all[k][1]] = () => { throw new Error('broken ' + all[k][1]) } } catch (e) { } }",
			Use = "[new Intl.NumberFormat('de', { style: 'currency', currency: 'EUR' }).format(1234.5), new Intl.DateTimeFormat('tr', { dateStyle: 'full', timeStyle: 'long', timeZone: 'America/New_York' }).format(1.8e12), new Intl.RelativeTimeFormat('en').format(-3, 'day'), "
			+ "new Intl.ListFormat('en').format(['a', 'b', 'c']), new Intl.DisplayNames('fr', { type: 'region' }).of('DE'), new Intl.DurationFormat('en').format({ hours: 1, minutes: 5 }), new Intl.PluralRules('ar').select(11), new Intl.Locale('tr').maximize() + '', 'i'.toLocaleUpperCase('tr'), new Intl.Collator('de').compare('ä', 'b'), [...new Intl.Segmenter('en').segment('e\\u0301x')].length] + ''",
			Good = "1.234,50 €,15 Ocak 2027 Cuma 03:00:00 GMT-5,3 days ago,a, b, and c,Allemagne,1 hr, 5 min,many,tr-Latn-TR,İ,-1,2";
		Is("Intl; " + Use, Good, text);
		Is("Intl; " + Break + "; " + Use, Good, text);
		Is("Intl; " + Use + "; " + Break + "; " + Use, Good, text);
		Is(Break + "; Intl; " + Use, Good, text);

		if (cache.Loaded < 5)
		{
			s_Bad++;
			Console.WriteLine("FILES: Intl came from the cache " + cache.Loaded + " times");
		}
	}

	static string Zone(JsZones zones, string here, string script, params string[] names)
	{
		try
		{
			using var engine = new Engine(new EngineOptions { Libraries = { JsIntl.For("en-US", zones, here, Array.ConvertAll(names, Text)) }, TimeZoneMinutes = 60 });
			return engine.Run("{ const format = (timeZone, timeZoneName) => new Intl.DateTimeFormat('en', { timeZone, timeZoneName, hour: 'numeric' }).format(1.8e12); " + script + " }").ToString().Replace('\u202f', ' ');
		}
		catch (Exception e) when (e is JsException || e is ArgumentException)
		{
			return e.Message;
		}
	}

	static void Zones(JsZones zones)
	{
		void Is(string got, string expected)
		{
			if (got.Contains(expected))
				return;

			s_Bad++;
			Console.WriteLine("FILES: a zone gives " + got + " and not " + expected);
		}

		const string New = "format('America/New_York', 'short')", Long = "format('America/New_York', 'long')", Here = "new Intl.DateTimeFormat().resolvedOptions().timeZone + new Date(1.8e12).toLocaleTimeString()";
		Is(Zone(null, null, New), "Invalid time zone specified: America/New_York: the game has given no zones with names. Add the file zones.txt to the game");
		Is(Zone(zones, null, "format('Europe/Nowhere')"), "Invalid time zone specified: Europe/Nowhere: zones.txt does not have it");
		Is(Zone(zones, null, New), "3 AM GMT-5");
		Is(Zone(zones, null, New, "zone-names"), "3 AM GMT-5");
		Is(Zone(zones, null, New, "en-names"), "3 AM GMT-5");
		Is(Zone(zones, null, New + " + " + Long, "zone-names", "en-names"), "3 AM EST3 AM Eastern Standard Time");
		Is(Zone(zones, "europe/ISTANBUL", Here), "Europe/Istanbul11:00:00 AM");
		Is(Zone(zones, null, Here), "+01:009:00:00 AM");
		Is(Zone(zones, "Europe/Nowhere", Here), "The time zone 'Europe/Nowhere' is not known: zones.txt does not have it");
		Is(Zone(null, "gmt", Here), "GMT8:00:00 AM");
		Is(Zone(JsZones.OfSystem, null, "format('Asia/Tokyo')"), "5 PM");
		Is(Zone(zones, null, "const all = Intl.supportedValuesOf('timeZone'); all.length > 300 && all.includes('Asia/Kolkata') && !all.includes('Asia/Calcutta') && all.join() === [...all].sort().join()"), "true");
	}

	public static int Run(JsZones zones, string text)
	{
		if (zones != null)
			Zones(zones);
		else
			Console.WriteLine("FILES: no zones: set ZONES");

		const string Calendar = "new Intl.DateTimeFormat('tr-u-ca-japanese', { timeZone: 'UTC', dateStyle: 'long' }).format(0)";
		Gives("(1234.5).toLocaleString('tr')", "1,234.5");
		Gives("(1234.5).toLocaleString('tr')", "1.234,5", "tr");
		Gives(Calendar, "1 Ocak 1970", "tr");
		Gives(Calendar, "1 Ocak 45 Shōwa", "tr-calendars", "tr");
		Gives(Calendar, "January 1, 1970", "de", "de-calendars");
		Gives("Intl.supportedValuesOf('calendar').join()", "gregory,iso8601", "tr");
		Gives("new Intl.DisplayNames('tr', { type: 'region' }).of('DE')", "DE", "tr");
		Gives("new Intl.DisplayNames('tr', { type: 'region' }).of('DE')", "Almanya", "tr", "tr-names");
		Gives("Intl.supportedValuesOf('collation') + ['ş', 'z', 's', 't'].sort(new Intl.Collator('tr').compare) + 'a'.localeCompare('ä', 'de', { sensitivity: 'base' })", "s,ş,t,z0", "tr", "sort");
		Gives("Intl.supportedValuesOf('collation') + ['ä', 'af', 'ad'].sort(new Intl.Collator('de-u-co-phonebk').compare)", "phonebkad,ä,af", "de", "sort");
		Gives("try { new Intl.Collator() } catch (e) { e.message + 'a'.localeCompare('B') }", "Intl.Collator needs the order of the letters: add the file sort.txt to the game-1", "tr");
		Gives("[...new Intl.Segmenter('tr', { granularity: 'word' }).segment('Çağla geldi')].map(p => p.segment).join('|')", "Çağla| |geldi", "segments");
		Gives("try { new Intl.Segmenter() } catch (e) { e.message }", "Intl.Segmenter needs the kinds of characters: add the file segments.txt to the game", "tr");
		IsRefused("a file of names alone", "needs the language file tr.txt", Text("tr-names"));
		IsRefused("a file of calendars alone", "needs the language file tr.txt", Text("de"), Text("tr-calendars"));
		IsRefused("another text", "This is no data file", "{}");
		IsRefused("an older file", "This is no data file", Text("tr").Replace("JsIntl 1 ", "JsIntl 0 "));
		IsRefused("a file without lines", "it has no lines", "JsIntl 1 language tr\nCLDR");
		IsRefused("a region of nothing", "is damaged at tr-XX qq", Text("tr") + "[tr-XX qq]\n");

		if (text != null)
			InTypeScript(text);

		Console.WriteLine(s_Bad == 0 ? "FILES_PASS" : "FILES_FAIL " + s_Bad);
		return s_Bad == 0 ? 0 : 1;
	}
}
