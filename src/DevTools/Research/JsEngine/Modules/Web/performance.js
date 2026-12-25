// performance.now and timeOrigin, by https://w3c.github.io/hr-time/ . JsWeb.Performance(() => text), which adds the clock.

class Performance {
	#origin = nativeClock(true);
	#start = nativeClock(false);
	#last = 0;

	get timeOrigin() { return this.#origin; }

	// The clock can be coarse, and never goes back.
	now() { return this.#last = Math.max(this.#last, nativeClock(false) - this.#start); }
	toJSON() { return { timeOrigin: this.#origin }; }
}

for (const key of ["timeOrigin", "now", "toJSON"])
	Object.defineProperty(Performance.prototype, key, { enumerable: true });

Object.defineProperty(Performance.prototype, Symbol.toStringTag, { value: "Performance", configurable: true });
export const performance = new Performance();
