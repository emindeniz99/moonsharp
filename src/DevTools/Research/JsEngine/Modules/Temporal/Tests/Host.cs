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

	// A file of the database of time zones: from each time on (seconds since 1970) this offset, first the one before all times, and the rule.
	static byte[] ZoneFile(string rule, int before, params (long From, int Offset)[] changes)
	{
		var file = new List<byte>();

		void Number(long n, int size)
		{
			for (int k = size - 1; k >= 0; k--)
				file.Add((byte)(n >> 8 * k));
		}

		for (int size = 4; size <= 8; size += 4)
		{
			if (size == 8 && rule == null)
				break;

			file.AddRange(Encoding.ASCII.GetBytes(rule == null ? "TZif\0" : "TZif2"));
			file.AddRange(new byte[15]);
			var count = new[] { 0, 0, 0, changes.Length, changes.Length + 1, 4 };

			foreach (int n in count)
				Number(n, 4);

			foreach (var change in changes)
				Number(change.From, size);

			for (int k = 1; k <= changes.Length; k++)
				file.Add((byte)k);

			Number(before, 4);
			Number(0, 2);

			foreach (var change in changes)
			{
				Number(change.Offset, 4);
				Number(0, 2);
			}

			file.AddRange(Encoding.ASCII.GetBytes("ABC\0"));
		}

		if (rule != null)
			file.AddRange(Encoding.ASCII.GetBytes("\n" + rule + "\n"));

		return file.ToArray();
	}

	// The changes of 2030 and the offset before each. The file has one change, in 2020, so that they come from the rule.
	static string ByRule(string rule, string from = "2030-01-01T00Z")
	{
		return Run(JsTemporal.With(name => ZoneFile(rule, 0, (1577836800, 0))),
			"let z = Temporal.Instant.from('" + from + "').toZonedDateTimeISO('Test/Zone'), s = z.offset; for (let k = 0; k < 2; k++) if (z = z.getTimeZoneTransition('next')) s += ' ' + z.toInstant().toString() + z.offset; else break; s");
	}

	static void All()
	{
		Check("big integers come too", "0", () => Run(JsTemporal.Library, "String(new Temporal.Instant(0n).epochNanoseconds)"));
		Check("and may be there before", "1 1", () => Run(JsLibrary.BigIntegers, "String(new Temporal.Instant(1n).epochNanoseconds) + ' ' + BigInt(1)", o => o.Libraries.Add(JsTemporal.Library)));
		Check("or come after", "1 1 true", () => Run(JsTemporal.Library, "String(new Temporal.Instant(1n).epochNanoseconds) + ' ' + BigInt(1) + ' ' + (Object.getPrototypeOf(1n) === BigInt.prototype)", o => o.Libraries.Add(JsLibrary.BigIntegers)));

		// ---- names ----

		var asked = new List<string>();
		JsLibrary library = JsTemporal.With(name =>
		{
			asked.Add(name);

			if (name == "Test/Wrong")
				throw new IOException("no disk");

			return name == "Test/Zone" ? ZoneFile("ABC-1", 0) : null;
		});
		Check("a zone of the host", "1970-01-01T01:00:00+01:00[Test/Zone]", () => Run(library, "const z = new Temporal.ZonedDateTime(0n, 'tEST/zone'); z.toString()"));
		Check("the host is asked once for a name", "Test/Zone", () =>
		{
			asked.Clear();
			Run(library, "for (let k = 0; k < 5; k++) new Temporal.ZonedDateTime(0n, 'Test/Zone'); new Temporal.ZonedDateTime(0n, 'etc/UTC'), new Temporal.ZonedDateTime(0n, 'gmt')");
			return string.Join(" ", asked);
		});
		Check("a zone that the host does not have", "RangeError: The time zone 'Test/None' is not known here. The game can give time zones with JsTemporal.With", () => Run(library, "new Temporal.ZonedDateTime(0n, 'Test/None')"));
		Check("an exception of the host", "Error: no disk / IOException", () => Run(library, "new Temporal.ZonedDateTime(0n, 'Test/Wrong')"));
		Check("which a script can catch", "no disk", () => Run(library, "try { new Temporal.ZonedDateTime(0n, 'Test/Wrong') } catch (e) { e.message }"));
		Check("no name leads to another file", "", () =>
		{
			asked.Clear();

			foreach (string name in new[] { "../Test/Zone", "Test/../../x", "Test/./Zone", "/etc/passwd", "Test//Zone", "Test\\\\Zone", "C:Zone", "Zone.tab", "", new string('a', 65), "Zone\\0", "Zöne" })
				if (!Run(library, "new Temporal.ZonedDateTime(0n, '" + name + "')").StartsWith("RangeError"))
					asked.Add("no error for " + name);

			return string.Join(" ", asked);
		});
		Check("TimeZoneInfo", "1970-01-01T01:00:00+01:00[Europe/Paris]", () => Run(JsTemporal.Library, "new Temporal.ZonedDateTime(0n, 'europe/paris').toString()"));
		Check("TimeZoneInfo, not there", "RangeError: The time zone 'Europe/Nowhere' is not known here. The game can give time zones with JsTemporal.With", () => Run(JsTemporal.With(null), "new Temporal.ZonedDateTime(0n, 'Europe/Nowhere')"));

		// ---- the zone of Now ----

		Check("Now is in UTC", "UTC", () => Run(JsTemporal.Library, "Temporal.Now.timeZoneId()"));
		Check("or in the zone of Date", "-03:30 -03:30", () => Run(JsTemporal.Library, "Temporal.Now.timeZoneId() + ' ' + Temporal.Now.zonedDateTimeISO().offset", o => o.TimeZoneMinutes = -210));
		Check("or in one with a name", "Asia/Tokyo +09:00", () => Run(JsTemporal.With(null, "Asia/Tokyo"), "Temporal.Now.timeZoneId() + ' ' + Temporal.Now.zonedDateTimeISO().offset", o => o.TimeZoneMinutes = -210));

		foreach (string wrong in new[] { "Asia/Nowhere", "", "x y", "Asia/Tokyo ", "Test/Wrong" })
			Check("no such zone for Now: " + wrong, true, () =>
			{
				try { return Run(wrong == "Test/Wrong" ? JsTemporal.With(name => throw new IOException(), wrong) : JsTemporal.With(null, wrong), "1"); }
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
		Check("rule: none", "+00:00", () => ByRule(""));

		foreach (string wrong in new[] { "CET", "-1", "CET-1CEST", "CET-1CEST,M3.5.0", "CET-1CEST,M13.5.0,M10.5.0", "CET-1CEST,M3.0.0,M10.5.0", "CET-1CEST,M3.5.7,M10.5.0", "CET-1CEST,J0,J5", "CET-1CEST,M3.5.0,M10.5.0,", "CET-24", "<CET-1", "CET-1:60", "CET-1CEST,M3.5.0/168,M10.5.0" })
			Check("rule: " + wrong, true, () => ByRule(wrong).StartsWith("RangeError"));

		string changes = "let z = Temporal.Instant.from('1960-01-01T00Z').toZonedDateTimeISO('Test/Zone'), s = z.offset, back = []; while (z.epochMilliseconds < 2e9 && (z = z.getTimeZoneTransition('next'))) s += ' ' + z.epochMilliseconds / 1000 + z.offset;"
			+ "z = Temporal.Instant.from('2005-01-01T00Z').toZonedDateTimeISO('Test/Zone'); while (z = z.getTimeZoneTransition('previous')) back.push(z.epochMilliseconds / 1000 + z.offset); s + ' | ' + back.join(' ')";
		Check("times of a file, one without a change of the offset", "-00:44:30 0+01:00 1000000+00:00 | 1000000+00:00 0+01:00", () => Run(JsTemporal.With(name => ZoneFile("UTC0", -2670, (0, 3600), (500000, 3600), (1000000, 0))), changes));
		Check("a file of the first version", "-00:44:30 0+01:00 1000000+00:00 | 1000000+00:00 0+01:00", () => Run(JsTemporal.With(name => ZoneFile(null, -2670, (0, 3600), (500000, 3600), (1000000, 0))), changes));
		Check("times in the wrong order", true, () => Run(JsTemporal.With(name => ZoneFile("UTC0", 0, (5, 3600), (5, 0))), changes).StartsWith("RangeError"));

		byte[] mine = ZoneFile("ABC0", 0, (0, 3600), (86400 * 9, 0));
		Check("the file belongs to the zone", "+01:00 +01:00", () => Run(JsTemporal.With(name => mine), "const z = new Temporal.ZonedDateTime(0n, 'Test/Zone'), was = z.offset; change(); was + ' ' + z.add({ days: 1 }).offset",
			null, engine => engine.Global.Set("change", engine.NewFunction("change", a => { Array.Clear(mine, 0, mine.Length); return default; }))));
	}

	// Files with random faults: a script gets a zone or an error, and nothing else happens.
	static void Damaged()
	{
		var random = new Random(1);
		var good = new List<byte[]> { ZoneFile("CET-1CEST,M3.5.0,M10.5.0/3", 0, (0, 3600), (1000000, 0)), ZoneFile("AEST-10AEDT,J1/5,J300/3", 0, (-5, 60)), ZoneFile(null, 5, (0, 3600)), ZoneFile("", 0) };

		foreach (string name in new[] { "Europe/Paris", "America/St_Johns", "Africa/Casablanca" })
			if (File.Exists("/usr/share/zoneinfo/" + name))
				good.Add(File.ReadAllBytes("/usr/share/zoneinfo/" + name));

		int zones = 0;
		const int count = 20000;
		byte[] data = null;
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 2000, Libraries = { JsTemporal.With(name => data) } });
		JsValue use = engine.Run("(n, t) => { try { var z = Temporal.Instant.fromEpochMilliseconds(Math.trunc(t)).toZonedDateTimeISO('Test/Z' + n) } catch (e) { return e instanceof RangeError ? 0 : 2 }"
			+ "z.getTimeZoneTransition('next'); z.getTimeZoneTransition('previous'); z.startOfDay(); z.hoursInDay; z.add({ months: 5 }).until(z, { largestUnit: 'year' }); return 1 }");

		for (int k = 0; k < count; k++)
		{
			data = (byte[])good[random.Next(good.Count)].Clone();

			for (int n = random.Next(1, 4); n > 0 && data.Length > 0; n--)
				if (random.Next(4) == 0)
					Array.Resize(ref data, random.Next(data.Length));
				else
					data[random.Next(random.Next(2) == 0 ? data.Length : Math.Min(data.Length, 140))] = (byte)(random.Next(2) == 0 ? random.Next(256) : new[] { 0, 1, 255, 128, '\n', ',', '/', '9' }[random.Next(8)]);

			try
			{
				var got = (int)use.Call(new string((char)('a' + k % 26), k / 26 % 50 + 1) + k, (random.NextDouble() - 0.5) * 1.6e13).AsNumber();
				zones += got == 2 ? throw new Exception("another error") : got;
			}
			catch (Exception e) { throw new Exception("with the file " + Convert.ToBase64String(data), e); }
		}

		if (zones < count / 8)
			throw new Exception(zones + " zones of " + count);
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
				string got = Run(JsTemporal.Library, make + (kind == 0 ? " while (true) { " + call + " }" : " while (true) try { while (true) a.push(" + (call.StartsWith("try") ? "d.add(s)); " + call : call + ")") + " } catch (e) { }"), o =>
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
		// Each name is another zone for this host.
		Check("memory of zones", true, () =>
		{
			byte[] file = ZoneFile("UTC0", 0, (5, 3600), (50, 0));
			using var engine = new Engine(new EngineOptions { Libraries = { JsTemporal.With(name => file) }, MemoryLimit = 5000000 });

			try { engine.Run("for (let k = 0; k < 200000; k++) new Temporal.ZonedDateTime(0n, 'Test/Zone' + '-a'.repeat(k % 20) + '/B' + k);"); }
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
		Check("damaged files", null, () => { Damaged(); return null; });
		Console.WriteLine((s_Bad == 0 ? "HOST_PASS: " : "HOST_FAIL: ") + s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}
}
