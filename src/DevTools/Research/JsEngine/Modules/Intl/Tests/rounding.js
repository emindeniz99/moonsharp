// Every way to round, exact digits of long texts and big integers, and ranges.
(function () {
	const out = [], numbers = [0, 1, 1.5, 2.5, -2.5, 1.25, 1.005, 0.045, 12.345, 99.95, -99.95, 1024, 12345.6789, 0.00012345, 1e21, 123456789.987654321, 2.675, 0.1 + 0.2, 7, 37.5, 62.5, 87.5, 112.5];
	const modes = ["ceil", "floor", "expand", "trunc", "halfCeil", "halfFloor", "halfExpand", "halfTrunc", "halfEven"];

	for (const roundingMode of modes) {
		const all = [{ maximumFractionDigits: 0 }, { maximumFractionDigits: 1 }, { maximumFractionDigits: 2, minimumFractionDigits: 2 }, { maximumSignificantDigits: 2 }, { maximumSignificantDigits: 1 }, { notation: "compact" }];

		for (const roundingIncrement of [1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000])
			for (const d of [0, 1, 2])
				all.push({ roundingIncrement, minimumFractionDigits: d, maximumFractionDigits: d });

		for (const o of all) {
			const f = new Intl.NumberFormat("en", { ...o, roundingMode });
			out.push(roundingMode + " " + JSON.stringify(o) + ": " + numbers.map(n => f.format(n)).join(" "));
		}
	}

	for (const roundingPriority of ["morePrecision", "lessPrecision"])
		for (const [a, b, c, d] of [[0, 2, 1, 3], [2, 2, 2, 2], [1, 3, 3, 5], [0, 0, 1, 2], [3, 3, 1, 1], [0, 5, 2, 4]]) {
			const o = { roundingPriority, minimumFractionDigits: a, maximumFractionDigits: b, minimumSignificantDigits: c, maximumSignificantDigits: d };
			out.push(JSON.stringify(o) + ": " + numbers.map(n => new Intl.NumberFormat("en", o).format(n)).join(" "));
		}

	const f = new Intl.NumberFormat("en", { maximumFractionDigits: 20 }), z = new Intl.NumberFormat("en", { minimumFractionDigits: 2, trailingZeroDisplay: "stripIfInteger" });

	for (const v of ["123456789012345678901234567890.12345678901234567890", " 12 ", "", "1e3", "-1.5E-3", ".5", "5.", "abc", "1_000", "0x10", "-0", "-Infinity", "1e400", "-1e400", "1e-400", 123456789012345678901234567890n, -5n, 0n, null, true, undefined, [7], "1.7976931348623157e308"])
		out.push(String(v) + " " + f.format(v).slice(0, 80) + " " + z.format(v).slice(0, 60));

	for (const l of ["en", "tr", "de", "es", "ar", "ja", "ru", "fr", "pt-PT"])
		for (const o of [{}, { style: "percent" }, { style: "currency", currency: "USD" }, { style: "currency", currency: "EUR", currencyDisplay: "name" }, { style: "currency", currency: "EUR", currencyDisplay: "code" }, { notation: "compact" },
			{ notation: "compact", compactDisplay: "long" }, { style: "unit", unit: "meter", unitDisplay: "long" }, { notation: "scientific" }, { signDisplay: "always" }, { style: "currency", currency: "USD", currencySign: "accounting" }]) {
			const f = new Intl.NumberFormat(l, o);

			for (const [a, b] of [[1, 2], [1, 1], [0, 1], [1000, 2000], [-3, 5], [-5, -3], [-3, -3], [1.0001, 1.0002], [1000, 5e6], [21, 22], [3, Infinity], ["1", 5n], [5, 3]])
				out.push(l + " " + JSON.stringify(o) + " " + a + ".." + b + ": " + f.formatRange(a, b) + " " + f.formatRangeToParts(a, b).map(p => p.type + "=" + p.value).join("|").replaceAll("|literal=", "")); // V8 joins the spaces of two parts
		}

	return out.join("\n");
})()
