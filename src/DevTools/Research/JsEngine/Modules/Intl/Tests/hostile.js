// Every function of Intl with odd arguments: each may throw an error of JavaScript and none may end the host. It has to say "done true"; what the calls give is in the other files.
(function () {
	const bad = [undefined, null, 0, -1, NaN, 1e308, "", "x", "en", "tr-TR", [], {}, () => 1, Symbol("s"), 5n, { length: 1e3 }, { length: -1 }, { get length() { throw new RangeError("g"); } },
		new Proxy({}, { get() { throw new TypeError("p"); } }), new Proxy([], {}), { valueOf() { throw 1; } }, { toString() { return "en"; } }, Object.freeze({}), "en-u-nu-arab-ca-roc-hc-h11",
		new Date(NaN), new Date(8.64e15), new Date(-8.64e15), { style: "currency", currency: "USD" }, { style: "unit", unit: "meter-per-meter" }, { type: "region" }, { type: "language" },
		{ minimumFractionDigits: 100 }, { minimumIntegerDigits: 21, minimumSignificantDigits: 21 }, { notation: "compact", maximumSignificantDigits: 1 }, { hours: 1 }, { hours: 9007199254740992 },
		{ timeZone: "+23:59", dateStyle: "full", timeStyle: "full" }, { dayPeriod: "long", hour: "numeric", era: "long" }, "P1Y", "PT", "1e999999999", "-1e-999999999", "9".repeat(5000),
		"I\u0307".repeat(3000), "a-".repeat(3000)];
	const names = Object.getOwnPropertyNames(Intl).filter(n => typeof Intl[n] === "function"), classes = names.filter(n => Intl[n].prototype), texts = ["toLocaleString", "toLocaleUpperCase",
		"toLocaleLowerCase", "toLocaleDateString", "toLocaleTimeString"];
	let seed = 0, good = 0;
	const below = n => { seed = (Math.imul(seed, 1103515245) + 12345) >>> 0; return (seed >>> 8) % n; }, odd = () => bad[below(bad.length)];
	const attempt = f => { try { f(); good++; } catch (e) { if (!(e instanceof Error) && e !== 1) throw e; } };

	for (let start = 1; start <= 4; start++) {
		const objects = [Intl];
		seed = start;

		for (let k = 0; k < 5000; k++) {
			const C = Intl[classes[below(classes.length)]];
			attempt(() => { const o = below(4) ? new C(odd(), odd()) : C.call(odd(), odd(), odd()); if (o && typeof o === "object") objects.push(o); });
			attempt(() => {
				const o = objects[below(objects.length)], from = below(5) && o !== Intl ? Object.getPrototypeOf(o) : C.prototype, own = Object.getOwnPropertyNames(from);
				const d = Object.getOwnPropertyDescriptor(from, own[below(own.length)]), v = (d.get || d.value).call(below(6) ? o : odd(), odd(), odd());
				if (typeof v === "function") v(odd());
			});
			attempt(() => [Intl.getCanonicalLocales, Intl.supportedValuesOf, Intl.NumberFormat.supportedLocalesOf][below(3)](odd(), odd()));
			attempt(() => odd()[texts[below(texts.length)]](odd(), odd()));
			if (objects.length > 400) objects.length = 1;
		}
	}

	return "done " + (good > 10000);
})()
