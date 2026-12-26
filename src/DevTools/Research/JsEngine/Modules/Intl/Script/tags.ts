// Tags of languages, en-US-u-hc-h12, in their parts and in the one form that the standard wants, and which language fits. The same as ../LanguageTag.cs and the end of ../IntlLibrary.cs.
(own: Own) => {
	"use strict";
	const { find, available, option } = own;
	const most = 32; // variants: each of them is compared with all others
	const isType = (s: string) => /^[a-z\d]{3,8}(-[a-z\d]{3,8})*$/i.test(s), tagged = (key: string) => find("", "tg." + key), byCode = (a: string, b: string) => a < b ? -1 : a > b ? 1 : 0;
	const start = /^([a-z]{2,3}|[a-z]{5,8})(?:-([a-z]{4}))?(?:-([a-z]{2}|\d{3}))?((?:-(?:[a-z\d]{5,8}|\d[a-z\d]{3}))*)(?=-|$)/;

	class Tag {
		language = "und"; script = ""; region = ""; variants: string[] = [];
		extensions: string[] = []; // without that for u: "t-en-m0-true", "x-private"
		attributes: string[] = []; keys = new Map<string, string>(); hasUnicode = false;

		// The language up to the variants, at the start of a text in lower case. Gives what is left, or undefined.
		readStart(text: string): string | undefined {
			const m = start.exec(text);

			if (!m)
				return;

			this.language = m[1];
			this.script = m[2] ? m[2][0].toUpperCase() + m[2].slice(1) : "";
			this.region = m[3]?.toUpperCase() ?? "";
			this.variants = m[4] ? m[4].slice(1).split("-") : [];
			return this.variants.length > most || new Set(this.variants).size < this.variants.length ? undefined : text.slice(m[0].length);
		}

		readUnicode(text: string) {
			const m = /^((?:-[a-z\d]{3,8})*)((?:-[a-z\d][a-z](?:-[a-z\d]{3,8})*)*)$/.exec(text);

			if (!m || !text)
				return false;

			this.hasUnicode = true;
			this.attributes = m[1] ? m[1].slice(1).split("-") : [];

			for (const [, key, value] of m[2].matchAll(/-([a-z\d][a-z])((?:-[a-z\d]{3,8})*)(?=-|$)/g))
				if (!this.keys.has(key)) // the first one counts
					this.keys.set(key, value.slice(1));

			return true;
		}

		// ---- the one form ----

		canonicalize(hasNames = true) {
			this.variants.sort(byCode);

			if (hasNames)
				this.rename();

			this.keys = new Map([...this.keys].map(([key, value]): [string, string] => [key, hasNames ? nameOf("u.", key, value) : value === "true" ? "" : value]).sort((a, b) => byCode(a[0], b[0])));
			this.attributes = [...new Set(this.attributes)].sort(byCode);
			this.extensions = this.extensions.map(e => e[0] === "t" && hasNames ? transformed(e) : e).sort((a, b) => +(a[0] === "x") - +(b[0] === "x") || byCode(a[0], b[0]));
			return this;
		}

		rename() {
			// One name can lead to the next.
			for (let k = 0; k < 8 && this.renameOnce(); k++);

			this.script = tagged("s." + this.script) ?? this.script;
			const regions = this.region && tagged("t." + this.region)?.split(" ");

			if (regions) {
				// A region that became several: the one where the language is mostly spoken, or the first.
				const likely = tagOf(this.language, this.script);
				this.region = regions.length > 1 && likely.maximize() && regions.includes(likely.region) ? likely.region : regions[0];
			}

			for (let k = 0; k < this.variants.length; k++) {
				const now = tagged("v." + this.variants[k]);

				if (now !== undefined)
					this.variants = [...new Set([...this.variants.filter((_, n) => n !== k), now])].sort(byCode), k = -1;
			}
		}

		renameOnce() {
			const { language, variants } = this;

			// The names with variants: all pairs of them, then each alone.
			for (let k = 0; k < variants.length; k++)
				for (let n = variants.length; n > k; n--) {
					const name = variants[k] + (n < variants.length ? "-" + variants[n] : ""), now = tagged(`l.${language}-${name}`) ?? (language === "und" ? undefined : tagged("l.und-" + name));

					if (now !== undefined) {
						this.variants = variants.filter((_, at) => at !== k && at !== n);
						return this.take(now);
					}
				}

			let now = this.region && tagged(`l.${language}-${this.region}`);

			if (now)
				this.region = "";
			else
				now = tagged("l." + language);

			return !!now && this.take(now);
		}

		// What the new name says; what the tag says itself stays.
		take(now: string) {
			const other = parse(now)!;
			this.language = other.language === "und" ? this.language : other.language;
			this.script ||= other.script;
			this.region ||= other.region;
			this.variants = [...new Set([...this.variants, ...other.variants])].sort(byCode);
			return true;
		}

		// Adds the script and the region that the tag most likely means. False: nothing is known.
		maximize() {
			const { language, script, region } = this, s = script && "-" + script, r = region && "-" + region, likely = (rest: string) => tagged("likely." + rest);

			if (language !== "und" && script && region)
				return tagged("likely.en") !== undefined;

			const found = likely(language + s + r) ?? (r ? likely(language + r) : undefined) ?? (s ? likely(language + s) : undefined) ?? likely(language) ?? (s ? likely("und" + s) : undefined);

			if (found === undefined)
				return false;

			const parts = found.split("-");
			this.language = language === "und" ? parts[0] : language;
			this.script = script || parts[1];
			this.region = region || parts[2];
			return true;
		}

		minimize() {
			if (!this.maximize())
				return;

			for (const [script, region] of [["", ""], ["", this.region], [this.script, ""]]) {
				const less = tagOf(this.language, script, region);
				less.maximize();

				if (less.language === this.language && less.script === this.script && less.region === this.region) {
					this.script = script;
					this.region = region;
					return;
				}
			}
		}

		set(key: string, value: string) {
			this.hasUnicode = true;
			this.keys.set(key, value === "true" ? "" : value);
			this.keys = new Map([...this.keys].sort((a, b) => byCode(a[0], b[0])));
		}

		base() { return [this.language, this.script, this.region, ...this.variants].filter(part => part).join("-"); }

		toString() {
			const unicode = this.hasUnicode ? "u" + this.attributes.map(a => "-" + a).join("") + [...this.keys].map(([key, value]) => "-" + key + (value && "-" + value)).join("") : undefined;
			const all = [...this.extensions], at = all.findIndex(e => e[0] > "u" || e[0] === "x");

			if (unicode !== undefined)
				all.splice(at < 0 ? all.length : at, 0, unicode);

			return [this.base(), ...all].join("-");
		}
	}

	const tagOf = (language: string, script = "", region = "") => Object.assign(new Tag(), { language, script, region });

	// Undefined: this is no tag.
	const parse = (text: string): Tag | undefined => {
		const tag = new Tag();
		let rest = tag.readStart(text.toLowerCase());

		if (rest === undefined)
			return;

		for (const seen = new Set<string>(); rest;) {
			const m: any = /^-([a-z\d])((?:-[a-z\d]{2,8})+)(?=-|$)/.exec(rest), x: any = /^-(x(?:-[a-z\d]{1,8})+)$/.exec(rest);

			if (x) {
				tag.extensions.push(x[1]);
				return tag;
			}

			if (!m || seen.has(m[1]) || m[1] === "x")
				return;

			seen.add(m[1]);
			rest = rest.slice(m[0].length);

			if (m[1] === "u" ? !tag.readUnicode(m[2]) : m[1] === "t" && !readTransform(m[2]))
				return;

			if (m[1] !== "u")
				tag.extensions.push(m[1] + m[2]);
		}

		return tag;
	};

	const readTransform = (text: string) => {
		const fields = /^((?:-[a-z]\d(?:-[a-z\d]{3,8})+)*)$/;

		if (fields.test(text))
			return true;

		const rest = new Tag().readStart(text.slice(1));
		return rest !== undefined && fields.test(rest);
	};

	const nameOf = (letter: string, key: string, value: string) => {
		let now = value && tagged(letter + key + "." + value);

		if (!now && (key === "rg" || key === "sd") && letter === "u.") {
			now = tagged("d." + value)?.split(" ")[0].toLowerCase();

			if (now?.length === 2)
				now += "zzzz";
		}

		value = now || value;
		return value === "true" && letter === "u." ? "" : value;
	};

	const transformed = (extension: string) => {
		let rest = extension.slice(1), text = "t";
		const tag = new Tag(), after = tag.readStart(rest.slice(1));

		if (after !== undefined)
			text += "-" + tag.canonicalize().base().toLowerCase(), rest = after;

		return text + [...rest.matchAll(/-([a-z]\d)((?:-[a-z\d]{3,8})+)/g)].map(([, key, value]) => `-${key}-${nameOf("t.", key, value.slice(1))}`).sort(byCode).join("");
	};

	// ---- languages ----

	const tagsOf = new WeakMap<object, Tag>(); // of the objects of Intl.Locale

	const canonical = (value: any) => {
		const known = tagsOf.get(value);

		if (known)
			return known.toString();

		const text = `${value}`, tag = parse(text);

		if (!tag)
			throw new RangeError("Incorrect locale information provided: " + text.slice(0, 100));

		return tag.canonicalize().toString();
	};

	// CanonicalizeLocaleList.
	const localesOf = (given: any): string[] => {
		if (given === undefined)
			return [];

		if (typeof given === "string" || tagsOf.has(given))
			return [canonical(given)];

		if (given === null)
			throw new TypeError("Cannot convert undefined or null to object");

		const all = new Set<string>(), o = Object(given), length = Math.min(Math.floor(+o.length || 0), 2 ** 53 - 1);

		for (let k = 0; k < length; k++)
			if (k in o) {
				const v = o[k];

				if (typeof v !== "string" && Object(v) !== v)
					throw new TypeError("Incorrect locale information provided");

				all.add(canonical(v));
			}

		return [...all];
	};

	const groups = new Map<string, string[][]>();

	return {
		// The language that a script gets when it names none, from the one that the game says.
		playerOf(locale = "en-US"): string {
			const tag = parse(locale);

			if (!tag)
				throw new RangeError(`"${locale}" is no language tag such as en-US`);

			return available(tag.base()) ?? "en-US";
		},
		Tag, parse, tagsOf, isType, localesOf,

		// An option such as numberingSystem, which has the form of a value in a tag, in the one form that it has.
		typeOption(options: any, name: string, key: string): string | undefined {
			const value = option(options, name);

			if (value === undefined)
				return;

			if (!isType(value))
				throw new RangeError(`Invalid ${name} : ${value.slice(0, 100)}`);

			return tagged(`u.${key}.${value.toLowerCase()}`) ?? value.toLowerCase();
		},

		// ResolveLocale. keys: for each key of a tag that counts what the options say, the usual value, and whether another one is known. Gives the locale that has data, that with the wishes of the tag that count, and
		// the values.
		resolve(requested: string[], keys: Record<string, [string | undefined, (data: string) => string | undefined, (data: string, value: string) => boolean]> = {}) {
			const first = requested.find(locale => available(locale) !== undefined), data = first === undefined ? own.player : available(first)!, tag = first && first.length > data.length ? parse(first)! : undefined;
			let extension = "";
			const values = Object.entries(keys).map(([key, [wish, usual, knows]]) => {
				const wanted = tag?.keys.get(key);
				let value = usual(data), more = "";

				if (wanted !== undefined && knows(data, wanted || "true"))
					value = wanted || "true", more = `-${key}${wanted && "-" + wanted}`;

				if (wish !== undefined && wish !== value && knows(data, wish))
					value = wish, more = "";

				extension += more;
				return value;
			});
			return { data, locale: extension ? data + "-u" + extension : data, values };
		},

		regionOf(tag: Tag): string {
			const full = tagOf(tag.language, tag.script);
			return tag.region || (full.maximize() ? full.region : available(tag.base()) === undefined ? "001" : find(tag.base(), "region")!);
		},

		// "first.sun=AG AS ..": the part of the key after the prefix, for the line that has the word.
		groupOf(prefix: string, word: string): string | undefined {
			const lines = groups.get(prefix) ?? own.keys("", "sh." + prefix).map(group => [group, ` ${find("", "sh." + prefix + group)} `]);
			groups.set(prefix, lines);
			return lines.find(([, words]) => words.includes(` ${word} `))?.[0];
		}
	};
}
