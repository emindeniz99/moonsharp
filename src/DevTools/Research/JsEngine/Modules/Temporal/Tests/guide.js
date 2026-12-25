// The examples of ../guide.md, which check.sh puts in front of this: what they give for times that are known.
(function () {
	const bad = [];
	let good = 0;
	const is = (got, expected) => { if (JSON.stringify(got) === JSON.stringify(expected)) good++; else bad.push(JSON.stringify(got) + " and not " + JSON.stringify(expected)); };
	const at = s => Temporal.ZonedDateTime.from(s), then = s => Temporal.Instant.from(s);
	const eve = at("2026-12-24T22:00+01:00[+01:00]");
	is(dailyReward(undefined, eve), { canClaim: true, isStreak: false, secondsLeft: 7200, today: "2026-12-24" });
	is(dailyReward("2026-12-24", eve), { canClaim: false, isStreak: false, secondsLeft: 7200, today: "2026-12-24" });
	is(dailyReward("2026-12-23", eve), { canClaim: true, isStreak: true, secondsLeft: 7200, today: "2026-12-24" });
	is(dailyReward("2026-12-24", at("2026-12-25T00:00+01:00[+01:00]")), { canClaim: true, isStreak: true, secondsLeft: 86400, today: "2026-12-25" });
	is(dailyReward("2026-03-28", at("2026-03-29T00:00[Europe/Paris]")).secondsLeft, 23 * 3600); // the clock goes to 3 at 2
	is(dailyReward("2026-10-24", at("2026-10-25T00:00[Europe/Paris]")).secondsLeft, 25 * 3600);
	is(typeof dailyReward().secondsLeft, "number");
	is(seasonText(then("2026-12-24T21:00Z")), "66 days 3 hours");
	is(seasonText(then("2027-02-28T21:30:30Z")), "2 hours 30 minutes");
	is(seasonText(then("2027-03-01T00:00Z")), "The season is over");
	is(Temporal.PlainDate.from("2027-03-01").toZonedDateTime("+03:00").toInstant().toString(), "2027-02-28T21:00:00Z");
	is(typeof Temporal.PlainDate.from("2027-03-01").toZonedDateTime(Temporal.Now.timeZoneId()).toInstant().epochMilliseconds, "number");
	is(startBuilding(8, then("2026-12-24T12:30Z")), "2026-12-24T20:30:00Z");
	is(secondsUntil("2026-12-24T20:30:00Z", then("2026-12-24T20:29:29.5Z")), 31);
	is(secondsUntil("2026-12-24T20:30:00Z", then("2026-12-25T00:00Z")), 0);
	return bad.concat("guide.md: " + good + " good, " + bad.length + " bad").join("\n");
})()
