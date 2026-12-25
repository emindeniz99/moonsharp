// JsIntl 1 script
// Intl.DisplayNames: the names of languages, regions, scripts, currencies, calendars and parts of a date. The same as ../DisplayNames.cs.
(own: Own) => {
	"use strict";
	const { find, findWide, option, finish, matchers } = own;
	const styles = ["narrow", "short", "long"], types = ["language", "region", "script", "currency", "calendar", "dateTimeField"], fallbacks = ["code", "none"], displays = ["dialect", "standard"];
	const fields = ["era", "year", "quarter", "month", "weekOfYear", "weekday", "day", "dayPeriod", "hour", "minute", "second", "timeZoneName"];

	class DisplayNames {
		#locale: string;
		#style: string;
		#type: string;
		#fallback: string;
		#display: string;

		constructor(locales: any, options: any) {
			const requested = Intl.getCanonicalLocales(locales);

			if (Object(options) !== options)
				throw new TypeError("The options of Intl.DisplayNames must be an object");

			option(options, "localeMatcher", matchers);
			this.#style = option(options, "style", styles, "long")!;
			const type = option(options, "type", types);

			if (type === undefined)
				throw new TypeError('Required option "type" must not be undefined');

			this.#type = type;
			this.#fallback = option(options, "fallback", fallbacks, "code")!;
			this.#display = option(options, "languageDisplay", displays, "dialect")!;
			this.#locale = new Intl.PluralRules(requested).resolvedOptions().locale;
		}

		of(code: any) {
			code = this.#codeOf(`${code}`);
			return this.#nameOf(code) ?? (this.#fallback === "code" ? code : undefined);
		}

		resolvedOptions() { return { locale: this.#locale, style: this.#style, type: this.#type, fallback: this.#fallback, ...(this.#type === "language" ? { languageDisplay: this.#display } : {}) }; }

		#find(key: string) { return find(this.#locale, "na." + key); }
		#short(key: string) { return this.#style !== "long" ? this.#find(key + ".short") : undefined; }

		// CanonicalCodeForDisplayNames.
		#codeOf(code: string) {
			switch (this.#type) {
				case "language":
					if (!/[-_][a-z\d][-_]/i.test(code))
						return Intl.getCanonicalLocales(code)[0];

					break;
				case "region":
					if (/^([a-z]{2}|\d{3})$/i.test(code))
						return code.toUpperCase();

					break;
				case "script":
					if (/^[a-z]{4}$/i.test(code))
						return code[0].toUpperCase() + code.slice(1).toLowerCase();

					break;
				case "currency":
					if (/^[a-z]{3}$/i.test(code))
						return code.toUpperCase();

					break;
				case "calendar":
					if (/^[a-z\d]{3,8}(-[a-z\d]{3,8})*$/i.test(code))
						return code.toLowerCase();

					break;
				default:
					if (fields.includes(code))
						return code;
			}

			throw new RangeError("Invalid argument to Intl.DisplayNames.prototype.of");
		}

		#nameOf(code: string): string | undefined {
			switch (this.#type) {
				case "language": return this.#languageOf(code);
				case "region": return this.#regionOf(code);
				case "script": return this.#find("s." + code);
				case "currency": return (find(this.#locale, "cn." + code) ?? this.#find("cn." + code))?.split("|")[0];
				case "calendar": return this.#find("k." + code) ?? (code === "gregory" ? this.#find("k.gregorian") : undefined);
				default: return findWide(this.#locale, "na.f.", this.#style, code);
			}
		}

		#regionOf(code: string) { return this.#short("t." + code) ?? this.#find("t." + code); }

		// "British English", "Chinese (Traditional, Taiwan)".
		#languageOf(code: string) {
			const tag: any = new Intl.Locale(code), named = (tag: string) => this.#short("l." + tag) ?? this.#find("l." + tag);
			let name: string | undefined, { script, region } = tag;

			if (this.#display === "dialect") {
				name = script && region ? named(`${tag.language}-${script}-${region}`) : undefined;

				if (name !== undefined)
					script = region = undefined;
				else if (script && !region && (name = named(tag.language + "-" + script)) !== undefined)
					script = undefined;
				else if (region && !script && (name = named(tag.language + "-" + region)) !== undefined)
					region = undefined;
			}

			name ??= named(tag.language);

			if (name === undefined)
				return;

			const [pattern, join] = this.#find("locale")!.split("|"), more: string[] = [];

			if (script)
				more.push(this.#find("s." + script) ?? script);

			if (region)
				more.push(this.#regionOf(region) ?? region);

			for (const variant of code.split("-").slice(1).filter(part => /^([a-z\d]{5,8}|\d[a-z\d]{3})$/.test(part)))
				more.push(this.#find("v." + variant) ?? variant.toUpperCase());

			if (!more.length)
				return name;

			let text = more.reduce((all, one) => join.replace("{0}", () => all).replace("{1}", () => one));
			// Brackets within brackets are square ones.
			text = pattern.includes("（") ? text.replace(/（/g, "［").replace(/）/g, "］") : text.replace(/\(/g, "[").replace(/\)/g, "]");
			return pattern.replace("{0}", () => name!).replace("{1}", () => text);
		}
	}

	return { DisplayNames: finish(DisplayNames, "DisplayNames") };
}
