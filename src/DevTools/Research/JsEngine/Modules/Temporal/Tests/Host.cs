// What a script cannot ask: the module from the side of the host.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JsEngine;

static class Host
{
	static int s_Good, s_Bad;

	static void Check(string name, object expected, Func<object> test)
	{
		object got;

		try { got = test(); }
		catch (Exception e) { got = e; }

		if (Equals(expected, got))
		{
			s_Good++;
			return;
		}

		s_Bad++;
		Console.WriteLine("FAILED " + name + ": expected " + expected + ", got " + got);
	}

	static string Run(JsLibrary library, string script, Action<EngineOptions> change = null, Action<Engine> then = null)
	{
		var options = new EngineOptions { Libraries = { library } };
		change?.Invoke(options);
		using var engine = new Engine(options);
		then?.Invoke(engine);

		try { return engine.Run(script).ToString(); }
		catch (JsException e) { return e.ErrorText + (e.InnerException != null ? " / " + e.InnerException.GetType().Name : ""); }
	}

	// zones.txt with these lines, which have to be in the order of the names in capitals.
	static string ZoneFile(params string[] lines)
	{
		string body = string.Join("\n", lines) + "\n";
		uint sum = 2166136261;

		foreach (char c in body)
			sum = unchecked((sum ^ c) * 16777619);

		return "JsEngine zones 1 " + sum.ToString("x8") + ", for the tests\n" + body;
	}

	static JsLibrary With(params string[] lines) { return JsTemporal.With(JsZones.Read(ZoneFile(lines))); }

	// The changes of 2030 and the offset before each. The file has one change, in 2020, so that they come from the rule.
	static string ByRule(string rule, string from = "2030-01-01T00Z")
	{
		return Run(With("Test/Zone=3600,0 " + rule + " 1!3725320448!"),
			"let z = Temporal.Instant.from('" + from + "').toZonedDateTimeISO('Test/Zone'), s = z.offset; for (let k = 0; k < 2; k++) if (z = z.getTimeZoneTransition('next')) s += ' ' + z.toInstant().toString() + z.offset; else break; s");
	}

	static void All()
	{
		Check("big integers come too", "0", () => Run(JsTemporal.Library, "String(new Temporal.Instant(0n).epochNanoseconds)"));
		Check("and may be there before", "1 1", () => Run(JsLibrary.BigIntegers, "String(new Temporal.Instant(1n).epochNanoseconds) + ' ' + BigInt(1)", o => o.Libraries.Add(JsTemporal.Library)));
		Check("or come after", "1 1 true", () => Run(JsTemporal.Library, "String(new Temporal.Instant(1n).epochNanoseconds) + ' ' + BigInt(1) + ' ' + (Object.getPrototypeOf(1n) === BigInt.prototype)", o => o.Libraries.Add(JsLibrary.BigIntegers)));

		Check("a second one takes its place", "Test/Zone true", () => Run(JsTemporal.Library, "new Temporal.ZonedDateTime(0n, 'Test/Zone').timeZoneId + ' ' + (new Date(0).toTemporalInstant() instanceof Temporal.Instant)", o => o.Libraries.Add(With("Test/Zone=0 A0 "))));

		// ---- names ----

		JsLibrary library = With("Test/Other=@Test/Zone", "Test/Zone=3600 ABC-1 ", "Test/Zone_Old>Test/Other", "Zone=0 ABC0 ");
		Check("a zone of the file", "1970-01-01T01:00:00+01:00[Test/Zone]", () => Run(library, "new Temporal.ZonedDateTime(0n, 'tEST/zone').toString()"));
		Check("one with the times of another", "+01:00[Test/Other] false", () => Run(library, "const z = new Temporal.ZonedDateTime(0n, 'Test/Other'); z.toString().slice(19) + ' ' + z.equals(z.withTimeZone('Test/Zone'))"));
		Check("an old name", "Test/Zone_Old +01:00 true", () => Run(library, "const z = new Temporal.ZonedDateTime(0n, 'test/zone_OLD'); z.timeZoneId + ' ' + z.offset + ' ' + z.equals(z.withTimeZone('Test/Other'))"));
		Check("names that begin alike", "Zone UTC Etc/GMT0", () => Run(library, "['zone', 'utc', 'etc/gmt0'].map(n => new Temporal.ZonedDateTime(0n, n).timeZoneId).join(' ')"));
		const string add = ". Add the file zones.txt to the game, and JsZones.Read(text) where the engine is made", ofSystem = " is not known: TimeZoneInfo of this device does not have it" + add;

		foreach (string name in new[] { "Test/None", "Test/Zon", "Test/Zone_", "Test", "A", "Zz" })
			Check("no zone: " + name, "RangeError: The time zone '" + name + "' is not known: zones.txt does not have it", () => Run(library, "new Temporal.ZonedDateTime(0n, '" + name + "')"));

		Check("without zones", "RangeError: The time zone 'Europe/Paris' is not known: the game has given no zones with names" + add, () => Run(JsTemporal.Library, "new Temporal.ZonedDateTime(0n, 'Europe/Paris')"));

		foreach (string wrong in new[] { "", "x", "JsEngine zones 1 ", "JsEngine zones 2 811c9dc5\n", ZoneFile("A=0 A0 ").Replace("A0", "A1"), ZoneFile("A=0 A0 ").Replace("\n", "\r\n"), ZoneFile("A=0 A0 ").Substring(0, 40) })
			Check("a damaged zones.txt", true, () => { try { JsZones.Read(wrong); return false; } catch (ArgumentException) { return true; } });

		foreach (string name in new[] { "Europe/../Europe/Paris", "../zoneinfo/Europe/Paris", "Test/../../x", "Test/./Zone", "/etc/passwd", "Test//Zone", "Test\\\\Zone", "C:Zone", "Zone.tab", "", new string('a', 65), "Zone\\0", "Z\u00f6ne" })
			Check("no name leads to a file of the system: " + name, true, () => Run(JsTemporal.With(JsZones.OfSystem), "new Temporal.ZonedDateTime(0n, '" + name + "')").StartsWith("RangeError"));

		Check("TimeZoneInfo", "1970-01-01T01:00:00+01:00[Europe/Paris]", () => Run(JsTemporal.With(JsZones.OfSystem), "new Temporal.ZonedDateTime(0n, 'europe/paris').toString()"));
		Check("TimeZoneInfo, not there", "RangeError: The time zone 'Europe/Nowhere'" + ofSystem, () => Run(JsTemporal.With(JsZones.OfSystem), "new Temporal.ZonedDateTime(0n, 'Europe/Nowhere')"));

		// ---- the zone of Now ----

		Check("Now is in UTC", "UTC", () => Run(JsTemporal.Library, "Temporal.Now.timeZoneId()"));
		Check("or in the zone of Date", "-03:30 -03:30", () => Run(JsTemporal.Library, "Temporal.Now.timeZoneId() + ' ' + Temporal.Now.zonedDateTimeISO().offset", o => o.TimeZoneMinutes = -210));
		Check("or in one with a name", "Asia/Tokyo +09:00", () => Run(JsTemporal.With(JsZones.OfSystem, "Asia/Tokyo"), "Temporal.Now.timeZoneId() + ' ' + Temporal.Now.zonedDateTimeISO().offset", o => o.TimeZoneMinutes = -210));

		Check("no such zone for Now, and what to do", true, () =>
		{
			try { return Run(JsTemporal.With(JsZones.OfSystem, "Asia/Nowhere"), "1"); }
			catch (ArgumentException e) { return e.Message.StartsWith("The time zone 'Asia/Nowhere'" + ofSystem); }
		});

		foreach (string wrong in new[] { "Asia/Nowhere", "", "x y", "Asia/Tokyo " })
			Check("no such zone for Now: " + wrong, true, () =>
			{
				try { return Run(JsTemporal.With(JsZones.OfSystem, wrong), "1"); }
				catch (ArgumentException) { return true; }
			});

		// ---- rules of zone files, the times by hand ----

		Check("rule: weeks", "+01:00 2030-03-31T01:00:00Z+02:00 2030-10-27T01:00:00Z+01:00", () => ByRule("CET-1CEST,M3.5.0,M10.5.0/3"));
		Check("rule: summer at New Year", "+11:00 2030-04-06T16:00:00Z+10:00 2030-10-05T16:00:00Z+11:00", () => ByRule("AEST-10AEDT,M10.1.0,M4.1.0/3"));
		Check("rule: winter time is the other one", "+00:00 2030-03-31T01:00:00Z+01:00 2030-10-27T01:00:00Z+00:00", () => ByRule("IST-1GMT0,M10.5.0,M3.5.0/1"));
		Check("rule: before and after the day", "-02:00 2030-03-31T01:00:00Z-01:00 2030-10-28T02:00:00Z-02:00", () => ByRule("<-02>2<-01>,M3.5.0/-1,M10.5.0/25"));
		Check("rule: half an hour", "+11:00 2030-04-06T15:00:00Z+10:30 2030-10-05T15:30:00Z+11:00", () => ByRule("<+1030>-10:30<+11>-11,M10.1.0,M4.1.0"));
		Check("rule: days without the leap day", "+00:00 2032-03-01T02:00:00Z+01:00 2032-12-31T01:00:00Z+00:00", () => ByRule("A0B,J60,J365", "2032-01-01T00Z")); // a name of one letter is as good
		Check("rule: days with it", "+00:00 2032-02-29T02:00:00Z+01:00 2032-12-31T01:00:00Z+00:00", () => ByRule("AAA0BBB,59,365", "2032-01-01T00Z"));
		Check("rule: always summer", "-04:00", () => ByRule("EST5EDT,0/0,J365/25"));
		string changes = "let z = Temporal.Instant.from('1960-01-01T00Z').toZonedDateTimeISO('Test/Zone'), s = z.offset, back = []; while (z.epochMilliseconds < 2e9 && (z = z.getTimeZoneTransition('next'))) s += ' ' + z.epochMilliseconds / 1000 + z.offset;"
			+ "z = Temporal.Instant.from('2005-01-01T00Z').toZonedDateTimeISO('Test/Zone'); while (z = z.getTimeZoneTransition('previous')) back.push(z.epochMilliseconds / 1000 + z.offset); s + ' | ' + back.join(' ')";
		Check("times of a file", "-00:44:30 0+01:00 1000000+00:00 | 1000000+00:00 0+01:00", () => Run(With("Test/Zone=-2670,3600,0 UTC0 1!2147483648!2!1000000!"), changes));
		Check("in quarters of an hour", "+00:00 0+01:00 900+00:00 | 900+00:00 0+01:00", () => Run(With("Test/Zone=0,3600 A0 1!2147483648!0001"), changes));
	}

	// Endless loops of each kind end with the time, and what they keep with the memory. A single call must not take long either.
	static void Limits()
	{
		const string make = "const d = Temporal.PlainDate.from('2024-02-29'), dt = Temporal.PlainDateTime.from('2024-02-29T23:59:59.999999999'), z = Temporal.ZonedDateTime.from('2024-02-29T12:00[Asia/Tokyo]'), t = Temporal.PlainTime.from('12:34:56.789'),"
			+ " i = Temporal.Instant.from('2024-02-29T00:00Z'), far = Temporal.Instant.from('-271821-04-20T00Z').toZonedDateTimeISO('Asia/Tokyo'), end = Temporal.Instant.from('+275760-09-13T00Z').toZonedDateTimeISO('Asia/Tokyo'), s = Temporal.Duration.from({ years: 1, nanoseconds: 1 }), a = [];"
			+ " let long = '2024-02-29T00:00'; for (let k = 0; k < 18; k++) long += long; let zeros = '0'; for (let k = 0; k < 20; k++) zeros += zeros;";
		string[] loops =
		{
			"d.add(s)", "d.until(dt, { largestUnit: 'year' })", "far.until(z, { largestUnit: 'year', smallestUnit: 'month', roundingIncrement: 100 })", "end.since(z, { largestUnit: 'year', smallestUnit: 'nanosecond', roundingIncrement: 500 })",
			"end.getTimeZoneTransition('previous')", "far.getTimeZoneTransition('next')", "z.startOfDay()", "z.hoursInDay", "z.round({ smallestUnit: 'hour' })", "s.total({ unit: 'nanosecond', relativeTo: far })",
			"s.round({ largestUnit: 'nanosecond', relativeTo: z })", "Temporal.Duration.compare(s, s, { relativeTo: z })", "z.toString()", "s.toString()", "Temporal.PlainDate.from('2024-02-29')", "Temporal.Now.zonedDateTimeISO()",
			"i.epochNanoseconds", "t.with({ hour: 1 })", "dt.toZonedDateTime('Asia/Tokyo')", "z.withTimeZone('UTC').toPlainDateTime().toPlainDate().toPlainYearMonth()", "try { Temporal.PlainDate.from(long) } catch (e) { }", "try { new Temporal.ZonedDateTime(0n, long) } catch (e) { }",
			"try { Temporal.PlainTime.from('12:34:56.' + zeros) } catch (e) { }", "try { Temporal.Duration.from('P' + zeros + 'Y') } catch (e) { }", "try { new Temporal.ZonedDateTime(0n, 'Europe/Nowhere') } catch (e) { }", "try { d + 1 } catch (e) { }",
			"try { d.add(new Temporal.Duration(4294967295, 4294967295, 4294967295)) } catch (e) { }", "Temporal.Duration.from({ days: 104249991374 }).total({ unit: 'hour' })", "try { dt.toZonedDateTime('Europe/Paris', { get disambiguation() { return 'reject' } }) } catch (e) { }",
		};

		foreach (string call in loops)
			for (int kind = 0; kind < 2; kind++)
			{
				var clock = System.Diagnostics.Stopwatch.StartNew();
				string got = Run(JsTemporal.With(JsZones.OfSystem), make + (kind == 0 ? " while (true) { " + call + " }" : " while (true) try { while (true) a.push(" + (call.StartsWith("try") ? "d.add(s)); " + call : call + ")") + " } catch (e) { }"), o =>
				{
					o.TimeLimitMs = kind == 0 ? 60 : 20000;
					o.MemoryLimit = kind == 0 ? 200000000 : 5000000;
				});
				Check((kind == 0 ? "time: " : "memory: ") + call + " -> " + got + " after " + clock.ElapsedMilliseconds + " ms", true, () => got.Contains(kind == 0 ? "time limit" : "memory") && clock.ElapsedMilliseconds < 2000);
			}
	}

	// How many a script can keep in 5,000,000 bytes: each has to count with what it takes, 40 bytes at least.
	static void Memory()
	{
		// Each name is another zone.
		Check("memory of zones", true, () =>
		{
			var lines = new System.Collections.Generic.List<string>();

			for (int k = 0; k < 20000; k++)
				lines.Add("Test/B" + k.ToString("d5") + "=0 A0 ");

			using var engine = new Engine(new EngineOptions { Libraries = { With(lines.ToArray()) }, MemoryLimit = 1000000 });

			try { engine.Run("for (let k = 0; k < 20000; k++) new Temporal.ZonedDateTime(0n, 'Test/B' + String(k).padStart(5, '0'));"); }
			catch (JsException e) { return e.IsLimit; }

			return "no end";
		});

		foreach (string make in new[] { "Temporal.PlainDate.from('2024-02-29')", "new Temporal.Duration(1)", "Temporal.Instant.fromEpochMilliseconds(a.length)" })
			Check("memory of " + make, true, () =>
			{
				using var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.Library }, MemoryLimit = 5000000 });

				try { engine.Run("var a = []; while (true) a.push(" + make + ")"); }
				catch (JsException e) when (e.IsLimit) { }

				double count = engine.Global.Get("a").Get("length").AsNumber();
				return count > 10000 && count < 40000 ? (object)true : count;
			});
	}

	public static int Run()
	{
		All();
		Limits();
		Memory();
		Console.WriteLine((s_Bad == 0 ? "HOST_PASS: " : "HOST_FAIL: ") + s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}
}
