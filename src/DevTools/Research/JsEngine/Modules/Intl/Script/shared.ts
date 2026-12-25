// JsIntl 1 shared 2
// What the other texts here have in common. It gets an object with what C# gives them and puts the functions beside it.
(own: Own) => {
	"use strict";
	const { find } = own, fallback = Symbol("IntlLegacyConstructedSymbol"); // where an object is that was made without new for one that is of the class by its prototype

	return {
		// The options of the older classes, where all but null will do, and those of the newer ones, which want an object.
		looseOptions(given: any) { return given === undefined ? { __proto__: null } : given === null ? given.options : Object(given); },
		strictOptions(given: any) {
			if (given === undefined)
				return { __proto__: null };

			if (Object(given) !== given)
				throw new TypeError("The options must be an object or undefined");

			return given;
		},

		// GetOption for a text.
		option(options: any, key: string, allowed?: string[], missing?: string): string | undefined {
			let v = options[key];

			if (v === undefined)
				return missing;

			v = `${v}`;

			if (allowed && !allowed.includes(v))
				throw new RangeError(`Value ${v} out of range for Intl options property ${key}`);

			return v;
		},

		// "noon:öğle|night1:gece": what follows the label.
		labelled(line: string | undefined, label: string): string | undefined {
			const at = line === undefined ? -1 : ("|" + line).indexOf("|" + label + ":");

			if (at < 0)
				return;

			const from = at + label.length + 1, end = line!.indexOf("|", from);
			return line!.slice(from, end < 0 ? undefined : end);
		},

		// A line for a width, long, short or narrow. One that is as that of the next wider form is only there once.
		findWide(locale: string, before: string, width: string, after: string): string | undefined {
			for (let k = "lsn".indexOf(width[0]); k >= 0; k--) {
				const found = find(locale, before + "lsn"[k] + "." + after);

				if (found !== undefined)
					return found;
			}
		},

		// What all classes have beside their methods.
		finish(type: any, name: string) {
			Object.defineProperty(type.prototype, Symbol.toStringTag, { value: "Intl." + name, configurable: true });
			const { supportedLocalesOf } = { supportedLocalesOf(locales: any, options: any = undefined) {
				const requested = own.localesOf(locales);
				own.option(own.looseOptions(options), "localeMatcher", own.matchers);
				return requested.filter(locale => own.available(locale) !== undefined);
			} };
			Object.defineProperty(type, "supportedLocalesOf", { value: supportedLocalesOf, writable: true, configurable: true });
			return type;
		},

		// NumberFormat and DateTimeFormat give an object without new too, so they are functions and no classes. create makes what is behind an object.
		legacy<T extends object>(name: string, create: (locales: any, options: any) => T, Methods: any): { type: any, of: (self: any, method: string) => T } {
			const made = new WeakMap<object, T>(), isOne = (self: any) => Object(self) === self && Function.prototype[Symbol.hasInstance].call(type, self);
			const type: any = { [name]: function (this: any) {
				const behind = create(arguments[0], arguments[1]), self = new.target ? this : Object.create(type.prototype);
				made.set(self, behind);

				if (!new.target && isOne(this)) {
					Object.defineProperty(this, fallback, { value: self });
					return this;
				}

				return self;
			} }[name];
			const { constructor, ...methods } = Object.getOwnPropertyDescriptors(Methods.prototype);
			Object.defineProperties(type.prototype, methods);
			Object.defineProperty(type, "prototype", { writable: false });
			own.finish(type, name);
			return {
				type, of(self, method) {
					const behind = made.get(self) ?? (isOne(self) ? made.get(self[fallback]) : undefined);

					if (!behind)
						throw new TypeError(`Method Intl.${name}.prototype.${method} called on incompatible receiver`);

					return behind;
				}
			};
		},

		// Puts functions in the place of others, or beside them.
		replace(target: any, functions: Record<string, Function>) {
			for (const name in functions)
				Object.defineProperty(target, name, { value: functions[name], writable: true, enumerable: false, configurable: true });
		},

		// Two of one type beside each other are one part.
		add(to: Part[], type: string, value: string) {
			const last = to[to.length - 1];

			if (last && last.type === type)
				last.value += value;
			else if (value)
				to.push({ type, value });
		},

		join(parts: Part[]) {
			let text = "";

			for (const p of parts)
				text += p.value;

			return text;
		},

		widths: ["long", "short", "narrow"], matchers: ["lookup", "best fit"]
	};
}
