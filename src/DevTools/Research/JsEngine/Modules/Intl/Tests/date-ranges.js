// From one date to another, in every language.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-CA", "es-MX", "pt-PT", "fr-CA", "zh-TW", "ar-EG", "de-u-hc-h12"], out = [];
	const from = Date.UTC(2026, 11, 25, 9, 4, 5, 67), ends = [0, 5, 7000, 60000 * 20, 3600000, 3600000 * 5, 86400000 * 2, 86400000 * 9, 86400000 * 100, 86400000 * 900].map(x => from + x);
	const all = [{}, { dateStyle: "full" }, { dateStyle: "long" }, { dateStyle: "medium" }, { dateStyle: "short" }, { timeStyle: "short" }, { timeStyle: "medium" }, { dateStyle: "medium", timeStyle: "short" }, { dateStyle: "full", timeStyle: "long" }, { year: "numeric" },
		{ month: "long" }, { month: "short", day: "numeric" }, { month: "long", day: "numeric" }, { year: "numeric", month: "long" }, { year: "numeric", month: "2-digit", day: "2-digit" }, { weekday: "long" }, { weekday: "short", month: "short", day: "numeric" }, { hour: "numeric" }, { hour: "2-digit", minute: "2-digit" },
		{ hour: "numeric", minute: "numeric", hour12: true }, { year: "numeric", month: "short", day: "numeric", hour: "numeric", minute: "numeric" }, { month: "narrow", day: "numeric" }, { era: "short" }, { day: "numeric" }, { hour: "numeric", minute: "numeric", timeZoneName: "short" }, { hour: "numeric", minute: "numeric", second: "numeric" },
		{ month: "long", day: "numeric", hour: "numeric" }, { hour: "numeric", dayPeriod: "short" }];

	for (const l of languages)
		for (const o of all) {
			const f = new Intl.DateTimeFormat(l, { timeZone: "UTC", ...o });

			for (const end of ends)
				out.push(l + " " + JSON.stringify(o) + " +" + (end - from) / 1000 + ": " + f.formatRange(from, end).replace(/\u202f/g, " ") + " # " + f.formatRangeToParts(from, end).map(p => p.type + "=" + p.value.replace(/\u202f/g, " ") + "=" + p.source).join("|"));
		}

	return out.join("\n");
})()
