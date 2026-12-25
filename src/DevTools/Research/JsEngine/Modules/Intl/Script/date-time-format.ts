// JsIntl 1 script
// Intl.DateTimeFormat, and toLocaleString of dates and of values of Temporal. The same as ../DateTimeFormat.cs, ../DatePatterns.cs, ../DateTimeFormatter.cs and ../TemporalDates.cs: what is odd here has its reason
// there. It stands on Intl.NumberFormat and Intl.Locale, whoever made them.
(own: Own) => {
	"use strict";
	const { find, keys, zone, temporal, looseOptions, option, labelled, finish, replace } = own;
	type Part = { type: string, value: string, source?: string };
	type Skeleton = { letters: string[], lengths: number[], types: number[] };
	type Entry = { pattern: string, skeleton: Skeleton, isNamed: boolean };
	type Clock = { time: number, era: number, year: number, yearOfEra: number, month: number, day: number, weekday: number, hour: number, minute: number, second: number, milli: number, offset: number }; // offset: in seconds
	type Range = { first: (string | undefined)[], second: string[], whole: string, date: string, time: string, between: string };
	type Token = { text: string, letter: string, length: number, field: number }; // field -1: a text

	// The parts of a date in the order in which they count.
	const Era = 0, Year = 1, Month = 2, Weekday = 3, Day = 4, DayPeriod = 5, Hour = 6, Minute = 7, Second = 8, Fraction = 9, Zone = 10, Count = 11;
	const types = ["era", "year", "month", "weekday", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecond", "timeZoneName"];
	const fields: Record<string, number | undefined> = { __proto__: null as any, G: Era, y: Year, u: Year, r: Year, U: Year, M: Month, L: Month, E: Weekday, c: Weekday, d: Day, a: DayPeriod, b: DayPeriod, B: DayPeriod, h: Hour, H: Hour, K: Hour, k: Hour, m: Minute, s: Second, S: Fraction, z: Zone, O: Zone, v: Zone };
	const cycles = ["h11", "h12", "h23", "h24"], hourLetters = "KhHk", styles = ["full", "long", "medium", "short"];
	const zoneNames = ["short", "long", "shortOffset", "longOffset", "shortGeneric", "longGeneric"], zoneLetters = ["z", "zzzz", "O", "OOOO", "v", "vvvv"];
	const words = ["narrow", "short", "long"], wordLengths = [5, 3, 4], numbers = ["2-digit", "numeric"];
	// The options that name a part, in the order in which they are read, and the letter of each.
	const options = ["weekday", "era", "year", "month", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecondDigits", "timeZoneName"], letters = "EGyMdBhmsSz";
	const isWord = (k: number) => k < 2 || k === 5, isTwelve = (letter: string) => letter === "h" || letter === "K";

	// ---- lines ----

	const split = (locale: string, key: string) => find(locale, key)?.split("|");

	// Calls f with each run of one letter that is a part of a date and puts what it gives in its place. What is in quotes stays.
	const change = (pattern: string, f: (run: string, letter: string, field: number, at: number) => string) =>
		pattern.replace(/'[^']*'?|([A-Za-z])\1*/g, (run, letter, at) => letter !== undefined && fields[letter] !== undefined ? f(run, letter, fields[letter]!, at) : run);

	// ---- the best pattern for the parts that a script asks for: ICU's DateTimePatternGenerator ----

	const Numeric = 0x100, Delta = 0x10, DateMask = (1 << DayPeriod) - 1, AllMask = (1 << Count) - 1;
	const appended = ["Era", "Year", "Month", "Day-Of-Week", "Day", "Dayperiod", "Hour", "Minute", "Second", "Fraction", "Timezone"];
	// How many Deltas a letter is away from the usual one of its part, as a number and as a word.
	const numberSteps: Record<string, number> = { L: 1, c: 2, u: 2, r: 3, H: 10, k: 11, K: 1 }, wordSteps: Record<string, number> = { G: 0, E: 0, a: 0, U: 0, z: 0, M: 0, L: 1, c: 2, b: 1, B: 3, v: 2, O: 1 };

	const typeOf = (letter: string, length: number) =>
		letter in wordSteps && !(length < 3 && (letter === "M" || letter === "L" || letter === "c")) ? (length >= 5 ? -0x101 : length === 4 ? -0x104 : -0x103) - Delta * wordSteps[letter] : Numeric + Delta * (numberSteps[letter] ?? 0) + length;

	const set = (s: Skeleton, field: number, letter: string, length: number) => {
		s.letters[field] = letter;
		s.lengths[field] = length;
		s.types[field] = letter && typeOf(letter, length);
	};

	// Of a pattern or a skeleton.
	const read = (text: string): Skeleton => {
		const s: Skeleton = { letters: Array(Count).fill(""), lengths: Array(Count).fill(0), types: Array(Count).fill(0) };
		change(text, (run, letter, field) => (set(s, field, letter, run.length), run));

		if (s.types[Minute] && s.types[Fraction] && !s.types[Second])
			set(s, Second, "s", 1);

		const hour = s.letters[Hour];

		if (isTwelve(hour) && !s.types[DayPeriod])
			set(s, DayPeriod, "a", 1);
		else if (hour && !isTwelve(hour))
			s.letters[DayPeriod] = "", s.lengths[DayPeriod] = s.types[DayPeriod] = 0;

		return s;
	};

	const skeletonOf = (pattern: string) => {
		const s = read(pattern);
		return s.letters.map((letter, k) => letter.repeat(s.lengths[k])).join("");
	};

	// The width without how many digits a number has.
	const widthOf = (type: number) => type > 0 ? type & ~0xF : type;

	// ---- calendars ----

	// Where the lines of each begin: after its own ones come those of all calendars but the Gregorian one, then those of that.
	const calendars: Record<string, string | undefined> = { __proto__: null as any, gregory: "g.", iso8601: "sh.i.", buddhist: "ca.b.", japanese: "ca.j.", roc: "ca.r." };
	const hasCalendar = (locale: string, name: string) => name === "gregory" || name === "iso8601" || calendars[name] !== undefined && find(locale, "ca.n.date") !== undefined;
	// The days since 1970 on which the Japanese eras began, from Meiji on, and the years.
	const eras = [-36959, -20974, -15713, 6947, 18017], firstYears = [1868, 1912, 1926, 1989, 2019];

	class Patterns {
		entries: Entry[] = [];
		found = new Map<string, string>();
		ranges = new Map<string, Range>();
		rangeSkeletons?: string[];
		tokens = new Map<string, Token[]>();
		lines = new Map<string, string[] | undefined>();
		missing = 0; // of nearest
		extra = 0;

		constructor(public locale: string, public calendar: string) {
			for (const letter of "GyMEdaHmsSv")
				this.add(letter);

			const dates = this.split("date")!, times = this.split("time")!;
			dates.forEach((date, k) => (this.add(date), this.add(times[k])));

			for (const skeleton of this.keys("s."))
				this.add(this.pattern("s." + skeleton)!, skeleton);

			// The order in which ICU looks at them: by the first letter of what they have.
			const rank = (e: Entry) => e.skeleton.letters.find(letter => letter)!.charCodeAt(0);
			this.entries.sort((a, b) => rank(a) - rank(b));
		}

		// Without the Gregorian ones: a pattern that is not there must not come from another calendar.
		pattern(key: string) {
			const start = calendars[this.calendar]!;
			return find(this.locale, start + key) ?? (start === "g." || start === "sh.i." ? undefined : find(this.locale, "ca.n." + key));
		}

		line(key: string) { return this.pattern(key) ?? find(this.locale, "g." + key); }
		split(key: string) { return this.line(key)?.split("|"); }

		keys(start: string) {
			const own = calendars[this.calendar]!, all = keys(this.locale, own + start);
			return own === "g." || own === "sh.i." ? all : [...new Set([...keys(this.locale, "ca.n." + start), ...all])];
		}

		// A date and a time as one text. style: 0 for full to 3 for short.
		both(style: number, date: string, time: string) { return (this.split("at") ?? this.split("both"))![style].replace("{1}", () => date).replace("{0}", () => time); }

		add(pattern: string, named?: string) {
			const skeleton = read(named ?? pattern), entry = { pattern, skeleton, isNamed: named !== undefined }, same = this.entries.findIndex(e => e.skeleton.types.every((type, k) => type === skeleton.types[k]));

			if (same >= 0) {
				if (entry.isNamed && !this.entries[same].isNamed)
					this.entries[same] = entry;
			}
			// Two standard patterns that differ only in the widths: the first one counts.
			else if (entry.isNamed || !this.entries.some(e => e.skeleton.letters.every((letter, k) => letter === skeleton.letters[k] && widthOf(e.skeleton.types[k]) === widthOf(skeleton.types[k]))))
				this.entries.push(entry);
		}

		// withHours: "hh" is two digits for the hour. Without it the pattern of the language says how many.
		best(skeleton: string, withHours = false): string {
			const key = withHours ? "!" + skeleton : skeleton;
			let found = this.found.get(key);

			if (found === undefined)
				this.found.set(key, found = this.find(read(skeleton), withHours));

			return found;
		}

		find(wanted: Skeleton, withHours: boolean): string {
			const best = this.nearest(wanted, AllMask);

			if (!this.missing && !this.extra)
				return this.adjust(best.pattern, best, wanted, withHours);

			const mask = wanted.types.reduce((all, type, k) => type ? all | 1 << k : all, 0), date = this.appended(wanted, mask & DateMask, withHours), time = this.appended(wanted, mask & ~DateMask, withHours);

			if (date === undefined || time === undefined)
				return date ?? time ?? "";

			const month = wanted.lengths[Month];
			return this.both(month === 4 ? wanted.types[Weekday] ? 0 : 1 : month === 3 ? 2 : 3, date, time);
		}

		nearest(wanted: Skeleton, mask: number): Entry {
			const mine = wanted.types.map((type, k) => mask >> k & 1 ? type : 0);
			let least = Infinity, best: Entry;
			this.missing = -1;
			this.extra = 0;

			for (const e of this.entries) {
				const others = e.skeleton.types;
				let distance = 0, missing = 0, extra = 0;

				for (let k = 0; k < Count; k++) {
					const a = mine[k], b = others[k];

					if (a === b)
						continue;

					if (a === 0)
						distance += 0x10000, extra |= 1 << k;
					else if (b === 0)
						distance += 0x1000, missing |= 1 << k;
					else
						distance += Math.abs(a - b);
				}

				if (distance < least || distance === least && this.missing < missing) {
					least = distance;
					best = e;
					this.missing = missing;
					this.extra = extra;

					if (distance === 0)
						break;
				}
			}

			return best!;
		}

		// The best pattern for some parts, and beside it the first one that it does not have: ICU adds only one.
		appended(wanted: Skeleton, mask: number, withHours: boolean): string | undefined {
			if (!mask)
				return;

			const fraction = 1 << Fraction, second = 1 << Second;
			let e = this.nearest(wanted, mask), missing = this.missing, result = this.adjust(e.pattern, e, wanted, withHours);

			if ((missing & (second | fraction)) === fraction && mask & second) {
				result = this.adjust(result, e, wanted, withHours, true);
				missing &= ~fraction;
			}

			if (missing) {
				e = this.nearest(wanted, missing);
				const top = 31 - Math.clz32(missing & ~this.missing), more = this.adjust(e.pattern, e, wanted, withHours), name = labelled(this.line("names"), appended[top]) ?? "F14";
				result = (this.line("append." + appended[top]) ?? "{0} ├{2}: {1}┤").replace("{0}", () => result).replace("{1}", () => more).replace("{2}", () => `'${name}'`);
			}

			return result;
		}

		// The pattern with the letters and widths that were asked for.
		adjust(pattern: string, entry: Entry, wanted: Skeleton, withHours: boolean, withFraction = false): string {
			return change(pattern, (run, c, field) => {
				const length = run.length;

				if (withFraction && field === Second)
					return run + (split(this.locale, "sym." + split(this.locale, "num")![0]) ?? split(this.locale, "sym.latn"))![0] + "S".repeat(wanted.lengths[Fraction]);

				if (!wanted.types[field])
					return run;

				let letter = wanted.letters[field], asked = letter === "E" ? Math.max(3, wanted.lengths[field]) : wanted.lengths[field];

				if (field === Minute || field === Second || field === Hour && !withHours)
					asked = length;
				else if (entry.isNamed && letter !== "c" && (entry.skeleton.lengths[field] === asked || typeOf(c, length) > 0 !== entry.skeleton.types[field] > 0))
					asked = length;

				return (field === Month || field === Weekday || field === Year ? c : letter).repeat(asked);
			});
		}

		// ---- from one date to another ----

		// A pattern for each part that can be the largest one that differs; first is undefined for the usual way, and "" when second is for both dates.
		rangeFor(skeleton: string): Range {
			let r = this.ranges.get(skeleton);

			if (!r)
				this.ranges.set(skeleton, r = this.makeRange(skeleton));

			return r;
		}

		makeRange(skeleton: string): Range {
			const s = read(skeleton), r: Range = { first: [], second: [], whole: this.best(skeleton), date: "", time: "", between: this.line("i")! };
			let date = "", time = "", usualDate = "", usualTime = "", shortTime = ""; // shortTime: one letter for the hour and the minute, and names as long as they are

			// The date and the time, and both in the form that the data has them in.
			s.letters.forEach((c, k) => {
				const n = s.lengths[k], run = c.repeat(n);

				if (k < DayPeriod) {
					date += run;
					usualDate += k === Day || c === "M" && n < 3 || c === "E" && n <= 3 ? c : run;
				}
				else if (k === DayPeriod) {
					time += skeleton.includes(c) ? run : "";
					usualTime += c === "a" ? "" : run;
					shortTime += c === "a" ? "" : run;
				}
				else if (c !== "O") {
					time += run;
					usualTime += k === Second || k === Fraction ? run : c;
					shortTime += k === Hour || k === Minute ? c : run;
				}
			});

			this.rangeSkeletons ??= this.keys("i.");
			const wanted = time ? usualTime : usualDate, [best, kind] = this.nearestRange(wanted), found = best !== undefined && kind !== -1;
			r.date = date && this.best(date);
			r.time = time && this.best(time);

			if (found && !time) {
				// When the month needs more than the skeleton, the larger parts need that and more: d, Md, yMd, GyMd. Otherwise each begins anew.
				let now: [string, string] = [wanted, best], isLonger = false;

				for (const field of [Day, Month, Year, Era]) {
					const other = this.setRange(r, field, ...now, kind);

					if (other && (isLonger ||= field === Month))
						now = other;
				}

				return r;
			}

			// ICU takes the usual widths for a date and its times that stand beside each other.
			if (!found && time && date) {
				r.date = this.best(usualDate);
				r.time = this.best(/[hHKk]/.test(time) ? usualTime.replace(/B+/, run => run.length === 4 ? "B" : run) : usualTime);
			}

			if (found)
				for (const field of [Minute, Hour, DayPeriod])
					this.setRange(r, field, wanted, best, kind);

			const setWhole = (field: number, pattern: string) => { r.first[field] = ""; r.second[field] = pattern; };

			if (time && !date) {
				const full = this.best("yMd" + shortTime);
				setWhole(Era, this.best("GyMd" + shortTime));

				for (const field of [Year, Month, Day])
					setWhole(field, full);
			}
			else if (found) {
				// Another day, month or year: both dates with their times, and with that part.
				let whole = skeleton;

				if (!date.includes("d"))
					setWhole(Day, this.best(whole = "d" + whole));

				// A month that stands alone, L, does not count as one.
				if (!date.includes("M"))
					setWhole(Month, this.best(whole = "M" + whole));

				if (!date.includes("y"))
					setWhole(Year, this.best(whole = "y" + whole));

				if (!date.includes("G"))
					setWhole(Era, this.best("G" + whole));

				// The same day: the date once, then the times.
				for (const field of [DayPeriod, Hour, Minute])
					if (r.first[field] !== undefined)
						this.setSplit(r, field, this.split("both")![2].replace("{0}", () => r.first[field] + r.second[field]).replace("{1}", () => r.date));
			}

			return r;
		}

		rangePattern(skeleton: string, field: number): string | undefined {
			const all = this.pattern("i." + skeleton);
			// "At night to in the evening" counts more than "AM to PM" where a language has both.
			return (field === Hour ? labelled(all, "H") : field === DayPeriod ? labelled(all, "B") : undefined) ?? labelled(all, "GyM\0dahm"[field]);
		}

		// Gives another skeleton, wanted and found, when only that one had a pattern.
		setRange(r: Range, field: number, wanted: string, best: string, kind: number): [string, string] | undefined {
			let pattern = this.rangePattern(best, field), other: [string, string] | undefined;

			if (pattern === undefined) {
				if (isIgnored(best, field))
					return;

				// With 24 hours there is no pattern for morning to afternoon: it is that for another hour.
				if (field === DayPeriod)
					pattern = this.rangePattern(best, Hour);
				else if (field <= Day) {
					const letter = "GyM\0d"[field];
					other = [letter + wanted, letter + best];
					pattern = this.rangePattern(other[1], field);

					if (pattern === undefined && kind === 0) {
						const [near, nearKind] = this.nearestRange(other[1]);
						kind = nearKind;

						if (near !== undefined && kind !== -1)
							pattern = this.rangePattern(best = near, field);
					}
				}
			}

			if (pattern === undefined)
				return;

			this.setSplit(r, field, kind ? widened(wanted, best, pattern, kind) : pattern);
			return other;
		}

		// "d–d MMM" into "d–" and "d MMM": the second date begins where a part comes the second time.
		setSplit(r: Range, field: number, pattern: string) {
			let seen = 0, place = -1;
			change(pattern, (run, letter, f, at) => {
				if (place < 0 && seen >> f & 1)
					place = at;

				seen |= 1 << f;
				return run;
			});
			r.first[field] = place < 0 ? pattern : pattern.slice(0, place);
			r.second[field] = place < 0 ? "" : pattern.slice(place);
		}

		// With a kind: 0 the same, 1 other widths, 2 only another letter for the zone or the hour, -1 other parts.
		nearestRange(wanted: string): [string | undefined, number] {
			const plain = wanted.replace(/z/g, "v").replace(/k/g, "H").replace(/K/g, "h").replace(/[ab]/g, ""), mine = countsOf(plain);
			let least = Infinity, best: string | undefined, kind = 0;

			for (const skeleton of this.rangeSkeletons!) {
				const others = countsOf(skeleton);
				let distance = 0, difference = 1;

				for (const letter in { ...mine, ...others }) {
					const a = mine[letter] ?? 0, b = others[letter] ?? 0;

					if (a === b)
						continue;

					if (!a || !b)
						difference = -1, distance += 0x1000;
					else if (letter === "M" && a <= 2 !== b <= 2)
						distance += 0x100;
					else
						distance += Math.abs(a - b);
				}

				if (distance < least)
					best = skeleton, least = distance, kind = difference;

				if (distance === 0) {
					kind = 0;
					break;
				}
			}

			return [best, plain !== wanted && kind !== -1 ? 2 : kind];
		}
	}

	const countsOf = (skeleton: string) => {
		const counts: Record<string, number> = {};

		for (const letter of skeleton)
			counts[letter] = (counts[letter] ?? 0) + 1;

		return counts;
	};

	const widened = (wanted: string, best: string, pattern: string, kind: number) => {
		const mine = countsOf(wanted), others: Record<string, number> = { a: 1, ...countsOf(best) };
		return change(pattern, (run, c) => {
			const at = c === "L" ? "M" : c, isUsual = (others[at] ?? 0) === run.length;
			let asked = mine[at] ?? 0;

			if (kind === 2) {
				if (c === "v" && mine.z)
					c = "z", asked = mine.z;
				else if (c === "h" && mine.K)
					c = "K";
				else if (c === "H" && mine.k)
					c = "k";
			}

			return c.repeat(isUsual && asked > run.length ? asked : run.length);
		});
	};

	// Whether all parts of a pattern are larger than this one. A part of the day, "at night", does not count for ICU, and a weekday changes with the day.
	const isIgnored = (pattern: string, field: number) => {
		const s = read(pattern);
		return !s.types.some((type, k) => type && k >= field && k !== Zone && s.letters[k] !== "B") && (field !== Day || !s.types[Weekday]);
	};

	const allPatterns = new Map<string, Patterns>();

	const patternsFor = (locale: string, calendar: string) => {
		const key = locale + " " + calendar;
		let p = allPatterns.get(key);

		if (!p)
			allPatterns.set(key, p = new Patterns(locale, calendar));

		return p;
	};

	// ---- writing ----

	// The runs of a pattern: letters, and what stands between them without its quotes.
	const tokensOf = (pattern: string): Token[] => {
		const all: Token[] = [];
		const addText = (text: string) => {
			const last = all[all.length - 1];

			if (last?.field === -1)
				last.text += text;
			else if (text)
				all.push({ text, letter: "", length: 0, field: -1 });
		};

		for (const [run, letter] of pattern.matchAll(/''|'[^']*'?|([A-Za-z])\1*|[^A-Za-z']+/g))
			if (letter !== undefined && fields[letter] !== undefined)
				all.push({ text: "", letter, length: run.length, field: fields[letter]! });
			else
				addText(run === "''" ? "'" : run[0] === "'" ? run.slice(1, run.endsWith("'") ? -1 : undefined) : run);

		return all;
	};

	class Formatter {
		locale!: string; data!: string; system!: string; zone!: string; zoneMinutes: number | undefined; digits!: string[] | undefined; patterns!: Patterns;
		hour = ""; pattern = ""; skeleton = ""; asked = ""; hourLetter = ""; forKinds: (Formatter | undefined)[] = []; dateStyle?: string; timeStyle?: string;

		clock(time: number): Clock {
			const offset: number = this.zoneMinutes === undefined ? zone(this.zone, time) : 60 * this.zoneMinutes, local = time + 1000 * offset, days = Math.floor(local / 86400000), rest = local - 86400000 * days;
			// The days since 1 March of the year 0, in periods of 400 years: http://howardhinnant.github.io/date_algorithms.html
			const z = days + 719468, period = Math.floor(z / 146097), inPeriod = z - period * 146097, year = Math.floor((inPeriod - Math.floor(inPeriod / 1460) + Math.floor(inPeriod / 36524) - Math.floor(inPeriod / 146096)) / 365);
			const inYear = inPeriod - (365 * year + Math.floor(year / 4) - Math.floor(year / 100)), month = Math.floor((5 * inYear + 2) / 153), full = year + period * 400 + (month < 10 ? 0 : 1);
			let era = full > 0 ? 1 : 0, yearOfEra = full > 0 ? full : 1 - full;

			switch (this.patterns.calendar) {
				case "buddhist": era = 0, yearOfEra = full + 543; break;
				case "roc": era = full > 1911 ? 1 : 0, yearOfEra = era ? full - 1911 : 1912 - full; break;
				// Before Meiji there are the Gregorian eras in Japan too.
				case "japanese": {
					const k = eras.findLastIndex(first => days >= first);

					if (k >= 0)
						era = k + 2, yearOfEra = full - firstYears[k] + 1;
				}
			}

			return {
				time, era, year: full, yearOfEra, month: month < 10 ? month + 2 : month - 10, day: inYear - Math.floor((153 * month + 2) / 5) + 1, weekday: ((days + 4) % 7 + 7) % 7,
				hour: Math.floor(rest / 3600000), minute: Math.floor(rest / 60000) % 60, second: Math.floor(rest / 1000) % 60, milli: rest % 1000, offset
			};
		}

		// "g.": of the calendar.
		line(key: string) {
			const lines = this.patterns.lines;
			let found = lines.get(key);

			if (found === undefined)
				lines.set(key, found = key.startsWith("g.") ? this.patterns.split(key.slice(2)) : split(this.data, key));

			return found;
		}

		number(n: number, least: number) {
			const text = (n < 0 ? "-" : "") + String(Math.abs(n)).padStart(least, "0"); // below 0 only before the first Buddhist year
			return this.digits ? [...text].map(c => this.digits![+c] ?? c).join("") : text;
		}

		// The names of months and weekdays: those that stand alone are often the same as those within a date.
		names(usual: string, letter: string, length: number) { return letter !== usual && this.line("g." + letter.repeat(length)) || this.line("g." + usual.repeat(length))!; }

		write(pattern: string, c: Clock, to: Part[]) {
			let tokens = this.patterns.tokens.get(pattern);

			if (!tokens)
				this.patterns.tokens.set(pattern, tokens = tokensOf(pattern));

			// In Japanese a year of an era is written without zeros and in usual digits, and the first one has a name.
			const hasFirstYear = this.patterns.calendar === "japanese" && /^ja\b/.test(this.data) && pattern.includes("年");

			for (const t of tokens)
				add(to, t.field < 0 ? "literal" : types[t.field], t.field < 0 ? t.text : hasFirstYear && t.field === Year ? c.yearOfEra === 1 ? "元" : String(c.yearOfEra) : this.text(t, c, tokens));

			return to;
		}

		text(t: Token, c: Clock, tokens: Token[]): string {
			const n = t.length, width = n === 4 || n === 5 ? n : "";

			switch (t.field) {
				case Era: return this.patterns.calendar !== "japanese" ? this.line("g.G" + width)![c.era] : c.era < 2 ? split(this.data, "g.G" + width)![c.era] : this.line("g.G" + width)![c.era - 2];
				case Year: return this.number(n === 2 ? c.yearOfEra % 100 : c.yearOfEra, n);
				case Month: return n < 3 ? this.number(c.month + 1, n) : this.names("M", t.letter, n)[c.month];
				case Weekday: return this.names("E", t.letter, Math.max(n, 3))[c.weekday];
				case Day: return this.number(c.day, n);
				case DayPeriod: return (t.letter === "B" ? this.partOfDay(c, width, tokens) : undefined) ?? this.line("g.a" + width)![c.hour < 12 ? 0 : 1];
				case Hour: return this.number(t.letter === "H" ? c.hour : t.letter === "K" ? c.hour % 12 : t.letter === "k" ? c.hour || 24 : (c.hour + 11) % 12 + 1, n);
				case Minute: return this.number(c.minute, n);
				case Second: return this.number(c.second, n);
				case Fraction: return this.number(Math.floor(c.milli / (n === 1 ? 100 : n === 2 ? 10 : 1)), n);
				default: return this.zoneText(t.letter, n, c);
			}
		}

		// "in the afternoon": the parts of the day are others in each language. Undefined: morning or afternoon will do.
		partOfDay(c: Clock, width: number | string, tokens: Token[]): string | undefined {
			const rules = this.line("periods"), names = this.patterns.line("B" + width);
			const isSharp = !(c.minute && tokens.some(t => t.field === Minute)) && !(c.second && tokens.some(t => t.field === Second));

			if (rules && isSharp && c.hour === 12 && rules.some(rule => rule.startsWith("noon:"))) {
				const noon = labelled(names, "noon");

				if (noon !== undefined)
					return noon;
			}

			for (const rule of rules ?? []) {
				const [name, hours] = rule.split(":"), [from, end] = hours.split("-");

				if (end !== undefined && (+from < +end ? c.hour >= +from && c.hour < +end : c.hour >= +from || c.hour < +end))
					return labelled(names, name);
			}
		}

		zoneText(letter: string, length: number, c: Clock): string {
			const isLong = length >= 4, size = Math.abs(c.offset), minutes = Math.floor(size / 60) % 60, seconds = size % 60, isUtc = isUtcName(this.zone);

			if (letter === "z" && isUtc) {
				const name = isLong ? this.line("zn.Etc/UTC")?.[1] : "UTC";

				if (name)
					return name;
			}

			const name = this.zoneMinutes === undefined && letter !== "O" ? zone(this.zone, c.time, letter, isLong, this.locale) : undefined;

			if (name !== undefined)
				return name;

			// + and - with hours and minutes, "GMT{0}", "GMT": GMT+3 or GMT+03:00.
			const parts = this.line("zone")!;

			if (size === 0 && letter === "z" && (isUtc || this.zoneMinutes !== undefined))
				return parts[3];

			const text = parts[c.offset < 0 ? 1 : 0].replace(/(H+)(.)mm/, (_, h, colon) => this.number(Math.floor(size / 3600), isLong ? 2 : 1) + (isLong || minutes || seconds ? colon + this.number(minutes, 2) : "") + (seconds ? colon + this.number(seconds, 2) : ""));
			return parts[2].replace("{0}", () => text);
		}

		range(from: number, end: number): Part[] {
			const a = this.clock(from), b = this.clock(end), half = (c: Clock) => c.hour < 12;
			const largest = a.era !== b.era ? Era : a.year !== b.year ? Year : a.month !== b.month ? Month : a.day !== b.day ? Day : half(a) !== half(b) ? DayPeriod : a.hour !== b.hour ? Hour : a.minute !== b.minute ? Minute
				: a.second !== b.second ? Second : a.milli !== b.milli ? Fraction : Count;
			const to: Part[] = [], setShared = () => (to.forEach(p => p.source = "shared"), to);

			const r = this.patterns.rangeFor(this.skeleton), first = r.first[largest], second = r.second[largest];

			if (first === undefined && (largest === Count || isIgnored(this.pattern, largest))) {
				this.write(this.pattern, a, to);
				return setShared();
			}

			// {0} and {1} of a text in the place of two writers.
			const fill = (text: string, zero: () => void, one: () => void) => text.split(/(\{[01]\})/).forEach(p => p === "{0}" ? zero() : p === "{1}" ? one() : add(to, "literal", p));
			const between = (pattern: string) => fill(r.between, () => this.write(pattern, a, to), () => this.write(pattern, b, to));

			if (first === undefined) {
				// The date once and then two times, or two of everything.
				if (largest >= DayPeriod && r.date && r.time)
					fill(this.line("g.both")![2], () => between(r.time), () => this.write(r.date, a, to));
				else
					between(r.whole);
			}
			else if (first === "")
				between(second);
			else {
				this.write(first, a, to);
				this.write(second, b, to);
			}

			// What is there twice belongs to one of the two times, with everything between such parts.
			let from1 = Infinity, to1 = -1, from2 = Infinity, to2 = -1;
			setShared().forEach((p, k) => {
				const n = p.type === "literal" ? -1 : to.findIndex((q, at) => at > k && q.type === p.type);

				if (n >= 0)
					from1 = Math.min(from1, k), to1 = k, from2 = Math.min(from2, n), to2 = Math.max(to2, n);
			});
			to.forEach((p, k) => p.source = k >= from1 && k <= to1 ? "startRange" : k >= from2 && k <= to2 ? "endRange" : "shared");
			return to;
		}
	}

	// Two of one type beside each other are one part.
	const add = (to: Part[], type: string, value: string) => {
		const last = to[to.length - 1];

		if (last && last.type === type)
			last.value += value;
		else if (value)
			to.push({ type, value });
	};

	const join = (parts: Part[]) => {
		let text = "";

		for (const p of parts)
			text += p.value;

		return text;
	};

	// ---- the options ----

	// In the one form that the value of such an option has.
	const typeOption = (o: any, key: "calendar" | "numberingSystem") => {
		const v = option(o, key);

		if (v !== undefined && !/^[a-z\d]{3,8}(-[a-z\d]{3,8})*$/i.test(v))
			throw new RangeError(`Invalid ${key} : ${v}`);

		return v && new Intl.Locale("en", { [key]: v })[key];
	};

	const knowsNumbers = (system: string) => new Intl.NumberFormat("en", { numberingSystem: system }).resolvedOptions().numberingSystem === system;

	const offsetName = (minutes: number) => {
		const size = Math.abs(minutes), two = (n: number) => String(n).padStart(2, "0");
		return (minutes < 0 ? "-" : "+") + two(Math.floor(size / 60)) + ":" + two(size % 60);
	};

	const setZone = (f: Formatter, v: any) => {
		if (v === undefined) {
			f.zone = zone();

			if (f.zone !== undefined)
				return;

			f.zoneMinutes = -new Date().getTimezoneOffset() + 0;
			f.zone = f.zoneMinutes ? offsetName(f.zoneMinutes) : "UTC";
			return;
		}

		v = `${v}`;
		const offset = /^([+-])([01]\d|2[0-3])(?::?([0-5]\d))?$/.exec(v);

		if (offset) {
			f.zoneMinutes = (offset[1] === "-" ? -1 : 1) * (60 * +offset[2] + +(offset[3] ?? 0)) + 0;
			f.zone = offsetName(f.zoneMinutes);
			return;
		}

		f.zone = zone(v);
	};

	const isUtcName = (name: string) => /^(Etc\/)?(UTC|GMT|UCT|Universal|Zulu|Greenwich|GMT0|GMT[+-]0)$/.test(name);

	const setPattern = (f: Formatter, pattern: string, hour: string) => {
		let hasHour = false;
		f.pattern = change(pattern, (run, _, field) => field === Hour ? (hasHour = true, hour.repeat(run.length)) : run);
		f.hour = hasHour ? hour : "";
		f.skeleton = skeletonOf(f.pattern);
	};

	const setStyles = (f: Formatter, hour: string) => {
		const date = f.dateStyle && f.patterns.split("date")![styles.indexOf(f.dateStyle)], k = styles.indexOf(f.timeStyle!);
		let time = f.timeStyle && f.patterns.split("time")![k];

		// A tag such as de-u-hc-h12 chooses the pattern of the time, "3:04 PM", and an option only changes that of the language: "03:04 PM".
		if (time && f.locale.includes("-hc-"))
			time = f.patterns.best(hour + ["mmsszzzz", "mmssz", "mmss", "mm"][k]);

		let pattern = !date ? time! : !time ? date : f.patterns.both(styles.indexOf(f.dateStyle!), date, time);

		// With another clock than the pattern has, 12 hours and not 24, it is chosen anew.
		if (time && isTwelve(/[hHKk]/.exec(time)?.[0] ?? "") !== isTwelve(hour))
			pattern = f.patterns.best(skeletonOf(pattern).replace(/[aB]/g, "").replace(/[hHKk]/g, hour), true);

		setPattern(f, pattern, hour);
	};

	// CreateDateTimeFormat. required and defaults: 1 for the date, 2 for the time, 3 for both.
	// ownZone: that of a Temporal.ZonedDateTime, which writes it when a script asks for nothing.
	const create = (locales: any, given: any, required: number, defaults: number, ownZone?: string): Formatter => {
		const requested = Intl.getCanonicalLocales(locales), o = looseOptions(given), f = new Formatter();
		option(o, "localeMatcher", ["lookup", "best fit"]);
		const wishes = [typeOption(o, "calendar"), undefined, typeOption(o, "numberingSystem")];
		const twelve = o.hour12, cycle = option(o, "hourCycle", cycles), first = Intl.NumberFormat.supportedLocalesOf(requested)[0], tag = first === undefined ? undefined : new Intl.Locale(first);
		f.data = f.locale = new Intl.NumberFormat(tag ? tag.baseName : []).resolvedOptions().locale;
		// hour12 counts more than hourCycle. In Japan the hours of 12 begin with 0.
		wishes[1] = twelve === undefined ? cycle : !twelve ? "h23" : f.data.includes("-JP") ? "h11" : "h12";
		const knows = [(v: string) => hasCalendar(f.data, v), (v: string) => cycles.includes(v), knowsNumbers];
		let extension = "";
		// ResolveLocale for ca, hc and nu.
		const values = ["gregory", undefined, split(f.data, "num")![0]].map((value, k) => {
			const wanted = [tag?.calendar, tag?.hourCycle, tag?.numberingSystem][k], wish = wishes[k];
			let more = "";

			if (wanted && knows[k](wanted))
				value = wanted, more = `-${["ca", "hc", "nu"][k]}-${wanted}`;

			if (wish !== undefined && wish !== value && knows[k](wish))
				value = wish, more = "";

			extension += more;
			return value;
		});

		if (extension)
			f.locale += "-u" + extension;

		f.system = values[2]!;
		f.patterns = patternsFor(f.data, values[0]!);
		const hour = hourLetters[cycles.indexOf(values[1] ?? hourCycleOf(f.data))];
		const wantedZone = o.timeZone;

		if (ownZone !== undefined && wantedZone !== undefined)
			throw new TypeError("a Temporal.ZonedDateTime has a time zone of its own, so timeZone cannot be an option");

		setZone(f, ownZone ?? wantedZone);
		let skeleton = "", hasDate = false, hasTime = false;
		options.forEach((name, k) => {
			let run = "";

			if (k === 9) {
				const v = o[name], n = v === undefined ? 0 : +v;

				if (v !== undefined && !(n >= 1 && n <= 3))
					throw new RangeError(name + " value is out of range.");

				run = "S".repeat(Math.floor(n));
			}
			else {
				const v = option(o, name, isWord(k) ? words : k === 3 ? [...numbers, ...words] : k === 10 ? zoneNames : numbers), letter = k === 6 ? hour : letters[k];

				if (v !== undefined)
					run = k === 10 ? zoneLetters[zoneNames.indexOf(v)] : letter.repeat(words.includes(v) ? wordLengths[words.indexOf(v)] : v === "2-digit" ? 2 : 1);
			}

			if (run) {
				skeleton += run;
				hasDate ||= k === 0 || k >= 2 && k <= 4;
				hasTime ||= k >= 5 && k <= 9;
			}
		});
		option(o, "formatMatcher", ["basic", "best fit"]);
		f.dateStyle = option(o, "dateStyle", styles);
		f.timeStyle = option(o, "timeStyle", styles);

		if (f.system !== "latn")
			f.digits = [...new Intl.NumberFormat("en", { numberingSystem: f.system, useGrouping: false }).format(9876543210)].reverse();

		f.asked = skeleton;
		f.hourLetter = hour;

		if (f.dateStyle || f.timeStyle) {
			if (skeleton)
				throw new TypeError(`Can't set option ${options[letters.indexOf(skeleton[0].replace(/[HKk]/, "h").replace(/[Ov]/, "z"))]} when ${f.dateStyle ? "dateStyle" : "timeStyle"} is used`);

			if (required === 1 && f.timeStyle || required === 2 && f.dateStyle)
				throw new TypeError("Invalid option : " + (required === 1 ? "timeStyle" : "dateStyle"));

			setStyles(f, hour);
			return f;
		}

		if (!(required & 1 && hasDate || required & 2 && hasTime))
			skeleton += (defaults & 1 ? "yMd" : "") + (defaults & 2 ? hour + "ms" : "") + (ownZone !== undefined && !/[zOv]/.test(skeleton) ? "z" : "");

		setPattern(f, f.patterns.best(skeleton, true), hour);
		return f;
	};

	// ---- values of Temporal: ../TemporalDates.cs ----

	// By kind, without ZonedDateTime: the letters of a pattern that it has, and the parts that it is written with when a script asks for none.
	const kinds = ["PlainDate", "PlainDateTime", "PlainYearMonth", "PlainMonthDay", "ZonedDateTime", "PlainTime", "Instant"];
	const kindLetters = [/[^GyMLEcd]/g, /[zOv]/g, /[^GyML]/g, /[^MLd]/g, /^/, /[^aBhHKkmsS]/g, /^/], kindDefaults = ["yMd", "yMdhms", "yM", "Md", "", "hms", "yMdhms"];

	const forTemporal = (f: Formatter, [kind, , calendar]: [number, number, string, string]): Formatter => {
		if (kind === 4)
			throw new TypeError("a Temporal.ZonedDateTime has a time zone of its own: call its toLocaleString, or format its toInstant()");

		checkCalendar(f, kind, calendar);
		const made = f.forKinds[kind] ??= newForKind(f, kind);

		if (!made)
			throw new TypeError(`nothing of a Temporal.${kinds[kind]} is among the parts that were asked for`);

		return made;
	};

	const checkCalendar = (f: Formatter, kind: number, calendar: string) => {
		if (kind < 5 && (kind === 2 || kind === 3 || calendar !== "iso8601") && calendar !== f.patterns.calendar)
			throw new RangeError(`a Temporal.${kinds[kind]} of the calendar ${calendar} cannot be written in the calendar ${f.patterns.calendar}`);
	};

	const newForKind = (f: Formatter, kind: number): Formatter | undefined => {
		const only = (skeleton: string) => skeleton.replace(kindLetters[kind], ""), isPart = /[^GzOv]/;
		let pattern: string;

		if (f.dateStyle || f.timeStyle) {
			if (kind === 5 ? !f.timeStyle : !f.dateStyle && kind !== 1 && kind !== 6)
				return;

			const kept = only(f.skeleton);
			pattern = kept === f.skeleton ? f.pattern : f.patterns.best(kept, true);
		}
		else {
			let kept = only(f.asked);

			// An era and a zone alone are no parts: the usual ones come with them.
			if (!isPart.test(kept)) {
				if (isPart.test(f.asked))
					return;

				kept += kindDefaults[kind].replace("h", f.hourLetter);
			}

			pattern = f.patterns.best(kept, true);
		}

		const made: Formatter = Object.assign(new Formatter(), f, { forKinds: [] });

		if (kind !== 6)
			made.zone = "UTC", made.zoneMinutes = 0;

		setPattern(made, pattern, f.hourLetter);
		return made;
	};

	const hourCycleOf = (locale: string) => new Intl.Locale(locale).getHourCycles()[0];

	// ---- the class ----

	const formatters = new WeakMap<object, Formatter & { bound?: Function }>(), fallback = Symbol("IntlLegacyConstructedSymbol");

	// Not a class, because Intl.DateTimeFormat() without new gives one too.
	const DateTimeFormat: any = function DateTimeFormat(this: any) {
		const f = create(arguments[0], arguments[1], 3, 1), self = new.target ? this : Object.create(DateTimeFormat.prototype);
		formatters.set(self, f);

		if (!new.target && Object(this) === this && Function.prototype[Symbol.hasInstance].call(DateTimeFormat, this)) {
			Object.defineProperty(this, fallback, { value: self });
			return this;
		}

		return self;
	};

	const formatterOf = (self: any, name: string) => {
		let f = formatters.get(self);

		if (!f && Object(self) === self && Function.prototype[Symbol.hasInstance].call(DateTimeFormat, self))
			f = formatters.get(self[fallback]);

		if (!f)
			throw new TypeError(`Method Intl.DateTimeFormat.prototype.${name} called on incompatible receiver`);

		return f;
	};

	const timeOf = (v: number) => {
		if (!(Math.abs(v) <= 8.64e15))
			throw new RangeError("Invalid time value");

		return Math.trunc(v) + 0;
	};

	const partsOf = (f: Formatter, v: any): Part[] => {
		const value = temporal(v);

		if (!value)
			return dateParts(f, v);

		f = forTemporal(f, value);
		return f.write(f.pattern, f.clock(value[1]), []);
	};

	const dateParts = (f: Formatter, v: any) => f.write(f.pattern, f.clock(v === undefined ? Date.now() : timeOf(+v)), []);

	const rangeOf = (f: Formatter, from: any, end: any) => {
		if (from === undefined || end === undefined)
			throw new TypeError((from === undefined ? "startDate" : "endDate") + " cannot be undefined");

		const first = temporal(from), second = temporal(end);

		if (first || second) {
			if (first?.[0] !== second?.[0])
				throw new TypeError("a range of Temporal needs two values of one kind");

			forTemporal(f, first!);
			return forTemporal(f, second!).range(first![1], second![1]);
		}

		from = +from;
		end = +end;
		return f.range(timeOf(from), timeOf(end));
	};

	class Methods {
		get format() {
			const f = formatterOf(this, "format");

			if (!f.bound)
				Object.defineProperty(f.bound = (date: any) => join(partsOf(f, date)), "name", { value: "" });

			return f.bound;
		}

		formatToParts(date: any) { return partsOf(formatterOf(this, "formatToParts"), date); }
		formatRange(startDate: any, endDate: any) { return join(rangeOf(formatterOf(this, "formatRange"), startDate, endDate)); }
		formatRangeToParts(startDate: any, endDate: any) { return rangeOf(formatterOf(this, "formatRangeToParts"), startDate, endDate); }

		resolvedOptions() {
			const f = formatterOf(this, "resolvedOptions"), o: any = { locale: f.locale, calendar: f.patterns.calendar, numberingSystem: f.system, timeZone: f.zone };

			if (f.hour) {
				o.hourCycle = cycles[hourLetters.indexOf(f.hour)];
				o.hour12 = isTwelve(f.hour);
			}

			if (!f.dateStyle && !f.timeStyle) {
				const s = read(f.skeleton);
				options.forEach((name, k) => {
					const field = fields[letters[k]]!, n = s.lengths[field], letter = s.letters[field];

					// A calendar has an era in each of its patterns, "G", also when nobody asked for one.
					if (n && !(k === 5 && letter !== "B") && !(k === 1 && n < 3))
						o[name] = k === 9 ? n : k === 10 ? zoneNames[zoneLetters.indexOf(letter.repeat(n))] : isWord(k) || k === 3 && n > 2 ? n === 5 ? "narrow" : n === 4 ? "long" : "short" : n === 2 ? "2-digit" : "numeric";
				});
			}

			if (f.dateStyle)
				o.dateStyle = f.dateStyle;

			if (f.timeStyle)
				o.timeStyle = f.timeStyle;

			return o;
		}
	}

	const { constructor, ...methods } = Object.getOwnPropertyDescriptors(Methods.prototype);
	Object.defineProperties(DateTimeFormat.prototype, methods);
	finish(DateTimeFormat, "DateTimeFormat");
	Object.defineProperty(DateTimeFormat, "prototype", { writable: false });
	// ---- dates ----

	const time = Date.prototype.getTime;
	const locale = (required: number, defaults: number) => {
		let last: Formatter | undefined, lastLocale: any, lastZone = 0;
		return (self: any, locales: any, given: any) => {
			const t = time.call(self), isUsual = given === undefined && (locales === undefined || typeof locales === "string"), zone = new Date().getTimezoneOffset();

			if (t !== t)
				return "Invalid Date";

			if (!isUsual)
				return join(partsOf(create(locales, given, required, defaults), t));

			if (!last || lastLocale !== locales || lastZone !== zone)
				last = create(locales, given, required, defaults), lastLocale = locales, lastZone = zone;

			return join(partsOf(last, t));
		};
	};
	const all = locale(3, 3), date = locale(1, 1), hours = locale(2, 2);
	replace(Date.prototype, {
		toLocaleString(this: any, locales: any = undefined, options: any = undefined) { return all(this, locales, options); },
		toLocaleDateString(this: any, locales: any = undefined, options: any = undefined) { return date(this, locales, options); },
		toLocaleTimeString(this: any, locales: any = undefined, options: any = undefined) { return hours(this, locales, options); }
	});

	kinds.forEach((name, kind) => {
		const proto = (globalThis as any).Temporal?.[name].prototype, wants = kind === 5 ? 2 : kind === 0 || kind === 2 || kind === 3 ? 1 : 3;
		const functions = {
			toLocaleString(this: any, locales: any = undefined, options: any = undefined) {
				const value = temporal(this);

				if (value?.[0] !== kind)
					throw new TypeError("this is not a Temporal." + name);

				let f = create(locales, options, wants, wants, value[3]);

				if (kind === 4)
					checkCalendar(f, kind, value[2]);
				else
					f = forTemporal(f, value);

				return join(f.write(f.pattern, f.clock(value[1]), []));
			}
		};

		if (proto)
			replace(proto, functions);
	});

	return { DateTimeFormat };
}
