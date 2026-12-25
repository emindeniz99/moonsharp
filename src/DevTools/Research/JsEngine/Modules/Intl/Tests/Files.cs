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

	public static int Run(JsZones zones)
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
		IsRefused("a file of names alone", "needs the language file tr.txt", Text("tr-names"));
		IsRefused("a file of calendars alone", "needs the language file tr.txt", Text("de"), Text("tr-calendars"));
		IsRefused("another text", "This is no data file", "{}");
		IsRefused("an older file", "This is no data file", Text("tr").Replace("JsIntl 1 ", "JsIntl 0 "));
		IsRefused("a file without lines", "it has no lines", "JsIntl 1 language tr\nCLDR");
		IsRefused("a region of nothing", "is damaged at tr-XX qq", Text("tr") + "[tr-XX qq]\n");
		Console.WriteLine(s_Bad == 0 ? "FILES_PASS" : "FILES_FAIL " + s_Bad);
		return s_Bad == 0 ? 0 : 1;
	}
}
