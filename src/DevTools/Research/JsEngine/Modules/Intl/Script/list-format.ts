// JsIntl 1 script
// Intl.ListFormat: "A, B, and C". The same as ../ListFormat.cs.
(own: Own) => {
	"use strict";
	const { findWide, strictOptions, option, finish, widths, matchers } = own;
	const types = ["conjunction", "disjunction", "unit"];

	class ListFormat {
		#locale: string;
		#type: string;
		#style: string;
		#between: string[]; // of two elements, after the first, in the middle and before the last

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = Intl.getCanonicalLocales(locales);
			options = strictOptions(options);
			option(options, "localeMatcher", matchers);
			this.#type = option(options, "type", types, "conjunction")!;
			this.#style = option(options, "style", widths, "long")!;
			this.#locale = new Intl.PluralRules(requested).resolvedOptions().locale;
			this.#between = findWide(this.#locale, "list.", this.#style, ["and", "or", "unit"][types.indexOf(this.#type)])!.split("|").map(pattern => pattern.slice(3, -3));
		}

		format(list: any) {
			let text = "";

			for (const p of this.#parts(list))
				text += p.value;

			return text;
		}

		formatToParts(list: any) { return this.#parts(list); }
		resolvedOptions() { return { locale: this.#locale, type: this.#type, style: this.#style }; }

		#parts(list: any) {
			const all: string[] = [], parts: { type: string, value: string }[] = [];

			for (const v of list ?? (list === undefined ? [] : list)) {
				if (typeof v !== "string")
					throw new TypeError(`Iterable yielded ${typeof v === "symbol" ? "a symbol" : v} which is not a string`);

				all.push(v);
			}

			const [two, start, middle, end] = this.#between;
			all.forEach((value, k) => {
				const between = k > 0 && this.#sound(all.length === 2 ? two : k === 1 ? start : k === all.length - 1 ? end : middle, value);

				if (between)
					parts.push({ type: "literal", value: between });

				parts.push({ type: "element", value });
			});
			return parts;
		}

		// In Spanish "y" is "e" before an i, and "o" is "u" before an o, also of ocho and once.
		#sound(between: string, next: string) {
			if (!this.#locale.startsWith("es"))
				return between;

			return between === " y " && /^(i|hi($|[^ae]))/i.test(next) ? " e " : between === " o " && /^(o|ho|8|11($| ))/i.test(next) ? " u " : between;
		}
	}

	return { ListFormat: finish(ListFormat, "ListFormat") };
}
