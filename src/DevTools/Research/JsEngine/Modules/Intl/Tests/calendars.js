// The other calendars: buddhist, japanese and roc, which count the years in their own way, and iso8601, which has the same patterns in every language.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-CA", "es-MX", "pt-PT", "fr-CA", "zh-TW", "zh-HK", "ar-EG", "ja-JP-u-nu-hanidec"], out = [];
	const words = ["narrow", "short", "long"], numbers = ["numeric", "2-digit"], styles = ["full", "long", "medium", "short"];
	const parts = { weekday: words, era: words, year: numbers, month: [...words, ...numbers], day: numbers, dayPeriod: words, hour: numbers, minute: numbers, second: numbers };
	// From 1868 on in Japan: V8 has older eras too, and this engine counts there as in Europe. V8 also changes to the Julian calendar before 1582 in these calendars.
	const times = ["1868-10-23T00:00Z", "1912-07-29T23:59Z", "1912-07-30T00:00Z", "1911-12-31T12:00Z", "1912-01-01T12:00Z", "1926-12-24T01:00Z", "1926-12-25T01:00Z", "1989-01-07T13:05Z", "1989-01-08T00:00Z", "2019-04-30T23:59:59Z", "2019-05-01T00:00Z", "2020-02-29T12:00Z", "2026-12-25T15:04:05Z", "2100-07-04T00:00Z"].map(t => Date.parse(t));
	const older = { japanese: [], buddhist: ["1582-10-15", "1799-12-31", "1867-05-05"].map(t => Date.parse(t)) };
	older.roc = older.iso8601 = older.buddhist;
	let seed = 7;
	const below = n => { seed = (Math.imul(seed, 1103515245) + 12345) >>> 0; return (seed >>> 8) % n; };

	for (const calendar of ["buddhist", "japanese", "roc", "iso8601"])
		for (const l of languages) {
			const all = [{}, ...styles.map(dateStyle => ({ dateStyle })), { dateStyle: "long", timeStyle: "short" }, { dateStyle: "short", timeStyle: "medium" }, { timeStyle: "full" }], mine = [...times, ...older[calendar]];

			for (let k = 0; k < 40; k++) {
				const o = {}, most = 2 + below(5);

				for (const name in parts)
					if (below(8) < most && (calendar !== "iso8601" || name !== "era")) // V8 has no name for an era there
						o[name] = parts[name][below(parts[name].length)];

				if (below(4) === 0)
					o.hour12 = below(2) === 0;

				all.push(o);
			}

			for (const o of all) {
				const f = new Intl.DateTimeFormat(l, { calendar, timeZone: "UTC", ...o }), a = mine[below(mine.length)], b = mine[below(mine.length)];
				out.push(l + " " + calendar + " " + JSON.stringify(o) + ": " + mine.map(t => f.format(t)).join("; "));
				out.push(a + " " + b + ": " + f.formatRange(a, b) + "; " + f.formatRange(a, a + 7e6) + "; " + f.formatRange(a, a + 9e8) + " " + f.formatToParts(a).map(p => p.type + "=" + p.value.replace(/\u202f/g, " ")).join("|"));
			}

			out.push(JSON.stringify(new Intl.DateTimeFormat(l + (l.includes("-u-") ? "" : "-u") + "-ca-" + calendar, { timeZone: "UTC" }).resolvedOptions()));
		}

	return out.join("\n").replace(/\u202f/g, " "); // of these V8 leaves some
})()
