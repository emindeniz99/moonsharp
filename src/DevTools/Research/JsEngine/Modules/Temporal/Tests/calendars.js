// Random calls with the calendars gregory, buddhist, japanese and roc for both engines, as random.js: random.sh sets SEED and COUNT. The days around the start of an era, eras that a
// calendar does not have, two years that are not the same and fields that are missing come often.
(function () {
	let state = SEED * 7919 + 5 | 0;
	const lines = [];

	function next() { // mulberry32
		state = state + 0x6D2B79F5 | 0;
		let t = Math.imul(state ^ state >>> 15, 1 | state);
		t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
		return (t ^ t >>> 14) >>> 0;
	}

	const below = n => next() % n;
	const pick = list => list[below(list.length)];
	const between = (a, b) => a + below(b - a + 1);
	const calendars = ["gregory", "buddhist", "japanese", "japanese", "roc"], all = [...calendars, "iso8601"];
	const spelled = c => below(9) ? c : pick([c.toUpperCase(), c[0].toUpperCase() + c.slice(1), "gregorian", "", "2024-12-24[u-ca=" + c + "]", "iso", c + " "]);
	const eras = { gregory: ["ce", "bce", "ad", "bc"], buddhist: ["be"], japanese: ["reiwa", "heisei", "showa", "taisho", "meiji", "ce", "bce", "ad", "bc"], roc: ["roc", "broc"], iso8601: ["ce"] };
	const starts = ["2019-05-01", "1989-01-08", "1926-12-25", "1912-07-30", "1873-01-01", "1868-10-23", "1912-01-01", "0001-01-01", "-000543-01-01", "-271821-04-19", "+275760-09-13", "1972-02-29"];
	const day = () => pick([() => Temporal.PlainDate.from(pick(starts)).add({ days: between(-3, 3) }), () => new Temporal.PlainDate(between(1860, 2040), between(1, 12), between(1, 28)),
		() => new Temporal.PlainDate(between(-3000, 4000), between(1, 12), between(1, 28)), () => new Temporal.PlainDate(between(-271820, 275759), between(1, 12), between(1, 28))])();
	const date = () => day().withCalendar(pick(all));
	const make = { PlainDate: date, PlainDateTime: () => date().toPlainDateTime({ hour: between(0, 23), nanosecond: between(0, 999) }), ZonedDateTime: () => date().toZonedDateTime({ timeZone: pick(["UTC", "+05:30", "-11:00"]), plainTime: "10:20" }),
		PlainYearMonth: () => date().toPlainYearMonth(), PlainMonthDay: () => date().toPlainMonthDay() };
	const kinds = Object.keys(make);
	const overflow = () => pick([undefined, { overflow: "reject" }, { overflow: "constrain" }]);
	const duration = () => { const d = {}, sign = pick([1, -1]); for (const u of ["years", "months", "weeks", "days"]) if (below(2)) d[u] = sign * between(0, pick([3, 40, 2000])); return d; };

	// The fields of a day in its calendar, with some left out and some not right.
	function fields(calendar, from) {
		const d = from.withCalendar(calendar), o = {};
		const era = below(3);
		if (era != 0 || below(12) == 0) o.year = d.year;
		if (era != 1 && calendar != "iso8601" || below(20) == 0) {
			if (below(25)) o.era = d.era ?? "ce";
			if (below(25)) o.eraYear = d.eraYear ?? d.year;
			if (below(6) == 0) o.era = pick(eras[calendar]);
			if (below(6) == 0) o.eraYear = pick([0, -1, 1, 64, 100, 2, 6000, d.year, 1e9, "7"]);
			if (below(40) == 0) o.era = pick(["CE", "xyz", "reiwa", "be", 5, null, "heisei"]);
		}
		if (below(8) == 0) o.year = pick([0, 1, -1, 2024, 543, 113, 300000, -300000, 1999]);
		if (below(2)) o.month = below(12) ? d.month : between(0, 14);
		if (o.month === undefined && below(12) || below(8) == 0) o.monthCode = below(12) ? d.monthCode : pick(["M13", "M02", "M05L", "M00", "m01"]);
		if (below(12)) o.day = below(4) ? d.day : between(27, 32);
		return o;
	}

	const names = ["calendarId", "era", "eraYear", "year", "month", "monthCode", "day", "daysInYear", "daysInMonth", "monthsInYear", "inLeapYear", "dayOfYear", "weekOfYear", "yearOfWeek"];
	const show = x => x !== null && typeof x == "object" ? names.map(n => String(x[n])).join(",") + " " + x.toString() + " " + x.toString({ calendarName: "always" }) : String(x);
	const has = (a, name) => typeof a[name] == "function";

	const calls = [
		() => { const k = pick(kinds), c = pick(all), o = { calendar: spelled(c), ...fields(c, day()) }, how = overflow(); if (k == "ZonedDateTime") o.timeZone = "UTC"; return [`${k}.from(${JSON.stringify(o)}, ${JSON.stringify(how)})`, () => Temporal[k].from(o, how)]; },
		() => { const k = pick(kinds), c = pick(all), o = { calendar: c, ...fields(c, day()) }, how = overflow(); if (k == "ZonedDateTime") o.timeZone = "UTC"; return [`${k}.from(${JSON.stringify(o)}, ${JSON.stringify(how)})`, () => Temporal[k].from(o, how)]; },
		() => { const k = pick(kinds), a = make[k](), o = fields(a.calendarId, day()), how = overflow(); for (const n of Object.keys(o)) if (below(3) && !(n[0] == "e" && below(4))) delete o[n]; return [`${a}.with(${JSON.stringify(o)}, ${JSON.stringify(how)})`, () => a.with(o, how)]; },
		() => { const a = make[pick(kinds.slice(0, 3))](), c = spelled(pick(all)); return [`${a}.withCalendar(${c})`, () => a.withCalendar(c)]; },
		() => { const a = make[pick(kinds.slice(0, 4))](), d = duration(), how = overflow(), what = pick(["add", "subtract"]); return [`${a}.${what}(${JSON.stringify(d)})`, () => a[what](d, how)]; },
		() => { const k = pick(kinds.slice(0, 4)), a = make[k](); let b = make[k](); if (below(4) && k != "PlainYearMonth") b = b.withCalendar(a.calendarId); const o = { largestUnit: pick(["years", "months", "auto"]) }, what = pick(["until", "since"]);
			return [`${a}.${what}(${b}, ${JSON.stringify(o)})`, () => a[what](b, o)]; },
		() => { const k = pick(kinds), a = make[k](); let b = below(2) ? make[k]() : k == "PlainYearMonth" || k == "PlainMonthDay" ? Temporal[k].from(String(a)) : a.withCalendar(pick(all)); return [`${a} and ${b}`, () => a.equals(b) + " " + (Temporal[k].compare ? Temporal[k].compare(a, b) : "")]; },
		() => { const a = make[pick(kinds)](), o = { calendarName: pick(["auto", "always", "never", "critical"]) }; return [`${a}.toString(${JSON.stringify(o)})`, () => a.toString(o) + " " + JSON.stringify(a)]; },
		() => { const a = make[pick(kinds)](), way = pick(["toPlainDate", "toPlainYearMonth", "toPlainMonthDay", "toPlainDateTime"]), o = a instanceof Temporal.PlainYearMonth ? { day: between(1, 32) } : a instanceof Temporal.PlainMonthDay ? fields(a.calendarId, day()) : undefined;
			if (o?.era !== undefined || o?.eraYear !== undefined) delete o.year; // V8 does not look at the era beside a year here, where the standard finds two years
			return [`${a}.${way}(${JSON.stringify(o)})`, () => has(a, way) ? a[way](o) : "none"]; },
		() => { const k = pick(kinds), d = day(), s = pick([String(d), d.toPlainYearMonth().toString(), d.toPlainMonthDay().toString(), d + "T10:20", d + "T00:00+00:00"]) + (k == "ZonedDateTime" ? "[UTC]" : "") + `[${pick(["", "!"])}u-ca=${spelled(pick(all))}]`; return [`${k}.from(${s})`, () => Temporal[k].from(s)]; },
		() => { const k = pick(kinds), y = between(1800, 2100), m = between(1, 12), c = pick([spelled(pick(all)), undefined, 5]); return [`new ${k}(${y}, ${m}, ${c})`, () => k == "PlainDate" ? new Temporal.PlainDate(y, m, 5, c) : k == "PlainDateTime" ? new Temporal.PlainDateTime(y, m, 5, 1, 2, 3, 4, 5, 6, c)
			: k == "PlainYearMonth" ? new Temporal.PlainYearMonth(y, m, c, below(2) ? 5 : undefined) : k == "PlainMonthDay" ? new Temporal.PlainMonthDay(m, 5, c, y) : new Temporal.ZonedDateTime(BigInt(y - 1970) * 31556952000000000n, "UTC", c)]; },
		() => { const c = pick(all), o = { calendar: c, ...fields(c, day()) }, d = duration(); return [`total of ${JSON.stringify(d)} from ${JSON.stringify(o)}`, () => Temporal.Duration.from(d).total({ unit: pick(["months", "days"]), relativeTo: o })]; },
	];

	for (let k = 0; k < COUNT; k++) {
		let what = "making", result;

		try {
			const [name, call] = pick(calls)();
			what = name;
			result = show(call());
		} catch (e) {
			result = e.name;
		}

		lines.push(`${what} = ${result}`);
	}

	return lines.join("\n");
})()
