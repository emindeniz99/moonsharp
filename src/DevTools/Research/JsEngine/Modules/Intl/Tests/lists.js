// Lists, and times such as "in 3 days", in every language.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "en-AU", "es-MX", "pt-PT", "fr-CA", "zh-TW", "de-AT", "ar-EG", "hi-u-nu-deva"], out = [];
	const lists = [[], [""], ["A"], ["A", "B"], ["A", "B", "C"], ["A", "B", "C", "D"], ["", ""], ["x", "iglesia"], ["x", "Hiena"], ["x", "hijo"], ["x", "hi"], ["x", "y", "I"], ["x", "otro"], ["x", "8"], ["x", "11"], ["x", "110"], ["x", "11 y"], ["x", "Hora"]];

	for (const l of languages) {
		for (const type of ["conjunction", "disjunction", "unit"])
			for (const style of ["long", "short", "narrow"]) {
				const f = new Intl.ListFormat(l, { type, style });
				out.push(l + " " + type + " " + style + ": " + lists.map(x => f.format(x)).join("; "));
				out.push(f.formatToParts(new Set(["A", "B", "C"])).map(p => p.type + "=" + p.value).join("|"));
			}

		for (const style of ["long", "short", "narrow"])
			for (const numeric of ["always", "auto"]) {
				const f = new Intl.RelativeTimeFormat(l, { style, numeric });
				out.push(JSON.stringify(f.resolvedOptions()));

				for (const unit of ["second", "minute", "hour", "day", "week", "month", "quarter", "years"]) {
					out.push(l + " " + style + " " + numeric + " " + unit + ": " + [0, -0, 1, -1, 2, -2, 3, -3, 1.5, -1.5, 5, 11, -21, 100, -1234.5, 1e6].map(n => f.format(n, unit)).join("; "));
					out.push(f.formatToParts(-1234.5, unit).map(p => p.type + "=" + p.value + "=" + p.unit).join("|"));
				}
			}
	}

	return out.join("\n");
})()
