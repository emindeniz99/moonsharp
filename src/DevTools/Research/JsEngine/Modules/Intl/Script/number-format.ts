// JsIntl 1 script
// Intl.NumberFormat, and toLocaleString of numbers. The same as ../NumberFormat.cs.
(own: Own) => {
	"use strict";
	const { find, option, looseOptions, localesOf, typeOption, resolve, groupOf, systems, legacy, replace, join, Digits, NumberFormatter, notations, displays } = own;
	const styles = ["decimal", "percent", "currency", "unit"], currencyDisplays = ["code", "symbol", "narrowSymbol", "name"], unitDisplays = ["short", "narrow", "long"], signs = ["auto", "never", "always", "exceptZero", "negative"];
	const units = ("acre bit byte celsius centimeter day degree fahrenheit fluid-ounce foot gallon gigabit gigabyte gram hectare hour inch kilobit kilobyte kilogram kilometer liter megabit megabyte meter microsecond mile mile-scandinavian milliliter " +
		"millimeter millisecond minute month nanosecond ounce percent petabyte pound second stone terabit terabyte week yard year").split(" ");

	const create = (locales: any, options: any): any => {
		const requested = localesOf(locales);
		options = looseOptions(options);
		option(options, "localeMatcher", own.matchers);
		const { data, locale, values } = resolve(requested, systems(typeOption(options, "numberingSystem", "nu"))), f = new NumberFormatter(data, values[0]!);
		f.locale = locale;
		f.style = option(options, "style", styles, "decimal")!;
		const currency = option(options, "currency");

		if (currency !== undefined && !/^[a-z]{3}$/i.test(currency))
			throw new RangeError("Invalid currency code : " + currency.slice(0, 100));

		if (currency === undefined && f.style === "currency")
			throw new TypeError("Currency code is required with currency style.");

		f.currencyDisplay = option(options, "currencyDisplay", currencyDisplays, "symbol")!;
		f.currencySign = option(options, "currencySign", ["standard", "accounting"], "standard")!;
		const unit = option(options, "unit");

		if (unit !== undefined && !(units.includes(unit) || /^.+-per-.+$/.test(unit) && unit.split("-per-").length === 2 && unit.split("-per-").every(one => units.includes(one))))
			throw new RangeError(`Invalid unit argument for Intl.NumberFormat() '${unit.slice(0, 100)}'`);

		if (unit === undefined && f.style === "unit")
			throw new TypeError("Unit is required with unit style.");

		f.unitDisplay = option(options, "unitDisplay", unitDisplays, "short")!;
		f.notation = option(options, "notation", notations, "standard")!;
		let least = 0, most = f.style === "percent" ? 0 : 3;

		if (f.style === "currency") {
			f.currency = currency!.toUpperCase();

			if (f.notation === "standard")
				least = most = +(groupOf("digits.", f.currency) ?? 2);
		}
		else if (f.style === "unit")
			f.unit = unit!;

		f.setDigits(options, least, most);
		f.compactDisplay = option(options, "compactDisplay", displays, "short")!;
		const group = options.useGrouping, usual = f.notation === "compact" ? "min2" : "auto";

		// GetBooleanOrStringNumberFormatOption.
		if (group === undefined)
			f.grouping = usual;
		else if (group === true)
			f.grouping = "always";
		else if (!group)
			f.grouping = false;
		else {
			const text = `${group}`;

			if (!["min2", "auto", "always", "true", "false"].includes(text))
				throw new RangeError(`Value ${text.slice(0, 100)} out of range for Intl.NumberFormat options property useGrouping`);

			f.grouping = text === "true" || text === "false" ? usual : text;
		}

		f.sign = option(options, "signDisplay", signs, "auto")!;
		return f.prepare();
	};

	// ToIntlMathematicalValue.
	const numeric = (v: any) => {
		if (typeof v === "number")
			return Digits.of(v);

		if (Object(v) === v)
			v = primitive(v);

		if (typeof v === "bigint") {
			const text = String(v), d = new Digits();
			d.isNegative = text[0] === "-";
			return d.read(d.isNegative ? text.slice(1) : text);
		}

		if (typeof v === "string") {
			const text = v.trim();

			if (/^[+-]?(\d+\.?\d*|\.\d+)(e[+-]?\d+)?$/i.test(text)) {
				const d = new Digits().read(text.replace(/^[+-]/, ""));
				d.isNegative = text[0] === "-";

				// Digits beyond those of a number count, but not a size beyond it.
				if (d.point > 308 && Math.abs(+text) === Infinity || d.point < -1000) {
					d.isInfinite = d.point > 0;
					d.digits = "";
					d.point = 0;
				}

				return d;
			}
		}

		return Digits.of(+v);
	};

	// ToPrimitive with the hint "number", which no operator gives without changing the result.
	const primitive = (v: any) => {
		const own = v[Symbol.toPrimitive];
		let found: any;

		if (own !== undefined && own !== null) {
			found = own.call(v, "number");

			if (Object(found) !== found)
				return found;
		}
		else
			for (const name of ["valueOf", "toString"])
				if (typeof v[name] === "function" && (found = v[name](), Object(found) !== found))
					return found;

		throw new TypeError("Cannot convert object to primitive value");
	};

	const rangeOf = (f: any, start: any, end: any) => {
		if (start === undefined || end === undefined)
			throw new TypeError((start === undefined ? "start" : "end") + " is undefined");

		const a = numeric(start), b = numeric(end);

		if (a.isNaN || b.isNaN)
			throw new RangeError("Invalid argument: a range has no NaN");

		return f.formatRange(a, b);
	};

	class Methods {
		get format() {
			const f = number.of(this, "format");

			if (!f.bound)
				Object.defineProperty(f.bound = (value: any) => f.text(numeric(value)), "name", { value: "" });

			return f.bound;
		}

		formatToParts(value: any) { return number.of(this, "formatToParts").format(numeric(value)); }
		formatRange(start: any, end: any) { return join(rangeOf(number.of(this, "formatRange"), start, end)); }
		formatRangeToParts(start: any, end: any) { return rangeOf(number.of(this, "formatRangeToParts"), start, end); }

		resolvedOptions() {
			const f = number.of(this, "resolvedOptions");
			return {
				locale: f.locale, numberingSystem: f.system, style: f.style, ...(f.style === "currency" ? { currency: f.currency, currencyDisplay: f.currencyDisplay, currencySign: f.currencySign } : f.style === "unit" ? { unit: f.unit, unitDisplay: f.unitDisplay } : {}),
				...f.digitOptions(), useGrouping: f.grouping, notation: f.notation, ...(f.notation === "compact" ? { compactDisplay: f.compactDisplay } : {}), signDisplay: f.sign, ...f.roundingOptions()
			};
		}
	}

	const number: any = legacy("NumberFormat", create, Methods), valueOf = Number.prototype.valueOf;
	let last: any, lastLocale: any; // of toLocaleString without options: a game writes many numbers in one language

	replace(Number.prototype, {
		toLocaleString(this: any, locales: any = undefined, options: any = undefined) {
			const n = valueOf.call(this), isUsual = options === undefined && (locales === undefined || typeof locales === "string");

			if (!isUsual)
				return create(locales, options).text(Digits.of(n));

			if (!last || lastLocale !== locales)
				last = create(locales, options), lastLocale = locales;

			return last.text(Digits.of(n));
		}
	});
	Object.assign(own, { units, numeric, numberFormatter: create }); // for the other texts
	return { NumberFormat: number.type };
}
