// Intl.Collator and localeCompare: the Unicode Collation Algorithm (https://www.unicode.org/reports/tr10/) with sort.txt and the rules of the languages, whose form ../README.md describes. The same as ../LetterOrder.cs, ../LetterForms.cs and
// ../Collator.cs. A letter is one number, its weight: ((primary * 2^14 + secondary) * 2^11 + tertiary) * 4 + 0 for a small letter, 2 for a capital and 1 for both, as "Ch". A mark has the primary 0.
(own: Own) => {
	"use strict";
	const { find, looseOptions, option, replace, localesOf, resolve, typeOption, matchers, sortText } = own;
	const Primary = 2 ** 27, Secondary = 2 ** 13, Common = 32 * 32, Small = 2 * 64; // the usual secondary and tertiary weight. Weights of the table have 31 places between them for the rules, and 63
	const weight = (primary: number, secondary: number, tertiary: number, letterCase: number) => ((primary * 2 ** 14 + secondary) * 2 ** 11 + tertiary) * 4 + letterCase;
	const secondaryOf = (w: number) => Math.floor(w / Secondary) % 2 ** 14, tertiaryOf = (w: number) => Math.floor(w / 4) % 2 ** 11;
	const withTertiary = (w: number, tertiary: number) => w - w % Secondary + tertiary * 4 + (isCapital(tertiary / 64) ? 2 : 0);
	const isCapital = (code: number) => code >= 8 && code <= 12 || code === 14 || code === 17 || code === 18 || code === 29;
	const caseOf = (text: string) => text === text.toLowerCase() ? 0 : text === text.toUpperCase() ? 2 : 1;
	const valueOf = (code: string) => parseInt(code, 32), Han = 0x50000, Others = 0x400000;

	// What a character is: its weight, or when it has several or begins something longer, all of them.
	type Special = { weights?: number[], more: [string, number[]][] }; // the longest text first, without the character
	type Slot = number | Special;

	// ---- the order of one set of rules ----

	class Order {
		pages: Slot[][] = []; // by the upper and the lower half of a code
		afterMarks = 0; // punctuation ends here
		firstDigit = 0; numbers = 0; emoji = 0; han = 0;
		isBackwards = false; isShifted = false;
		same: number[][] = []; // characters that are as the usual form, from one code to another: １ as 1

		constructor(rules: string) {
			const options = /^(\[(?!before)[^\]]*\])*/.exec(rules)![0], order = /\[reorder ([^\]]*)\]/.exec(options)?.[1].split(" ") ?? [];
			this.isBackwards = options.includes("[backwards 2]");
			this.isShifted = options.includes("[alternate shifted]");
			this.same = (/\[same ([^\]]*)\]/.exec(options)?.[1].split(" ") ?? []).map(range => range.split("-").map(code => parseInt(code, 16)));
			this.read(order, options.includes("[kana]"));
			rules.slice(options.length).split("&").slice(1).forEach(rule => this.change(rule));
		}

		read(order: string[], isOneKana: boolean) {
			const parts = new Map<string, string>();

			for (const part of sortText!.slice(sortText!.indexOf("\n[")).split("\n[").slice(1))
				parts.set(part.slice(0, part.indexOf("]")), part.slice(part.indexOf("\n") + 1).replace(/\n+$/, ""));

			const usual = ["space", "punctuation", "symbol", "currency", "digit"], scripts = [...parts.keys()].filter(name => /^[A-Z]/.test(name)).concat("Hani");
			let primary = 64;

			for (const group of [...usual, ...order.filter(name => scripts.includes(name)), ...scripts.filter(name => !order.includes(name))]) {
				if (group === "Hani") {
					this.han = primary;
					primary += Han;
					continue;
				}

				if (group === "digit") { // numbers of several digits come before the digits
					this.numbers = primary;
					this.firstDigit = primary += 4096;
				}

				for (const word of parts.get(group)!.split(" ")) {
					const range = /^(\\....|.)-(\\....|.)$/.exec(word);

					if (range)
						for (let code = plain(range[1]).charCodeAt(0); code <= plain(range[2]).charCodeAt(0); code++, primary += 64)
							this.put(String.fromCharCode(code), [weight(primary, Common, Small, 0)]);
					else {
						this.word(word, primary, Common, group === "Kana" && isOneKana);
						primary += 64;
					}
				}

				if (group === "punctuation")
					this.afterMarks = primary;
				else if (group === "symbol") // room for the pictures, which the file does not have
					this.emoji = primary, primary += 4096;
			}

			for (const mark of parts.get("marks")!.split(" "))
				this.word(mark.slice(mark.indexOf("=") + 1), 0, parseInt(mark, 16) * 32, false);

			for (const text of listed(parts.get("nothing")!))
				this.put(text, [0]);

			for (const line of parts.get("as")!.split(" ")) {
				const at = line.indexOf("=", 1), weights: number[] = [], text = plain(line.slice(0, at).replace(/^\{|\}$/g, "")), isSame = this.isSame(text);

				for (const piece of line.slice(at + 1).split("|")) {
					const tertiary = valueOf(piece[0]) * 64;

					for (const [text, several = text] of piece.slice(1).matchAll(/~.|\{([^}]*)\}|\\....|./g))
						weights.push(...text[0] === "~" ? [weight(0, (0x11f + +text[1]) * 32, tertiary, 0)] : this.weightsOf(plain(several), true).map(w => isSame ? w : withTertiary(w, tertiary)));
				}

				this.put(text, weights);
			}
		}

		// "aA|3ａ|4ⓐ"
		word(word: string, primary: number, secondary: number, isOneKana: boolean) {
			word.split("|").forEach((piece, k) => {
				const texts = [...(k ? piece.slice(1) : piece).matchAll(/\{([^}]*)\}|\\....|./g)].map(m => plain(m[1] ?? m[0]));
				const code = k ? valueOf(piece[0]) : 2;

				texts.forEach((text, n) => {
					const now = !k && n ? 8 : isOneKana && code > 14 && code < 19 ? code < 17 ? 13 : 14 : !this.isSame(text) ? code : isCapital(code) && code !== 18 ? 8 : 2;
					this.put(text, [weight(primary, secondary, now * 64, primary && isCapital(now) ? 2 : 0)]);
				});
			});
		}

		isSame(text: string) { return this.same.some(([from, to = from]) => text.charCodeAt(0) >= from && text.charCodeAt(0) <= to); }

		put(text: string, weights: number[]) {
			const code = text.charCodeAt(0), page = this.pages[code >> 8] ??= [], old = page[code & 255];

			if (text.length === 1 && (typeof old !== "object")) {
				page[code & 255] = weights.length === 1 ? weights[0] : { weights, more: [] };
				return;
			}

			const special: Special = typeof old === "object" ? old : page[code & 255] = { weights: old === undefined ? undefined : [old], more: [] };

			if (text.length === 1)
				special.weights = weights;
			else {
				const rest = text.slice(1), at = special.more.findIndex(([other]) => other === rest);

				if (at >= 0)
					special.more[at][1] = weights;
				else {
					special.more.push([rest, weights]);
					special.more.sort((a, b) => b[0].length - a[0].length);
				}
			}
		}

		// "[before 1]i<ı<<<I": what comes behind a letter, or right before it.
		change(rule: string) {
			const [, before, anchor, list] = /^(?:\[before (.)\])?(\[[^\]]*\]|[^<=]+)(.*)$/.exec(rule)!;
			let now = anchor[0] === "[" ? [weight(0, 0, 31 * 64, 0)] : this.weightsOf(partsOf(anchor), true), isFirst = true;

			for (const [, sign, given] of list.matchAll(/(<+|=)([^<=]+)/g)) {
				const level = sign === "=" ? 0 : sign.length, bar = given.indexOf("|"), text = bar < 0 ? given : given.slice(0, bar);

				if (level) {
					let last = now.length - 1;

					while (last > 0 && (level === 1 && now[last] < Primary || level === 2 && now[last] < Secondary))
						last--;

					const w = now[last], step = isFirst && before ? -31 : 1, primary = Math.floor(w / Primary);
					now = [...now.slice(0, last), level === 1 ? weight(primary + step, Common, Small, 0) : level === 2 ? weight(primary, secondaryOf(w) + step, Small, 0) : weight(primary, secondaryOf(w), tertiaryOf(w) + step, 0)];
					isFirst = false;
				}

				if (bar < 0)
					this.putAll(text, now.map(w => w >= Primary ? w - w % 4 + caseOf(text) : w));
				else // "カキ|ー": the mark behind each of these
					for (const letter of text)
						this.putAll(letter + given.slice(bar + 1), [...this.weightsOf(letter), ...now]);
			}
		}

		// As it is and in its parts, since a text can have both.
		putAll(text: string, weights: number[]) {
			const parts = partsOf(text);
			this.put(text, weights);

			if (parts !== text)
				this.put(parts, weights);
		}

		// What the table does not have.
		missing(text: string): Slot {
			const code = text.codePointAt(0)!, parts = partsOf(text), isHan = code >= 0x4e00 && code < 0xa000 || code >= 0xfa0e && code < 0xfa2a;
			const weights = parts !== text ? this.weightsOf(parts, true)
				: [weight(code >= 0x1f000 && code < 0x1fc00 ? this.emoji + code - 0x1f000 : isHan ? this.han + code : code >= 0x3400 && code < 0x4dc0 || code >= 0x20000 && code < 0x40000 ? this.han + 0x10000 + code : Others + code, Common, Small, 0)];
			return weights.length === 1 ? weights[0] : { weights, more: [] };
		}

		slotAt(text: string, k: number): Slot {
			const code = text.charCodeAt(k), page = this.pages[code >> 8] ??= [];
			return page[code & 255] ??= this.missing(text[k]);
		}

		// isParts: the text is in its normal form, NFD. isNumeric: digits are numbers.
		weightsOf(text: string, isParts = false, isNumeric = false): number[] {
			const all: number[] = [], length = text.length, zero = this.firstDigit, digit = (w: Slot) => typeof w === "number" && w >= zero * Primary && w < (zero + 640) * Primary && tertiaryOf(w) < 256 ? Math.floor(w / Primary - zero) / 64 : -1; // but ²

			for (let k = 0; k < length; k++) {
				const code = text.charCodeAt(k);

				if (code >= 0xd800 && code < 0xdc00 && k + 1 < length && text.codePointAt(k)! > 0xffff) {
					const slot = this.missing(text.slice(k, ++k + 1));
					typeof slot === "number" ? all.push(slot) : all.push(...slot.weights!);
					continue;
				}

				const slot = this.slotAt(text, k);

				if (typeof slot === "number") {
					// A mark: from now on in the normal form, in which marks have their order.
					if (slot < Primary && slot && !isParts && code >= 0x300) {
						const parts = partsOf(text);

						if (parts !== text)
							return this.weightsOf(parts, true, isNumeric);

						isParts = true;
					}

					if (isNumeric && digit(slot) >= 0)
						k = this.number(text, k, digit, all);
					else if (code >= 0xe40 && code <= 0xe44 && k + 1 < length && text.charCodeAt(k + 1) >= 0xe01 && text.charCodeAt(k + 1) <= 0xe2e) // vowels of Thai that stand before their letter
						all.push(this.slotAt(text, ++k) as number, slot);
					else if (slot)
						all.push(slot);

					continue;
				}

				let found = slot.weights, end = k + 1;

				for (const [rest, weights] of slot.more)
					if (text.startsWith(rest, k + 1)) {
						found = weights;
						end += rest.length;
						break;
					}

				// Marks that belong to it with others between them: a + cedilla + ring is å with a cedilla. Those between must be of another class.
				if (slot.more.length)
					for (let at = end; at < length && this.isMark(text, at); at++) {
						const longer = slot.more.find(([rest]) => rest === text.slice(k + 1, end) + text[at]);

						if (longer && (at === end || classOf(text[at - 1]) !== classOf(text[at]))) {
							found = longer[1];
							text = text.slice(0, end) + text[at] + text.slice(end, at) + text.slice(at + 1);
							end++;
						}
					}

				if (!found) {
					const alone = this.missing(text[k]);
					found = slot.weights = typeof alone === "number" ? [alone] : alone.weights!;
				}

				for (const w of found)
					if (w)
						all.push(w);

				k = end - 1;
			}

			return all;
		}

		isMark(text: string, k: number) {
			const slot = this.slotAt(text, k), w = typeof slot === "number" ? slot : slot.weights?.[0] ?? 1;
			return w > 0 && w < Primary;
		}

		// 10 after 9: first how long it is, then three digits at a time.
		number(text: string, k: number, digit: (w: Slot) => number, all: number[]): number {
			let digits = "", end = k;

			for (let value; end < text.length && (value = digit(this.slotAt(text, end))) >= 0; end++)
				digits += value;

			digits = digits.replace(/^0+/, "");
			all.push(weight(this.numbers + Math.min(digits.length, 3000), Common, Small, 0));

			for (let at = 0; at < digits.length; at += 3)
				all.push(weight(this.numbers + 1 + +digits.slice(at, at + 3).padEnd(3, "0"), Common, Small, 0));

			return end - 1;
		}
	}

	const plain = (text: string) => text.replace(/\\(....)/g, (_, hex) => String.fromCharCode(parseInt(hex, 16)));

	const listed = (text: string) => [...text.matchAll(/(\\....|.)(?:-(\\....|.))?/g)].flatMap(([, from, to = from]) => {
		const first = plain(from).charCodeAt(0);
		return Array.from({ length: plain(to).charCodeAt(0) - first + 1 }, (_, k) => String.fromCharCode(first + k));
	});

	// ---- the normal form, NFD: letters in their parts, and marks in the order of their classes. Not by normalize, which does nothing on a .NET without its data about cultures ----

	const composed = new Map<string, string>(), markClasses = new Map<string, number>();

	const readForms = () => {
		const line = (name: string) => sortText!.slice(sortText!.indexOf(`\n[${name}]\n`) + name.length + 4).split("\n", 1)[0].split(" ");

		for (const group of line("composed")) {
			const all = plain(group), mark = all[0] === "=" ? "" : all[0];

			for (let k = 1; k < all.length; k += 2)
				composed.set(all[k], all[k + 1] + mark);
		}

		line("classes").forEach((group, k) => listed(group).forEach(mark => markClasses.set(mark, k + 1)));
	};

	const classOf = (c: string) => markClasses.get(c) ?? 0;

	const partsOf = (text: string): string => {
		let out = "", isMarked = false;

		for (const c of text) {
			const code = c.charCodeAt(0);
			let part = c;

			if (code >= 0xac00 && code < 0xd7a4) {
				const n = code - 0xac00;
				part = String.fromCharCode(0x1100 + Math.floor(n / 588), 0x1161 + Math.floor(n % 588 / 28), ...n % 28 ? [0x11a7 + n % 28] : []);
			}
			else
				for (let found; code >= 0xc0 && (found = composed.get(part[0])); )
					part = found + part.slice(1);

			isMarked ||= part.length > 1 || code >= 0x300 && classOf(c) > 0;
			out += part;
		}

		if (!isMarked)
			return out;

		// Marks in the order of their classes, and those of one class as they were.
		const all = [...out];

		for (let from = 0, end = 0; from < all.length; from = end + 1) {
			for (end = from; end < all.length && classOf(all[end]); end++);

			if (end > from + 1)
				all.slice(from, end).sort((a, b) => classOf(a) - classOf(b)).forEach((mark, k) => all[from + k] = mark);
		}

		return all.join("");
	};

	// ---- comparing ----

	const orders = new Map<string, Order>(), sensitivities = ["base", "accent", "case", "variant"], firsts = ["upper", "lower", "false"];

	class Comparer {
		locale = ""; usage = "sort"; sensitivity = "variant"; ignorePunctuation = false; collation = "default"; numeric = false; caseFirst = "false"; order!: Order;
		kept = new Map<string, number[]>(); // to sort is to ask for the same texts again and again

		weightsOf(text: string): number[] {
			let all = this.kept.get(text);

			if (!all) {
				all = this.order.weightsOf(text, false, this.numeric);

				// Punctuation does not count, and neither do marks on it.
				if (this.ignorePunctuation) {
					const limit = this.order.afterMarks * Primary;
					let isOut = false;
					all = all.filter(w => !(isOut = w < limit && (w >= Primary || isOut)));
				}

				if (this.kept.size >= 1000)
					this.kept.clear();

				if (text.length < 200)
					this.kept.set(text, all);
			}

			return all;
		}

		compare(a: string, b: string): number {
			if (a === b)
				return 0;

			const x = this.weightsOf(a), y = this.weightsOf(b), sensitivity = this.sensitivity;

			for (let i = 0, j = 0; ;) {
				let v = 0, w = 0;

				while (i < x.length && (v = x[i++]) < Primary)
					v = 0;

				while (j < y.length && (w = y[j++]) < Primary)
					w = 0;

				v = Math.floor(v / Primary);
				w = Math.floor(w / Primary);

				if (v !== w)
					return v < w ? -1 : 1;

				if (!v)
					break;
			}

			if (sensitivity === "base")
				return 0;

			const first = this.caseFirst, byCase = (w: number) => first === "upper" ? 2 - w % 4 : w % 4;

			if (sensitivity === "case")
				return byLevel(x, y, w => w < Primary ? 0 : 1 + byCase(w));

			const bySecondary = this.order.isBackwards ? byLevel([...x].reverse(), [...y].reverse(), secondaryOf) : byLevel(x, y, secondaryOf);
			return bySecondary || sensitivity === "accent" ? bySecondary : byLevel(x, y, first === "false" ? tertiaryOf : w => tertiaryOf(w) && tertiaryOf(w) + 2048 * (w < Primary ? 3 : byCase(w)));
		}
	}

	// The first place where the two are not the same at one level. What has nothing there does not count.
	const byLevel = (x: number[], y: number[], level: (w: number) => number) => {
		for (let i = 0, j = 0; ;) {
			let v = 0, w = 0;

			while (i < x.length && !v)
				v = level(x[i++]);

			while (j < y.length && !w)
				w = level(y[j++]);

			if (v !== w)
				return v < w ? -1 : 1;

			if (!v)
				return 0;
		}
	};

	const create = (locales: any, given: any): Comparer => {
		const requested = localesOf(locales), options = looseOptions(given), c = new Comparer();
		c.usage = option(options, "usage", ["sort", "search"], "sort")!;
		option(options, "localeMatcher", matchers);
		const collation = typeOption(options, "collation", "co"), numeric = options.numeric, caseFirst = option(options, "caseFirst", firsts);
		const { data, locale, values } = resolve(requested, {
			co: [collation, () => "default", (data: string, value: string) => c.usage === "sort" && value !== "search" && find(data, "sort." + value) !== undefined],
			kf: [caseFirst, () => "false", (_: string, value: string) => firsts.includes(value)], kn: [numeric === undefined ? undefined : String(!!numeric), () => "false", (_: string, value: string) => value === "true" || value === "false"]
		});

		if (sortText === undefined)
			throw new RangeError("Intl.Collator needs the order of the letters: add the file sort.txt to the game");

		c.locale = locale;
		c.collation = values[0]!;
		c.caseFirst = values[1]!;
		c.numeric = values[2] === "true";
		const rules = (c.usage === "search" ? find(data, "sort.search") : c.collation === "default" ? undefined : find(data, "sort." + c.collation)) ?? find(data, "sort") ?? "";
		let order = orders.get(rules);

		if (!composed.size)
			readForms();

		if (!order)
			orders.set(rules, order = new Order(rules));

		c.order = order;
		c.sensitivity = option(options, "sensitivity", sensitivities, "variant")!;
		c.ignorePunctuation = options.ignorePunctuation === undefined ? order.isShifted : !!options.ignorePunctuation;
		return c;
	};

	class Methods {
		resolvedOptions() {
			const { locale, usage, sensitivity, ignorePunctuation, collation, numeric, caseFirst } = collator.of(this, "resolvedOptions");
			return { locale, usage, sensitivity, ignorePunctuation, collation, numeric, caseFirst };
		}

		get compare() {
			const c = collator.of(this, "compare");

			if (!c.bound)
				Object.defineProperty(c.bound = (x: any, y: any) => c.compare(`${x}`, `${y}`), "name", { value: "" });

			return c.bound;
		}
	}

	const collator = own.legacy<Comparer & { bound?: Function }>("Collator", create, Methods);
	let last: Comparer | undefined, lastLocale: any; // of localeCompare without options: a game sorts many names in one language

	if (sortText !== undefined)
		replace(String.prototype, {
			localeCompare(this: any, that: any, locales: any = undefined, options: any = undefined) {
				if (this === undefined || this === null)
					throw new TypeError("String.prototype.localeCompare called on null or undefined");

				const a = `${this}`, b = `${that}`;

				if (options !== undefined || locales !== undefined && typeof locales !== "string")
					return create(locales, options).compare(a, b);

				if (!last || lastLocale !== locales)
					last = create(locales, undefined), lastLocale = locales;

				return last.compare(a, b);
			}
		});

	return { Collator: collator.type };
}
