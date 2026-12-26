// Durations in every language and style.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-AU", "es-MX", "ar-EG", "hi-u-nu-deva"], out = [];
	const durations = [{ years: 1, months: 2, weeks: 3, days: 4, hours: 5, minutes: 6, seconds: 7, milliseconds: 8, microseconds: 9, nanoseconds: 10 }, { hours: 1, minutes: 5 }, { hours: 1, seconds: 5 }, { minutes: 5 }, { seconds: 61, milliseconds: 1500 }, { milliseconds: 999, microseconds: 1500, nanoseconds: 3000001 }, { seconds: 1, milliseconds: 999, microseconds: 999, nanoseconds: 1001 }, { days: -3, hours: -4 }, { hours: -1, seconds: -3 },
		{ milliseconds: 123, microseconds: 456 }, { days: 0 }, { hours: 12345 }, { days: 2, seconds: 30 }, { seconds: 9007199254740991 - 1, nanoseconds: 999999999 }];
	const all = [{}, { style: "long" }, { style: "narrow" }, { style: "digital" }, { hours: "numeric" }, { hours: "2-digit" }, { minutes: "2-digit" }, { milliseconds: "numeric" }, { style: "digital", fractionalDigits: 3 }, { style: "long", microseconds: "numeric", fractionalDigits: 2 }, { daysDisplay: "always" },
		{ style: "digital", hoursDisplay: "auto" }, { style: "digital", hoursDisplay: "auto", minutesDisplay: "auto" }, { years: "long", days: "narrow" }, { seconds: "numeric" }, { style: "digital", days: "long", secondsDisplay: "auto" }];

	// V8 writes ":" and not a new part of the list after a unit in words, "1 hr:5", and adds up large numbers as doubles.
	const isOther = (o, d) => d.seconds > 1e12 && d.nanoseconds && (o.style === "digital" || Object.values(o).some(x => x === "numeric" || x === "2-digit")) || o.seconds === "numeric" || o.style === "digital" && o.hoursDisplay === "auto" && d.days && !d.hours;

	for (const l of languages)
		for (const o of all) {
			const f = new Intl.DurationFormat(l, o);
			out.push(JSON.stringify(f.resolvedOptions()));

			for (const d of durations.filter(d => !isOther(o, d)))
				out.push(l + " " + JSON.stringify(o) + " " + JSON.stringify(d) + ": " + f.format(d) + " # " + f.formatToParts(d).map(p => p.type + "=" + p.value + "=" + p.unit).join("|"));
		}

	return out.join("\n");
})()
