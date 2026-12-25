// Calls the functions of Temporal with what nobody should give them. An exception of .NET would end the program. random.sh sets SEED and COUNT and compares what each call
// gave, or which error, but for the time. toLocaleString is
// not called: it needs Intl, and Node reads a list of languages without an end to the end of its memory.
(function () {
	let state;
	const kinds = {};
	const next = () => { // mulberry32
		state = state + 0x6D2B79F5 | 0;
		let t = Math.imul(state ^ state >>> 15, 1 | state);
		t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
		return (t ^ t >>> 14) >>> 0;
	};
	const pick = list => list[next() % list.length];
	const T = Temporal;
	const objects = {
		PlainDate: ["2024-02-29", "-271821-04-19", "+275760-09-13"], PlainTime: ["23:59:59.999999999", "00:00"], PlainDateTime: ["2024-02-29T12:00", "-271821-04-19T00:00:00.000000001", "+275760-09-13T23:59"],
		PlainYearMonth: ["2024-02", "-271821-04", "+275760-09"], PlainMonthDay: ["02-29", "12-31"], Duration: ["P1Y2M3W4DT5H6M7.008S", "-P1D", "PT9007199254740991S", "P4294967295Y", "PT0S"],
		Instant: ["1970-01-01T00:00Z", "-271821-04-20T00:00Z", "+275760-09-13T00:00Z"], ZonedDateTime: ["2024-03-31T02:30[Europe/Paris]", "2010-03-04T23:10+08:00[Antarctica/Casey]", "+275760-09-13T00:00Z[UTC]", "-271821-04-20T00:00Z[-05:30]"],
	};
	const object = kind => T[kind].from(pick(objects[kind]));
	const units = ["year", "months", "week", "day", "hours", "minute", "second", "millisecond", "microseconds", "nanosecond", "auto", "era"];
	const number = () => pick([0, -0, 1, -1, 12, 13, 31, 1.5, NaN, Infinity, -Infinity, 2 ** 31, 2 ** 53, 1e24, 1e300, -271821, 275760, 99]);
	const parts = names => {
		const o = {};
		for (const k of names) if (next() % 3) o[k] = pick([number, number, () => "3", () => undefined, () => ({ valueOf() { throw 1; } })])();
		if (typeof o.year == "number" && o.year > 1e9 && o.year < Infinity) o.year = 1e9; // V8 takes 2147483647 for larger ones, and whether that is a leap year decides in a PlainMonthDay
		return o;
	};
	const odd = [
		number, () => undefined, () => null, () => true, () => "", () => "a", () => "\ud800", () => Symbol(), () => 10n ** pick([1n, 20n, 21n, 400n]), () => pick(units), () => pick(objects[pick(Object.keys(objects))]), () => pick(["UTC", "+01:30", "Europe/Paris", "2024-02-29[u-ca=iso8601]", "iso8601", "next"]),
		() => [], () => ({}), () => T, () => object(pick(Object.keys(objects))), () => object(pick(Object.keys(objects))), () => new Proxy({}, {}), () => new Proxy(object("PlainDate"), {}), () => new Proxy({}, { get(o, k) { if (next() % 9 == 0) throw k; return number(); } }),
		() => parts(["year", "month", "day", "hour", "minute", "second", "nanosecond"]), () => ({ ...parts(["year", "month", "day", "hour"]), monthCode: pick(["M02", "M13", "M05L", 5]), timeZone: pick(["UTC", "Europe/Paris", 1]), offset: pick(["+01:00", "Z", undefined]) }),
		() => parts(["years", "months", "weeks", "days", "hours", "nanoseconds"]),
		...[1, 2, 3, 4].map(() => () => ({ largestUnit: pick(units), smallestUnit: pick(units), roundingIncrement: pick([1, 2, 5, 1e9, number()]), roundingMode: pick(["ceil", "halfEven", "expand", "x"]), unit: pick(units), relativeTo: pick([undefined, object("ZonedDateTime"), object("PlainDate"), "2024-01-01", {}]),
			overflow: pick(["reject", "constrain"]), fractionalSecondDigits: pick(["auto", 9, 3, number()]) })),
		() => ({ get largestUnit() { return { toString() { throw 2; } }; }, get overflow() { return this; } }), () => function () { }, () => class extends T.PlainDate { }, () => Object.create(T.Duration.prototype), () => Object.freeze(object("Duration")),
	];

	function find(o, path) {
		for (const k of Reflect.ownKeys(o)) {
			const d = Object.getOwnPropertyDescriptor(o, k);

			for (const f of [d.value, d.get])
				if (typeof f == "function" && k != "constructor" && k != "toLocaleString") {
					(kinds[path[0] ?? ""] ??= []).push([f, path.length == 2, [...path, String(k)].join(".")]);

					if (path.length == 0) find(f, [k]), find(f.prototype, [k, "prototype"]);
				} else if (k === "Now" && f) find(f, [k]);
		}
	}

	find(T, []);
	for (const k in kinds) kinds[k].sort((a, b) => a[2] < b[2] ? -1 : 1); // the order of the properties is the engine's

	const names = Object.keys(kinds).sort(), lines = [];

	for (let i = 0; i < COUNT; i++) {
		state = Math.imul(SEED * 1000003 + i, 0x9E3779B1); // each call for itself
		const kind = pick(names), [f, isMethod, name] = pick(kinds[kind]), args = [];
		const self = isMethod && next() % 20 ? object(kind) : pick(odd)();
		while (args.length < 5 && next() % 4) args.push(pick(odd)());

		try {
			const x = next() % 4 || isMethod ? Reflect.apply(f, self, args) : Reflect.construct(f, args, pick([f, f, function () { }, class extends f { }]));
			lines.push(name + " " + (kind == "Now" ? "" : typeof x == "object" && x !== null ? String(x) + JSON.stringify(x) : String(x)));
		} catch (e) {
			lines.push(name + " " + (e instanceof Error ? e.name : "thrown " + String(e)));
		}
	}

	return lines.join("\n");
})()
