// What the classes look like from outside: flags, lengths, the order in which options are read, what calls without new give, and which error a wrong use is.
(function () {
	const out = [], attempt = f => { try { return String(f()); } catch (e) { return e.name; } };
	const flags = d => (d.writable ? "w" : "") + (d.enumerable ? "e" : "") + (d.configurable ? "c" : "") + (d.get ? "g" : "") + (d.set ? "s" : "");
	const show = (name, o, key) => {
		const d = Object.getOwnPropertyDescriptor(o, key), f = d.get || d.value;
		out.push(name + "." + String(key) + ": " + flags(d) + " " + (typeof f === "function" ? f.name + " " + f.length + " " + ("prototype" in f) + " " + attempt(() => (Reflect.construct(Object, [], f), "constructs")) : typeof f === "string" ? f : typeof f));
	};
	const classes = ["NumberFormat", "PluralRules", "ListFormat", "RelativeTimeFormat", "DateTimeFormat", "DisplayNames", "DurationFormat"], needs = { DisplayNames: { type: "region" } };
	const reads = (f, given = {}) => {
		const seen = [];
		const r = attempt(() => (f(new Proxy(given, { get(o, k) { seen.push(String(k)); return o[k]; } })), "good"));
		return r + " " + seen.join();
	};

	for (const name of classes) {
		const C = Intl[name], P = C.prototype;
		show("Intl", Intl, name);

		for (const key of Reflect.ownKeys(C).map(String).sort())
			if (key !== "length" && key !== "name")
				show(name, C, key);

		for (const key of Reflect.ownKeys(P).sort((a, b) => String(a) < String(b) ? -1 : 1))
			show(name + ".prototype", P, key);

		out.push(name + " proto: " + (Object.getPrototypeOf(C) === Function.prototype) + " " + (Object.getPrototypeOf(P) === Object.prototype) + " " + Object.prototype.toString.call(P));
		out.push(name + " options: " + reads(o => new C("en", o), needs[name]).replace("notation,compactDisplay,minimumI", "minimumI")); // Node 24 does not know these two of PluralRules
		out.push(name + " wrong: " + [() => C("en", needs[name]), () => new C("en", null), () => new C("en", 5), () => new C("e", needs[name]), () => new C(null, needs[name]), () => new C(["en", 5], needs[name]), () => C.supportedLocalesOf("en", null), () => C.supportedLocalesOf("en", { localeMatcher: "x" })]
			.map(f => attempt(() => (f(), "good"))).join());

		// A class of a script, and another prototype.
		class Mine extends C { }
		const mine = new Mine("de", needs[name]), other = Reflect.construct(C, ["de", needs[name]], Object);
		out.push(name + " extends: " + [mine instanceof Mine, mine instanceof C, mine.resolvedOptions().locale, Object.getPrototypeOf(other) === Object.prototype, P.resolvedOptions.call(other).locale].join());

		for (const key of Reflect.ownKeys(P).sort((a, b) => String(a) < String(b) ? -1 : 1))
			if (typeof key === "string" && key !== "constructor") {
				const d = Object.getOwnPropertyDescriptor(P, key), f = d.get || d.value;
				out.push(name + "." + key + " of others: " + [undefined, null, 1, {}, P, new Intl.NumberFormat()].map(o => attempt(() => (f.call(o), "good"))).join());
			}
	}

	const D = Intl.DateTimeFormat, d = new D("en", { timeZone: "UTC" });
	out.push("bound: " + [d.format === d.format, d.format.name === "", d.format.length, "prototype" in d.format, attempt(() => new d.format()), flags(Object.getOwnPropertyDescriptor(d.format, "name") || {})].join());
	out.push("without new: " + [D("en") instanceof D, D.call({}, "en") instanceof D, D.call(5, "en") instanceof D].join());

	// The old way: an object that inherits from the prototype gets a formatter behind a symbol.
	for (const C of [D, Intl.NumberFormat]) {
		const old = Object.create(C.prototype), same = C.call(old, "de") === old, symbols = Object.getOwnPropertySymbols(old);
		out.push("old: " + [same, symbols.length, symbols.map(s => s.description + " " + flags(Object.getOwnPropertyDescriptor(old, s))), attempt(() => old.resolvedOptions().locale), attempt(() => C.call(old, "de"))].join());
	}

	for (const bad of [NaN, Infinity, 8.64e15 + 1, "x", {}, 5n, Symbol(), null, "5", true, -0.9])
		out.push("time " + String(bad) + ": " + [() => d.format(bad), () => d.formatToParts(bad).length, () => d.formatRange(bad, 0), () => d.formatRange(0, bad), () => d.formatRangeToParts(0, bad).length].map(attempt).join(" | "));

	out.push("range: " + [() => d.formatRange(), () => d.formatRange(0), () => d.formatRange(undefined, 0), () => d.formatRange(864e5, 0)].map(attempt).join(" | "));
	const seen = [], time = n => ({ valueOf() { seen.push(n); return n === 1 ? NaN : 0; } });
	out.push("range order: " + attempt(() => d.formatRange(time(1), time(2))) + seen.join());

	for (const o of [{ dateStyle: "full", year: "numeric" }, { timeStyle: "x" }, { hour: "long" }, { month: "x" }, { fractionalSecondDigits: 0 }, { fractionalSecondDigits: 4 }, { fractionalSecondDigits: 1.9 }, { fractionalSecondDigits: "2" }, { calendar: "x" }, { calendar: "abc" }, { calendar: "GREGORY" },
		{ calendar: "iso8601" }, { calendar: "" }, { numberingSystem: "arab" }, { numberingSystem: "abcd" }, { numberingSystem: "a" }, { hourCycle: "h13" }, { hour12: "" }, { hour12: "x", hour: "numeric" }, { timeZone: "" }, { timeZone: "x" }, { timeZone: "utc" }, { timeZone: "+24:00" }, { timeZone: "+5:30" }, { timeZone: "+0530" },
		{ timeZone: "+05" }, { timeZone: "-00:00" }, { timeZone: "+05:30:00" }, { timeZone: null }, { formatMatcher: "x" }, { localeMatcher: "x" }, { timeZoneName: "x" }, { dayPeriod: "x" }, { weekday: null }, { dateStyle: null }])
		out.push(JSON.stringify(o) + ": " + attempt(() => new D("en", { timeZone: "UTC", ...o }).format(1e12)) + " " + attempt(() => { const r = new D("en", { timeZone: "UTC", ...o }).resolvedOptions(); return [r.calendar, r.numberingSystem, r.timeZone, r.hourCycle].join(); }));

	for (const l of ["en-u-ca-buddhist-x-a", "de-u-ca", "de-u-ca-iso8601-nu-arab", "de-u-nu-abcd", "de-u-hc-h13", "de-AT-u-hc-h11-ca-gregorian", "xx", ["xx", "tr-u-nu-arab"], [], "zh-Hant", "en-ZZ-u-hc-h23", "ja-JP", "JA"])
		out.push(JSON.stringify(l) + ": " + attempt(() => { const r = new D(l, { hour: "numeric", timeZone: "UTC" }).resolvedOptions(); return [Array.isArray(l) && !l.length || l === "xx" ? "" : r.locale, r.numberingSystem, r.calendar, r.hourCycle].join(); }));

	const date = Date.prototype;

	for (const key of ["toLocaleString", "toLocaleDateString", "toLocaleTimeString"]) {
		show("Date.prototype", date, key);
		out.push(key + ": " + [() => date[key].call({}), () => date[key].call(5), () => new Date(NaN)[key]("x"), () => new Date(NaN)[key](), () => new Date(0)[key]("en", null), () => new Date(0)[key]("en", { dateStyle: "short" }), () => new Date(0)[key]("en", { timeStyle: "short" }), () => new Date(0)[key]("en", { era: "short" })].map(attempt).join(" | "));
	}

	return out.join("\n");
})()
