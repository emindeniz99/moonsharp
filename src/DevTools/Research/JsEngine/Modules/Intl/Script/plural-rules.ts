// JsIntl 1 script
// Intl.PluralRules. The same as ../PluralFormat.cs.
(own: Own) => {
	"use strict";
	const { looseOptions, option, localesOf, resolve, finish, Digits, DigitOptions, NumberFormatter, PluralRules: Rules, rangeForm, categories, notations, displays, matchers } = own;

	class PluralRules {
		#locale: string;
		#type: string;
		#display: string;
		#options: any;
		#rules: any;
		#compact: any; // for notation: "compact", which has to find the exponent

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = localesOf(locales), digits = new DigitOptions();
			options = looseOptions(options);
			option(options, "localeMatcher", matchers);
			this.#type = option(options, "type", ["cardinal", "ordinal"], "cardinal")!;
			digits.notation = option(options, "notation", notations, "standard")!;
			this.#display = option(options, "compactDisplay", displays, "short")!;
			digits.setDigits(options, 0, 3);
			this.#locale = resolve(requested).locale;
			this.#options = digits;
			this.#rules = Rules.of(this.#locale, this.#type === "ordinal");

			if (digits.notation !== "standard") {
				this.#compact = Object.assign(new NumberFormatter(this.#locale, "latn"), digits, { compactDisplay: this.#display });
				this.#compact.prepare();
			}
		}

		select(value: any) { return this.#select(Digits.of(+value)); }

		selectRange(start: any, end: any) {
			this.#locale; // before all else: is this one?

			if (start === undefined || end === undefined)
				throw new TypeError((start === undefined ? "start" : "end") + " is undefined");

			const a = Digits.of(+start), b = Digits.of(+end);

			if (a.isNaN || b.isNaN)
				throw new RangeError("Invalid argument: a range has no NaN");

			return rangeForm(this.#locale, this.#select(a), this.#select(b));
		}

		resolvedOptions() {
			const { notation } = this.#options, has = this.#rules.rules.map((r: any) => r[0]);
			return {
				locale: this.#locale, type: this.#type, notation, ...(notation === "compact" ? { compactDisplay: this.#display } : {}), ...this.#options.digitOptions(),
				pluralCategories: categories.filter((c: string) => c === "other" || has.includes(c)), ...this.#options.roundingOptions()
			};
		}

		#select(d: any): string {
			if (!d.isFinite)
				return "other";

			if (!this.#compact)
				return this.#rules.select(d.operands(this.#options.round(d), 0));

			const r = this.#compact.prepareNumber(d);
			return this.#rules.select(d.operands(r.decimals, r.exponent));
		}
	}

	return { PluralRules: finish(PluralRules, "PluralRules") };
}
