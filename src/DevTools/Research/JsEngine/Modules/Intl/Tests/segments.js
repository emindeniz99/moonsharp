// Intl.Segmenter: texts of each script, all classes of characters in pairs and random texts of them, containing at each place, and errors. Node divides Chinese, Japanese and Thai with dictionaries,
// which we do not have: segments.txt here has the last lines twice.
(() => {
	const out = [], letters = new Intl.Segmenter("en"), words = new Intl.Segmenter("en", { granularity: "word" });
	// For ICU a word is none when it ends with "_", a syllable of Hangul or the like and a mark, by the last of its rules. For us it is one.
	const isOdd = /[_'"\uac00-\ud7a3][\u0301\u200c\u200d\u00ad\u0903\u094d]|\u200d\p{Extended_Pictographic}/u, like = p => isOdd.test(p.segment) ? "?" : p.isWordLike ? "*" : "";
	const divide = s => {
		const codes = text => /^[ -~]*$/.test(text) ? text : [...text].map(c => c >= " " && c <= "~" ? c : "\\" + c.codePointAt(0).toString(16)).join("");
		return [...letters.segment(s)].map(p => codes(p.segment)).join("|") + "  " + [...words.segment(s)].map(p => codes(p.segment) + like(p)).join("|");
	};
	const say = f => { try { return JSON.stringify(f()); } catch (e) { return e.name; } };

	for (const s of ["", "can't stop 3.14 1,000 a.b a:b U.S.A. e-mail", "rock'n'roll 'tis l'été qu'il", "1.2.3 1..2 $5.00 5% 10€ 1,,2 1,a", "foo_bar 3a a3 _ __ _a 1_", "a\r\nb\n\nc  d\t e\r\r\n", "x@y.com http://a.b/c?d=e", "안녕하세요 세계 한\u1100\u1161\u11a8", "ｶﾅ カタカナ ー カー",
		"👨‍👩‍👧 🇹🇷🇩🇪🇫 👍🏽 ❤️ 1️⃣ 🏴󠁧󠁢󠁥󠁮󠁧󠁿 👩🏽‍🚀x", "e\u0301 \u0301 a\u0301\u0327.\u0301b", "צה\"ל ד' ד\"ר אב'ג א\"b", "नमस्ते क्षत्रिय हिन्दी স্ত্রী", "مرحبا بالعالم ٣٫١٤", "Привет, мир! д.б.", "Çağla'nın İstanbul’da", "\ud800 \udc00a \ud83d", "①② ™ ℹ️ ⓜ", "a\u200db \u200d👧 a\u200cb a\u00adb", "Level 10: +5 HP!", "\u0600\u0661 \u0d4eക"])
		out.push(divide(s));

	// One of each class, and some that are special to a rule.
	const some = [..."a1_.,:'\" \n\r\tא٣カ\u0301\u200d\u200c\u00ad\u0903\u0600👧❤🇹©क\u094d\u0937\u1100\u1161\u11a8가각ⓜ-\u3000\u2028\u0d4e"], signs = some.map(c => "\\" + c.codePointAt(0).toString(16));

	some.forEach((a, k) => {
		const lines = [letters, words].map(by => some.map(b => some.filter(c => [...by.segment(a + b + c)].length < 3).map(c => [...by.segment(a + b + c)].map(p => p.segment.length + like(p)).join("")).join(" ")).join(","));
		out.push(signs[k] + ": " + lines.join(" / "));
	});

	let seed = 1;
	const random = n => (seed = (seed * 1103515245 + 12345) % 2147483648) % 65536 % n;

	for (let k = 0; k < 1500; k++) {
		const s = Array.from({ length: 3 + random(25) }, () => some[random(some.length)]).join("");
		out.push([letters, words].map(by => [...by.segment(s)].map(p => p.segment.length + like(p)).join(" ")).join(" / "));
	}

	// Every character between two letters, one line for 256.
	for (let page = 0; page < 0x323; page++) {
		if (page >= 0xd8 && page < 0xe0)
			continue;

		const line = Array.from({ length: 256 }, (_, k) => {
			const c = String.fromCodePoint(page * 256 + k);

			if (/[\p{Script=Han}\p{Script=Hiragana}\p{Script=Thai}\p{Script=Lao}\p{Script=Khmer}\p{Script=Myanmar}\p{Script=Tai_Le}\p{Script=New_Tai_Lue}\p{Script=Tai_Tham}\p{Script=Tai_Viet}\p{Script=Ahom}]/u.test(c))
				return "-";

			return [...letters.segment("a" + c + "a")].length + "" + [...words.segment("a" + c + "a")].reduce((n, p) => n * 2 + p.isWordLike, 1).toString(36);
		});
		const text = line.join(" ");
		out.push(page.toString(16) + ": " + (new Set(line).size === 1 ? line[0] : text));
	}

	// Backward and forward, and from any place.
	for (const by of [letters, words])
		for (const s of ["can't stop 3.14 e\u0301 👨‍👩‍👧 🇹🇷🇩🇪🇫 a\r\nb  c", "\u0301\u0301a", "🇹🇷🇩🇪🇫🇷"]) {
			const all = by.segment(s), at = k => { const p = all.containing(k); return p && p.index + ":" + p.segment.length + (p.isWordLike ?? "") + (p.input === s); };
			const forward = Array.from(s, (_, k) => at(k)), backward = Array.from(s, (_, k) => at(s.length - 1 - k)), any = Array.from(s, (_, k) => at(k * 7 % s.length));
			out.push(forward.join(" "), backward.join(" "), any.join(" "));
		}

	const all = letters.segment("abc"), i = all[Symbol.iterator](), P = Object.getPrototypeOf(all), I = Object.getPrototypeOf(i);
	out.push(say(() => [all.containing(), all.containing(-1), all.containing(3), all.containing(1.9), all.containing(-0.5), all.containing("2"), all.containing(NaN), all.containing(Infinity)]));
	out.push(say(() => [i.next(), i.next(), i.next(), i.next(), i.next()]), say(() => [...words.segment(undefined), ...words.segment(1.5), ...words.segment(null)]));
	out.push(say(() => [P, I, Intl.Segmenter.prototype].map(o => Reflect.ownKeys(o).map(key => { const d = Object.getOwnPropertyDescriptor(o, key); return [String(key), typeof d.value, d.value.name, d.value.length, d.writable, d.enumerable, d.configurable]; }))));
	out.push(say(() => [Object.getPrototypeOf(I) === Object.getPrototypeOf(Object.getPrototypeOf([][Symbol.iterator]())), Object.getPrototypeOf(P) === Object.prototype, i[Symbol.iterator]() === i, String(i), String(all), Object.keys(all), Intl.Segmenter.length, Intl.Segmenter.name]));

	for (const f of [() => Intl.Segmenter("en"), () => new Intl.Segmenter("en", { granularity: "line" }), () => new Intl.Segmenter("en", null), () => new Intl.Segmenter("en", "word"), () => new Intl.Segmenter("x"), () => P.containing.call({}, 1), () => P[Symbol.iterator].call(letters), () => I.next.call(all),
		() => Intl.Segmenter.prototype.segment.call({}, ""), () => Intl.Segmenter.prototype.resolvedOptions.call(all), () => letters.segment(Symbol()), () => all.containing(1n), () => letters.resolvedOptions(), () => new Intl.Segmenter("tr-TR-u-nu-arab", { granularity: "word" }).resolvedOptions(),
		() => new Intl.Segmenter(["xx", "de-CH"], { localeMatcher: "lookup" }).resolvedOptions(), () => Intl.Segmenter.supportedLocalesOf(["tr", "xx", "en-US"])])
		out.push(say(f));

	const log = [];
	new Intl.Segmenter("en", new Proxy({}, { get(_, key) { log.push(key); } }));
	out.push(log.join(" "));

	// A script that changes the iterator is seen.
	const next = I.next;
	I.next = function () { const r = next.call(this); return r.done ? r : { value: r.value.segment + "!", done: false }; };
	out.push([...letters.segment("xyz")].join(""));
	I.next = next;
	out.push(...["漢字かな交じり文 カタカナ", "時々〆切", "我喜欢玩游戏。", "สวัสดีครับ ฉันชอบเกม", "ខ្ញុំ ចូលចិត្ត", "မြန်မာ", "abc漢字123ひらがな_x"].map(divide));
	return out.join("\n");
})()
