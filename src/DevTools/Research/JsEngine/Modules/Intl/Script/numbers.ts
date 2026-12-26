// Decimal digits, plural rules, and a number as text in one language. The same as ../Digits.cs, ../PluralRule.cs and ../NumberFormatter.cs.
(own: Own) => {
	"use strict";
	const { find, option, labelled, findWide, add, join } = own;
	type Operands = { n: number, i: number, v: number, w: number, f: number, t: number, e: number, c: number };
	type Rounded = { decimals: number, exponent: number, compact: string | undefined, sign: number, category: string | undefined };

	// ---- digits: 0.ddd * 10^point, without zeros at the ends. Zero has none. ----

	class Digits {
		digits = ""; point = 0; isNegative = false; isNaN = false; isInfinite = false;

		get isFinite() { return !this.isNaN && !this.isInfinite; }
		get isZero() { return !this.digits && this.isFinite; }
		// The power of ten of the first digit: 2 for 123. 0 for zero.
		get magnitude() { return this.digits ? this.point - 1 : 0; }

		static of(n: number) {
			const d = new Digits();
			d.isNegative = n < 0 || Object.is(n, -0);
			d.isNaN = n !== n;
			d.isInfinite = Math.abs(n) === Infinity;
			return d.isFinite ? d.read(String(Math.abs(n))) : d;
		}

		// Digits with a point and an exponent, without a sign.
		read(text: string) {
			let end = text.indexOf("e");
			end = end < 0 ? text.indexOf("E") : end;
			const mantissa = end < 0 ? text : text.slice(0, end), point = mantissa.indexOf(".");
			this.point = (point < 0 ? mantissa.length : point) + (end < 0 ? 0 : Math.max(-1e8, Math.min(+text.slice(end + 1), 1e8)));
			return this.trim(point < 0 ? mantissa : mantissa.slice(0, point) + mantissa.slice(point + 1));
		}

		trim(digits: string) {
			let zeros = 0, end = digits.length;

			while (digits[zeros] === "0")
				zeros++;

			while (end > zeros && digits[end - 1] === "0")
				end--;

			this.digits = digits.slice(zeros, end);
			this.point = this.digits ? this.point - zeros : 0;
			return this;
		}

		copy() { return Object.assign(new Digits(), this); }
		shift(by: number) { this.point += this.digits ? by : 0; }

		// The digits from 10^power down to 10^0 or the like, with zeros where there are none.
		slice(power: number, count: number) {
			const from = this.point - 1 - power;

			if (from >= 0 && from + count <= this.digits.length)
				return this.digits.slice(from, from + count);

			const before = Math.min(count, Math.max(0, -from));
			return ("0".repeat(before) + this.digits.slice(Math.max(from, 0), Math.max(from + count, 0))).padEnd(count, "0");
		}

		// To a multiple of increment * 10^power, where increment is 1, 2 or 5 with zeros, or 25 with them.
		round(power: number, increment: number, mode: string) {
			for (; increment % 10 === 0; increment /= 10)
				power++;

			const keep = this.point - power;

			if (!this.digits || !this.isFinite || increment === 1 && keep >= this.digits.length)
				return;

			const head = keep > 0 ? this.digits.slice(0, keep).padEnd(keep, "0") : "", tail = keep >= 0 ? this.digits.slice(keep) : "0"; // tail: 0.ddd of the last place that stays
			const last = +head.slice(-6), over = last % increment, isBelow = keep < 0; // so far above a multiple; below: everything is less than a tenth of the last place

			if (!over && !isBelow && !tail)
				return;

			// What is left against half of a step.
			const rest = isBelow || !tail ? -1 : tail === "5" ? 0 : tail > "5" ? 1 : -1, half = increment === 1 ? rest : increment === 2 ? (over === 1 ? (isBelow || tail ? 1 : 0) : -1) : Math.sign(over - (increment >> 1)) || rest;
			const isUp = mode === "ceil" || half === 0 && mode === "halfCeil" ? !this.isNegative : mode === "floor" || half === 0 && mode === "halfFloor" ? this.isNegative : mode === "expand" || mode !== "trunc" && (half > 0 || half === 0 && (mode === "halfExpand" || mode === "halfEven" && ((last - over) / increment & 1) === 1));
			const text = plus(head || "0", (isUp ? increment : 0) - over);
			this.point = power + text.length;
			this.trim(text);
		}

		// What a plural rule asks, when so many decimals are written behind the point and the number is this times 10^exponent.
		operands(decimals: number, exponent: number): Operands {
			const v = Math.max(0, decimals - exponent), e = Math.max(0, exponent), size = this.point + exponent, f = this.slice(-1 - exponent, v), t = f.replace(/0+$/, "");
			// No rule looks at more than the last six digits, but it can ask whether the number is a small one.
			const i = size > 0 ? +this.slice(Math.min(size, 15) - 1 - exponent, Math.min(size, 15)) + (size > 15 ? 1e15 : 0) : 0;
			return { n: t ? i + 0.5 : i, i, v, w: t.length, f: +f, t: +t, e, c: e };
		}
	}

	// A whole number in digits and a small one.
	const plus = (digits: string, n: number): string => {
		const sum = +digits.slice(-12) + n, head = digits.slice(0, -12);

		if (sum >= 1e12)
			return plus(head || "0", 1) + String(sum - 1e12).padStart(12, "0");

		return sum < 0 ? plus(head, -1) + String(sum + 1e12).padStart(12, "0") : head + String(sum).padStart(Math.min(digits.length, 12), "0");
	};

	// ---- how many digits a number gets, for NumberFormat and PluralRules ----

	const modes = ["ceil", "floor", "expand", "trunc", "halfCeil", "halfFloor", "halfExpand", "halfTrunc", "halfEven"], priorities = ["auto", "morePrecision", "lessPrecision"], increments = [1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 2500, 5000];

	const whole = (v: any, key: string, least: number, most: number, missing: any) => {
		if (v === undefined)
			return missing;

		v = +v;

		if (!(v >= least && v <= most))
			throw new RangeError(key + " value is out of range.");

		return Math.floor(v);
	};

	class DigitOptions {
		leastWhole = 1; leastDecimals = 0; mostDecimals = 3; leastDigits = 0; mostDigits = 0; hasDecimals = true; increment = 1; mode = "halfExpand"; priority = "auto"; zeros = "auto"; notation = "standard"; // leastDigits 0: they do not count

		// SetNumberFormatDigitOptions.
		setDigits(o: any, least: number, most: number) {
			this.leastWhole = whole(o.minimumIntegerDigits, "minimumIntegerDigits", 1, 21, 1);
			const decimals = [o.minimumFractionDigits, o.maximumFractionDigits], digits = [o.minimumSignificantDigits, o.maximumSignificantDigits];
			this.increment = whole(o.roundingIncrement, "roundingIncrement", 1, 5000, 1);

			if (!increments.includes(this.increment))
				throw new RangeError("roundingIncrement value is out of range.");

			this.mode = option(o, "roundingMode", modes, "halfExpand")!;
			this.priority = option(o, "roundingPriority", priorities, "auto")!;
			this.zeros = option(o, "trailingZeroDisplay", ["auto", "stripIfInteger"], "auto")!;

			if (this.increment !== 1)
				most = least;

			const hasDigits = digits.some(v => v !== undefined), hasDecimals = decimals.some(v => v !== undefined), needsDigits = this.priority !== "auto" || hasDigits;
			const needsDecimals = this.priority !== "auto" || !hasDigits && (hasDecimals || this.notation !== "compact");
			this.leastDigits = 1;
			this.mostDigits = 21;

			if (needsDigits && hasDigits) {
				this.leastDigits = whole(digits[0], "minimumSignificantDigits", 1, 21, 1);
				this.mostDigits = whole(digits[1], "maximumSignificantDigits", this.leastDigits, 21, 21);
			}

			if (needsDecimals && hasDecimals) {
				let from = whole(decimals[0], "minimumFractionDigits", 0, 100, undefined), to = whole(decimals[1], "maximumFractionDigits", 0, 100, undefined);

				if (from > to)
					throw new RangeError("maximumFractionDigits value is out of range.");

				from ??= Math.min(least, to);
				to ??= Math.max(most, from);
				least = from, most = to;
			}

			this.leastDecimals = least;
			this.mostDecimals = most;
			this.hasDecimals = needsDecimals;

			if (!needsDigits && !needsDecimals) {
				this.leastDecimals = this.mostDecimals = 0;
				this.leastDigits = 1;
				this.mostDigits = 2;
				this.hasDecimals = true;
				this.priority = "morePrecision";
			}
			else if (!needsDigits)
				this.leastDigits = 0;

			if (this.increment !== 1) {
				if (this.leastDigits)
					throw new TypeError("roundingIncrement value is invalid.");

				if (this.leastDecimals !== this.mostDecimals)
					throw new RangeError("roundingIncrement value is out of range.");
			}
		}

		// What resolvedOptions gives of them, in two parts.
		digitOptions() {
			return {
				minimumIntegerDigits: this.leastWhole, ...(this.hasDecimals ? { minimumFractionDigits: this.leastDecimals, maximumFractionDigits: this.mostDecimals } : {}),
				...(this.leastDigits ? { minimumSignificantDigits: this.leastDigits, maximumSignificantDigits: this.mostDigits } : {})
			};
		}

		roundingOptions() { return { roundingIncrement: this.increment, roundingMode: this.mode, roundingPriority: this.priority, trailingZeroDisplay: this.zeros }; }

		// Rounds, and says how many decimals are to be written.
		round(d: Digits): number {
			if (!d.isFinite)
				return 0;

			const visible = () => d.digits.length - d.point;
			let decimals: number;

			if (!this.leastDigits) {
				d.round(-this.mostDecimals, this.increment, this.mode);
				decimals = Math.max(this.leastDecimals, visible());
			}
			else if (!this.hasDecimals) {
				d.round(d.magnitude - this.mostDigits + 1, 1, this.mode);
				decimals = Math.max(this.leastDigits - 1 - d.magnitude, visible());
			}
			else {
				// The two ways to round, by the place of the last digit that each keeps.
				const byDecimals = -this.mostDecimals, before = d.magnitude, isMore = this.priority === "morePrecision";
				let byDigits = before - this.mostDigits + 1;
				d.round(isMore ? Math.min(byDecimals, byDigits) : Math.max(byDecimals, byDigits), 1, this.mode);

				if (!d.isZero && d.magnitude !== before && byDecimals === byDigits)
					byDigits++;

				decimals = Math.max(byDigits <= byDecimals === isMore ? this.leastDigits - 1 - d.magnitude : this.leastDecimals, visible());
			}

			return this.zeros !== "auto" && d.digits.length <= d.point || decimals < 0 ? 0 : decimals;
		}
	}

	// ---- plural rules: "n % 10 = 3..4 and n % 100 != 13,14 or v = 0", as CLDR writes them ----

	const categories = ["zero", "one", "two", "few", "many", "other"];
	type Relation = { letter: keyof Operands, by: number, wanted: boolean, ranges: number[][] };

	const rulesOf = (text: string): Relation[][] => text.split(" or ").map(all => all.split(" and ").map(relation => {
		const [, letter, by, not, list] = /^\s*(\w)\s*(?:%\s*(\d+)\s*)?(!?)=\s*(.*)$/.exec(relation)!;
		return { letter: letter as keyof Operands, by: +(by ?? Infinity), wanted: !not, ranges: list.split(",").map(range => { const [from, to = from] = range.split("..").map(Number); return [from, to]; }) };
	}));

	class PluralRules {
		static all = new Map<string, PluralRules>();
		rules: [string, Relation[][]][] = [];

		static of(data: string, isOrdinal: boolean) {
			const key = (isOrdinal ? "nth." : "one.") + data;
			let rules = PluralRules.all.get(key);

			if (!rules)
				PluralRules.all.set(key, rules = new PluralRules(data, isOrdinal ? "nth." : "one."));

			return rules;
		}

		constructor(data: string, kind: string) {
			for (const category of categories) {
				const rule = find(data, kind + category);

				if (rule !== undefined)
					this.rules.push([category, rulesOf(rule)]);
			}
		}

		select(o: Operands) {
			const holds = (r: Relation) => {
				const value = o[r.letter] % r.by;
				return r.ranges.some(([from, to]) => value >= from && value <= to && Math.floor(value) === value) === r.wanted; // 1.5 is in no range
			};
			return this.rules.find(([, rule]) => rule.some(all => all.every(holds)))?.[0] ?? "other";
		}
	}

	// The form for a category, or that for "other".
	const form = (forms: string | undefined, category: string) => labelled(forms, category) ?? labelled(forms, "other");

	// All ten, or undefined for a system that nobody knows. The data has only the first one when the others follow it.
	const digitsOf = (system: string): string[] | undefined => {
		const digits = [...labelled(find("", "sh.systems"), system) ?? ""];
		return digits.length === 1 ? [..."0123456789"].map((_, k) => String.fromCodePoint(digits[0].codePointAt(0)! + k)) : digits.length ? digits : undefined;
	};

	// The plural form of a range: "1–2 meters".
	const rangeForm = (data: string, from: string, to: string) => labelled(find(data, "plurals"), from + "-" + to) ?? "other";

	// ---- a number as text ----

	const DecimalSign = 0, GroupSign = 1, Percent = 2, Plus = 3, Minus = 4, Approximately = 5, Exponential = 6, InfinitySign = 9, Nan = 10, CurrencyDecimal = 12, CurrencyGroup = 13;

	// "#,##,##0.00 ¤;(..)" into what is before and after the number, and how many digits its groups have.
	const splitPattern = (pattern: string) => {
		const [positive, negative] = pattern.match(/(?:'[^']*'|[^;'])+/g) ?? [""], around = (one: string) => {
			const m = /^((?:'[^']*'|[^#0'])*)([#0,.]*)([^]*)$/.exec(one)!; // "mille" stands for the number too
			return [m[1], m[3], m[2]];
		};
		const [before, after, number] = around(positive), groups = number.split(".")[0].split(",");
		const first = groups.length > 1 ? groups[groups.length - 1].length : 0;
		return { positive: [before, after], negative: negative === undefined ? undefined : around(negative), first, next: groups.length > 2 ? groups[groups.length - 2].length : first };
	};
	type Pattern = ReturnType<typeof splitPattern>;
	const zerosOf = (pattern: string) => /^(?:'[^']*'|[^0'])*(0*)/.exec(pattern)![1].length;
	// Spaces and marks for the direction around a sign or a unit are parts of their own.
	const spaces = "[ \\t\\xa0\\u202f\\u200f\\u200e\\u061c\\u2009]*", spaced = new RegExp(`^(${spaces})([^]*?)(${spaces})$`), startsWithSpace = new RegExp("^" + spaces.replace("*", "")), endsWithSpace = new RegExp(spaces.replace("*", "") + "$");

	const put = (to: Part[], type: string, value: string) => {
		const [, before, middle, after] = spaced.exec(value)!;
		add(to, "literal", before);
		add(to, type, middle);
		add(to, "literal", after);
	};

	class NumberFormatter extends DigitOptions {
		locale = ""; style = "decimal"; currency = ""; unit = ""; currencyDisplay = "symbol"; currencySign = "standard"; compactDisplay = "short"; unitDisplay = "short"; sign = "auto"; grouping: string | false = "auto";
		from = ""; digits: string[] = []; symbols: string[] = []; decimal = ""; group = ""; currencyText: string | undefined; pattern!: Pattern; least = 1; largest = 14; compacts: Record<string, string[] | undefined> = {}; patterns: Record<string, Pattern | undefined> = {};
		names: Record<string, string> = {}; around: Record<string, string[] | undefined> = {}; isLatin = true;

		data: string; system: string; rules: any;

		constructor(data: string, system: string, rules = PluralRules.of(data, false)) {
			super();
			this.data = data;
			this.system = system;
			this.rules = rules;
		}

		// A percent sign as the unit of a compact number, "5 Mio. %", or the usual pattern for the unit percent.
		get isPercentUnit() { return this.style === "unit" && this.unit === "percent" && this.unitDisplay !== "long"; }
		get hasPercentUnit() { return this.notation === "compact" && (this.style === "percent" || this.isPercentUnit); }
		get hasLongName() { return this.style === "currency" && this.currencyDisplay === "name"; }
		get percentType() { return this.style === "unit" ? "unit" : "percentSign"; }

		// Once all options are there.
		prepare() {
			const { data, system, currency, hasLongName } = this, isMoney = this.style === "currency";
			this.symbols = (find(data, "sym." + system) ?? find("", "sh.sym." + system) ?? find(data, "sym.latn"))!.split("|");
			this.from = find(data, "dec." + system) !== undefined ? system : "latn";
			this.digits = digitsOf(system)!;
			this.isLatin = system === "latn";
			this.decimal = isMoney && this.symbols[CurrencyDecimal] || this.symbols[DecimalSign];
			this.group = isMoney && this.symbols[CurrencyGroup] || this.symbols[GroupSign];
			let pattern = find(data, ((this.style === "percent" || this.isPercentUnit) && !this.hasPercentUnit ? "pct." : isMoney && !hasLongName ? "cur." : "dec.") + this.from)!;

			if (isMoney) {
				const isAccounting = this.currencySign === "accounting", own = hasLongName || isAccounting || !this.isLatin ? undefined : find(data, "cp." + currency);

				if (own !== undefined)
					[pattern, this.decimal, this.group] = own.split("|");
				else if (!hasLongName)
					pattern = pattern.split("|")[isAccounting ? 1 : 0];

				const signs = this.currencyDisplay === "code" || hasLongName ? undefined : find(data, "c." + currency)?.split("|");
				this.currencyText = !signs ? currency : this.currencyDisplay === "narrowSymbol" && signs[1] || signs[0];
			}

			const p = this.pattern = splitPattern(pattern), least = +find(data, "num")!.split("|")[1][0], { grouping } = this;

			if (grouping === false)
				p.first = 0;
			else if (grouping === "always" && !p.first)
				p.first = p.next = 3;

			this.least = grouping === "always" ? 1 : grouping === "min2" ? Math.max(2, least) : least;

			if (this.notation === "compact")
				this.largest = this.compact("other", 3, true);

			return this;
		}

		prepareNumber(d: Digits): Rounded {
			const r: Rounded = { decimals: 0, exponent: 0, compact: undefined, sign: 0, category: undefined };

			if (this.style === "percent")
				d.shift(2);

			if (this.notation === "standard" || !d.isFinite)
				r.decimals = this.round(d);
			else {
				const { magnitude } = d, before = d.copy();
				d.shift(-(r.exponent = this.exponentFor(magnitude)));
				r.decimals = this.round(d);

				// 999.9 thousand became 1000 thousand.
				if (!d.isZero && d.magnitude + r.exponent !== magnitude) {
					const other = this.exponentFor(magnitude + 1);

					if (other !== r.exponent) {
						Object.assign(d, before).shift(-other);
						r.exponent = other;
						r.decimals = this.round(d);
					}
				}

				if (this.notation === "compact")
					r.compact = this.compactFor(d, r);
			}

			const isNegative = d.isNegative && !d.isNaN;
			r.sign = this.sign === "never" || this.sign === "exceptZero" && (d.isZero || d.isNaN) || this.sign === "negative" && d.isZero ? 0 : isNegative ? -1 : this.sign === "always" || this.sign === "exceptZero" ? 1 : 0;

			if (this.style === "unit" && !this.isPercentUnit || this.hasLongName || this.hasPercentUnit)
				r.category = d.isFinite ? this.rules.select(d.operands(r.decimals, r.exponent)) : "other";

			return r;
		}

		// The plural form for a number with as many decimals as are written.
		categoryOf(size: number) { const d = Digits.of(size); return this.rules.select(d.operands(this.round(d), 0)); }

		exponentFor(magnitude: number) {
			if (this.notation === "scientific")
				return magnitude;

			if (this.notation === "engineering")
				return Math.floor(magnitude / 3) * 3;

			// So many digits as the pattern has zeros stay before the point; what is larger than the last pattern goes on with that one.
			const most = Math.min(magnitude, this.largest), pattern = magnitude < 3 ? "0" : this.compact("other", most), zeros = zerosOf(pattern);
			return !zeros || pattern.length === 1 ? 0 : most - zeros + 1;
		}

		compactFor(d: Digits, r: Rounded) {
			const magnitude = Math.min(d.magnitude + r.exponent, this.largest);

			if (!r.exponent || magnitude < 3)
				return;

			const o = d.operands(r.decimals, 0), pattern = (o.i === 1 && !r.decimals ? this.compact("1", magnitude) : "") || this.compact(this.rules.select(o), magnitude);
			return pattern.length === 1 ? undefined : pattern;
		}

		// category "1": the number 1 alone. asksSize: gives the magnitude of the last one.
		compact(category: string, magnitude: number): string;
		compact(category: string, magnitude: number, asksSize: true): number;
		compact(category: string, magnitude: number, asksSize?: boolean) {
			let all = this.compacts[category];

			if (!all) {
				// There are no long forms of prices.
				const name = this.style === "currency" && !this.hasLongName ? "curshort." : this.compactDisplay === "long" ? "long." : "short.", from = name + (find(this.data, name + this.from + ".other") !== undefined ? this.from : "latn") + ".";
				all = this.compacts[category] = (find(this.data, from + category) ?? (category === "1" ? "" : find(this.data, from + "other")!)).split("|");
			}

			return asksSize ? all.length + 2 : all[magnitude - 3] ?? "";
		}

		// ---- writing ----
		//
		// A number has three things around its digits: inside the exponent, in the middle its sign, its currency and what makes it compact, and outside its unit or the name of its currency.

		format(d: Digits): Part[] {
			const to: Part[] = [];
			this.write(d, this.prepareNumber(d), to, false);
			return to;
		}

		// The text alone. What stands around the digits is the same for each sign and plural form, unless the number is compact.
		text(d: Digits): string {
			const r = this.prepareNumber(d);

			if (r.compact !== undefined || !d.isFinite || this.notation !== "standard") {
				const to: Part[] = [];
				this.write(d, r, to, false);
				return join(to);
			}

			const key = r.category === undefined ? r.sign : r.sign + r.category, [before, after] = this.around[key] ??= this.textAround(d, r);
			return after === undefined ? before : before + this.digitText(d, r) + after;
		}

		textAround(d: Digits, r: Rounded): string[] {
			const to: Part[] = [];
			this.write(d, r, to, false);
			const text = join(to), digits = this.digitText(d, r), at = to.findIndex(p => p.type === "integer");
			return at < 0 ? [text] : [join(to.slice(0, at)), text.slice(join(to.slice(0, at)).length + digits.length)];
		}

		digitText(d: Digits, r: Rounded): string {
			const count = Math.max(d.isZero ? 0 : d.point, this.leastWhole), { first, next } = this.pattern;
			let whole = this.own(d.slice(count - 1, count));

			if (first && count - first >= this.least)
				for (let left = first; left < count; left += next) {
					const at = (count - left) * this.digits[0].length;
					whole = whole.slice(0, at) + this.group + whole.slice(at);
				}

			return r.decimals > 0 ? whole + this.decimal + this.own(d.slice(-1, r.decimals)) : whole;
		}

		// isAbout: with the sign for "about" that a range from a number to the same one gets.
		write(d: Digits, r: Rounded, to: Part[], isAbout: boolean) {
			const around = r.category === undefined ? undefined : this.longPattern(r.category), outside = this.style === "currency" ? "currency" : this.percentType;

			// "one day" in Arabic has no number.
			if (around !== undefined && !around.includes("{0}")) {
				put(to, outside, around);
				return;
			}

			const [first, last] = around?.split("{0}") ?? ["", ""], [before, after, isOwn] = this.patternFor(r, isAbout);
			put(to, outside, first);
			this.writeBefore(before, isOwn, d.isFinite, r, to, isAbout);
			this.writeDigits(d, r, to);
			this.writeAffix(after, r, to, false, d.isFinite, false);
			put(to, outside, last);
		}

		// The last one is true when the pattern says itself where the sign is.
		patternFor(r: Rounded, isAbout: boolean): [string, string, boolean] {
			const { positive, negative } = r.compact === undefined ? this.pattern : this.patterns[r.compact] ??= splitPattern(r.compact);
			const isOwn = negative !== undefined && (r.sign < 0 || (r.sign > 0 || isAbout) && (negative[0] + negative[1]).includes("-"));
			return [...(isOwn ? negative : positive).slice(0, 2) as [string, string], isOwn];
		}

		writeBefore(before: string, isOwn: boolean, isDigit: boolean, r: Rounded, to: Part[], isAbout: boolean) {
			if (!isOwn)
				this.writeSign(r.sign, isAbout, to);

			this.writeAffix(before, r, to, true, isDigit, isAbout);
		}

		writeSign(sign: number, isAbout: boolean, to: Part[]) {
			if (isAbout)
				put(to, "approximatelySign", this.symbols[Approximately]);

			if (sign)
				put(to, sign < 0 ? "minusSign" : "plusSign", this.symbols[sign < 0 ? Minus : Plus]);
		}

		writeAffix(s: string, r: Rounded, to: Part[], isBefore: boolean, isDigit: boolean, isAbout: boolean) {
			if (!s)
				return;

			// Between a currency that ends in a letter and the number there is a space that no pattern has. What is no sign belongs to a compact number, or is only written, as a bracket.
			const { currencyText } = this, hasGap = isDigit && currencyText !== undefined && s[isBefore ? s.length - 1 : 0] === "¤" && !(isBefore ? /[\p{S}\p{Zs}\u20a0-\u20cf]$/u : /^[\p{S}\p{Zs}\u20a0-\u20cf]/u).test(currencyText);
			const letters = (text: string) => r.compact === undefined ? add(to, "literal", text) : put(to, "compact", text);

			if (hasGap && !isBefore)
				add(to, "literal", "\xa0");

			for (const [part] of s.matchAll(/'[^']*'?|[¤%+-]|[^'¤%+-]+/g))
				if (part === "¤")
					put(to, "currency", currencyText!);
				else if (part === "%")
					put(to, this.percentType, this.symbols[Percent]);
				else if (part === "-")
					this.writeSign(r.sign, isAbout, to);
				else if (part === "+")
					put(to, "plusSign", this.symbols[Plus]);
				else
					letters(part === "''" ? "'" : part[0] === "'" ? part.slice(1, part.length > 1 && part.endsWith("'") ? -1 : undefined) : part);

			if (hasGap && isBefore)
				add(to, "literal", "\xa0");
		}

		own(digits: string) { return this.isLatin ? digits : [...digits].map(c => this.digits[+c]).join(""); }

		writeDigits(d: Digits, r: Rounded, to: Part[]) {
			if (r.compact !== undefined && !r.compact.includes("0"))
				return;

			if (!d.isFinite) {
				put(to, d.isNaN ? "nan" : "infinity", this.symbols[d.isNaN ? Nan : InfinitySign]);
				return;
			}

			const count = Math.max(d.isZero ? 0 : d.point, this.leastWhole), { first, next } = this.pattern, whole = d.slice(count - 1, count);

			if (first && count - first >= this.least) {
				let end = (count - first) % next || next;
				add(to, "integer", this.own(whole.slice(0, end)));

				for (; end < count; end += next) {
					add(to, "group", this.group);
					add(to, "integer", this.own(whole.slice(end, end + (count - end <= first ? first : next))));

					if (count - end <= first)
						break;
				}
			}
			else
				add(to, "integer", this.own(whole));

			if (r.decimals > 0) {
				add(to, "decimal", this.decimal);
				add(to, "fraction", this.own(d.slice(-1, r.decimals)));
			}

			if (this.notation !== "scientific" && this.notation !== "engineering")
				return;

			put(to, "exponentSeparator", this.symbols[Exponential]);

			if (r.exponent < 0)
				put(to, "exponentMinusSign", this.symbols[Minus]);

			add(to, "exponentInteger", this.own(String(Math.abs(r.exponent))));
		}

		// From one number to another. What both have the same is written once, by the rules of ICU.
		formatRange(from: Digits, end: Digits): Part[] {
			const a = this.prepareNumber(from), b = this.prepareNumber(end), [before, after, isOwn] = this.patternFor(a, false), [before2, after2, isOwn2] = this.patternFor(b, false), to: Part[] = [];
			const affix = (write: (to: Part[]) => void) => { const parts: Part[] = []; write(parts); return parts; };
			const left = affix(to => this.writeBefore(before, isOwn, from.isFinite, a, to, false)), right = affix(to => this.writeAffix(after, a, to, false, from.isFinite, false));
			const left2 = affix(to => this.writeBefore(before2, isOwn2, end.isFinite, b, to, false)), right2 = affix(to => this.writeAffix(after2, b, to, false, end.isFinite, false));
			let isShared = before === before2 && after === after2 && isOwn === isOwn2 && a.sign === b.sign;

			if (isShared && a.exponent === b.exponent && from.digits === end.digits && from.point === end.point && from.isNegative === end.isNegative && from.isInfinite === end.isInfinite) {
				this.write(from, a, to, true);
				to.forEach(p => p.source = "shared");
				return to;
			}

			// A single sign such as $ is written twice.
			const size = join(left).length + join(right).length;
			isShared &&= size > 1;
			const around = a.category === undefined ? undefined : this.longPattern(rangeForm(this.data, a.category, b.category!)), [first, last] = around?.split("{0}") ?? ["", ""], outside = this.style === "currency" ? "currency" : this.percentType;
			let between = find(this.data, "range." + this.from)!.split("|")[0].slice(3, -3);

			if (!isShared && size || this.notation === "scientific" || this.notation === "engineering")
				between = (startsWithSpace.test(between) ? "" : " ") + between + (endsWithSpace.test(between) ? "" : " ");

			const push = (source: string, parts: Part[]) => parts.forEach(p => {
				const last = to[to.length - 1];

				if (last && last.type === p.type && last.source === source)
					last.value += p.value;
				else
					to.push({ type: p.type, value: p.value, source });
			});
			const digits = (d: Digits, r: Rounded) => affix(to => this.writeDigits(d, r, to));
			push("shared", affix(to => put(to, outside, first)));
			push(isShared ? "shared" : "startRange", left);
			push("startRange", digits(from, a));

			if (!isShared)
				push("startRange", right);

			push("shared", [{ type: "literal", value: between }]);

			if (!isShared)
				push("endRange", left2);

			push("endRange", digits(end, b));
			push(isShared ? "shared" : "endRange", right2);
			push("shared", affix(to => put(to, outside, last)));
			return to;
		}

		// "{0} US dollars", "{0} km/h".
		longPattern(category: string) { return this.names[category] ??= this.makePattern(category); }

		makePattern(category: string): string {
			const { data, currency, unit, unitDisplay } = this, unitForms = (unit: string) => findWide(data, "u.", unitDisplay, unit);

			if (this.style === "currency") {
				const names = find(data, "cn." + currency) ?? find(data, "na.cn." + currency), name = names === undefined ? currency : form(names, category) ?? names.split("|")[0];
				return form(find(data, "curunit." + this.from), category)!.replace("{1}", () => name);
			}

			const forms = this.hasPercentUnit ? findWide(data, "u.", "short", "percent") : unitForms(unit);

			if (forms !== undefined)
				return form(forms, category)!;

			const [upper, lower] = unit.split("-per-"), above = form(unitForms(upper), category)!, below = unitForms(lower), own = labelled(below, "per");

			if (own !== undefined)
				return own.replace("{0}", () => above);

			const single = form(below, this.rules.select({ n: 1, i: 1, v: 0, w: 0, f: 0, t: 0, e: 0, c: 0 }))!.replace("{0}", "").trim();
			return unitForms("per")!.replace("{0}", () => above).replace("{1}", () => single);
		}
	}

	return {
		Digits, DigitOptions, PluralRules, NumberFormatter, digitsOf, rangeForm, categories,
		notations: ["standard", "scientific", "engineering", "compact"], displays: ["short", "long"],
		// How resolve looks at a number system.
		systems(wish: string | undefined) { return { nu: [wish, (data: string) => find(data, "num")!.split("|")[0], (_: string, value: string) => value === "latn" || digitsOf(value) !== undefined] }; }
	};
}
