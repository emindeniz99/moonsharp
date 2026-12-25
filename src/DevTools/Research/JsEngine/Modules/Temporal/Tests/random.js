// Random calls of Temporal, for both engines: random.sh sets SEED and COUNT in front of it and compares the lines. Numbers near the limits, ends of months and leap days come often.
(function () {
	let state = SEED * 7919 + 1 | 0;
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
	const maybe = (chance, f) => next() % 100 < chance ? f() : undefined;
	const units = ["year", "month", "week", "day", "hour", "minute", "second", "millisecond", "microsecond", "nanosecond"];
	const modes = ["ceil", "floor", "expand", "trunc", "halfCeil", "halfFloor", "halfExpand", "halfTrunc", "halfEven"];
	const steps = [1, 1, 1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 15, 20, 30, 100, 250, 500];
	const zones = ["UTC", "+00:00", "+05:30", "-08:00", "+14:00", "-00:01", "+23:59", ...ZONES];

	function year() { return pick([() => between(1890, 2110), () => between(1, 4000), () => between(-271821, 275760), () => pick([-271821, 275760, 0, -1, 1, 1600, 1900, 2000, 1972]), () => between(1968, 2040)])(); }
	function date() {
		const y = year(), m = between(1, 12);
		return { year: y, month: m, day: pick([between(1, 28), between(28, 31), 1, 31]) };
	}
	function time() {
		return pick([() => ({ hour: 0 }), () => ({ hour: 23, minute: 59, second: 59, millisecond: 999, microsecond: 999, nanosecond: pick([999, 998, 500]) }),
			() => ({ hour: between(0, 23), minute: between(0, 59) }),
			() => ({ hour: between(0, 23), minute: between(0, 59), second: between(0, 59), millisecond: between(0, 999), microsecond: between(0, 999), nanosecond: between(0, 999) })])();
	}
	function duration(from, to) {
		const d = {}, sign = pick([1, -1]);
		const most = [600, 5000, 20000, 200000, 1e6, 1e8, 1e10, 1e13, 1e15, 9e15];
		for (let k = from; k <= to; k++)
			if (below(3) == 0) d[units[k] + "s"] = sign * pick([between(0, 13), between(0, 100), Math.floor(next() / 4294967296 * most[k]), 1]);
		if (below(40) == 0 && to == 9) d.nanoseconds = sign * pick([9007199254740993, 2 ** 80, 1e24]);
		if (Object.keys(d).length == 0) d[units[to] + "s"] = sign * between(0, 50);
		return Temporal.Duration.from(d);
	}
	function options(from, to) {
		const o = {};
		const small = maybe(60, () => between(from, to));
		if (small !== undefined) o.smallestUnit = units[small] + pick(["", "s"]);
		const large = maybe(60, () => between(from, small ?? to));
		if (large !== undefined) o.largestUnit = units[large];
		const step = maybe(40, () => pick(steps));
		if (step !== undefined) o.roundingIncrement = step;
		const mode = maybe(70, () => pick(modes));
		if (mode !== undefined) o.roundingMode = mode;
		return o;
	}
	const overflow = () => maybe(30, () => ({ overflow: pick(["reject", "constrain"]) }));
	const plainDate = () => Temporal.PlainDate.from(date());
	const plainTime = () => Temporal.PlainTime.from(time());
	const dateTime = () => Temporal.PlainDateTime.from({ ...date(), ...time() });
	const instant = () => new Temporal.Instant(pick([() => BigInt(next()) * 1000000000n + BigInt(next()) % 1000000000n, () => (BigInt(next()) - 2147483648n) * 4023000000000n + BigInt(next()),
		() => 8640000000000000000000n * BigInt(pick([1, -1])) - 0n, () => BigInt(next()) - 2147483648n, () => (BigInt(next()) - 2147483648n) * 1000000000n])());
	const zoned = () => below(3) ? instant().toZonedDateTimeISO(pick(zones)) : Temporal.ZonedDateTime.from({ year: between(1900, 2100), month: between(1, 12), day: between(1, 31), ...time(), timeZone: pick(zones) }, { disambiguation: pick(["compatible", "earlier", "later"]) });
	// A local time around a change of the clock of a zone, where it can be twice or never.
	const changing = () => {
		const zone = pick(zones), change = Temporal.PlainDate.from({ year: between(1900, 2100), month: between(1, 12), day: 1 }).toZonedDateTime(zone).getTimeZoneTransition(pick(["next", "previous"]));
		return [(change ? change.toPlainDateTime() : dateTime()).add({ minutes: 15 * between(-12, 12) }), zone];
	};
	const near = (o, f) => below(2) ? f() : o.add(duration(0, o.hour === undefined ? 3 : 9)); // another one, often not far away
	const relative = () => pick([plainDate, dateTime, zoned, () => undefined])();
	const yearMonth = () => { const d = date(); return Temporal.PlainYearMonth.from({ year: d.year, month: d.month }); };
	const show = x => typeof x == "bigint" ? x + "n" : Object.is(x, -0) ? "-0" : String(x);
	const digits = () => { const o = {}; if (below(2)) o.fractionalSecondDigits = pick([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, "auto"]); else o.smallestUnit = pick(units.slice(5)); o.roundingMode = pick(modes); return o; };
	const difference = (make, from, to) => () => { const a = make(), b = near(a, make), o = options(from, to), how = pick(["until", "since"]); return [`${a}.${how}(${b}, ${JSON.stringify(o)})`, () => a[how](b, o)]; };
	const adding = (make, from, to) => () => { const a = make(), d = duration(from, to), o = overflow(), how = pick(["add", "subtract"]); return [`${a}.${how}(${d}, ${JSON.stringify(o)})`, () => a[how](d, o)]; };
	const rounding = (make, from) => () => { const a = make(), o = { smallestUnit: units[between(from, 9)], roundingMode: pick(modes), roundingIncrement: pick(steps) }; return [`${a}.round(${JSON.stringify(o)})`, () => a.round(o)]; };
	const text = make => () => { const a = make(), o = digits(); return [`${a}.toString(${JSON.stringify(o)})`, () => a.toString(o)]; };

	const calls = [
		difference(plainDate, 0, 3), difference(dateTime, 0, 9), difference(dateTime, 0, 9), difference(plainTime, 4, 9), difference(yearMonth, 0, 1), difference(instant, 4, 9), difference(zoned, 0, 9), difference(zoned, 0, 9),
		adding(plainDate, 0, 9), adding(dateTime, 0, 9), adding(plainTime, 0, 9), adding(yearMonth, 0, 1), adding(instant, 4, 9), adding(zoned, 0, 9),
		rounding(plainTime, 4), rounding(dateTime, 3), rounding(instant, 4), rounding(zoned, 3), text(plainTime), text(dateTime), text(instant), text(zoned), text(() => duration(0, 9)),
		() => { const d = duration(0, 9), o = options(0, 9), r = relative(); if (r) o.relativeTo = r; return [`${d}.round(${JSON.stringify(o)})`, () => d.round(o)]; },
		() => { const d = duration(0, 9), o = options(0, 9), r = relative(); if (r) o.relativeTo = r; return [`${d}.round(${JSON.stringify(o)})`, () => d.round(o)]; },
		() => { const d = duration(0, 9), o = { unit: pick(units) }, r = relative(); if (r) o.relativeTo = r; return [`${d}.total(${JSON.stringify(o)})`, () => d.total(o)]; },
		() => { const d = duration(0, 9), o = { unit: pick(units) }, r = relative(); if (r) o.relativeTo = r; return [`${d}.total(${JSON.stringify(o)})`, () => d.total(o)]; },
		() => { const a = duration(0, 9), b = below(2) ? duration(0, 9) : a.negated(), r = relative(); return [`Duration.compare(${a}, ${b}, ${r})`, () => Temporal.Duration.compare(a, b, { relativeTo: r })]; },
		() => { const a = duration(3, 9), b = duration(3, 9); return [`${a}.add(${b})`, () => a.add(b) + " " + a.subtract(b)]; },
		() => { const d = plainDate(); return [`parts of ${d}`, () => [d.dayOfWeek, d.dayOfYear, d.weekOfYear, d.yearOfWeek, d.daysInMonth, d.daysInYear, d.inLeapYear, d.monthCode, d.toPlainYearMonth(), d.toPlainMonthDay()].join(" ")]; },
		() => { const z = zoned(); return [`parts of ${z}`, () => [z.offset, z.hoursInDay, z.startOfDay(), z.epochNanoseconds, z.epochMilliseconds, z.toPlainDateTime(), z.toInstant()].join(" ")]; },
		() => { const z = zoned(), how = pick(["next", "previous"]); return [`${z}.getTimeZoneTransition(${how})`, () => z.getTimeZoneTransition(how)]; },
		() => { const d = dateTime(), z = pick(zones), o = { disambiguation: pick(["compatible", "earlier", "later", "reject"]) }; return [`${d}.toZonedDateTime(${z}, ${JSON.stringify(o)})`, () => d.toZonedDateTime(z, o)]; },
		() => { const [d, z] = changing(), o = { disambiguation: pick(["compatible", "earlier", "later", "reject"]) }; return [`${d}.toZonedDateTime(${z}, ${JSON.stringify(o)})`, () => d.toZonedDateTime(z, o)]; },
		() => { const [d, z] = changing(), o = { smallestUnit: pick(["day", "hour", "minute"]), roundingIncrement: 1, roundingMode: pick(modes) }, a = d.toZonedDateTime(z, { disambiguation: pick(["earlier", "later"]) });
			return [`${a}.round(${JSON.stringify(o)}) and more`, () => [a.round(o), a.startOfDay(), a.hoursInDay, a.add({ days: 1 }), a.subtract({ hours: 24 }), a.with({ minute: 7 }, { offset: "prefer" })].join(" ")]; },
		() => { const z = zoned(), o = { ...(below(2) ? time() : { day: between(1, 31) }) }; if (below(3) == 0) o.offset = pick(["+01:00", "-05:00", "+00:00"]); const how = { offset: pick(["prefer", "use", "ignore", "reject"]), disambiguation: pick(["compatible", "earlier", "later"]) };
			return [`${z}.with(${JSON.stringify(o)}, ${JSON.stringify(how)})`, () => z.with(o, how)]; },
		() => { const d = plainDate(), o = {}; if (below(2)) o.month = between(1, 14); if (below(2)) o.day = between(1, 33); if (below(3) == 0) o.year = year(); const how = overflow(); return [`${d}.with(${JSON.stringify(o)}, ${JSON.stringify(how)})`, () => d.with(o, how)]; },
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
