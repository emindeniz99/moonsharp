// The order of letters, for make.mjs: sort.txt from the root table of CLDR, and the lines "sort" of the languages from their rules. ../README.md describes the form ("sort.txt").
import fs from "node:fs";
import path from "node:path";

// The scripts whose letters the file has, in the order of the table. A character that several scripts use belongs to all of them.
const scripts = [["Latn", "Latin"], ["Grek", "Greek"], ["Cyrl", "Cyrillic"], ["Geor", "Georgian"], ["Armn", "Armenian"], ["Hebr", "Hebrew"], ["Arab", "Arabic"], ["Deva", "Devanagari"], ["Thai", "Thai"], ["Hang", "Hangul"], ["Kana", "Hiragana"], ["Kana", "Katakana"]];
const wanted = new RegExp(`^[\\p{Script=Common}\\p{Script=Inherited}${scripts.map(([, name]) => `\\p{Script_Extensions=${name}}`).join("")}]+$`, "u");
const groups = [["space", /^[\p{Z}\p{C}]/u], ["punctuation", /^\p{P}/u], ["symbol", /^[^\p{P}\p{Z}\p{C}]/u], ["currency", /^\p{Sc}/u], ["digit", /^0/], ...scripts.map(([code, name]) => [code, new RegExp(`^(?=\\p{L})\\p{Script=${name}}`, "u")])];
const words = /[⑴-⒵㈀-㏿\ufbea-\ufbfb\ufc00-\ufdf9\ufe70-\ufe7f]/; // characters that stand for several, ㎏ and ﷺ: 5 KB that nobody sorts by
const digits = "0123456789abcdefghijklmnopqrstuv"; // of a tertiary weight
const usual = 2, upper = 8, variants = 0x11f; // secondary weights from here on belong to no mark: ‘ is ' with the first of them

const code = c => c.codePointAt(0);
const escape = text => [...text].map(c => /[\p{M}\p{C}\p{Z}]/u.test(c) || " -|{}[]=\\~#".includes(c) ? "\\" + code(c).toString(16).padStart(4, "0") : c).join("");
const item = text => [...text].length > 1 ? "{" + escape(text) + "}" : escape(text); // several characters that are one

function readTable(folder) {
	const table = new Map();

	for (const line of fs.readFileSync(path.join(folder, "common/uca/allkeys_CLDR.txt"), "utf8").split("\n")) {
		const m = /^([\dA-F ]+?)\s*;\s*((?:\[[^\]]*\])+)/.exec(line);

		if (m)
			table.set(String.fromCodePoint(...m[1].split(" ").map(c => parseInt(c, 16))), [...m[2].matchAll(/\[[.*]([\dA-F]+)\.([\dA-F]+)\.([\dA-F]+)\]/g)].map(w => w.slice(1).map(x => parseInt(x, 16))));
	}

	return table;
}

// "①-⑳": characters whose codes follow each other.
function runs(list) {
	const codes = list.map(code).sort((a, b) => a - b), text = k => escape(String.fromCodePoint(k));
	let out = "";

	for (let k = 0, end; k < codes.length; k = end + 1) {
		for (end = k; codes[end + 1] === codes[end] + 1; end++);

		out += text(codes[k]) + (end > k + 1 ? "-" : "") + (end > k ? text(codes[end]) : "");
	}

	return out;
}

const characters = Array.from({ length: 0x10000 }, (_, k) => String.fromCharCode(k)).filter(c => c < "\ud800" || c > "\udfff");
const byParts = new Map(characters.filter(c => c.normalize("NFD") !== c).reverse().map(c => [c.normalize("NFD"), c]));

// Marks of different classes can change places: "230\0300-\0314..". They are found by which of them the normal form puts first.
function classes() {
	const isBefore = (a, b) => (b + a).normalize("NFD") !== b + a, groups = [];
	const marks = characters.filter(mark => /^\p{M}$/u.test(mark) && wanted.test(mark) && mark.normalize("NFD") === mark && (isBefore("\u0334", mark) || isBefore(mark, "\u0315"))); // class 0 changes places with none

	for (const mark of marks) {
		const at = groups.findIndex(group => !isBefore(group[0], mark));

		if (at < 0)
			groups.push([mark]);
		else if (isBefore(mark, groups[at][0]))
			groups.splice(at, 0, [mark]);
		else
			groups[at].push(mark);
	}

	return groups.map(runs).join(" ");
}

export function sortFile(folder, header) {
	const table = readTable(folder), weightsOf = text => [...text].flatMap(c => table.get(c) ?? [[-1, 0, 0]]);
	const letters = new Map(), marks = new Map(), nothing = [], others = [], composed = new Map();
	const add = (map, key, text, weight) => {
		const all = map.get(key) ?? map.set(key, []).get(key);

		if (!all.some(([other]) => other === text)) // {ا\\0653} is there as one character too
			all.push([text, weight]);
	};

	for (const [text, all] of table) {
		if (!wanted.test(text) || [...text].some(c => code(c) > 0xffff))
			continue;

		const parts = text.normalize("NFD"), weights = all.filter(w => w[0] || w[1] || w[2]);

		// "À" is A and a mark, "Ǻ" is Å and a mark, and "Å", the sign, another character.
		if (text.length === 1 && parts !== text && !/[\uac00-\ud7a3]/.test(text)) {
			const rest = [...parts].slice(0, -1).join(""), front = byParts.get(rest) ?? rest, isPair = [...parts].length > 1 && front.length === 1, key = isPair ? [...parts].at(-1) : "=", other = isPair ? front : parts;

			if (other.length !== 1)
				throw new Error("sort.txt has no form for the parts of " + text);

			composed.set(key, (composed.get(key) ?? "") + escape(text) + escape(other));
		}

		// What follows from the parts of a letter needs no line, and that a vowel of Thai goes behind its consonant is a rule.
		if ([...text].length === 1 && parts !== text && JSON.stringify(weightsOf(parts)) === JSON.stringify(all) || /^[\u0e40-\u0e44][\u0e01-\u0e2e]$/.test(text))
			continue;

		if (!weights.length)
			nothing.push(text);
		else if (weights.length === 1)
			weights[0][0] ? add(letters, weights[0][0], parts, weights[0][2]) : add(marks, weights[0][1], parts, weights[0][2]);
		else if (weights.some(w => w[0] >= 0xfb00) || words.test(text)) // Chinese characters in a circle
			continue;
		else
			others.push([text, weights]);
	}

	// "aA|3ａ|4ⓐ": the usual one, the capital, and others behind their tertiary weight.
	const word = all => {
		const by = {}, first = all.find(([, w]) => w === usual), capitals = all.filter(([, w]) => w === upper), capital = first && capitals.length === 1 ? capitals[0] : undefined;
		all.filter(one => one !== first && one !== capital).sort((a, b) => a[1] - b[1]).forEach(([text, w]) => (by[digits[w]] ??= []).push(item(text)));
		return (first ? item(first[0]) : "") + (capital ? item(capital[0]) : "") + Object.entries(by).map(([w, texts]) => "|" + w + texts.join("")).join("");
	};

	const primaries = [...letters.keys()].sort((a, b) => a - b), alone = p => letters.get(p)?.length === 1 && letters.get(p)[0][1] === usual && letters.get(p)[0][0].length === 1 ? code(letters.get(p)[0][0]) : 0;
	const lines = [];
	let group = -1;

	for (let k = 0, end; k < primaries.length; k = end + 1) {
		const first = letters.get(primaries[k])[0][0], start = alone(primaries[k]), next = groups.findIndex(([, test], n) => n > group && test.test(first));

		if ((next === group + 1 && next < 5 || next > 4 && group > 3) && groups[next][0] !== groups[group]?.[0])
			lines.push(`[${groups[group = next][0]}]`, []);

		for (end = k; start && alone(primaries[end + 1]) === start + end + 1 - k; end++);

		if (end < k + 2)
			end = k;

		lines[lines.length - 1].push(end > k ? escape(String.fromCodePoint(start)) + "-" + escape(String.fromCodePoint(start + end - k)) : word(letters.get(primaries[k])));
	}

	// "æ=4a~0e": the letters of a text with that weight; ~0 is the first of the variants.
	const letterOf = new Map([...letters].map(([p, all]) => [p, (all.find(([text, w]) => w === usual && text.length === 1) ?? all[0])[0]])), markOf = new Map([...marks].map(([s, all]) => [s, all[0][0]]));
	const textOf = weights => {
		let out = "", now;

		for (const [p, s, w] of weights) {
			if (w !== now && (p || s < variants))
				out += (out ? "|" : "") + digits[now = w];

			out += p ? item(letterOf.get(p)) : s >= variants ? "~" + (s - variants) : escape(markOf.get(s));
		}

		return out;
	};

	return [
		...header, ...lines.map(line => Array.isArray(line) ? line.join(" ") : line),
		"[marks]", [...marks.keys()].sort((a, b) => a - b).map(s => s.toString(16) + "=" + word(marks.get(s))).join(" "),
		"[nothing]", runs(nothing), "[composed]", [...composed].map(([mark, pairs]) => (mark === "=" ? mark : escape(mark)) + pairs).join(" "),
		"[classes]", classes(), "[as]", others.map(([text, weights]) => item(text) + "=" + textOf(weights)).join(" ")
	].join("\n") + "\n";
}

// The rules of a language as CLDR has them, without spaces, comments and what this module leaves out: {sort: "&C<ç<<<Ç..", "sort.phonebk": ..}.
const kinds = { standard: "sort", "private-pinyin": "sort", phonebook: "sort.phonebk", traditional: "sort.trad" }; // sort.search: when a language has another order for "search"

export function sortRules(folder, locale) {
	const file = path.join(folder, `common/collation/${locale.replace("-", "_")}.xml`), out = {};

	if (!fs.existsSync(file))
		return out;

	const text = fs.readFileSync(file, "utf8").replace(/<!--[^]*?-->/g, "");

	for (const [, type, body] of text.replace(/type='([^']*)'/g, 'type="$1"').matchAll(/<collation type="([^"]*)"[^>]*>([^]*?)<\/collation>/g)) {
		if (!kinds[type] || locale === "ko" && type !== "standard")
			continue;

		const plain = text => text.replace(/<\/?cr>|<!\[CDATA\[|\]\]>/g, "").replace(/\\u([\dA-F]{4})/g, (_, hex) => String.fromCharCode(parseInt(hex, 16))).replace(/\s#.*$/gm, "").replace(/[\u200e\u200f]/g, "");
		// Without the order of Chinese characters.
		let rules = locale === "ko" ? "[reorder Hang Hani]" : (locale === "zh" ? "[reorder Hani]" : "") + plain(locale === "ja" ? /type="private-kana"[^>]*>([^]*?)<\/collation>/.exec(text)[1] : body);
		rules = rules.replace(/\[(normalization on|strength \d|optimize [^\]]*)\]/g, "").replace(/\s*([&<=|/])\s*/g, "$1").replace(/\s+/g, " ").trim().replace(/\] &/g, "]&").replace(/\] \[/g, "][");
		// "&ا=ﺍ" and "&1=１" for each letter are "[same ..]": what is between these codes is as its simple form. Arabic: the forms of a letter in a word; Japanese: wide and half characters, and the parts of Hangul.
		const same = { ar: ["fb50-fdef fe70-fefc", /[\ufb50-\ufdff\ufe70-\ufefc]/], ja: ["3000 3131-318e ff01-ffef", /[\u3000\u3131-\u318e\uff01-\uffef]/] }[locale];

		if (same) {
			rules = rules.split("&").map(rule => rule.replace(/(<+|=)([^<=|]+)(?=[<=]|$)/g, (all, _, given) => same[1].test(given) ? "" : all)).filter((rule, k) => !k || /[<=]/.test(rule.replace(/'.'/, ""))).join("&");
			rules = rules.replace(/^((?:\[(?!before)[^\]]*\])*)/, `$1[same ${same[0]}]`);
		}

		// ゝ, which repeats a letter, is only in names from long ago, and its rules are many.
		rules = rules.split("&").filter(rule => !/[ゝゞヽヾ]/.test(rule)).join("&");
		// "&に<<<<ニ=ﾆ" for each letter is "[kana]": both alphabets are the same one here.
		if (locale === "ja")
			rules = rules.replace(/&.<{4}.(=.)*(?=&|$)/gu, "").replace("[same", "[kana][same").replace(/<{4}/g, "=");

		// "カ|ー=キ|ー" is "カキ|ー": each of them before it.
		rules = rules.replace(/(?:[^&<=|]\|(.))(?:=[^&<=|]\|\1)+/gu, all => all.replace(/\|.=?/gu, "") + "|" + all.at(-1));

		if (rules)
			out[kinds[type]] = rules;

		if (type === "phonebook" && /import de-u-co-phonebk/.test(text))
			out["sort.search"] = rules;
	}

	return out;
}
