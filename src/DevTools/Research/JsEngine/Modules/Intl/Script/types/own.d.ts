// What a text of ../ gets: what ../../Script.cs gives, and what the shared texts put beside it. For editors only: nothing of this runs.
type Part = { type: string, value: string, unit?: string, source?: string };

type Own = {
	// ---- ../../Script.cs ----
	player: string; // the language of the player
	files(): string[]; // the texts of the data files: what belongs to no language, English, and those that the game gave
	zones(): string[]; // the names of all time zones that the game gave
	// The name of a time zone as the database has it, or that of the player for none; with a time its offset in seconds; and with a letter of a pattern, z or v, what it is called then.
	zone(name?: string, time?: number, letter?: string, isLong?: boolean, locale?: string): any;
	// The kind, the milliseconds, the calendar and the zone of a value of Temporal.
	temporal(value: any): [number, number, string, string] | undefined;

	// ---- languages.ts ----
	// A line of the data files. In front of its key stands "ca." for the calendars but the Gregorian one, "na." for the names, "sh." for what belongs to no language and "tg." for old names of languages.
	find(locale: string, key: string): string | undefined;
	keys(locale: string, start: string): string[]; // the rest of all keys that begin with a text
	available(locale: string): string | undefined; // BestAvailableLocale
	hasCalendars: boolean;

	// ---- shared.ts ----
	looseOptions(given: any): any;
	strictOptions(given: any): any;
	option(options: any, key: string, allowed?: string[], missing?: string): string | undefined;
	labelled(line: string | undefined, label: string): string | undefined;
	findWide(locale: string, before: string, width: string, after: string): string | undefined;
	finish(type: any, name: string): any;
	legacy<T extends object>(name: string, create: (locales: any, options: any) => T, Methods: any): { type: any, of(self: any, method: string): T };
	replace(target: any, functions: Record<string, Function>): void;
	add(to: Part[], type: string, value: string): void;
	join(parts: Part[]): string;
	widths: string[];
	matchers: string[];

	// ---- tags.ts ----
	parse(text: string): any; // a Tag
	tagsOf: WeakMap<object, any>;
	isType(text: string): boolean;
	localesOf(given: any): string[]; // CanonicalizeLocaleList
	typeOption(options: any, name: string, key: string): string | undefined;
	resolve(requested: string[], keys?: Record<string, any>): { data: string, locale: string, values: (string | undefined)[] };
	regionOf(tag: any): string;
	groupOf(prefix: string, word: string): string | undefined;

	// ---- numbers.ts ----
	Digits: any; DigitOptions: any; PluralRules: any; NumberFormatter: any;
	digitsOf(system: string): string[] | undefined; // all ten
	rangeForm(data: string, from: string, to: string): string;
	systems(wish: string | undefined): Record<string, any>; // for resolve
	categories: string[]; notations: string[]; displays: string[];
	units: string[]; numberFormatter(locales: any, options: any): any; numeric(value: any): any; // number-format.ts
};
