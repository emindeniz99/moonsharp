// Intl.Segmenter: letters as people count them, and words, by https://www.unicode.org/reports/tr29/ and segments.txt, whose form ../README.md describes. The same as ../Segmenter.cs.
(own: Own) => {
	"use strict";
	const { finish, strictOptions, option, localesOf, resolve, matchers, segmentsText } = own;
	const starts: number[] = [], letterKinds: string[] = [], wordKinds: string[] = []; // the first character of each range, and its classes

	const readKinds = () => {
		const ranges: [number, number, string][] = [];

		for (const line of segmentsText!.split(/\r?\n/).slice(3))
			for (const range of line ? line.slice(3).split(" ") : []) {
				const [first, last = first] = range.split("-");
				ranges.push([parseInt(first, 16), parseInt(last, 16), line]);
			}

		const add = (start: number, kinds: string) => { starts.push(start); letterKinds.push(kinds[0]); wordKinds.push(kinds[1]); };
		let end = 0;

		for (const [first, last, kinds] of ranges.sort((a, b) => a[0] - b[0])) {
			if (first > end) // characters of no class
				add(end, "--");

			add(first, kinds);
			end = last + 1;
		}

		add(end, "--");
	};

	const rangeOf = (c: number) => {
		let low = 0, high = starts.length;

		while (high - low > 1) {
			const middle = low + high >> 1;

			if (starts[middle] <= c)
				low = middle;
			else
				high = middle;
		}

		return low;
	};

	// Syllables of Hangul: with a last sound, and without.
	const letterOf = (c: number) => c >= 32 && c < 127 ? "-" : c >= 0xac00 && c < 0xd7a4 ? (c - 0xac00) % 28 ? "t" : "v" : letterKinds[rangeOf(c)];
	const wordOf = (c: number) => (c | 32) >= 97 && (c | 32) <= 122 ? "A" : wordKinds[rangeOf(c)];
	const lengthOf = (c: number) => c > 0xffff ? 2 : 1;

	// ---- letters as people count them ----

	const isControl = (c: string) => c === "C" || c === "R" || c === "N", isMark = (c: string) => c === "E" || c === "e" || c === "I" || c === "J";
	const isSyllable = (a: string, b: string) => a === "L" ? b === "L" || b === "V" || b === "v" || b === "t" : a === "v" || a === "V" ? b === "V" || b === "T" : (a === "t" || a === "T") && b === "T";

	const endOfLetter = (s: string, at: number) => {
		let c = s.codePointAt(at)!, end = at + lengthOf(c), before = letterOf(c), now = before, flags = 0, picture = 0, joined = 0; // 1 behind a picture and its marks, or a letter of India, and 2 when the sign that joins the next came

		for (; ; before = now) {
			picture = now === "X" ? 1 : picture !== 1 || !isMark(now) ? 0 : now === "J" ? 2 : 1;
			joined = now === "K" ? 1 : now === "I" ? joined && 2 : now === "E" || now === "J" ? joined : 0;
			flags = now === "F" ? flags + 1 : 0;

			if (end === s.length)
				return end;

			now = letterOf(c = s.codePointAt(end)!);

			if (isControl(before) || isControl(now) ? before !== "R" || now !== "N" : !(isMark(now) || now === "S" || before === "P" || now === "K" && joined === 2 || now === "X" && picture === 2 || now === "F" && flags % 2 === 1 || isSyllable(before, now)))
				return end;

			end += lengthOf(c);
		}
	};

	// ---- words ----

	const isLetter = (c: string) => c === "A" || c === "H", isWord = (c: string) => isLetter(c) || c === "0" || c === "K" || c === "G" || c === "W" || c === "T";
	const canHaveLine = (c: string) => c === "_" || c === "K" || c === "0" || isLetter(c);
	const isOneWord = (a: string, b: string) => a === "_" || b === "_" ? canHaveLine(a) && canHaveLine(b) : (isLetter(a) || a === "0") && (isLetter(b) || b === "0") || a === b && (a === "K" || a === "G" || a === "T");
	const isBetween = (a: string, sign: string, b: string) => isLetter(a) && isLetter(b) && (sign === "L" || sign === "B" || sign === "Q" || sign === "D" && a === "H" && b === "H") || a === "0" && b === "0" && (sign === "M" || sign === "B" || sign === "Q");

	const endOfWord = (s: string, at: number): [number, boolean] => {
		let c = s.codePointAt(at)!, end = at + lengthOf(c), before = wordOf(c), isAny = isWord(before);

		if (before === "N")
			return [c === 13 && s[end] === "\n" ? end + 1 : end, false];

		for (let isJoiner = c === 0x200d, isDirect = true, flags = before === "F" ? 1 : 0; end < s.length;) {
			c = s.codePointAt(end)!;
			let now = wordOf(c), next = end + lengthOf(c);

			if (now === "N")
				break;

			if (now === "E") { // marks belong to what is before them
				isJoiner = c === 0x200d;
				isDirect = false;
				end = next;
				continue;
			}

			if (!(isJoiner && letterOf(c) === "X" || now === "S" && before === "S" && isDirect || now === "F" && flags % 2 === 1 || isOneWord(before, now) && (now !== "G" || isDirect))) {
				// "can't", "3.14": a sign with the same on both sides.
				let after = next, then = "E";

				while (then === "E" && after < s.length) {
					const c = s.codePointAt(after)!;
					then = wordOf(c);
					after += lengthOf(c);
				}

				if (isBetween(before, now, then))
					now = then, next = after;
				else if (before !== "H" || now !== "Q")
					break;
			}

			flags = now === "F" ? flags + 1 : 0;
			isAny ||= isWord(now) || now === "_" && before === "_"; // also __, as in ICU
			isDirect = true;
			isJoiner = false;
			before = now;
			end = next;
		}

		return [end, isAny];
	};

	// ---- the classes ----

	type Segment = { segment: string, index: number, input: string, isWordLike?: boolean };
	type Behind = { text: string, isWords: boolean, last: number }; // last: where the segment begins that was asked for last, since most scripts go forward
	const behind = new WeakMap<object, Behind>(), iterators = new WeakMap<object, { of: Behind, at: number }>();

	const segmentAt = ({ text, isWords }: Behind, index: number): Segment => {
		if (!isWords)
			return { segment: text.slice(index, endOfLetter(text, index)), index, input: text };

		const [end, isWordLike] = endOfWord(text, index);
		return { segment: text.slice(index, end), index, input: text, isWordLike };
	};

	// A place at or before at where both kinds always divide.
	const safeBefore = (s: string, at: number) => {
		for (; at > 0; at--) {
			const before = s.charCodeAt(at - 1), c = s.charCodeAt(at);

			if (before === 10 || before === 32 && (c >= 48 && c < 58 || (c | 32) >= 97 && (c | 32) <= 122))
				break;
		}

		return at;
	};

	const ofSegments = {
		containing(given: any) {
			const self = behind.get(this);

			if (!self)
				throw new TypeError("Method Intl.Segments.prototype.containing called on incompatible receiver");

			const index = Math.trunc(+given) || 0;

			if (index < 0 || index >= self.text.length)
				return undefined;

			for (let at = self.last <= index ? Math.max(safeBefore(self.text, index), self.last) : safeBefore(self.text, index); ;) {
				const found = segmentAt(self, at), end = at + found.segment.length;

				if (end > index) {
					self.last = at;
					return found;
				}

				at = end;
			}
		},

		[Symbol.iterator]() {
			const self = behind.get(this);

			if (!self)
				throw new TypeError("Method Intl.Segments.prototype[Symbol.iterator] called on incompatible receiver");

			const made = Object.create(ofIterators);
			iterators.set(made, { of: self, at: 0 });
			return made;
		}
	};

	const ofIterators = Object.create(Object.getPrototypeOf(Object.getPrototypeOf([][Symbol.iterator]())), {
		next: {
			value: {
				next(this: any) {
					const self = iterators.get(this);

					if (!self)
						throw new TypeError("Method Segmenter String Iterator.prototype.next called on incompatible receiver");

					if (self.at >= self.of.text.length)
						return { value: undefined, done: true };

					const value = segmentAt(self.of, self.at);
					self.at += value.segment.length;
					return { value, done: false };
				}
			}.next, writable: true, configurable: true
		},
		[Symbol.toStringTag]: { value: "Segmenter String Iterator", configurable: true }
	});

	for (const name of ["containing", Symbol.iterator] as (keyof typeof ofSegments)[])
		Object.defineProperty(ofSegments, name, { enumerable: false });

	class Segmenter {
		#locale: string;
		#granularity: string;

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = localesOf(locales);
			options = strictOptions(options);
			option(options, "localeMatcher", matchers);
			this.#granularity = option(options, "granularity", ["grapheme", "word", "sentence"], "grapheme")!;

			if (this.#granularity === "sentence")
				throw new RangeError("Intl.Segmenter of this module does not find sentences");

			if (segmentsText === undefined)
				throw new RangeError("Intl.Segmenter needs the kinds of characters: add the file segments.txt to the game");

			if (!starts.length)
				readKinds();

			this.#locale = resolve(requested).locale;
		}

		resolvedOptions() { return { locale: this.#locale, granularity: this.#granularity }; }

		segment(given: any) {
			const isWords = this.#granularity === "word", made = Object.create(ofSegments);
			behind.set(made, { text: `${given}`, isWords, last: 0 });
			return made;
		}
	}

	return { Segmenter: finish(Segmenter, "Segmenter") };
}
