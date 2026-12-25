// What a text of ../ gets: the functions that ../../Script.cs gives, and those of ../shared.ts. For editors only: nothing of this runs.
type Own = {
	// A line of the data files. In front of its key stands "ca." for the calendars but the Gregorian one, "na." for the names, and "sh." for what belongs to no language.
	find(locale: string, key: string): string | undefined;
	// The rest of all keys that begin with a text.
	keys(locale: string, start: string): string[];
	// The name of a time zone as the database has it, or that of the player for none; with a time its offset in seconds; and with a letter of a pattern, z or v, what it is called then.
	zone(name?: string, time?: number, letter?: string, isLong?: boolean, locale?: string): any;
	// The kind, the milliseconds, the calendar and the zone of a value of Temporal.
	temporal(value: any): [number, number, string, string] | undefined;

	looseOptions(given: any): any;
	strictOptions(given: any): any;
	option(options: any, key: string, allowed?: string[], missing?: string): string | undefined;
	labelled(line: string | undefined, label: string): string | undefined;
	findWide(locale: string, before: string, width: string, after: string): string | undefined;
	finish(type: any, name: string): any;
	replace(target: any, functions: Record<string, Function>): void;
	widths: string[];
	matchers: string[];
};
