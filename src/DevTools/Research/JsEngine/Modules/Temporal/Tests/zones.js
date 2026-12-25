// For zones.sh. NAMES: [name, a seed]. All changes of these zones from FROM to TO, both ways, and with COUNT the offsets at so many random times.
(function () {
	const lines = [];

	for (let [name, seed] of NAMES) {
		let start;

		try {
			start = Temporal.Instant.from(FROM + "-01-01T00Z").toZonedDateTimeISO(name);
		} catch (e) {
			continue; // Node has no Factory
		}

		for (let k = 0; k < COUNT; k++) {
			seed = seed * 48271 % 2147483647; // the same as in zones.py
			const time = -4102444800 + seed * 6;
			lines.push(name + " " + time + " " + Temporal.Instant.fromEpochMilliseconds(time * 1000).toZonedDateTimeISO(name).offsetNanoseconds / 1e9);
		}

		if (COUNT) continue;

		const end = start.withTimeZone("UTC").with({ year: TO }).withTimeZone(name), forward = [], back = [];
		for (let z = start; (z = z.getTimeZoneTransition("next")) && z.epochMilliseconds < end.epochMilliseconds;) forward.push(z.epochMilliseconds / 1000 + z.offset);
		for (let z = end; (z = z.getTimeZoneTransition("previous")) && z.epochMilliseconds > start.epochMilliseconds;) back.unshift(z.epochMilliseconds / 1000 + z.offset);
		lines.push(name + " " + start.offset + " " + forward.join(" "));
		if (forward.join() != back.join()) lines.push(name + " the other way " + back.join(" "));
	}

	return lines.join("\n");
})()
