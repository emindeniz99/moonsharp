// What a formatter has to know of a value of Temporal, whichever Temporal the game has: ours in C#, or one of npm as a package.
(own: Own) => {
	"use strict";
	const global: any = globalThis, kinds = ["PlainDate", "PlainDateTime", "PlainYearMonth", "PlainMonthDay", "ZonedDateTime", "PlainTime", "Instant"]; // of ../../Zones/TemporalValue.cs
	let readers: ((value: any) => [number, number, string, string])[] | undefined;

	const readerOf = (name: string, kind: number) => {
		const proto = global.Temporal[name].prototype, toString = proto.toString, getter = (key: string) => Object.getOwnPropertyDescriptor(proto, key)!.get!;

		if (kind === 4 || kind === 6) {
			const time = getter("epochMilliseconds"), calendar = kind === 4 ? getter("calendarId") : undefined, zone = kind === 4 ? getter("timeZoneId") : undefined;
			return (value: any): any => [kind, time.call(value), calendar?.call(value), zone?.call(value)];
		}

		// "-000001-02-03T04:05:06.789[u-ca=iso8601]": of a month and a day too, whose year is the one that it has inside.
		return (value: any): any => {
			const [, year = "1970", month = "01", day = "01", hour = 0, minute = 0, second = 0, fraction = "", calendar] =
				/^(?:([+-]?\d{4,6})-(\d\d)-(\d\d))?T?(?:(\d\d):(\d\d):(\d\d)(?:\.(\d+))?)?(?:\[u-ca=(.*)\])?$/.exec(toString.call(value, { calendarName: "always" }))!;
			const date = new Date(0);
			date.setUTCFullYear(+year, +month - 1, +day);
			return [kind, date.getTime() + ((+hour * 60 + +minute) * 60 + +second) * 1000 + Math.floor(+(fraction + "000").slice(0, 3)), calendar];
		};
	};

	return {
		temporalKinds: kinds,
		temporal(value: any): [number, number, string, string] | undefined {
			if (Object(value) !== value || value instanceof Date)
				return;

			if (!readers) {
				// A getter: a Temporal that comes at its first touch, so there is no value of it yet.
				if (!Object.getOwnPropertyDescriptor(global, "Temporal")?.value)
					return;

				readers = kinds.map(readerOf);
			}

			// Each function of Temporal refuses what is not its own.
			for (const read of readers)
				try {
					return read(value);
				} catch (e) {
					if (!(e instanceof TypeError))
						throw e;
				}
		}
	};
}
