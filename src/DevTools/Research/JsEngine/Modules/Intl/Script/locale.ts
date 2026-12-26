// Intl.Locale, getCanonicalLocales and supportedValuesOf. The same as ../LocaleClass.cs.
(own: Own) => {
	"use strict";
	const { find, keys, option, looseOptions, localesOf, available, parse, tagsOf, isType, regionOf, groupOf, finish, hasCalendars } = own;
	const days = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"], rightToLeft = " Adlm Arab Aran Avst Chrs Cprt Elym Hatr Hebr Hung Khar Lydi Mand Mani Mend Merc Mero Narb Nbat Nkoo Orkh Ougr Palm Phli Phlp Phnx Prti Rohg Samr Sarb Sogd Sogo Syrc Thaa Yezi ";
	const wrong = () => new RangeError("Incorrect locale information provided");

	const areVariants = (s: string) => {
		const all = s.toLowerCase().split("-");
		return all.length <= 32 && new Set(all).size === all.length && all.every(v => /^([a-z\d]{5,8}|\d[a-z\d]{3})$/.test(v));
	};

	const part = (options: any, name: string, isOne: (s: string) => boolean) => {
		const text = option(options, name);

		if (text !== undefined && !isOne(text))
			throw wrong();

		return text;
	};

	const tagOf = (self: any, name: string) => {
		const tag = tagsOf.get(self);

		if (!tag)
			throw new TypeError(`Method Intl.Locale.prototype.${name} called on incompatible receiver`);

		return tag;
	};

	const changed = (tag: any, change: (tag: any) => void) => {
		const copy = parse(tag.toString());
		change(copy);
		return new Locale(copy.toString());
	};

	class Locale {
		constructor(tag: any, options: any = undefined) {
			if (typeof tag !== "string" && Object(tag) !== tag)
				throw new TypeError("First argument to Intl.Locale constructor can't be empty or missing");

			const text = tagsOf.get(tag)?.toString() ?? `${tag}`, o = looseOptions(options), t = parse(text);

			if (!t)
				throw wrong();

			// The start of the tag first, in the one form that it has, and then what the options say.
			const language = part(o, "language", s => /^([a-z]{2,3}|[a-z]{5,8})$/i.test(s)), script = part(o, "script", s => /^[a-z]{4}$/i.test(s)), region = part(o, "region", s => /^([a-z]{2}|\d{3})$/i.test(s)), variants = part(o, "variants", areVariants);
			t.canonicalize(false);
			t.language = language?.toLowerCase() ?? t.language;
			t.script = script ? script[0].toUpperCase() + script.slice(1).toLowerCase() : t.script;
			t.region = region?.toUpperCase() ?? t.region;
			t.variants = variants?.toLowerCase().split("-") ?? t.variants;
			t.canonicalize();
			const calendar = part(o, "calendar", isType), collation = part(o, "collation", isType);
			let day = option(o, "firstDayOfWeek");

			if (day !== undefined) {
				if (/^[0-7]$/.test(day))
					day = days[(+day + 6) % 7];

				if (!isType(day))
					throw wrong();
			}

			const cycle = option(o, "hourCycle", ["h11", "h12", "h23", "h24"]), first = option(o, "caseFirst", ["upper", "lower", "false"]), numeric = o.numeric, system = part(o, "numberingSystem", isType);

			for (const [key, value] of Object.entries({ ca: calendar, co: collation, fw: day, hc: cycle, kf: first, kn: numeric === undefined ? undefined : String(!!numeric), nu: system }))
				if (value !== undefined)
					t.set(key, find("", `tg.u.${key}.${value.toLowerCase()}`) ?? value.toLowerCase());

			tagsOf.set(this, t);
		}

		toString() { return tagOf(this, "toString").toString(); }
		maximize() { return changed(tagOf(this, "maximize"), tag => tag.maximize()); }
		minimize() { return changed(tagOf(this, "minimize"), tag => tag.minimize()); }
		get baseName() { return tagOf(this, "baseName").base(); }
		get language() { return tagOf(this, "language").language; }
		get script() { return tagOf(this, "script").script || undefined; }
		get region() { return tagOf(this, "region").region || undefined; }
		get variants() { return tagOf(this, "variants").variants.join("-") || undefined; }
		get calendar() { return tagOf(this, "calendar").keys.get("ca"); }
		get caseFirst() { return tagOf(this, "caseFirst").keys.get("kf"); }
		get collation() { return tagOf(this, "collation").keys.get("co"); }
		get firstDayOfWeek() { return tagOf(this, "firstDayOfWeek").keys.get("fw"); }
		get hourCycle() { return tagOf(this, "hourCycle").keys.get("hc"); }
		get numberingSystem() { return tagOf(this, "numberingSystem").keys.get("nu"); }
		get numeric() { return tagOf(this, "numeric").keys.get("kn") === ""; }

		getCalendars() { return [tagOf(this, "getCalendars").keys.get("ca") ?? "gregory"]; }
		getCollations() { return [tagOf(this, "getCollations").keys.get("co") ?? "default"]; }

		getHourCycles() {
			const tag = tagOf(this, "getHourCycles"), region = regionOf(tag);
			return [tag.keys.get("hc") ?? ((groupOf("hours.", tag.language + "-" + region) ?? groupOf("hours.", region) ?? "H")[0] === "h" ? "h12" : "h23")];
		}

		getNumberingSystems() {
			const tag = tagOf(this, "getNumberingSystems");
			return [tag.keys.get("nu") ?? (available(tag.base()) === undefined ? "latn" : find(tag.base(), "num")!.split("|")[0])];
		}

		getTextInfo() {
			const tag = tagOf(this, "getTextInfo"), full = parse(tag.base());
			full.maximize();
			return { direction: (full.script ? rightToLeft.includes(` ${full.script} `) : ["ar", "he", "fa", "ur"].includes(tag.language)) ? "rtl" : "ltr" };
		}

		getWeekInfo() {
			const tag = tagOf(this, "getWeekInfo"), region = regionOf(tag), weekend = (groupOf("weekend.", region) ?? "sat-sun").split("-"), wish = tag.keys.get("fw");
			return { firstDay: days.indexOf(days.includes(wish) ? wish : groupOf("first.", region) ?? "mon") + 1, weekend: [...new Set(weekend.map(day => days.indexOf(day) + 1))] };
		}
	}

	const type = finish(Locale, "Locale");
	delete type.supportedLocalesOf;
	return {
		Locale: type,
		...{
			getCanonicalLocales(locales: any) { return localesOf(locales); },
			supportedValuesOf(key: any) {
				key = `${key}`;

				switch (key) {
					case "calendar": return hasCalendars ? ["buddhist", "gregory", "iso8601", "japanese", "roc"] : ["gregory", "iso8601"];
					case "collation": return [["de", "phonebk"], ["es", "trad"]].filter(([language, name]) => own.sortText !== undefined && find(language, "sort." + name) !== undefined).map(([, name]) => name);
					case "currency": return keys("en", "cn.").sort();
					case "numberingSystem": return find("", "sh.systems")!.split("|").map(system => system.split(":")[0]).sort();
					case "timeZone": return ["UTC", ...own.zones()].sort();
					case "unit": return [...own.units].sort();
					default: throw new RangeError("Invalid key : " + key.slice(0, 100));
				}
			}
		}
	};
}
