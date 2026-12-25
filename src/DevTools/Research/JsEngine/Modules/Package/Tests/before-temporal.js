// What temporal-polyfill expects of an engine and ours does not have: Intl.DateTimeFormat, from which it takes the zone of the machine and the changes of all others. This one knows UTC only.
globalThis.Intl ??= {};
Intl.DateTimeFormat ??= class DateTimeFormat {
	#zone;
	constructor(languages, options) {
		this.#zone = options?.timeZone ?? "UTC";
		if (!/^(utc|(etc\/)?gmt|etc\/utc)$/i.test(this.#zone)) throw new RangeError("There are no data of the time zone " + this.#zone);
	}
	resolvedOptions() { return { locale: "en", calendar: "gregory", numberingSystem: "latn", timeZone: "UTC" }; }
	format(time) { return String(time); }
	static supportedLocalesOf() { return ["en"]; }
};
