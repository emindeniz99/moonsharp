// Numbers, percents, prices, units and compact numbers in every language of ../Languages and some of their regions, against Node.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-IN", "en-ZA", "en-CH", "de-CH", "de-AT", "fr-CA", "fr-CH", "es-MX", "es-AR", "es-US", "pt-PT", "ar-EG", "ar-MA", "zh-TW", "zh-HK", "ru-UA", "hi-IN-u-nu-deva", "ar-u-nu-arab"];
	const numbers = [0, -0, 1, -1, 2, 3, 5, 11, 21, 100, 0.5, 1.5, -2.25, 1234.5, 9999.995, -12345.678, 999999, 1234567.891, 1e9, -1.5e12, 1e15, 1.234e17, 0.000123, NaN, Infinity, -Infinity];
	const options = [
		{}, { style: "percent" }, { minimumFractionDigits: 2 }, { maximumSignificantDigits: 3 }, { useGrouping: false }, { useGrouping: "min2" }, { useGrouping: "always" }, { signDisplay: "always" }, { signDisplay: "exceptZero" },
		{ signDisplay: "negative" }, { signDisplay: "never" }, { minimumIntegerDigits: 5 }, { notation: "scientific" }, { notation: "engineering" }, { notation: "compact" }, { notation: "compact", compactDisplay: "long" },
		{ notation: "compact", maximumFractionDigits: 2 }, { notation: "compact", style: "percent" },
		{ style: "currency", currency: "USD" }, { style: "currency", currency: "EUR", currencyDisplay: "narrowSymbol" }, { style: "currency", currency: "JPY" }, { style: "currency", currency: "TRY", currencyDisplay: "code" },
		{ style: "currency", currency: "GBP", currencyDisplay: "name" }, { style: "currency", currency: "KWD" }, { style: "currency", currency: "USD", currencySign: "accounting" }, { style: "currency", currency: "USD", currencySign: "accounting", signDisplay: "always" },
		{ style: "currency", currency: "INR", notation: "compact" }, { style: "currency", currency: "USD", notation: "compact", compactDisplay: "long" }, { style: "currency", currency: "RUB", notation: "compact", currencyDisplay: "name" },
		{ style: "currency", currency: "USD", currencyDisplay: "code", notation: "compact" }, { style: "currency", currency: "CNY", minimumFractionDigits: 0 }, { style: "currency", currency: "XYZ" }, { style: "currency", currency: "XYZ", currencyDisplay: "name" },
		{ style: "unit", unit: "kilometer" }, { style: "unit", unit: "day", unitDisplay: "long" }, { style: "unit", unit: "celsius", unitDisplay: "narrow" }, { style: "unit", unit: "kilometer-per-hour" }, { style: "unit", unit: "megabyte-per-second", unitDisplay: "long" },
		{ style: "unit", unit: "liter-per-meter", unitDisplay: "narrow" }, { style: "unit", unit: "percent" }, { style: "unit", unit: "second", notation: "compact", compactDisplay: "long", unitDisplay: "long" },
	];
	const out = [];

	for (const l of languages)
		for (const o of options) {
			const f = new Intl.NumberFormat(l, o), parts = [];

			for (const n of numbers) {
				out.push(l + " " + JSON.stringify(o) + " " + n + ": " + f.format(n));
				parts.push(f.formatToParts(n).map(p => (p.type === "unit" && (p.value === "%" || p.value === "٪") ? "percentSign" : p.type) + "=" + p.value).join("|")); // V8 calls the sign of a compact percent a unit
			}

			out.push(...parts);
			out.push(JSON.stringify(f.resolvedOptions()));
		}

	return out.join("\n");
})()
