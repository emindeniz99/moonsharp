// JsIntl 1 script
// Intl.RelativeTimeFormat: "in 3 days", "yesterday". The same as ../RelativeTimeFormat.cs, and on Intl.NumberFormat and Intl.PluralRules, whoever made them.
(own: Own) => {
	"use strict";
	const { findWide, looseOptions, option, labelled, finish, widths, matchers } = own;
	const numerics = ["always", "auto"], units = ["second", "minute", "hour", "day", "week", "month", "quarter", "year"];

	class RelativeTimeFormat {
		#locale: string;
		#style: string;
		#numeric: string;
		#numbers: Intl.NumberFormat;
		#plurals: Intl.PluralRules;

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = Intl.getCanonicalLocales(locales);
			options = looseOptions(options);
			const localeMatcher = option(options, "localeMatcher", matchers, "best fit") as any, numberingSystem = option(options, "numberingSystem", undefined);
			this.#numbers = new Intl.NumberFormat(requested, { localeMatcher, numberingSystem });
			this.#locale = this.#numbers.resolvedOptions().locale;
			this.#style = option(options, "style", widths, "long")!;
			this.#numeric = option(options, "numeric", numerics, "always")!;
			this.#plurals = new Intl.PluralRules(this.#locale);
		}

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

		// The number, the pattern, where the number is in it, and the unit. A word such as "yesterday" has no place for one.
		#pick(value: any, given: any): [number, string, number, string] {
			value = +value;
			given = `${given}`;
			const unit = given.endsWith("s") ? given.slice(0, -1) : given;

			if (!units.includes(unit))
				throw new RangeError(`Invalid unit argument '${given}'`);

			if (!Number.isFinite(value))
				throw new RangeError("Value need to be finite number for Intl.RelativeTimeFormat");

			const word = this.#numeric === "auto" ? labelled(findWide(this.#locale, "r.", this.#style, unit), String(value)) : undefined;

			if (word !== undefined)
				return [value, word, -1, unit];

			const size = Math.abs(value), forms = findWide(this.#locale, "r.", this.#style, unit + (value < 0 || Object.is(value, -0) ? ".past" : ".future"));
			const pattern = (labelled(forms, this.#plurals.select(size)) ?? labelled(forms, "other"))!;
			return [size, pattern, pattern.indexOf("{0}"), unit];
		}
	}

	return { RelativeTimeFormat: finish(RelativeTimeFormat, "RelativeTimeFormat") };
}
