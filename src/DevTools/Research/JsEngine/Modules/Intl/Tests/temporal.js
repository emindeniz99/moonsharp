// Values of Temporal in Intl.DateTimeFormat, and their toLocaleString. Node has them from version 26 on.
(function () {
	if (typeof Temporal === "undefined")
		return "no Temporal";

	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-CA", "es-MX", "pt-PT", "fr-CA", "zh-TW"], out = [];
	const calendars = ["iso8601", "gregory", "buddhist"], base = Temporal.PlainDateTime.from("2026-07-04T15:06:07.089");
	const kinds = {
		PlainDate: c => base.toPlainDate().withCalendar(c), PlainDateTime: c => base.withCalendar(c), PlainTime: () => base.toPlainTime(), Instant: () => Temporal.Instant.fromEpochMilliseconds(1.8e12),
		PlainYearMonth: c => base.toPlainDate().withCalendar(c).toPlainYearMonth(), PlainMonthDay: c => base.toPlainDate().withCalendar(c).toPlainMonthDay(), ZonedDateTime: c => base.withCalendar(c).toZonedDateTime("Europe/Istanbul")
	};
	const all = [{}, { dateStyle: "full" }, { dateStyle: "long" }, { dateStyle: "medium" }, { dateStyle: "short" }, { timeStyle: "full" }, { timeStyle: "short" }, { dateStyle: "medium", timeStyle: "short" }, { dateStyle: "full", timeStyle: "long" }, { hour: "numeric" }, { year: "numeric" }, { month: "long" },
		{ month: "long", day: "numeric", hour: "numeric", timeZoneName: "short" }, { weekday: "long" }, { weekday: "short", month: "short", day: "numeric" }, { dayPeriod: "long" }, { minute: "2-digit", second: "2-digit", fractionalSecondDigits: 2 }, { hour: "2-digit", minute: "2-digit", hour12: false }, { calendar: "buddhist" },
		{ timeZoneName: "short" }, { year: "2-digit", month: "narrow", weekday: "narrow" }];
	const say = f => {
		let text;

		try {
			text = f();
		} catch (e) {
			text = e.name;
		}

		return String(text).replace(/\u202f/g, " ");
	};
	let k = 0;

	for (const [name, make] of Object.entries(kinds))
		for (const o of all)
			for (const c of calendars) {
				for (const l of ["en", languages[++k % 17 + 1], languages[(5 * k + 3) % 17 + 1]]) {
					const v = make(c), f = new Intl.DateTimeFormat(l + (c === "iso8601" ? "" : "-u-ca-" + c), { timeZone: "America/New_York", ...o }), later = name.startsWith("Plain") && name !== "PlainMonthDay" ? v.add(name === "PlainTime" ? { hours: 2 } : { months: 5 }) : v;
					out.push([l, name, c, JSON.stringify(o)].join(" ") + ": " + say(() => f.format(v)) + " # " + say(() => v.toLocaleString(f.resolvedOptions().locale, o)) + " # " + say(() => f.formatRange(v, later)) + " # " + say(() => f.formatToParts(v).map(p => p.type + "=" + p.value).join("|")));
				}
			}

	const f = new Intl.DateTimeFormat("en", { timeZone: "UTC" }), d = base.toPlainDate();
	out.push(say(() => f.formatRange(d, base)), say(() => f.formatRange(d, 0)), say(() => f.formatRange(0, d)), say(() => base.toZonedDateTime("UTC").toLocaleString("en", { timeZone: "UTC" })), say(() => new Temporal.Duration(1, 2, 3, 4, 5).toLocaleString("en")),
		say(() => new Temporal.Duration(0, 0, 0, 0, 5, 6, 7, 89).toLocaleString("tr", { style: "digital" })), say(() => new Intl.DurationFormat("de", { style: "long" }).format(Temporal.Duration.from("P1DT2H"))), say(() => Temporal.PlainDate.prototype.toLocaleString.call(base)));
	return out.join("\n");
})()
