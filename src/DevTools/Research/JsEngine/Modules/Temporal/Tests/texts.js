// Reads texts that are nearly right, or right in a rare form, with all from functions: what each gives or which error. random.sh sets SEED and COUNT. Whether a text is good at all say the
// patterns below, which are the grammar of the standard (13.31): Node ignores what follows a ], takes P1Y2Y, and refuses the time 02-00, where only 02-01 could be a day.
// Keys with - or _, and keys and values of one letter, are left out,
// because it knows none.
(function () {
	let state = SEED * 7919 + 1 | 0;
	const lines = [];
	const next = () => { // mulberry32
		state = state + 0x6D2B79F5 | 0;
		let t = Math.imul(state ^ state >>> 15, 1 | state);
		t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
		return (t ^ t >>> 14) >>> 0;
	};
	const pick = list => list[next() % list.length];
	const digits = n => String(next() % 10 ** n).padStart(n, "0");
	const two = most => String(next() % (most + 1)).padStart(2, "0");
	const maybe = (chance, f) => next() % 100 < chance ? f() : "";
	const month = () => pick([two(12), "02", "12"]), day = () => pick([two(31), "29", "01"]);
	const year = () => pick([() => "20" + two(99), () => digits(4), () => pick(["+", "-"]) + "00" + digits(4), () => pick(["-271821", "+275760", "-000000", "+000000", "\u2212001000"]), () => "+" + digits(6)])();
	const date = () => { const s = pick(["-", ""]); return pick([() => year() + s + month() + s + day(), () => year() + s + month() + s + day(), () => year() + s + month(), () => pick(["", "--"]) + month() + s + day()])(); };
	const fraction = () => pick([".", ","]) + digits(1 + next() % 9) + maybe(3, () => "0");
	const time = () => { const s = pick([":", ":", ""]); return pick([() => two(23), () => two(23) + s + two(59), () => two(23) + s + two(59) + s + pick([two(59), "60"]) + maybe(50, fraction)])(); };
	const offset = () => pick([() => "Z", () => "z", () => pick(["+", "-", "\u2212"]) + time(), () => pick(["+", "-"]) + "0" + digits(1) + ":" + two(59)])();
	const zone = () => "[" + maybe(10, () => "!") + pick(["UTC=", "UTC", "Europe/Paris", "+01:00", "-0800", "+01:00:00", "etc/gmt", "Europe/Nowhere", "a", "..", "Asia/Tokyo"]) + "]";
	const calendar = () => "[" + maybe(30, () => "!") + pick(["u-ca=iso8601", "u-ca=ISO8601", "u-ca=", "U-CA=iso8601", "foo=bar", "xy=12-", "u-ca=nothing", "foo"]) + "]";
	const amount = () => pick([String(next() % 100), "0", digits(3), String(next()), "9007199254740992", "99999999999999999999"]);
	const duration = () => maybe(30, () => pick(["-", "+", "\u2212"])) + pick(["P", "P", "P", "p", ""]) + ["Y", "M", "W", "D"].map(u => maybe(35, () => amount() + pick([u, u, u, u.toLowerCase()]))).join("")
		+ maybe(70, () => pick(["T", "T", "t"]) + ["H", "M", "S"].map(u => maybe(50, () => amount() + maybe(25, fraction) + u)).join(""));
	const moment = () => maybe(90, date) + maybe(75, () => pick(["T", "t", " ", "T", ""]) + time() + maybe(60, offset)) + maybe(50, zone) + maybe(30, calendar) + maybe(8, calendar);
	const kinds = ["PlainDate", "PlainTime", "PlainDateTime", "PlainYearMonth", "PlainMonthDay", "Instant", "ZonedDateTime", "Duration"];

	function change(s) { // one or two mistakes
		for (let k = next() % 3; k > 0 && s.length > 0; k--) {
			const at = next() % s.length;
			s = pick([() => s.slice(0, at) + s.slice(at + 1), () => s.slice(0, at) + pick([..."0129TZ+-:.,[]!=/ PYMWDHS\u2212\u0660\0é"]) + s.slice(at), () => s.slice(0, at) + pick([..."0129TZ+-:.,[]"]) + s.slice(at + 1), () => s.slice(0, at), () => s + s.slice(at)])();
		}

		return s;
	}

	const Y = "([+-]\\d{6}|\\d{4})", M = "(0[1-9]|1[0-2])", D = "(0[1-9]|[12]\\d|3[01])", h = "(?:[01]\\d|2[0-3])", m = "[0-5]\\d", f = "(?:[.,]\\d{1,9})?";
	const clock = s => `${h}(?::${m}(?::${s}${f})?|${m}(?:${s}${f})?)?`, T = clock("(?:[0-5]\\d|60)"), O = "[+-]" + clock(m);
	const part = "[A-Za-z._][A-Za-z._\\d+-]*", Z = `\\[!?(?:${part}(?:/${part})*|[+-]${h}(?::?${m})?)\\]`, A = "(?:\\[!?[a-z_][a-z_\\d-]*=[A-Za-z\\d]+(?:-[A-Za-z\\d]+)*\\])*";
	const ymd = `(?:${Y}-${M}-${D}|${Y}${M}${D})`, plain = `${ymd}(?:[Tt ]${T}(?:${O})?)?(?:${Z})?${A}`, withTime = `${ymd}[Tt ]${T}(?:${O})?(?:${Z})?${A}`;
	const all = {
		PlainDate: plain, PlainDateTime: plain, PlainTime: `(?:[Tt]?${T}(?:${O})?(?:${Z})?${A}|${withTime})`, PlainYearMonth: `(?:${Y}-?${M}(?:${Z})?${A}|${plain})`, PlainMonthDay: `(?:(?:--)?${M}-?${D}(?:${Z})?${A}|${plain})`,
		Instant: `${ymd}[Tt ]${T}(?:[Zz]|${O})(?:${Z})?${A}`, ZonedDateTime: `${ymd}(?:[Tt ]${T}(?:[Zz]|${O})?)?${Z}${A}`,
		Duration: `[+-]?[Pp](?=\\d|[Tt]\\d)(?:\\d+[Yy])?(?:\\d+[Mm])?(?:\\d+[Ww])?(?:\\d+[Dd])?(?:[Tt](?=\\d)(?:\\d+[.,]\\d{1,9}[Hh]|(?:\\d+[Hh])?(?:\\d+[.,]\\d{1,9}[Mm]|(?:\\d+[Mm])?(?:\\d+${f}[Ss])?)))?`,
	};
	const whole = p => new RegExp("^" + p + "$");
	const patterns = Object.fromEntries(kinds.map(k => [k, whole(all[k])])), startsWithDay = new RegExp("^" + ymd), short = new RegExp(`^${T}(?:${O})?(?:${Z})?${A}$`), beginning = new RegExp(`^${T}(?:${O})?`);
	const monthDay = whole(`(?:--)?${M}-?${D}`), yearMonth = whole(`${Y}-?${M}`), length = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

	function isGood(kind, s) {
		if (!patterns[kind].test(s)) return false;
		if (kind == "Duration") return true;
		if (kind == "PlainTime" && short.test(s)) { const start = beginning.exec(s)[0], d = monthDay.exec(start); return !yearMonth.test(start) && !(d && d[2] <= length[d[1] - 1]); }
		if (kind == "PlainTime" && /^[Tt]/.test(s)) return true;
		if (kind == "PlainYearMonth" && whole(`${Y}-?${M}(?:${Z})?${A}`).test(s)) return !s.startsWith("-000000");
		const md = kind == "PlainMonthDay" && whole(`(?:--)?${M}-?${D}(?:${Z})?${A}`).exec(s), d = md ? [0, "2000", md[1], md[2]] : startsWithDay.exec(s).filter(x => x !== undefined), y = Number(d[1]);
		return d[1] != "-000000" && d[3] <= (d[2] == "02" && (y % 4 != 0 || y % 100 == 0 && y % 400 != 0) ? 28 : length[d[2] - 1]);
	}

	const isNode = typeof process == "object";

	for (let i = 0; i < COUNT; i++) {
		const kind = pick(kinds), right = kind == "Duration" ? duration() : moment(), s = next() % 2 ? right : change(right);
		let result;

		if (/[=-][A-Za-z\d][\]-]|\[!?\w=|\[!?_|\[!?\w+-[\w-]*=/.test(s.replace("u-ca=", "uca="))) {
			lines.push("left out");
			continue;
		}

		const good = isGood(kind, s), options = kind == "ZonedDateTime" ? { offset: pick(["use", "ignore", "reject", "prefer"]) } : undefined;

		try { result = isNode && !good ? "RangeError" : String(Temporal[kind].from(isNode && kind == "PlainTime" && short.test(s) ? "T" + s : s, options)); }
		catch (e) { result = e.name; }

		lines.push(kind + " " + JSON.stringify(s) + " = " + result);

		if (next() % 4 == 0) {
			try { result = isNode && !good && s.endsWith("]") ? "RangeError" : new Temporal.ZonedDateTime(0n, s).timeZoneId; } catch (e) { result = e.name; }
			lines.push("zone " + JSON.stringify(s) + " = " + result);
		}
	}

	return lines.join("\n");
})()
