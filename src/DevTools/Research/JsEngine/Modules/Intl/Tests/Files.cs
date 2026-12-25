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

	public static int Run()
	{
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
