// JsIntl 1 script
// Intl.RelativeTimeFormat: "in 3 days", "yesterday". The same as ../RelativeTimeFormat.cs, for the comparison of both ways in ../README.md. It stands on Intl.NumberFormat and
// Intl.PluralRules, whoever made them, and on find, which gives a line of the data files.
(find: (locale: string, key: string) => string | undefined) => {
	const matchers = ["lookup", "best fit"], widths = ["long", "short", "narrow"], numerics = ["always", "auto"], units = ["second", "minute", "hour", "day", "week", "month", "quarter", "year"];

	// GetOption for a text.
	const option = (options: any, key: string, allowed: string[] | undefined, missing?: string): string | undefined => {
		let v = options[key];

		if (v === undefined)
			return missing;

		v = `${v}`;

		if (allowed && !allowed.includes(v))
			throw new RangeError(`Value ${v} out of range for Intl options property ${key}`);

		return v;
	};

	// "one:..|other:.." or "-1:dün|0:bugün": what follows the label.
	const labelled = (line: string | undefined, label: string): string | undefined => {
		const part = line?.split("|").find(p => p.startsWith(label + ":"));
		return part?.slice(label.length + 1);
	};

	class RelativeTimeFormat {
		#locale: string;
		#style: string;
		#numeric: string;
		#numbers: Intl.NumberFormat;
		#plurals: Intl.PluralRules;

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = Intl.getCanonicalLocales(locales), nothing: any = undefined;
			options = options === undefined ? { __proto__: null } : options === null ? nothing.options : Object(options);
			const localeMatcher = option(options, "localeMatcher", matchers, "best fit") as any, numberingSystem = option(options, "numberingSystem", undefined);
			this.#numbers = new Intl.NumberFormat(requested, { localeMatcher, numberingSystem });
			this.#locale = this.#numbers.resolvedOptions().locale;
			this.#style = option(options, "style", widths, "long")!;
			this.#numeric = option(options, "numeric", numerics, "always")!;
			this.#plurals = new Intl.PluralRules(this.#locale);
		}

		static supportedLocalesOf(locales: any, options: any = undefined) { return Intl.NumberFormat.supportedLocalesOf(locales, options); }

		format(value: any, unit: any) {
			const [size, pattern, place] = this.#pick(value, unit);
			return place < 0 ? pattern : pattern.slice(0, place) + this.#numbers.format(size) + pattern.slice(place + 3);
		}

		formatToParts(value: any, unit: any) {
			const [size, pattern, place, one] = this.#pick(value, unit), literal = (value: string) => value ? [{ type: "literal", value }] : [];
			return place < 0 ? literal(pattern) : [...literal(pattern.slice(0, place)), ...this.#numbers.formatToParts(size).map(p => ({ type: p.type, value: p.value, unit: one })), ...literal(pattern.slice(place + 3))];
		}

		resolvedOptions() {
			return { locale: this.#locale, style: this.#style, numeric: this.#numeric, numberingSystem: this.#numbers.resolvedOptions().numberingSystem };
		}

		// A line of a narrow form that is as the short one is only there once, and so on.
		#find(rest: string): string | undefined {
			for (let k = widths.indexOf(this.#style); k >= 0; k--) {
				const found = find(this.#locale, `r.${widths[k][0]}.${rest}`);

				if (found !== undefined)
					return found;
			}
		}

		// The number, the pattern, where the number is in it, and the unit. A word such as "yesterday" has no place for one.
		#pick(value: any, given: any): [number, string, number, string] {
			value = +value;
			given = `${given}`;
			const unit = given.endsWith("s") ? given.slice(0, -1) : given;

			if (!units.includes(unit))
				throw new RangeError(`Invalid unit argument '${given}'`);

			if (!Number.isFinite(value))
				throw new RangeError("Value need to be finite number for Intl.RelativeTimeFormat");

			const word = this.#numeric === "auto" ? labelled(this.#find(unit), String(value)) : undefined;

			if (word !== undefined)
				return [value, word, -1, unit];

			const size = Math.abs(value), forms = this.#find(unit + (value < 0 || Object.is(value, -0) ? ".past" : ".future"));
			const pattern = (labelled(forms, this.#plurals.select(size)) ?? labelled(forms, "other"))!;
			return [size, pattern, pattern.indexOf("{0}"), unit];
		}
	}

	Object.defineProperty(RelativeTimeFormat.prototype, Symbol.toStringTag, { value: "Intl.RelativeTimeFormat", configurable: true });
	return { RelativeTimeFormat };
}
