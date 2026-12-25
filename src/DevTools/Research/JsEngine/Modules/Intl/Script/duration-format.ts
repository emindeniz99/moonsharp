// Intl.DurationFormat: "1 hr, 5 min", "1:05:00". The same as ../DurationFormat.cs.
(own: Own) => {
	"use strict";
	const { find, findWide, strictOptions, option, finish, join, add, matchers, localesOf, typeOption, resolve, systems, Digits, NumberFormatter } = own;
	const units = ["years", "months", "weeks", "days", "hours", "minutes", "seconds", "milliseconds", "microseconds", "nanoseconds"], byName = [3, 4, 8, 7, 5, 1, 9, 6, 2, 0];
	const Hours = 4, Minutes = 5, Seconds = 6, Milliseconds = 7, words = ["long", "short", "narrow"], numbers = [...words, "numeric", "2-digit"], isNumber = (style: string) => !words.includes(style);

	// IsValidDuration.
	const checked = (d: number[]) => {
		if (d.some(n => n > 0) && d.some(n => n < 0))
			throw new RangeError("The units of a duration must all have the same sign");

		const [whole] = combined(d, Seconds), size = d.map(Math.abs);

		if (!(size[0] < 2 ** 32 && size[1] < 2 ** 32 && size[2] < 2 ** 32 && 86400 * size[3] + 3600 * size[Hours] + 60 * size[Minutes] + whole < 2 ** 53))
			throw new RangeError("The duration is too long");

		return d;
	};

	// The size of a unit with all smaller ones as its billionths.
	const combined = (d: number[], unit: number): [number, number] => {
		let whole = Math.abs(d[unit]), nanos = 0;

		for (let k = unit + 1, in1 = 1000, left = 1e6; k < units.length; k++, in1 *= 1000, left /= 1000) {
			const size = Math.abs(d[k]), rest = size % in1;
			whole += (size - rest) / in1;
			nanos += rest * left;
		}

		return [whole + Math.floor(nanos / 1e9), nanos % 1e9];
	};

	// "P1Y2M3W4DT5H6M7.008009010S", also with a sign.
	const read = (text: string) => {
		const m = /^([+-])?P(?:(\d+)Y)?(?:(\d+)M)?(?:(\d+)W)?(?:(\d+)D)?(?:(T)(?:(\d+)(?:[.,](\d{1,9})(?=H$))?H)?(?:(\d+)(?:[.,](\d{1,9})(?=M$))?M)?(?:(\d+)(?:[.,](\d{1,9})(?=S$))?S)?)?$/i.exec(text);

		if (!m || !m.slice(2, 6).some(x => x) && !m[6] || m[6] && !(m[7] || m[9] || m[11]))
			throw new RangeError("Invalid time value: " + text.slice(0, 100));

		const sign = m[1] === "-" ? -1 : 1, d = [m[2], m[3], m[4], m[5], m[7], m[9], m[11], 0, 0, 0].map(x => sign * +(x ?? 0) + 0);
		// Billionths of the last unit, in the smaller ones.
		[[m[8], 3600, Minutes], [m[10], 60, Seconds], [m[12], 1, Milliseconds]].forEach(([part, seconds, k]: any) => {
			if (!part)
				return;

			let nanos = +part.padEnd(9, "0") * seconds;

			for (; k < units.length; k++) {
				const length = [6e10, 1e9, 1e6, 1e3, 1][k - Minutes];
				d[k] = sign * Math.floor(nanos / length) + 0;
				nanos %= length;
			}
		});
		return d;
	};

	// ToDurationRecord.
	const durationOf = (v: any): number[] => {
		if (typeof v === "string")
			return checked(read(v));

		if (Object(v) !== v)
			throw new TypeError("The duration must be an object or a text");

		const d = Array(units.length).fill(0);
		let hasAny = false;

		for (const k of byName) {
			const n = v[units[k]];

			if (n === undefined)
				continue;

			hasAny = true;
			d[k] = +n + 0;

			if (!Number.isInteger(d[k]))
				throw new RangeError(units[k] + " must be a whole number");
		}

		if (!hasAny)
			throw new TypeError("The duration has none of the units, such as hours");

		return checked(d);
	};

	class DurationFormat {
		#locale: string;
		#data: string;
		#system: string;
		#style: string;
		#digits: number | undefined;
		#styles: string[] = []; // "fraction": a part of the unit before, 7.008 seconds
		#always: boolean[] = [];
		#formats: any[] = [];
		#between: string[]; // of two units, after the first, in the middle and before the last

		constructor(locales: any = undefined, options: any = undefined) {
			const requested = localesOf(locales);
			options = strictOptions(options);
			option(options, "localeMatcher", matchers);
			const { data, locale, values } = resolve(requested, systems(typeOption(options, "numberingSystem", "nu")));
			this.#locale = locale;
			this.#data = data;
			this.#system = values[0]!;
			const style = this.#style = option(options, "style", [...words, "digital"], "short")!;
			let afterNumber = false, afterFraction = false;

			units.forEach((name, k) => {
				let own = option(options, name, k < Hours ? words : k < Milliseconds ? numbers : numbers.slice(0, 4)), always = true;

				if (own === undefined)
					if (style === "digital")
						own = k < Hours ? "short" : "numeric", always = k >= Hours && k <= Seconds;
					else if (afterNumber)
						own = "numeric", always = k === Minutes || k === Seconds;
					else
						own = style, always = false;

				if (own === "numeric" && k >= Milliseconds)
					own = "fraction", always = false;

				always = option(options, name + "Display", ["auto", "always"], always ? "always" : "auto") === "always";

				if (always && own === "fraction" || afterFraction && own !== "fraction" || afterNumber && !isNumber(own))
					throw new RangeError(`The styles of ${name} and of the unit before it do not fit together`);

				this.#styles.push((k === Minutes || k === Seconds) && afterNumber ? "2-digit" : own);
				this.#always.push(always);

				if (k >= Hours)
					afterNumber = isNumber(own), afterFraction = own === "fraction";
			});
			const digits = options.fractionalDigits;

			if (digits !== undefined && !(+digits >= 0 && +digits <= 9))
				throw new RangeError("fractionalDigits value is out of range.");

			this.#digits = digits === undefined ? undefined : Math.floor(+digits);
			this.#between = findWide(data, "list.", style === "digital" ? "short" : style, "unit")!.split("|").map(pattern => pattern.slice(3, -3));
		}

		format(duration: any) {
			return join(this.#parts(duration));
		}

		formatToParts(duration: any) { return this.#parts(duration); }

		resolvedOptions() {
			const o: any = { locale: this.#locale, numberingSystem: this.#system, style: this.#style };
			units.forEach((name, k) => {
				o[name] = this.#styles[k] === "fraction" ? "numeric" : this.#styles[k];
				o[name + "Display"] = this.#always[k] ? "always" : "auto";
			});

			if (this.#digits !== undefined)
				o.fractionalDigits = this.#digits;

			return o;
		}

		// PartitionDurationFormatPattern. Each unit is an element of a list; hours, minutes and seconds as numbers are one: "4 days, 5:06:07".
		#parts(duration: any): Part[] {
			const d = durationOf(duration), items: Part[][] = [];
			let isNegative = d.some(n => n < 0);

			for (let k = 0; k < units.length; k++) {
				if (isNumber(this.#styles[k])) {
					if (this.#styles[k] !== "fraction")
						this.#clock(d, k, isNegative, items);

					break;
				}

				const isLast = k >= Seconds && this.#styles[k + 1] === "fraction", [whole, nanos] = isLast ? combined(d, k) : [Math.abs(d[k]), 0];

				if (whole || nanos || this.#always[k]) {
					items.push(this.#unit(k, whole, nanos, isLast, isNegative));
					isNegative = false;
				}

				if (isLast)
					break;
			}

			const [two, start, middle, end] = this.#between, parts: Part[] = [];
			items.forEach((item, k) => {
				if (k > 0)
					add(parts, "literal", items.length === 2 ? two : k === 1 ? start : k === items.length - 1 ? end : middle);

				parts.push(...item);
			});
			return parts;
		}

		#unit(k: number, whole: number, nanos: number, hasFraction: boolean, isNegative: boolean): Part[] {
			const unit = units[k].slice(0, -1), style = this.#styles[k];
			const format = this.#formats[k] ??= Object.assign(new NumberFormatter(this.#data, this.#system), isNumber(style) ? { grouping: false, leastWhole: style === "2-digit" ? 2 : 1 } : { style: "unit", unit, unitDisplay: style },
				hasFraction ? { leastDecimals: this.#digits ?? 0, mostDecimals: this.#digits ?? 9, mode: "trunc" } : {}).prepare();
			const d = new Digits().read(`${whole}.${String(nanos).padStart(9, "0")}`);
			d.isNegative = isNegative;
			return format.format(d).map((p: Part) => ({ type: p.type, value: p.value, unit }));
		}

		// FormatNumericUnits: from unit k on.
		#clock(d: number[], k: number, isNegative: boolean, items: Part[][]) {
			const hasFraction = this.#styles[Milliseconds] === "fraction", [whole, nanos] = hasFraction ? combined(d, Seconds) : [Math.abs(d[Seconds]), 0];
			const hours = Math.abs(d[Hours]), minutes = Math.abs(d[Minutes]), hasHours = k === Hours && (hours > 0 || this.#always[Hours]), hasSeconds = whole > 0 || nanos > 0 || this.#always[Seconds];
			const hasMinutes = k <= Minutes && (hasHours && hasSeconds || minutes > 0 || this.#always[Minutes]), item: Part[] = [];
			const push = (k: number, whole: number, nanos: number, hasFraction: boolean) => {
				if (item.length)
					item.push({ type: "literal", value: (find(this.#data, "sym." + this.#system) ?? find(this.#data, "sh.sym." + this.#system) ?? find(this.#data, "sym.latn"))!.split("|")[11] });

				item.push(...this.#unit(k, whole, nanos, hasFraction, isNegative));
				isNegative = false;
			};

			if (hasHours)
				push(Hours, hours, 0, false);

			if (hasMinutes)
				push(Minutes, minutes, 0, false);

			if (hasSeconds)
				push(Seconds, whole, nanos, hasFraction);

			if (item.length)
				items.push(item);
		}
	}

	const DurationType = finish(DurationFormat, "DurationFormat"), proto = Object.getOwnPropertyDescriptor(globalThis, "Temporal")?.value?.Duration.prototype;

	if (proto) {
		const sign = Object.getOwnPropertyDescriptor(proto, "sign")!.get!;
		own.replace(proto, {
			toLocaleString(this: any, locales: any = undefined, options: any = undefined) {
				sign.call(this); // refuses what is no Temporal.Duration
				return new DurationFormat(locales, options).format(this);
			}
		});
	}

	return { DurationFormat: DurationType };
}
