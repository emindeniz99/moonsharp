// Names of languages, regions, scripts, currencies, calendars and parts of a date.
(function () {
	const languages = ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en-GB", "es-MX", "pt-PT", "zh-TW", "de-AT"], out = [];
	const codes = {
		language: "en tr de fr es pt ru ar hi ja ko zh en-US en-GB en-AU de-AT de-CH fr-CA es-419 es-MX es-ES pt-BR pt-PT zh-Hans zh-Hant zh-TW zh-Hant-TW zh-Hant-HK zh-Hans-SG sr-Latn sr-Cyrl-BA az-Cyrl-AZ tr-TR ar-EG ar-001 nl-BE ro-MD fa-AF sw-CD xx tlh ku uz-Arab en-Latn-US ca-ES-valencia de-1996 en-fonipa".split(" "),
		region: "US GB TR DE FR ES BR RU EG IN JP KR CN TW HK MO 419 001 150 XK CI PS MM ZZ XX".split(" "), script: "Latn Cyrl Arab Hans Hant Deva Jpan Kore Grek Hebr Zzzz Xxxx".split(" "),
		currency: "USD EUR TRY GBP JPY RUB CNY KRW XYZ DEM BTC".split(" "), calendar: "gregory buddhist japanese roc islamic islamic-civil hebrew chinese persian iso8601 indian coptic xyz".split(" "),
		dateTimeField: "era year quarter month weekOfYear weekday day dayPeriod hour minute second timeZoneName".split(" ")
	};

	for (const l of languages)
		for (const type in codes)
			for (const style of ["long", "short", "narrow"])
				for (const o of type === "language" ? [{}, { languageDisplay: "standard" }] : [{}, { fallback: "none" }]) {
					const f = new Intl.DisplayNames(l, { type, style, ...o });
					out.push(JSON.stringify(f.resolvedOptions()));

					for (const code of codes[type])
						out.push(l + " " + type + " " + style + " " + JSON.stringify(o) + " " + code + ": " + f.of(code));
				}

	return out.join("\n");
})()
