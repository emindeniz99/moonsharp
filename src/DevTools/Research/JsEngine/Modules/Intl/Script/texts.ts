// Upper and lower case of a language, and toLocaleString of arrays and big integers. The same as ../Texts.cs.
(own: Own) => {
	"use strict";
	const { replace, localesOf } = own;
	const upper = String.prototype.toUpperCase, lower = String.prototype.toLowerCase, below = "[\\u0316-\\u0319\\u031b-\\u0333\\u0339-\\u033c\\u0345\\u0347-\\u0349\\u034d\\u034e\\u0353-\\u0356\\u{101fd}\\u{1d165}]*";
	// Turkish and Azeri have an i with a dot and one without, and Lithuanian keeps the dot of an i under an accent: https://www.unicode.org/Public/17.0.0/ucd/SpecialCasing.txt
	const dotted = new RegExp(`I(${below})\\u0307`, "gu"), soft = new RegExp(`([ijįɉɨʝʲϳіјᵢᶖᶤᶨḭịⁱⅈⅉⱼ]${below})\\u0307`, "gu");
	const accented = new RegExp(`[IJĮ](?=${below}[\\u0300-\\u0314\\u033d-\\u0344\\u0346\\u034a-\\u034c\\u0350-\\u0352\\u0357\\u0363-\\u036f])`, "gu");

	const changed = (self: any, locales: any, isUpper: boolean) => {
		if (self === undefined || self === null)
			throw new TypeError(`String.prototype.toLocale${isUpper ? "Upper" : "Lower"}Case called on null or undefined`);

		let s = `${self}`;
		const language = (localesOf(locales)[0] ?? own.player).split("-")[0];

		if (language === "tr" || language === "az")
			s = isUpper ? s.replace(/i/g, "İ") : s.replace(dotted, "i$1").replace(/İ/g, "i").replace(/I/g, "ı");
		else if (language === "lt")
			s = isUpper ? s.replace(soft, "$1") : s.replace(accented, c => lower.call(c) + "\u0307").replace(/Ì/g, "i\u0307\u0300").replace(/Í/g, "i\u0307\u0301").replace(/Ĩ/g, "i\u0307\u0303");

		return (isUpper ? upper : lower).call(s);
	};

	const method = "toLocaleString"; // by this name in brackets a package gets the one that is there now, and by a point the one from before all scripts
	const joining: object[] = []; // arrays whose toLocaleString runs now: one in itself is empty

	const joined = (self: any, length: number, locales: any, options: any) => {
		if (joining.includes(self))
			return "";

		joining.push(self);

		try {
			let text = "";

			for (let k = 0; k < length; k++) {
				const item = self[k];
				text += (k ? "," : "") + (item === undefined || item === null ? "" : item[method](locales, options));
			}

			return text;
		} finally {
			joining.pop();
		}
	};

	replace(String.prototype, {
		toLocaleUpperCase(this: any, locales: any = undefined) { return changed(this, locales, true); },
		toLocaleLowerCase(this: any, locales: any = undefined) { return changed(this, locales, false); }
	});
	replace(Array.prototype, {
		toLocaleString(this: any, locales: any = undefined, options: any = undefined) {
			const self = Object(this);
			return joined(self, +self.length, locales, options);
		}
	});

	if (typeof Int8Array !== "undefined") {
		const proto = Object.getPrototypeOf(Int8Array.prototype), length = Object.getOwnPropertyDescriptor(proto, "length")!.get!;
		replace(proto, { toLocaleString(this: any, locales: any = undefined, options: any = undefined) { return joined(this, length.call(this), locales, options); } });
	}

	if (typeof BigInt !== "undefined") {
		const value = BigInt.prototype.valueOf;
		replace(BigInt.prototype, { toLocaleString(this: any, locales: any = undefined, options: any = undefined) { return own.numberFormatter(locales, options).text(own.numeric(value.call(this))); } });
	}

	return {};
}
