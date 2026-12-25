// JsIntl 1 script
// Intl.RelativeTimeFormat: "in 3 days", "yesterday". The same as ../RelativeTimeFormat.cs.
(own: Own) => {
	"use strict";
	const { findWide, looseOptions, option, labelled, finish, widths, matchers, localesOf, typeOption, resolve, systems, Digits, NumberFormatter } = own;
	const numerics = ["always", "auto"], units = ["second", "minute", "hour", "day", "week", "month", "quarter", "year"];

	class RelativeTimeFormat {
		#locale: string;
		#style: string;
		#numeric: string;
		#numbers: any;

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = localesOf(locales);
			options = looseOptions(options);
			option(options, "localeMatcher", matchers);
			const { data, locale, values } = resolve(requested, systems(typeOption(options, "numberingSystem", "nu")));
			this.#locale = locale;
			this.#numbers = new NumberFormatter(data, values[0]!).prepare();
			this.#style = option(options, "style", widths, "long")!;
			this.#numeric = option(options, "numeric", numerics, "always")!;
		}

		format(value: any, unit: any) {
			const [size, pattern, place] = this.#pick(value, unit);
			return place < 0 ? pattern : pattern.slice(0, place) + this.#numbers.text(Digits.of(size)) + pattern.slice(place + 3);
		}

		formatToParts(value: any, unit: any) {
			const [size, pattern, place, one] = this.#pick(value, unit), literal = (value: string) => value ? [{ type: "literal", value }] : [];
			return place < 0 ? literal(pattern) : [...literal(pattern.slice(0, place)), ...this.#numbers.format(Digits.of(size)).map((p: Part) => ({ type: p.type, value: p.value, unit: one })), ...literal(pattern.slice(place + 3))];
		}

		resolvedOptions() {
			return { locale: this.#locale, style: this.#style, numeric: this.#numeric, numberingSystem: this.#numbers.system };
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
			const pattern = (labelled(forms, this.#numbers.categoryOf(size)) ?? labelled(forms, "other"))!;
			return [size, pattern, pattern.indexOf("{0}"), unit];
		}
	}

	return { RelativeTimeFormat: finish(RelativeTimeFormat, "RelativeTimeFormat") };
}
