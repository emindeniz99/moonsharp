// Collator and localeCompare: names in their order, and the answers for random words of each language with each option.
(() => {
	let seed = 1;
	const out = [], random = most => (seed = seed * 16807 % 2147483647) % most, one = list => list[random(list.length)];
	const names = {
		tr: "Çağla Cem Ümit Umut Ilgın İlknur Irmak İpek ışık isim Şule Selin Öykü Ozan Gökçe Güneş Zeynep zeki Âdem Adem Kâmil Kamil Hakkı Haki",
		de: "Müller Mueller Muller Möller Moller Ähre Aehre Ahre Straße Strasse strasse Österreich Ostern Übung Ufer Zebra ß ss",
		fr: "cote côte coté côté Cote Élan elan Étienne Eric œuf oeuf oeufs Œdipe garçon garcon Zoé zone naïf naif",
		es: "nada ñandú nube Nuñez Nunez llama luz lomo chico cinco cosa Ángel Angel año ano cuña cuna pingüino",
		pt: "maçã maca macã avó avô avo São Sao Conceição Conceicao João Joao não nao",
		ru: "ёлка ель Елена Ёжик ежик Анна анна Яна Юрий юрий Щукин Шукин Алексей йод иод Йод",
		ar: "أحمد احمد إبراهيم ابراهيم آمنة امنة فاطمة فاطمه علي على مُحَمَّد محمد يوسف سؤال سوال شيء شئ",
		hi: "अमित आरती इंदु ईशा कमल किरण कृष्ण क्षमा खुशी गीता ज्ञान चंद्र चन्द्र राम रमेश हरि ॐ",
		ja: "はな ハナ ばな パナ かー カー かあ カア カア ｶﾅ さくら サクラ ざくら じゅん ジュン じゆん きょう きよう プレイヤー プレイヤ プレイ 東京 京都",
		ko: "김철수 김영희 이순신 박지성 가 각 간 갂 나 다람쥐 ㄱ 한글 한국 안녕 안녕하세요",
		zh: "Li Lǐ lì Wáng wang Zhang zhāng",
		en: "resume résumé Resume co-op coop co op Coop item10 item9 item 9 item-9 100 99 9 a.b ab a b 😀x x _x $5 €5 £5 #1 @me zebra Zebra äpfel apple Ångström"
	};
	const letters = {
		tr: "aAâbcCçÇdgGğĞhıIiİjoOöÖsSşŞuUüÜz", de: "aAäÄeEoOöÖsSßẞuUüÜz", fr: "aàâæÆAcçCeéèêëEÉiîïoôœŒOuùûüyÿz", es: "aáAcChHlLnñÑNoóuúüz", pt: "aáâãàAcçCeéêoóôõOuúz", ru: "аАбеЕёЁиИйЙьъыЯяz", ar: "ابتةثجحخأإآءؤئىيهو\u064e\u064f\u0650\u0651\u0652\u0640",
		hi: "अआइईकखगघचजटडनपबमरलवसहक़ज़ािीुूेैोौंःँ्ॐ", ja: "あぁいかがきぎくーアァイカガキギクゃャっッつヅｱｶﾞー漢", ko: "가각갂간갇나낙다닥라마바사아자ㄱㄴㅏ각", zh: "aāáǎàAeēéěèüǖzZ", en: "aAàáâäåÅæÆbBcCdðeEfﬁghiIjklLłmnNoOøØpqrsStTuvwxyzZþ"
	};
	const others = "  --_.,'’\"!?()0123456789٣²½$€#&+", marks = "\u0301\u0308\u0327\u030a\u0323\u0302";
	// Not by normalize, which does nothing on a .NET without its data about cultures.
	const parts = { ç: "c\u0327", ğ: "g\u0306", ö: "o\u0308", ş: "s\u0327", ü: "u\u0308", İ: "I\u0307", ä: "a\u0308", é: "e\u0301", ñ: "n\u0303", ё: "е\u0308", й: "и\u0306", أ: "ا\u0654", آ: "ا\u0653", が: "か\u3099", ギ: "キ\u3099", 가: "\u1100\u1161", 각: "\u1100\u1161\u11a8", ǖ: "ü\u0304", å: "a\u030a" };
	const locales = ["tr", "de", "fr", "es", "pt", "ru", "ar", "hi", "ja", "ko", "zh", "en", "fr-CA", "de-u-co-phonebk", "de-AT-u-co-phonebk", "es-u-co-trad", "en-u-kn", "tr-u-kf-upper", "de-u-kf-lower-kn-true"];
	const say = f => { try { return f(); } catch (e) { return e.name; } };

	for (const locale of locales) {
		const base = locale.slice(0, 2), list = names[base].split(" ");
		out.push(`${locale} ${JSON.stringify(new Intl.Collator(locale).resolvedOptions())}`);

		for (const options of [undefined, { numeric: true }, { caseFirst: "upper" }, { ignorePunctuation: true }, { sensitivity: "base" }]) {
			const c = new Intl.Collator(locale, options), sorted = [...list, ...names.en.split(" ")].sort((a, b) => c.compare(a, b) || (a < b ? -1 : 1));
			out.push(sorted.map((name, k) => (k ? c.compare(sorted[k - 1], name) ? " < " : " = " : "") + name).join(""));
		}

		for (let n = 0; n < 150; n++) {
			const options = { sensitivity: one([undefined, "base", "accent", "case", "variant"]), numeric: one([undefined, undefined, true, false]), caseFirst: one([undefined, undefined, "upper", "lower", "false"]), ignorePunctuation: one([undefined, undefined, true, false]), usage: one([undefined, undefined, undefined, "sort"]) };
			const c = new Intl.Collator(locale, options), from = [...letters[base]], more = [...letters.en];
			const letter = () => { const k = random(20); return k < 14 ? one(from) : k < 16 ? one(more) : k < 19 ? one(others) : one(marks); };
			let line = "";

			for (let k = 0; k < 12; k++) {
				const word = Array.from({ length: 1 + random(6) }, letter), other = random(3) ? word.map(c => random(4) ? c : random(3) ? one([c.toUpperCase(), c.toLowerCase(), parts[c] ?? c, c + one(marks)]) : letter()) : Array.from({ length: 1 + random(6) }, letter);
				const a = word.join(""), b = other.join("");
				line += ` ${a}${"<=>"[c.compare(a, b) + 1]}${b}`;
			}

			out.push(`${locale} ${JSON.stringify(options)}:${line}`);
		}
	}

	// Two marks of one class keep the second from its letter, and one of another class does not.
	for (const [a, b] of [["o\u0301\u0308", "ö\u0301"], ["o\u0308\u0301", "ö\u0301"], ["o\u0323\u0308", "ö\u0323"], ["o\u0308\u0323", "ọ\u0308"], ["o\u0301\u0308", "oz"], ["o\u0301\u0308", "pz"], ["o\u0308\u0301", "oz"], ["i\u0323\u0307", "ız"], ["I\u0323\u0307", "İ\u0323"], ["I\u0301\u0307", "İ\u0301"]])
		out.push(["tr", "de", "en"].map(l => new Intl.Collator(l).compare(a, b)).join(" "));

	out.push(say(() => ["ä", "a", "z"].sort((a, b) => a.localeCompare(b, "de")).join("")), say(() => "a".localeCompare("B")), say(() => "a".localeCompare("á", "en", { sensitivity: "base" })), say(() => "2".localeCompare("10", undefined, { numeric: true })),
		say(() => String.prototype.localeCompare.call(null, "a")), say(() => "a".localeCompare("a", "x")), say(() => new Intl.Collator("en", { usage: "x" })), say(() => new Intl.Collator("en", { sensitivity: "x" })), say(() => new Intl.Collator("en", { caseFirst: "x" })), say(() => new Intl.Collator("en", null)),
		say(() => new Intl.Collator("en", { collation: "!" })), say(() => new Intl.Collator("en", { collation: "phonebk" }).resolvedOptions().collation), say(() => JSON.stringify(new Intl.Collator("de-u-kf-upper-kn", { usage: "search" }).resolvedOptions())),
		say(() => JSON.stringify(new Intl.Collator("de-u-co-standard-kn-false-kf-true").resolvedOptions())), say(() => new Intl.Collator("de", { usage: "search", sensitivity: "base" }).compare("Käse", "KAESE")), say(() => new Intl.Collator("tr", { usage: "search", sensitivity: "base" }).compare("ılık", "ILIK")),
		say(() => Intl.Collator.prototype.compare), say(() => Intl.Collator("tr").compare("ı", "i")), say(() => [Intl.Collator.name, Intl.Collator.length, String.prototype.localeCompare.length, new Intl.Collator().compare.length, `[${new Intl.Collator().compare.name}]`, Object.prototype.toString.call(new Intl.Collator())].join()),
		say(() => Object.getOwnPropertyNames(Intl.Collator.prototype).join()), say(() => { const asked = []; new Intl.Collator("en", new Proxy({}, { get: (_, key) => { asked.push(key); } })); return asked.join(); }), say(() => Intl.Collator.supportedLocalesOf(["tr", "xx"]).join()));
	return out.join("\n");
})()
