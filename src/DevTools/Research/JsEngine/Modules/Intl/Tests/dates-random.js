// Random options for random times, against Node: which pattern of a language is the nearest one, and the calendar at its odd places.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-AU", "en-CA", "en-IN", "es-MX", "es-AR", "pt-PT", "fr-CA", "de-AT", "zh-TW", "zh-HK", "ar-EG"], out = [];
	const words = ["narrow", "short", "long"], numbers = ["numeric", "2-digit"], zones = ["UTC", "+05:30", "-03:00", "+12:45", "-00:01", "+01:00"];
	const parts = { weekday: words, era: words, year: numbers, month: [...words, ...numbers], day: numbers, dayPeriod: words, hour: numbers, minute: numbers, second: numbers, fractionalSecondDigits: [1, 2, 3], timeZoneName: ["short", "long", "shortOffset", "longOffset"] };
	const times = ["0000-01-01T00:00Z", "0000-12-31T23:59:59.999Z", "0001-01-01T00:00Z", "-000001-06-15T12:00Z", "0004-02-29T06:00Z", "1582-10-10T18:30Z", "1900-02-28T23:59:59Z", "1900-03-01T00:00Z", "2000-02-29T12:30:15.5Z", "2100-02-28T22:00Z", "2100-03-01T01:00Z", "2024-12-31T12:00:00Z",
		"1969-12-31T23:59:59.001Z", "2026-07-04T03:07:09.010Z"].map(t => Date.parse(t)).concat(8.64e15, -8.64e15);
	let seed = 1;
	const below = n => { seed = (Math.imul(seed, 1103515245) + 12345) >>> 0; return (seed >>> 8) % n; };

	for (const t of times)
		for (const l of ["en", "de", "ar-EG"])
			out.push(l + " " + t + ": " + new Intl.DateTimeFormat(l, { era: "short", weekday: "short", year: "numeric", month: "short", day: "numeric", hour: "numeric", minute: "numeric", timeZone: "UTC" }).format(t));

	for (let k = 0; k < 8000; k++) {
		const l = languages[below(languages.length)], o = { timeZone: zones[below(zones.length)] }, most = 2 + below(5);

		for (const name in parts)
			if (below(8) < most)
				o[name] = parts[name][below(parts[name].length)];

		if (below(4) === 0)
			o.hour12 = below(2) === 0;

		const t = times[below(times.length)];
		out.push(l + " " + JSON.stringify(o) + " " + t + ": " + new Intl.DateTimeFormat(l, o).format(t));
	}

	return out.join("\n");
})()
