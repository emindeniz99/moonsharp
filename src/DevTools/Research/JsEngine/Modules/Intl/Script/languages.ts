// Reads the data files, the same ones as ../LanguageData.cs, whose texts it gets: English, what belongs to no language, and those that the game gave. A line is looked for in the text itself, so nothing is made of a file
// but where its regions begin.
(own: Own) => {
	"use strict";
	type Section = { text: string, from: number, end: number };
	type Language = { name: string, parent?: Language, language?: Section, names?: Section, calendars?: Section };
	const head = "JsIntl 1 ", all = new Map<string, Language>(), single: Record<string, Section> = {};
	const damaged = (what: string) => new RangeError("The data file of Intl is damaged at " + what);

	const add = (text: string) => {
		text = text.replace(/\r/g, "");
		const [kind, name] = text.slice(head.length, text.indexOf("\n")).split(" ") as ["language" | "names" | "calendars", string], first = text.indexOf("\n\n") + 1;

		if (!first)
			throw damaged("its start: it has no lines");

		if (name === undefined) {
			single[kind] = { text, from: first, end: text.length };
			return;
		}

		if (!all.has(name))
			if (kind === "language")
				all.set(name, { name });
			else
				throw new RangeError(`Intl got the ${kind} of ${name}, and needs the language file ${name}.txt too`);

		let language = all.get(name)!, from = first;

		// "\n[NAME PARENT]\n" and the lines of a region.
		for (let at = text.indexOf("\n[", from - 1); at >= 0; at = text.indexOf("\n[", from - 1)) {
			language[kind] = { text, from, end: at + 1 };
			from = text.indexOf("\n", at + 1) + 1;
			const [region, parent] = text.slice(at + 2, from - 2).split(" ");

			if (!all.has(parent))
				throw damaged(region + " " + parent);

			if (kind === "language" || !all.has(region))
				all.set(region, { name: region, parent: all.get(parent) });

			language = all.get(region)!;
		}

		language[kind] = { text, from, end: text.length };

		// "=PARENT=NAME NAME": these are as PARENT.
		for (const [, parent, names] of text.slice(0, first).matchAll(/^=(.+?)=(.+)$/gm))
			for (const name of names.split(" "))
				all.set(name, all.get(parent)!);
	};

	// The first lines of a file have no key, so a line has a line before it.
	const inSection = (s: Section | undefined, key: string) => {
		const at = s ? s.text.indexOf("\n" + key + "=", s.from - 1) : -1, from = at + key.length + 2;
		return at < 0 || at >= s!.end - 1 ? undefined : s!.text.slice(from, s!.text.indexOf("\n", from));
	};

	const keysIn = (s: Section | undefined, start: string) => {
		const keys: string[] = [];

		if (s)
			for (let at = s.text.indexOf("\n" + start, s.from - 1); at >= 0 && at < s.end - 1; at = s.text.indexOf("\n" + start, at + 1))
				keys.push(s.text.slice(at + 1 + start.length, s.text.indexOf("=", at)));

		return keys;
	};

	const files = own.files;
	single.shared = { text: "\n" + files[0] + "\n", from: 1, end: files[0].length + 2 };
	files.slice(1).map(text => {
		if (!text.startsWith(head))
			throw new RangeError(`This is no data file of this version of Intl: it has to begin with "${head}"`);

		return text.endsWith("\n") ? text : text + "\n";
	}).sort((a, b) => +b.startsWith(head + "language") - +a.startsWith(head + "language")).forEach(add);

	const available = (locale: string): string | undefined => {
		while (!all.has(locale)) {
			const end = locale.lastIndexOf("-");

			if (end < 0)
				return;

			locale = locale.slice(0, end);
		}

		return locale;
	};

	const kinds: Record<string, "names" | "calendars" | undefined> = { na: "names", ca: "calendars" }, singles: Record<string, string | undefined> = { sh: "shared", tg: "tags", zo: "zones" };
	const split = (key: string) => key[2] === "." && (key.slice(0, 2) in kinds || key.slice(0, 2) in singles) ? [key.slice(0, 2), key.slice(3)] : ["", key];
	const languageOf = (locale: string) => all.get(available(locale.replace(/-[a-z\d]-.*/, "")) ?? own.player);
	const found = new Map<string, string | undefined>(); // of the last lines that were asked for

	const find = (locale: string, key: string): string | undefined => {
		const both = locale + " " + key;
		let line = found.get(both);

		if (line === undefined && !found.has(both)) {
			const [file, rest] = split(key);

			if (singles[file])
				line = inSection(single[singles[file]!], rest);
			else
				for (let l = languageOf(locale); l && line === undefined; l = l.parent)
					line = inSection(l[kinds[file] ?? "language"], rest);

			if (found.size > 500)
				found.clear();

			found.set(both, line ||= undefined); // an empty line says that a region does not have what its parent has
		}

		return line;
	};

	return {
		find, available: (locale: string) => available(locale.replace(/-[a-z\d]-.*/, "")),
		keys(locale: string, start: string): string[] {
			const [file, rest] = split(start);

			if (singles[file])
				return keysIn(single[singles[file]!], rest);

			const keys = new Set<string>();

			for (let l = languageOf(locale); l; l = l.parent)
				keysIn(l[kinds[file] ?? "language"], rest).forEach(key => keys.add(key));

			return [...keys].filter(key => find(locale, start + key) !== undefined);
		},
		sortText: single.sort?.text,
		segmentsText: single.segments?.text,
		hasCalendars: [...all.values()].some(l => l.calendars)
	};
}
