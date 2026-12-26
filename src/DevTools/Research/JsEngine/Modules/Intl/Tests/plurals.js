// Plural forms, cardinal, ordinal, of compact numbers and of ranges.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "pt-PT", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB"], numbers = [0, 0.1, 0.5, 1.5, 1.0, 1.25, 1000, 10000, 100000, 1000000, 1000001, 1500000, 2000000, 1e9, 1e15, NaN, Infinity, -1, -2.5];
	const out = [];

	for (let k = 0; k <= 131; k++)
		numbers.push(k);

	for (const l of languages) {
		for (const o of [{}, { type: "ordinal" }, { minimumFractionDigits: 1 }, { maximumFractionDigits: 0 }, { minimumSignificantDigits: 3 }]) { // Node 24 does not know "notation" here
			const f = new Intl.PluralRules(l, o);
			out.push(l + " " + JSON.stringify(o) + ": " + numbers.map(n => f.select(n)).join(" "));
			const r = f.resolvedOptions();
			out.push(l + " " + r.type + " " + r.pluralCategories.slice().sort());
		}

		for (const a of [0, 1, 2, 3, 5, 11, 1.5])
			out.push(l + " from " + a + ": " + [0, 1, 2, 3, 5, 11, 100, 101, 102, 1000000].map(b => new Intl.PluralRules(l).selectRange(a, b) + "," + new Intl.PluralRules(l, { type: "ordinal" }).selectRange(a, b)).join(" "));
	}

	return out.join("\n");
})()
