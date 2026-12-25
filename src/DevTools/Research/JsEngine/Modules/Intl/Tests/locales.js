// Tags of languages, and what is known about them.
(function () {
	const out = [], tags = "en EN-us tr-TR zh-hant-tw sr-latn-rs iw in no-bok no sh mo tl jw de-DD ru-SU hy-SU no-bokmal-nynorsk en-saaho-xiang-aaland tl-hepburn-heploc-lojban cs-CS en-BU und und-Latn und-US und-Arab-EG aa-saaho sgn-GR ja-latn-hepburn-heploc cmn cmn-Hans zh-cmn-Hans art-lojban en-GB-oed i-klingon x-foo en-x-foo en-a-bbb-x-a-ccc en-u en-u-ca en-u-ca-gregorian en-u-ca-islamicc-nu-latn en-u-kn-true-kb-yes en-u-kn-false en-u-nu-latn-ca-gregory en-u-foo-bar-ca-buddhist en-u-attr-zzz-attr de-u-ks-primary en-u-tz-usnavajo en-u-rg-uk en-u-rg-fi01 en-u-sd-no23 en-t-zh-hans en-t-iw-m0-names en-t-en-us-t0-und en-t-m0-true en-t en-t-m0 en-b-warble-a-babble de-1996-1901 de-1996-1996 de-fonipa-1996 en-1234 en-12345 e en- -en en--us en_US en-usa en-uk 123 a-de root sl-rozaj-biske-1994 hr-BA-u-co-dictionary ar-001 es-419 es-005 fr-FX und-aaland cel-gaulish zh-min-nan qaai und-Qaai eng deu tur".split(" ");
	const attempt = f => { try { return f(); } catch (e) { return e.name; } };

	for (const t of tags)
		out.push(t + ": " + attempt(() => Intl.getCanonicalLocales(t)) + " " + attempt(() => new Intl.Locale(t).maximize()) + " " + attempt(() => new Intl.Locale(t).minimize()));

	const read = l => [l.toString(), l.baseName, l.language, l.script, l.region, l.variants, l.calendar, l.collation, l.hourCycle, l.caseFirst, l.numeric, l.numberingSystem, l.firstDayOfWeek].join(" | ");

	for (const [t, o] of [["en-Latn-US-u-ca-buddhist-kn-hc-h12", {}], ["tr", { region: "CY", calendar: "islamicc", numeric: true, caseFirst: "upper", hourCycle: "h11" }], ["en-u-kn", { numeric: false }], ["en", { firstDayOfWeek: 0 }], ["en", { firstDayOfWeek: "7" }], ["en", { firstDayOfWeek: "wed" }], ["en-US", { language: "iw", script: "hebr" }],
		["en", { region: "usa" }], ["en", { language: "e" }], ["en", { script: "lat" }], ["en", { calendar: "x" }], ["en", { hourCycle: "h13" }], ["en", { collation: "phonebk", numberingSystem: "ARAB" }], [new Intl.Locale("de-AT"), { region: "CH" }], [["en"], {}], [5, {}], [undefined, {}]])
		out.push(String(t) + " " + JSON.stringify(o) + ": " + attempt(() => read(new Intl.Locale(t, o))));

	for (const t of ["en", "en-GB", "tr", "ar", "ar-EG", "he", "de-CH", "ja", "pt-BR", "en-IN", "hi", "ur-PK", "en-AE", "fr-CA", "en-US-u-fw-mon-hc-h23-nu-arab"]) {
		const l = new Intl.Locale(t);
		out.push(t + ": " + JSON.stringify([l.getTextInfo(), l.getWeekInfo(), l.getHourCycles(), l.getNumberingSystems(), l.getCalendars()[0]]));
	}

	for (const list of [undefined, [], "tr", ["tr", "xx", "de-u-nu-latn"], ["tr", "tr"], { length: 2, 0: "en", 1: "fr" }, [undefined], [5], null, 5, new Intl.Locale("ko")])
		out.push(JSON.stringify(list) + ": " + attempt(() => Intl.getCanonicalLocales(list)) + " " + attempt(() => Intl.NumberFormat.supportedLocalesOf(list)));

	for (const key of ["numberingSystem", "unit", "nothing"])
		out.push(key + ": " + attempt(() => Intl.supportedValuesOf(key).join(" ")));

	// An option takes its place between the keys of the tag.
	out.push(new Intl.Locale("en-u-hc-h12-nu-latn", { calendar: "buddhist", numeric: true }) + " " + new Intl.Locale("en-u-ca-gregory", { numberingSystem: "arab", caseFirst: "upper" }));
	return out.join("\n");
})()
