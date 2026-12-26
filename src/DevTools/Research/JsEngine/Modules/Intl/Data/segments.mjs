// Where a text can be divided, for make.mjs: segments.txt from the files of the Unicode Character Database. ../README.md describes the form ("segments.txt").
import fs from "node:fs";
import path from "node:path";

const short = { // the names of Unicode's classes in the file. What is not here is as "Other"
	letters: { CR: "R", LF: "N", Control: "C", Extend: "E", ZWJ: "J", Regional_Indicator: "F", Prepend: "P", SpacingMark: "S", L: "L", V: "V", T: "T", LV: "", LVT: "", Extended_Pictographic: "X", Consonant: "K", Linker: "I" },
	words: { CR: "N", LF: "N", Newline: "N", Extend: "E", Format: "E", ZWJ: "E", Regional_Indicator: "F", Katakana: "K", Hebrew_Letter: "H", ALetter: "A", Single_Quote: "Q", Double_Quote: "D", MidNumLet: "B", MidLetter: "L", MidNum: "M", Numeric: "0", ExtendNumLet: "_", WSegSpace: "S" }
};

function* read(folder, file, property) {
	for (const line of fs.readFileSync(path.join(folder, file), "utf8").split("\n")) {
		const m = /^([\dA-F]+)(?:\.\.([\dA-F]+))?\s*;\s*(\w+)(?:; (\w+))?/.exec(line);

		if (m && (!property || m[3] === property))
			for (let c = parseInt(m[1], 16); c <= parseInt(m[2] ?? m[1], 16); c++)
				yield [c, property ? m[4] ?? m[3] : m[3]];
	}
}

export function segmentsFile(folder, header) {
	const letters = [], words = [];

	for (const [c, name] of read(folder, "GraphemeBreakProperty.txt"))
		letters[c] = short.letters[name];

	for (const [c, name] of read(folder, "emoji-data.txt", "Extended_Pictographic"))
		letters[c] = letters[c] || short.letters[name];

	// Letters of India that one sign joins: क्ष is one.
	const joined = new Set();

	for (const [c, name] of read(folder, "DerivedCoreProperties.txt", "InCB"))
		if (name === "Extend")
			joined.add(c);
		else
			letters[c] = short.letters[name];

	// ZERO WIDTH NON-JOINER and the like: a mark that ends such a letter.
	letters.forEach((name, c) => {
		if (name === "E" && !joined.has(c))
			letters[c] = "e";
	});

	for (const [c, name] of read(folder, "WordBreakProperty.txt"))
		words[c] = short.words[name];

	for (let c = 0; c < 0x40000; c++) {
		const text = c < 0xd800 || c > 0xdfff ? String.fromCodePoint(c) : "";

		if (c >= 0xac00 && c < 0xd7a4)
			words[c] = "G"; // Hangul, which ICU keeps apart from other letters and digits: 3월 is 3 and 월
		else if (/^[\p{Ideographic}\p{Script=Han}\p{Script=Hiragana}]/u.test(text) && (!words[c] || words[c] === "A") && /^[\p{L}\p{Nl}]/u.test(text))
			words[c] = "W"; // a word alone
		else if (!words[c] && /^[\p{L}\p{N}]/u.test(text) && /^[\p{Script=Thai}\p{Script=Lao}\p{Script=Khmer}\p{Script=Myanmar}\p{Script=Tai_Le}\p{Script=New_Tai_Lue}\p{Script=Tai_Tham}\p{Script=Tai_Viet}\p{Script=Ahom}]/u.test(text))
			words[c] = "T"; // no spaces between words, which only a dictionary can find
	}

	// "EE=300-36f 483-489": the class for letters, the one for words, "-" for none.
	const lists = new Map();

	for (let c = 0, end, kind; c < 0x110000; c = end + 1) {
		const of = c => (letters[c] || "-") + (words[c] || "-");
		kind = of(c);

		for (end = c; end < 0x10ffff && of(end + 1) === kind; end++);

		if (kind !== "--")
			lists.set(kind, (lists.get(kind) ?? "") + " " + c.toString(16) + (end > c ? "-" + end.toString(16) : ""));
	}

	return [...header, ...[...lists].map(([kind, list]) => kind + "=" + list.slice(1)), ""].join("\n");
}
