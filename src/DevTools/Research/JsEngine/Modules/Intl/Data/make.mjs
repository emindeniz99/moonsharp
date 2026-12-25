// make.mjs CLDR [LANGUAGE]...: writes the data files of the module from the packages of CLDR that fetch.sh put into the folder CLDR: ../Languages/tr.txt and tr-names.txt for
// each language, tags.txt, zone-names.txt, sort.txt and segments.txt, and EnglishData.cs and SharedData.cs. The form of a file is described in ../README.md ("The files").
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { sortFile, sortRules } from "./sort.mjs";
import { segmentsFile } from "./segments.mjs";

const here = path.dirname(fileURLToPath(import.meta.url)), cldr = process.argv[2];
const languages = process.argv.length > 3 ? process.argv.slice(3) : ["en", "tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh"];
const json = file => JSON.parse(fs.readFileSync(path.join(cldr, file), "utf8"));
const supplemental = name => json(`cldr-core/supplemental/${name}.json`).supplemental;
const version = json("cldr-core/package.json").version, core = path.join(cldr, "core");
const all = fs.readdirSync(path.join(cldr, "cldr-numbers-full/main"));

// A part of a locale, whose files hold what it inherits too. A few locales lack one.
function part(kind, locale, file) {
	const name = path.join(cldr, `cldr-${kind}-full/main/${locale}/${file}.json`);
	return fs.existsSync(name) ? JSON.parse(fs.readFileSync(name, "utf8")).main[locale] : null;
}

const parents = supplemental("parentLocales").parentLocales.parentLocale;
const parentOf = name => parents[name] ?? (name.includes("-") ? name.slice(0, name.lastIndexOf("-")) : "und");
const categories = ["zero", "one", "two", "few", "many", "other"];
const widths = { l: "long", s: "short", n: "narrow" };

// The simple units that ECMA-402 has, and the pairs with "per" that have a form of their own.
const units = new Set(("acre bit byte celsius centimeter day degree fahrenheit fluid-ounce foot gallon gigabit gigabyte gram hectare hour inch kilobit kilobyte kilogram kilometer liter megabit megabyte meter microsecond " +
	"mile mile-scandinavian milliliter millimeter millisecond minute month nanosecond ounce percent petabyte pound second stone terabit terabyte week yard year " +
	"kilometer-per-hour mile-per-hour meter-per-second mile-per-gallon liter-per-kilometer").split(" "));

const currencyData = supplemental("currencyData").currencyData;
const inUse = new Set();

for (const region of Object.values(currencyData.region))
	for (const entry of region)
		for (const [code, use] of Object.entries(entry))
			if (!use._to && use._tender !== "false")
				inUse.add(code);

const digitSystems = Object.entries(supplemental("numberingSystems").numberingSystems).filter(([, s]) => s._type === "numeric");
const isDigits = system => digitSystems.some(([name]) => name === system);

// "first|one:..|other:.." from an object with prefix + category. Forms that are as "other" are left out, and so is the first text when it is empty.
function forms(o, prefix, first = "") {
	const of = c => o[prefix + c], rest = categories.filter(c => of(c) !== undefined && (c === "other" || of(c) !== of("other"))).map(c => c + ":" + of(c));
	return [first, ...rest].join("|");
}

// ---- one locale: every line that it has, inherited ones too ----

function numbers(locale, out) {
	const n = part("numbers", locale, "numbers").numbers, native = n.otherNumberingSystems.native;
	out.num = [n.defaultNumberingSystem, n.minimumGroupingDigits, native, n.otherNumberingSystems.traditional ?? "", n.otherNumberingSystems.finance ?? ""].join("|");

	for (const system of new Set(["latn", n.defaultNumberingSystem, native])) {
		const s = n["symbols-numberSystem-" + system];

		if (!isDigits(system) || !s)
			continue;

		out["sym." + system] = [s.decimal, s.group, s.percentSign, s.plusSign, s.minusSign, s.approximatelySign, s.exponential, s.superscriptingExponent, s.perMille, s.infinity, s.nan, s.timeSeparator,
			s.currencyDecimal ?? "", s.currencyGroup ?? ""].join("|");
		const decimal = n["decimalFormats-numberSystem-" + system], currency = n["currencyFormats-numberSystem-" + system], misc = n["miscPatterns-numberSystem-" + system];
		out["dec." + system] = decimal.standard;
		out["pct." + system] = n["percentFormats-numberSystem-" + system].standard;
		out["sci." + system] = n["scientificFormats-numberSystem-" + system].standard;
		out["cur." + system] = [currency.standard, currency.accounting, currency["standard-alphaNextToNumber"], currency["accounting-alphaNextToNumber"]].join("|");
		out["curunit." + system] = forms(currency, "unitPattern-count-");
		out["range." + system] = [misc.range, misc.approximately].join("|");
		compact(out, "short." + system, decimal.short.decimalFormat);
		compact(out, "long." + system, decimal.long.decimalFormat);

		if (currency.short)
			compact(out, "curshort." + system, currency.short.standard);
	}
}

// The patterns from 1,000 on, twelve in most languages, for each plural category, and none for one that is as "other". "1" is for the number 1 alone: "mille" in French.
function compact(out, key, patterns) {
	const length = Math.max(...Object.keys(patterns).map(k => k.indexOf("-"))) - 3;
	const of = (c, alt) => Array.from({ length }, (_, k) => patterns[10 ** (k + 3) + "-count-" + c + alt] ?? patterns[10 ** (k + 3) + "-count-other" + alt] ?? "");

	for (const alt of ["", "-alt-alphaNextToNumber"]) {
		const other = of("other", alt).join("|"), name = key + (alt ? ".alpha" : "");

		if (/^\|*$/.test(other))
			continue;

		for (const c of categories)
			if (c === "other" || of(c, alt).join("|") !== other)
				out[name + "." + c] = of(c, alt).join("|");

		if (patterns["1000-count-1" + alt])
			out[name + ".1"] = Array.from({ length }, (_, k) => patterns[10 ** (k + 3) + "-count-1" + alt] ?? "").join("|");
	}
}

// Some currencies have a pattern of their own in a language: the euro of en-150, which en-CH has too. Its signs are those of the locale that brings it in.
function ownPattern(locale, code) {
	const pattern = l => part("numbers", l, "currencies").numbers.currencies[code]?.pattern, own = pattern(locale);

	for (let up = parentOf(locale); up !== "und" && pattern(up) === own; up = parentOf(up))
		locale = up;

	const e = part("numbers", locale, "currencies").numbers.currencies[code], s = part("numbers", locale, "numbers").numbers["symbols-numberSystem-latn"];
	return [own, e.decimal ?? s.currencyDecimal ?? s.decimal, e.group ?? s.currencyGroup ?? s.group].join("|");
}

function currencies(locale, out, names) {
	const c = part("numbers", locale, "currencies").numbers.currencies;

	for (const [code, e] of Object.entries(c)) {
		const symbol = e.symbol ?? code, narrow = e["symbol-alt-narrow"] ?? symbol;

		if (symbol !== code || narrow !== code)
			out["c." + code] = [symbol, narrow === symbol ? "" : narrow, e["symbol-alt-formal"] ?? ""].join("|").replace(/\|+$/, "");

		if (e.pattern && inUse.has(code)) {
			const signs = out["sym.latn"].split("|"), usual = [out["cur.latn"].split("|")[0], signs[12] || signs[0], signs[13] || signs[1]].join("|"), own = ownPattern(locale, code);

			if (own !== usual)
				out["cp." + code] = own;
		}

		if (e.displayName)
			(inUse.has(code) ? out : names)["cn." + code] = forms(e, "displayName-count-", e.displayName);
	}
}

// The names, patterns and ranges of one calendar, whose keys begin with start. fields gives the names of the parts.
function calendar(g, start, fields, out) {
	const d = g.dateTimeFormats, list = (o, keys = Object.keys(o)) => keys.map(k => o[k]?._value ?? o[k]).join("|");
	const months = Array.from({ length: 12 }, (_, k) => String(k + 1)), days = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

	// CLDR has U+202F between a time and "PM" since version 42. Browsers write a plain space there, because pages read such texts.
	const plain = o => { for (const k in o) if (typeof o[k] === "string") o[k] = o[k].replaceAll("\u202f", " "); else plain(o[k]); };
	plain(g);

	// The names of the fields are the letters of the patterns.
	for (const [letters, width] of [["MMM", "abbreviated"], ["MMMM", "wide"], ["MMMMM", "narrow"]]) {
		out[start + letters] = list(g.months.format[width], months);
		same(out, start + letters.replaceAll("M", "L"), list(g.months["stand-alone"][width], months), out[start + letters]);
	}

	for (const [letters, width] of [["EEE", "abbreviated"], ["EEEE", "wide"], ["EEEEE", "narrow"]]) {
		out[start + letters] = list(g.days.format[width], days);
		same(out, start + letters.replaceAll("E", "c"), list(g.days["stand-alone"][width], days), out[start + letters]);
	}

	for (const [count, width] of [["", "abbreviated"], ["4", "wide"], ["5", "narrow"]]) {
		const p = g.dayPeriods.format[width];
		out[start + "a" + count] = p.am + "|" + p.pm;
		out[start + "B" + count] = Object.keys(p).filter(k => !/^(am|pm|midnight)|-alt-/.test(k)).map(k => k + ":" + p[k]).join("|");
	}

	const four = ["full", "long", "medium", "short"];
	out[start + "date"] = list(g.dateFormats, four);
	out[start + "time"] = list(g.timeFormats, four);
	out[start + "both"] = list(d, four);
	same(out, start + "at", list(g["dateTimeFormats-atTime"].standard, four), out[start + "both"]);

	for (const [skeleton, pattern] of Object.entries(d.availableFormats))
		if (!/[wWQ]|-alt-|-count-/.test(skeleton))
			out[start + "s." + skeleton] = pattern._value ?? pattern;

	for (const [field, pattern] of Object.entries(d.appendItems))
		if (!/^(Week|Quarter)$/.test(field))
			out[start + "append." + field] = pattern;

	// "2026 (day: 25)" says what a number is that no pattern has.
	out[start + "names"] = ["Month", "Day", "Hour", "Minute", "Second", "Dayperiod"].map(k => k + ":" + fields[k.toLowerCase()].displayName).join("|");

	for (const [skeleton, patterns] of Object.entries(d.intervalFormats))
		out[start + (skeleton === "intervalFormatFallback" ? "i" : "i." + skeleton)] = typeof patterns === "string" ? patterns
			: Object.entries(patterns).filter(([k]) => !k.includes("-alt-")).map(([k, v]) => k + ":" + v).join("|");
}

const eras = (g, out, start, numbers) => {
	for (const [count, era] of [["", "eraAbbr"], ["4", "eraNames"], ["5", "eraNarrow"]])
		out[start + "G" + count] = numbers.map(n => g.eras[era][n]).join("|");
};

function dates(locale, out) {
	const g = part("dates", locale, "ca-gregorian").dates.calendars.gregorian;
	calendar(g, "g.", part("dates", locale, "dateFields").dates.fields, out);
	eras(g, out, "g.", [0, 1]);
}

// The calendars that differ from the Gregorian one only in how they count years. They have their patterns in common, n., and each has only what it says itself: b. for buddhist, j. for
// japanese from Meiji on, before which it counts as the Gregorian one, and r. for roc. Names of months and the like are here only if they are not those of the Gregorian calendar.
const others = { b: ["buddhist", [0]], j: ["japanese", [232, 233, 234, 235, 236]], r: ["roc", [0, 1]] };
const isPattern = key => /^..(date|time|i|[si]\..*)$/.test(key), isTime = key => /^..(time|[si]\.[^GyMEd]+)$/.test(key);
// What joins a date and a time: ICU takes that of the Gregorian calendar, whatever CLDR has.
const isJoiner = key => /^..(both|at)$/.test(key);

// The other calendars of a region. above: what its parent has. Where Node was seen to have other times than the packages: Mexico's Japanese calendar, and all of Hong Kong.
const inNode = {
	"es-MX": (key, value) => key === "j.time" ? value.replace(/\bh:/g, "hh:") : value,
	"zh-Hant-HK": (key, value, above) => key.endsWith(".time") ? above["n.time"] : value
};

function calendars(locale, usual, above) {
	const seen = o => {
		for (const key of Object.keys(o))
			o[key] = inNode[locale]?.(key, o[key], above) ?? o[key];
	};
	const out = {}, fields = part("dates", locale, "dateFields")?.dates.fields, generic = part("dates", locale, "ca-generic")?.dates.calendars.generic;

	if (!generic)
		throw new Error(locale + " has no generic calendar");

	calendar(generic, "n.", fields, out);
	seen(out);

	for (const [letter, [name, numbers]] of Object.entries(others)) {
		const own = {}, start = letter + ".", g = JSON.parse(fs.readFileSync(path.join(cldr, `cldr-cal-${name}-full/main/${locale}/ca-${name}.json`), "utf8")).main[locale].dates.calendars[name];
		calendar(g, start, fields, own);
		seen(own);

		for (const key in own) {
			const rest = key.slice(2);

			if (!isJoiner(key) && own[key] !== (isPattern(key) ? out["n." + rest] : usual["g." + rest]))
				out[key] = own[key];
		}

		for (const key in out)
			if (key.startsWith("n.") && isPattern(key) && own[start + key.slice(2)] === undefined)
				throw new Error(`${locale}: ${name} has no ${key.slice(2)}, and would get that of the generic calendar`);

		eras(g, out, start, numbers);
	}

	for (const key of Object.keys(out))
		if (key.startsWith("n.") && !isPattern(key))
			delete out[key];

	return out;
}

function same(out, key, value, other) {
	if (value !== other)
		out[key] = value;
}

function relative(locale, out, names) {
	const fields = part("dates", locale, "dateFields").dates.fields;

	for (const unit of ["year", "quarter", "month", "week", "day", "hour", "minute", "second"])
		for (const w of ["l", "s", "n"]) {
			const f = fields[unit + (w === "l" ? "" : "-" + widths[w])], key = "r." + w + "." + unit;
			// ICU has "now" too, which no script can get but with the style auto.
			const auto = Object.keys(f).filter(k => k.startsWith("relative-type-")).map(k => k.slice(14) + ":" + f[k]).join("|");
			out[key] = auto;
			out[key + ".future"] = forms(f["relativeTime-type-future"], "relativeTimePattern-count-").slice(1);
			out[key + ".past"] = forms(f["relativeTime-type-past"], "relativeTimePattern-count-").slice(1);
		}

	for (const [field, name] of Object.entries({ era: "era", year: "year", quarter: "quarter", month: "month", weekOfYear: "week", weekday: "weekday", day: "day", dayPeriod: "dayperiod", hour: "hour", minute: "minute", second: "second", timeZoneName: "zone" }))
		for (const w of ["l", "s", "n"])
			names["f." + w + "." + field] = fields[name + (w === "l" ? "" : "-" + widths[w])]?.displayName ?? "";

	// Narrow is mostly as short, and that sometimes as long.
	for (const o of [out, names])
		for (const key of Object.keys(o).filter(k => /^[rf]\.n\./.test(k)))
			fold(o, key);
}

// For the keys with .l., .s. and .n.: a line goes that is as that of the next wider form.
function fold(o, narrow) {
	const short = narrow.replace(".n.", ".s."), long = narrow.replace(".n.", ".l.");

	if (o[narrow] === o[short])
		delete o[narrow];

	if (o[short] === o[long])
		delete o[short];
}

function lists(locale, out) {
	const l = part("misc", locale, "listPatterns").listPatterns;

	for (const [key, kind] of [["and", "standard"], ["or", "or"], ["unit", "unit"]]) {
		for (const w of ["l", "s", "n"]) {
			const p = l["listPattern-type-" + kind + (w === "l" ? "" : "-" + widths[w])];
			const four = [p["2"], p.start, p.middle, p.end];
			out["list." + w + "." + key] = four.join("|");

			if (!four.every(x => x.startsWith("{0}") && x.endsWith("{1}")))
				throw new Error(locale + ": the module takes a pattern of a list for what stands between two elements: " + four);
		}

		fold(out, "list.n." + key);
	}
}

function unitNames(locale, out) {
	const u = part("units", locale, "units").units, keys = [];

	for (const [w, width] of Object.entries(widths))
		for (const [name, e] of Object.entries(u[width])) {
			const unit = name.replace(/^[a-z]+-/, "");

			if (name === "per")
				out["u." + w + ".per"] = e.compoundUnitPattern;
			else if (units.has(unit)) {
				out["u." + w + "." + unit] = forms(e, "unitPattern-count-", e.displayName) + (e.perUnitPattern ? "|per:" + e.perUnitPattern : "");
				keys.push(unit);
			}
		}

	for (const unit of new Set(["per", ...keys]))
		fold(out, "u.n." + unit);
}

const plurals = supplemental("plurals")["plurals-type-cardinal"], ordinals = supplemental("ordinals")["plurals-type-ordinal"];
const pluralRanges = supplemental("pluralRanges").plurals, dayPeriods = supplemental("dayPeriods").dayPeriodRuleSet;

function rules(locale, out) {
	const of = table => table[locale] ?? table[locale.split("-")[0]] ?? {};

	for (const [key, table] of [["one", plurals], ["nth", ordinals]])
		for (const [name, rule] of Object.entries(of(table)))
			if (!name.endsWith("-other"))
				out[key + "." + name.replace("pluralRule-count-", "")] = rule.replace(/\s*@.*/, "");

	// Those that are not "other", which is what ICU takes for a range that is not in the table.
	const other = Object.entries(of(pluralRanges)).filter(([, v]) => v !== "other").map(([k, v]) => [/start-(\w+)-end-(\w+)/.exec(k), v]).map(([k, v]) => k[1] + "-" + k[2] + ":" + v);

	if (other.length)
		out.plurals = other.join("|");

	// ICU 78 does not say midnight any more, since nobody knows which day it belongs to.
	const periods = Object.entries(of(dayPeriods)).filter(([k]) => k !== "midnight").map(([k, v]) => k + ":" + (v._at ? parseInt(v._at) : parseInt(v._from) + "-" + parseInt(v._before)));

	if (periods.length)
		out.periods = periods.join("|");
}

function displayNames(locale, names) {
	const of = (file, kind) => part("localenames", locale, file)?.localeDisplayNames?.[kind] ?? {};

	for (const [letter, file, kind] of [["l", "languages", "languages"], ["t", "territories", "territories"], ["s", "scripts", "scripts"]])
		for (const [code, name] of Object.entries(of(file, kind)))
			if (name !== code)
				names[letter + "." + code.replace("-alt-", ".")] = name;

	for (const [code, name] of Object.entries(of("variants", "variants")))
		if (!code.includes("-alt-"))
			names["v." + code.toLowerCase()] = name;

	for (const [code, name] of Object.entries(part("localenames", locale, "localeDisplayNames")?.localeDisplayNames.types.calendar ?? {}))
		names["k." + code.replace("-alt-", ".")] = name;

	const pattern = part("localenames", locale, "localeDisplayNames")?.localeDisplayNames.localeDisplayPattern;

	if (pattern)
		names.locale = [pattern.localePattern, pattern.localeSeparator, pattern.localeKeyTypePattern].join("|");
}

function zones(locale, out, names) {
	const z = part("dates", locale, "timeZoneNames").dates.timeZoneNames, three = o => o ? [o.generic ?? "", o.standard ?? "", o.daylight ?? ""].join("|") : "||";
	out.zone = [z.hourFormat.replace(";", "|"), z.gmtFormat, z.gmtZeroFormat, z.regionFormat, z["regionFormat-type-daylight"], z["regionFormat-type-standard"], z.fallbackFormat].join("|");

	for (const [name, e] of Object.entries(z.metazone ?? {}))
		names["z." + name] = three(e.long) + (e.short ? "|" + three(e.short) : "");

	const walk = (o, name) => {
		if (o.exemplarCity !== undefined || o.long || o.short) {
			if (o.exemplarCity !== undefined && o.exemplarCity !== name.split("/").pop().replaceAll("_", " "))
				names["zc." + name] = o.exemplarCity;

			if (o.long || o.short)
				(name === "Etc/UTC" ? out : names)["zn." + name] = three(o.long) + (o.short ? "|" + three(o.short) : "");
		} else
			for (const k in o)
				walk(o[k], name ? name + "/" + k : k);
	};
	walk(z.zone, "");
}

function locale(name, above) {
	const out = {}, names = {};
	numbers(name, out);
	currencies(name, out, names);
	dates(name, out);
	relative(name, out, names);
	lists(name, out);
	unitNames(name, out);
	rules(name, out);
	displayNames(name, names);
	zones(name, out, names);

	for (let from = name.startsWith("zh") ? "zh" : name; from !== "und"; from = parentOf(from))
		Object.entries(sortRules(core, from)).forEach(([key, value]) => out[key] ??= value);

	const other = calendars(name, out, above);

	for (const [key, value] of [...Object.entries(out), ...Object.entries(names), ...Object.entries(other)])
		if (/[\n\r]/.test(value) || key.includes("=") || value.includes("\0"))
			throw new Error(`${name}: ${key} has a character that the files cannot hold: ${value}`);

	return { out, names, other };
}

// ---- a language with its regions ----

const likely = supplemental("likelySubtags").likelySubtags, defaults = json("cldr-core/defaultContent.json").defaultContent;
const byCode = (a, b) => a < b ? -1 : a > b ? 1 : 0;
const lines = o => Object.keys(o).sort(byCode).map(k => k + "=" + o[k]);

function language(base) {
	const first = locale(base), made = new Map([[base, first]]);
	first.out.region = likely[base].split("-")[2];
	const files = { "": [...lines(first.out)], "-names": [...lines(first.names)], "-calendars": [...lines(first.other)] };
	const regions = all.filter(x => x.startsWith(base + "-") && !(parentOf(x) === "und" && x !== "zh-Hant")).filter(x => { // not hi-Latn, en-Shaw, which are languages of their own
		for (let p = x; p !== base; p = parentOf(p) === "und" ? base : parentOf(p))
			if (!p.startsWith(base + "-") || p.split("-")[1].length === 4 && !["zh"].includes(base) || p === "zh-Latn")
				return false;

		return true;
	});
	const parentHere = x => parentOf(x) === "und" ? base : parentOf(x);
	const sections = new Map([[base, []]]);

	// Locales that are as their parent are only names: en-US, tr-TR, and zh-TW for zh-Hant-TW.
	const plain = (name, parent) => { sections.get(parent).push(name); };

	for (const name of regions.sort((a, b) => a.split("-").length - b.split("-").length || depth(a) - depth(b) || byCode(a, b))) {
		const parent = parentHere(name), b = made.get(parent), a = locale(name, b.other);
		made.set(name, a);
		const more = { "": difference(a.out, b.out), "-names": difference(a.names, b.names), "-calendars": difference(a.other, b.other) };

		if (!Object.values(more).some(x => x.length)) {
			made.delete(name);
			made.set(name, b);
			plain(name, sections.has(parent) ? parent : above(parent));
			continue;
		}

		sections.set(name, []);
		files[""].push(`[${name} ${above(parent)}]`, ...more[""]);

		for (const kind of ["-names", "-calendars"])
			if (more[kind].length)
				files[kind].push(`[${name} ${above(parent)}]`, ...more[kind]);
	}

	function above(name) {
		while (!sections.has(name))
			name = parentHere(name);

		return name;
	}

	function depth(name) {
		let n = 0;

		for (; name !== base; name = parentHere(name))
			n++;

		return n;
	}

	for (const name of defaults.filter(x => x.startsWith(base + "-") && !x.includes("-", base.length + 6)))
		if (!all.includes(name) && name !== "zh-Hans-CN" && (parentHere(name) === base || sections.has(parentHere(name))))
			plain(name, parentHere(name));

	// zh-CN is zh-Hans-CN and zh-TW is zh-Hant-TW: names without the script for the locales that have one.
	if (base === "zh") {
		plain("zh-CN", "zh"); plain("zh-SG", above("zh-Hans-SG")); plain("zh-TW", "zh-Hant"); plain("zh-HK", above("zh-Hant-HK")); plain("zh-MO", above("zh-Hant-MO"));
	}

	const names = [...sections].map(([name, same]) => same.length ? "=" + name + "=" + [...new Set(same)].sort(byCode).join(" ") : null).filter(Boolean);
	return { "": header("language", base, names, files[""]), "-names": header("names", base, [], files["-names"]), "-calendars": header("calendars", base, [], files["-calendars"]) };
}

// A line without a value: the parent has one and this locale has none.
function difference(a, b) {
	const o = {};

	for (const k in a)
		if (a[k] !== b[k])
			o[k] = a[k];

	for (const k in b)
		if (a[k] === undefined)
			o[k] = "";

	return lines(o);
}

const notice = "Copyright © 2004-2025 Unicode, Inc. Unicode License v3, https://www.unicode.org/license.txt";

function header(kind, base, facts, body) {
	return [`JsIntl 1 ${kind} ${base}`, `CLDR ${version}. ${notice}`, ...facts, "", ...body, ""].join("\n");
}

// ---- what belongs to no language ----

function shared() {
	const out = {}, group = (prefix, entries) => {
		const by = {};

		for (const [who, what] of entries)
			(by[what] ??= []).push(who);

		for (const what in by)
			out[prefix + what] = by[what].sort(byCode).join(" ");
	};
	// ISO 4217, which the standard names, gives the Serbian dinar two digits, and so does ICU. CLDR says 0.
	group("digits.", Object.entries(currencyData.fractions).filter(([k, v]) => k !== "DEFAULT" && k !== "RSD" && v._digits !== "2").map(([k, v]) => [k, v._digits]));
	const week = supplemental("weekData").weekData, territories = o => Object.entries(o).filter(([k]) => /^([A-Z]{2}|001)$/.test(k));
	group("first.", territories(week.firstDay));
	group("weekend.", territories(week.weekendStart).map(([k, v]) => [k, v + "-" + (week.weekendEnd[k] ?? week.weekendEnd["001"])]));
	group("days.", territories(week.minDays));
	group("hours.", Object.entries(supplemental("timeData").timeData).map(([k, v]) => [k.replace("_", "-"), v._preferred + "," + v._allowed.replaceAll(" ", ",")]));
	// The first digit when the others follow it, else all ten.
	const digits = ([name, s]) => [name, [...s._digits].every((c, k, a) => c.codePointAt(0) === a[0].codePointAt(0) + k) ? [...s._digits][0] : s._digits];
	out.systems = digitSystems.map(digits).sort((a, b) => byCode(a[0], b[0])).map(([a, b]) => a + ":" + b).join("|");
	// The calendar iso8601 has the patterns that belong to no language, those of und, whatever the language.
	const iso = {};
	calendar(part("dates", "und", "ca-gregorian").dates.calendars.gregorian, "i.", part("dates", "und", "dateFields").dates.fields, iso);

	for (const key in iso)
		if ((isPattern(key) || /^..(time|append\..*)$/.test(key)) && !/^i\.s\.E(B?h)$/.test(key))
			out[key] = iso[key];

	// Of root.xml, which the packages do not have: what another language writes with these digits.
	out["sym.arab"] = "\u066b|\u066c|\u066a\u061c|\u061c+|\u061c-|~|\u0623\u0633|×|\u0609|∞|NaN|:||";
	out["sym.arabext"] = "\u066b|\u066c|\u066a|\u200e+\u200e|\u200e-\u200e|~|×\u06f1\u06f0^|×|\u0609|∞|NaN|\u066b||";
	return lines(out).join("\n") + "\n";
}

// ---- old names of languages and the like, and the script and region that a language mostly has ----

function tags() {
	const out = {}, alias = supplemental("aliases").metadata.alias;
	// Only what a tag of the language can be: no "i-klingon", and no "zh-yue", whose second part is of another kind.
	const isTag = k => /^([a-z]{2,3}|[a-z]{5,8})(-[A-Z][a-z]{3})?(-([A-Z]{2}|\d{3}))?(-([a-z\d]{5,8}|\d[a-z\d]{3}))*$/.test(k);

	for (const [k, v] of Object.entries(alias.languageAlias))
		if (isTag(k))
			out["l." + k] = v._replacement;

	for (const [letter, table] of [["t", alias.territoryAlias], ["s", alias.scriptAlias], ["v", alias.variantAlias], ["d", alias.subdivisionAlias]])
		for (const [k, v] of Object.entries(table))
			out[letter + "." + k] = v._replacement;

	for (const file of fs.readdirSync(path.join(cldr, "cldr-bcp47/bcp47")))
		for (const [letter, table] of Object.entries(json("cldr-bcp47/bcp47/" + file).keyword))
			for (const [key, values] of Object.entries(table))
				for (const [value, v] of Object.entries(values)) {
					if (value[0] === "_")
						continue;

					if (v._preferred)
						out[letter + "." + key + "." + value] = v._preferred;
					else if (v._alias)
						for (const old of v._alias.toLowerCase().split(" "))
							if (/^[a-z\d]{3,8}(-[a-z\d]{3,8})*$/.test(old))
								out[letter + "." + key + "." + old] = value;
				}

	const known = new Set(all.map(x => x.split("-")[0]));

	for (const [k, v] of Object.entries(likely))
		if (known.has(k.split("-")[0]))
			out["likely." + k] = v;

	return [`JsIntl 1 tags`, `CLDR ${version}. ${notice}`, "", ...lines(out), ""].join("\n");
}

// ---- the names of time zones: where each is, and which group of zones, "Eastern Time", it was in and since when ----

// Europe/Istanbul=TR*|Turkey 24553740|Europe_Eastern 7788420|.. : the country, * when its name is enough for the zone, and the groups, the newest first, each since that minute after 1970.
// Cuba=>America/Havana: the name that CLDR has. m.America_Central=America/Chicago|CA:America/Winnipeg|..: the zone after which the group is named, and those in other countries.
function zoneNames() {
	const out = {}, places = {}, { metazoneInfo, metazones } = supplemental("metaZones").metaZones, primary = new Set(Object.values(supplemental("primaryZones").primaryZones));
	const minute = s => s ? Date.parse(s.replace(" ", "T") + "Z") / 60000 : "";

	for (const [key, v] of Object.entries(json("cldr-bcp47/bcp47/timezone.json").keyword.u.tz)) {
		if (key[0] === "_" || !v._alias || key === "unk")
			continue;

		const [id, ...old] = v._alias.split(" "), country = id.startsWith("Etc/") ? "" : v._region ?? key.slice(0, 2).toUpperCase();
		(places[country] ??= []).push(id);
		let end = "";
		const all = [];

		for (const { usesMetazone: { _mzone, _from, _to } } of id.split("/").reduce((o, k) => o?.[k], metazoneInfo.timezone) ?? []) {
			if ((_from ?? "") !== end)
				all.push(" " + minute(end)); // no group for some time

			all.push(_mzone + (_from ? " " + minute(_from) : ""));
			end = _to ?? "";
		}

		if (end)
			all.push(" " + minute(end));

		// As zones.txt mostly has it: before 2000 a zone keeps the name that it had then.
		const newest = all.reverse().findIndex(g => !g.includes(" ") || +g.split(" ")[1] <= Date.UTC(2000) / 60000);
		out[id] = [country, ...all.slice(0, newest + 1).map((g, k) => k === newest ? g.split(" ")[0] : g)].join("|");

		for (const name of old)
			out[name] = ">" + id;
	}

	for (const [country, ids] of Object.entries(places))
		for (const id of ids)
			if (country && (ids.length === 1 || primary.has(id)))
				out[id] = out[id].replace(country, country + "*");

	for (const { mapZone: { _other, _type, _territory } } of metazones)
		out["m." + _other] = _territory === "001" ? _type + (out["m." + _other] ?? "") : (out["m." + _other] ?? "") + `|${_territory}:${_type}`;

	return [`JsIntl 1 zones`, `CLDR ${version}. ${notice}`, "", ...lines(out), ""].join("\n");
}

const cs = (name, about, text) => `namespace JsEngine
{
	// ${about} Written by Data/make.mjs from CLDR ${version}: change nothing here.
	// ${notice}
	static class ${name}
	{
		internal const string Text = @"${text.replaceAll('"', '""')}";
	}
}
`;

const target = path.join(here, "../Languages");
fs.mkdirSync(target, { recursive: true });

for (const name of languages) {
	const made = language(name);
	fs.writeFileSync(path.join(target, name + "-names.txt"), made["-names"]);
	fs.writeFileSync(path.join(target, name + "-calendars.txt"), made["-calendars"]);

	if (name === "en")
		fs.writeFileSync(path.join(here, "../EnglishData.cs"), cs("EnglishData", "English, which needs no file.", made[""]));
	else
		fs.writeFileSync(path.join(target, name + ".txt"), made[""]);
}

fs.writeFileSync(path.join(target, "tags.txt"), tags());
fs.writeFileSync(path.join(target, "zone-names.txt"), zoneNames());
fs.writeFileSync(path.join(target, "sort.txt"), sortFile(core, ["JsIntl 1 sort", `CLDR ${version}. ${notice}`, ""]));
fs.writeFileSync(path.join(target, "segments.txt"), segmentsFile(path.join(cldr, "ucd"), ["JsIntl 1 segments", `Unicode 17.0.0. ${notice}`, ""]));
fs.writeFileSync(path.join(here, "../SharedData.cs"), cs("SharedData", "What belongs to no language: regions, currencies and digits.", shared()));
