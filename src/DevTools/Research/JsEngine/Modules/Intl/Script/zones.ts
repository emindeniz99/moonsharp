// Time zones with names, from zones.txt of ../../Zones, and what they are called, from zone-names.txt. The same as ../../Zones/FileZone.cs and ../DateZone.cs, but the sum of the file is not looked at. All times here are
// whole seconds since 1970, and offsets seconds east of Greenwich.
(own: Own) => {
	"use strict";
	const { find, labelled, regionOf, parse } = own;
	type Zone = { id: string, primary: string, offsetAt(second: number): number, changeAfter(second: number): number | undefined, changeBefore(second: number): number | undefined, key?: string, groups?: string[] };
	type Change = (year: number) => number; // when a time of the year begins, in local seconds

	// ---- the file ----

	const lines = new Map<string, string>(); // by the name in capitals

	if (own.zoneText !== undefined) {
		if (!own.zoneText.startsWith("JsEngine zones 1 "))
			throw new RangeError("this is no zones.txt of this version");

		for (const line of own.zoneText.split("\n").slice(1))
			if (line)
				lines.set(line.slice(0, line.search(/[=>]/)).toUpperCase(), line);
	}

	const digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_", day = 86400;
	const daysTo = (year: number, month: number) => {
		const y = month > 2 ? year : year - 1, group = Math.floor(y / 400), inGroup = y - group * 400; // years that begin in March: then the leap day is the last one
		return group * 146097 + inGroup * 365 + Math.floor(inGroup / 4) - Math.floor(inGroup / 100) + Math.floor((153 * ((month + 9) % 12) + 2) / 5) - 719468;
	};
	const clock = (text: string) => {
		const [, sign, hours, minutes = 0, seconds = 0] = /^(-?)(\d+)(?::(\d+))?(?::(\d+))?$/.exec(text)!;
		return (sign ? -1 : 1) * (+hours * 3600 + +minutes * 60 + +seconds);
	};

	// "M3.5.0/2", "J60" or "59".
	const changeOf = (text: string): Change => {
		const [when, time = "2"] = text.split("/"), at = clock(time);

		if (when[0] !== "M") {
			const n = +when.replace("J", "");
			return year => (daysTo(year, 1) + n - (when[0] === "J" && !(n >= 60 && daysTo(year, 3) - daysTo(year, 2) === 29) ? 1 : 0)) * day + at;
		}

		const [month, week, weekday] = when.slice(1).split(".").map(Number);
		return year => {
			const first = daysTo(year, month), next = month < 12 ? daysTo(year, month + 1) : daysTo(year + 1, 1), days = first + (weekday - ((first + 4) % 7 + 7) % 7 + 7) % 7 + (week - 1) * 7;
			return (days >= next ? days - 7 : days) * day + at;
		};
	};

	// "7200,10800 <+03>-3 1abc1!-12345!..": the offsets, the rule for the years after the last change, and the changes, in quarters of an hour since the one before or, between !, in seconds.
	const zoneOf = (id: string, primary: string, data: string): Zone => {
		const [list, rule, changes = ""] = data.split(" "), offsets = list.split(",").map(Number), times: number[] = [], which: number[] = [];
		let last = -(2 ** 31);

		for (const [, k, seconds, quarters] of changes.matchAll(/(.)(?:!(-?\d+)!|(...))/g)) {
			last += seconds !== undefined ? +seconds : [...quarters].reduce((n, c) => n * 64 + digits.indexOf(c), 0) * 900;
			times.push(last);
			which.push(offsets[digits.indexOf(k)]);
		}

		const [, usualText, summerText, startText, endText] = /^(?:<[^>]*>|[A-Za-z]+)([-\d:]+)(?:(?:<[^>]*>|[A-Za-z]+)([-\d:]*),([^,]+),([^,]+))?$/.exec(rule)!;
		const usual = -clock(usualText), summer = summerText ? -clock(summerText) : usual + 3600, hasSummer = startText !== undefined, start = hasSummer ? changeOf(startText) : undefined, end = hasSummer ? changeOf(endText) : undefined;
		const startIn = (year: number) => start!(year) - usual, endIn = (year: number) => end!(year) - summer, final = times.length ? times[times.length - 1] : -Infinity;

		const yearOf = (second: number) => {
			const days = Math.floor((second + usual) / day);
			let year = 1970 + Math.floor(days * 400 / 146097);

			while (daysTo(year, 1) > days) year--;
			while (daysTo(year + 1, 1) <= days) year++;

			return year;
		};

		// How many of the times are not after this second.
		const countTo = (second: number) => {
			let from = 0, to = times.length;

			while (from < to) {
				const middle = from + to >> 1;
				times[middle] <= second ? from = middle + 1 : to = middle;
			}

			return from;
		};

		const offsetAt = (second: number) => {
			const count = countTo(second);

			if (count < times.length)
				return count ? which[count - 1] : offsets[0];

			if (!hasSummer)
				return usual;

			const year = yearOf(second), start = startIn(year), end = endIn(year);
			return (start < end ? second >= start && second < end : second >= start || second < end) ? summer : usual;
		};

		// The changes of the rule about this second.
		const byRule = (second: number) => {
			const year = hasSummer ? yearOf(second) : 0;
			return hasSummer ? [year - 1, year, year + 1].flatMap(y => [startIn(y), endIn(y)]).filter(at => at > final && offsetAt(at) !== offsetAt(at - 1)) : [];
		};

		return {
			id, primary, offsetAt,
			changeAfter(second) {
				const count = countTo(second), after = count < times.length ? [times[count]] : byRule(second).filter(at => at > second);
				return after.length ? Math.min(...after) : undefined;
			},
			changeBefore(second) {
				const count = countTo(second), before = count === times.length ? byRule(second).filter(at => at <= second) : [];
				return before.length ? Math.max(...before) : count ? times[count - 1] : undefined;
			}
		};
	};

	const odd = "GMT UTC UCT GMT0".split(" "), zones = new Map<string, Zone>();

	const zoneFor = (name: string): Zone | undefined => {
		const key = name.toUpperCase();
		let zone = zones.get(key);

		if (zone)
			return zone;

		// UTC and its other names, which need no data.
		const utc = /^(ETC\/)?(UTC|GMT|UCT|UNIVERSAL|ZULU|GREENWICH|GMT0|GMT[+-]0)$/.exec(key);

		if (utc) {
			const id = (utc[1] ? "Etc/" : "") + (odd.includes(utc[2]) || utc[2].startsWith("GMT") ? utc[2] : utc[2][0] + utc[2].slice(1).toLowerCase());
			zone = { id, primary: "UTC", offsetAt: () => 0, changeAfter() { return undefined; }, changeBefore() { return undefined; } };
		} else {
			const line = lines.get(key);

			if (line === undefined)
				return;

			const place = line.search(/[=>]/), id = line.slice(0, place), primary = line[place] === ">" ? line.slice(place + 1) : id, dataOf = (name: string) => { const line = lines.get(name.toUpperCase())!; return line.slice(line.indexOf("=") + 1); };
			const data = dataOf(primary);
			zone = zoneOf(id, primary, data[0] === "@" ? dataOf(data.slice(1)) : data);
		}

		// What CLDR calls it, Asia/Calcutta, and its line: the country, and the groups of zones that it was in, the newest first.
		const named = (name: string) => find("", "zo." + name);
		zone.key = zone.id;
		let line = named(zone.id) ?? named(zone.key = zone.primary);

		if (line?.[0] === ">")
			line = named(zone.key = line.slice(1));

		zone.groups = line?.split("|") ?? (named("Etc/UTC") !== undefined && named(zone.key) === undefined && zone.primary === "UTC" ? [""] : undefined);
		zones.set(key, zone);
		return zone;
	};

	const wanted = (name: string): Zone => {
		const zone = zoneFor(name);

		if (!zone)
			throw new RangeError(`Invalid time zone specified: ${name.slice(0, 100)}` + (lines.size ? ": zones.txt does not have it" : ": the game has given no zones with names. Add the file zones.txt to the game"));

		return zone;
	};

	// ---- summer: a time for which the clocks were put forward and are put back within a year ----

	const halfYear = 184 * day, longest = 345 * day; // in Morocco summer ends for the Ramadan alone

	const isOwnSummer = (z: Zone, second: number) => {
		const from = z.changeBefore(second), end = z.changeAfter(second), now = z.offsetAt(second);
		return from !== undefined && end !== undefined && end - from < longest && z.offsetAt(from - 1) < now && z.offsetAt(end) < now;
	};

	// Where summer stays, as in Vancouver since 2026, or ends when the zone moves to another group, the zone after which the group is named tells it.
	const isSummer = (z: Zone, second: number, group: string) => {
		if (isOwnSummer(z, second))
			return true;

		const reference = group ? referenceOf(group, "") : z.key!, golden = reference === z.key ? undefined : zoneFor(reference);
		return !!golden && golden.offsetAt(second) === z.offsetAt(second) && isOwnSummer(golden, second);
	};

	const hasSummerNear = (z: Zone, second: number) => {
		const before = z.changeBefore(second), after = z.changeAfter(second);
		return before !== undefined && second - before < halfYear && isOwnSummer(z, before - 1) || after !== undefined && after - second < halfYear && isOwnSummer(z, after);
	};

	// ---- names ----

	const groupAt = (z: Zone, second: number) => {
		for (const group of z.groups!.slice(1)) {
			const [name, since] = group.split(" ");

			if (since === undefined || second >= 60 * +since)
				return name;
		}

		return "";
	};

	// m.America_Central=America/Chicago|CA:America/Winnipeg|..
	const referenceOf = (group: string, region: string) => {
		const line = find("", "zo.m." + group) ?? "";
		return labelled(line, region) ?? line.split("|")[0];
	};

	// which: 0 generic, 1 standard, 2 summer, and three more for the short ones.
	const part = (locale: string, key: string, which: number, isLong: boolean) => find(locale, "na." + key)?.split("|")[isLong ? which : which + 3] || undefined;
	const nameOf = (z: Zone, locale: string, group: string, which: number, isLong: boolean) => part(locale, "zn." + z.key, which, isLong) ?? (group ? part(locale, "z." + group, which, isLong) : undefined);
	const cityOf = (z: Zone, locale: string) => find(locale, "na.zc." + z.key) ?? z.key!.slice(z.key!.lastIndexOf("/") + 1).replace(/_/g, " ");

	// "Eastern Time", "ET" or "New York Time".
	const genericOf = (z: Zone, second: number, locale: string, isLong: boolean): string | undefined => {
		if (find(locale, "na.locale") === undefined)
			return;

		const group = groupAt(z, second), generic = group ? part(locale, "z." + group, 0, isLong) : undefined, found = part(locale, "zn." + z.key, 0, isLong);

		if (found !== undefined)
			return found;

		// Without summer about this time it is the standard time, unless both have one name.
		if (group && !isSummer(z, second, group) && !hasSummerNear(z, second)) {
			const usual = nameOf(z, locale, group, 1, isLong);

			if (usual !== undefined && usual.toLowerCase() !== generic?.toLowerCase())
				return usual;
		}

		const patterns = find(locale, "zone")!.split("|"), country = z.groups![0].replace("*", ""), countryName = () => find(locale, "na.t." + country) ?? country;

		if (generic === undefined)
			return country ? patterns[4].replace("{0}", () => z.groups![0].endsWith("*") ? countryName() : cityOf(z, locale)) : undefined;

		// Another offset than the zone after which the group is named: "Central Time (Regina)".
		const reference = referenceOf(group, regionOf(parse(locale.replace(/-[a-z\d]-.*/, "")))), golden = reference === z.key ? undefined : zoneFor(reference), offset = z.offsetAt(second);

		if (!golden || golden.offsetAt(second + offset - golden.offsetAt(second)) === offset) // at the same time of the clock there
			return generic;

		return patterns[7].replace("{0}", () => country && referenceOf(group, country) === z.key ? countryName() : cityOf(z, locale)).replace("{1}", () => generic);
	};

	const here = own.timeZone === undefined ? undefined : wanted(own.timeZone);

	return {
		zone(name?: string, time?: number, letter?: string, isLong = false, locale = ""): any {
			if (name === undefined)
				return here?.id;

			const z = wanted(name);

			if (time === undefined)
				return z.id;

			const second = Math.floor(time / 1000);

			if (letter === undefined)
				return z.offsetAt(second);

			if (!z.groups)
				return;

			if (letter === "v")
				return genericOf(z, second, locale, isLong);

			const group = groupAt(z, second);
			return nameOf(z, locale, group, isSummer(z, second, group) ? 2 : 1, isLong);
		},
		zones: () => [...lines.values()].filter(line => line.search(/[=>]/) === line.indexOf("=")).map(line => line.slice(0, line.indexOf("=")))
	};
}
