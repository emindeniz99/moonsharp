// Dates and times in every language and with every option, against Node. In UTC and with fixed offsets.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-AU", "en-CA", "en-IN", "es-MX", "es-AR", "pt-PT", "fr-CA", "de-AT", "zh-TW", "zh-HK", "ar-EG", "hi-u-nu-deva", "en-u-hc-h23", "de-u-hc-h12"], out = [];
	const times = [Date.UTC(2026, 11, 25, 15, 4, 5, 67), Date.UTC(2026, 0, 1), Date.UTC(1999, 6, 9, 12), Date.UTC(-5, 1, 3, 23, 59, 59, 999), Date.UTC(2000, 1, 29, 9, 30)];
	const all = [{}], words = ["narrow", "short", "long"], numbers = ["numeric", "2-digit"], styles = ["full", "long", "medium", "short"];

	for (const s of styles) {
		all.push({ dateStyle: s }, { timeStyle: s });

		for (const t of styles)
			all.push({ dateStyle: s, timeStyle: t });
	}

	for (const w of words)
		all.push({ weekday: w }, { era: w }, { dayPeriod: w }, { month: w }, { hour: "numeric", dayPeriod: w }, { month: w, day: "numeric" }, { year: "numeric", month: w }, { year: "numeric", month: w, day: "numeric" }, { weekday: w, year: "numeric", month: w, day: "2-digit" },
			{ weekday: w, month: "short", day: "numeric" }, { weekday: w, day: "numeric" }, { weekday: w, hour: "numeric" }, { month: w, day: "numeric", hour: "numeric", minute: "2-digit" }, { era: w, year: "numeric", month: w }, { weekday: w, year: "numeric", month: w, day: "numeric", hour: "numeric", minute: "numeric", second: "numeric" });

	for (const n of numbers)
		all.push({ year: n }, { month: n }, { day: n }, { hour: n }, { minute: n }, { second: n }, { year: n, month: n }, { month: n, day: n }, { year: n, month: n, day: n }, { hour: n, minute: n }, { minute: n, second: n }, { hour: n, minute: n, second: n },
			{ hour: n, hour12: true }, { hour: n, minute: n, hour12: false }, { hour: n, minute: n, hourCycle: "h11" }, { hour: n, hourCycle: "h24" }, { year: n, month: n, day: n, hour: n, minute: n }, { hour: n, minute: n, second: n, fractionalSecondDigits: 3 });

	all.push({ year: "numeric", day: "numeric" }, { year: "numeric", weekday: "long" }, { era: "short", month: "long", day: "numeric" }, { minute: "numeric", fractionalSecondDigits: 1 }, { fractionalSecondDigits: 2 }, { dateStyle: "short", timeStyle: "short", hour12: true },
		{ timeStyle: "medium", hour12: false }, { timeZoneName: "short" }, { timeZoneName: "long" }, { hour: "numeric", timeZoneName: "short" }, { hour: "numeric", minute: "numeric", timeZoneName: "longOffset", timeZone: "+05:30" }, { timeStyle: "full", timeZone: "-03:00" }, { timeStyle: "long", timeZone: "+0100" });

	for (const l of languages)
		for (const o of all) {
			if (/-hc-/.test(l) && ("hour12" in o || "hourCycle" in o))
				continue; // a tag and an option that contradict each other: V8 mixes the patterns of both

			const f = new Intl.DateTimeFormat(l, { timeZone: "UTC", ...o });
			out.push(l + " " + JSON.stringify(o) + ": " + times.map(t => f.format(t)).join("; "));
			out.push(f.formatToParts(times[0]).map(p => p.type + "=" + p.value.replace(/\u202f/g, " ")).join("|")); // V8 has a plain space in the text only

			const r = f.resolvedOptions();

			// V8 looks for letters in the words of a pattern too: "d" in "MMMM 'de' y".
			for (const k of ["day", "second"])
				if (!(k in o) && Object.keys(o).length)
					delete r[k];

			// It also asks for the width of an hour with the letters of 12 and 24 only.
			if (r.hourCycle === "h24" || r.hourCycle === "h11")
				delete r.hour;

			out.push(JSON.stringify(r));
		}

	const d = new Date(times[0]);

	for (const l of [undefined, ...languages])
		out.push(d.toLocaleString(l), d.toLocaleDateString(l), d.toLocaleTimeString(l), d.toLocaleDateString(l, { month: "long" }), d.toLocaleTimeString(l, { month: "long" }), d.toLocaleString(l, { weekday: "short" }));

	return out.join("\n");
})()
