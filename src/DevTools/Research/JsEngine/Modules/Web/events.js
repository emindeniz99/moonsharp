// Event, CustomEvent, EventTarget, AbortController and AbortSignal, by https://dom.spec.whatwg.org/ . There is no tree of nodes: an event has one target.
// JsPackage.Global("Event CustomEvent EventTarget AbortController AbortSignal", () => text)
// With DOMException its errors are of that class. AbortSignal.timeout needs setTimeout, which every Engine has.

const fail = (message, name) => typeof DOMException === "function" ? new DOMException(message, name) : Object.assign(new Error(message), { name });
const started = Date.now(), now = () => typeof performance === "object" ? performance.now() : Date.now() - started;

// As the interfaces of the web are: what a class has is seen by for .. in.
function expose(C) {
	for (const o of [C, C.prototype])
		for (const key of Object.getOwnPropertyNames(o))
			if (key !== "constructor" && key !== "prototype" && key !== "length" && key !== "name")
				Object.defineProperty(o, key, { enumerable: true });

	Object.defineProperty(C.prototype, Symbol.toStringTag, { value: C.name, configurable: true });
}

function need(given, count, what) {
	if (given < count)
		throw new TypeError(`${what}: ${count} argument${count > 1 ? "s" : ""} required, but only ${given} present`);
}

// An argument that is a list of options.
function dictionary(v, what) {
	if (v === undefined || v === null)
		return {};

	if (typeof v !== "object" && typeof v !== "function")
		throw new TypeError(what + ": the options are not an object");

	return v;
}

// ---- Event ----

const NONE = 0, AT_TARGET = 2;
let state; // the fields of an event, for EventTarget

export class Event {
	#s;
	static { state = e => #s in e ? e.#s : null; }

	constructor(type, init = undefined) {
		need(arguments.length, 1, "Event");
		type = `${type}`;
		const { bubbles, cancelable, composed } = dictionary(init, "Event");
		this.#s = { type, bubbles: !!bubbles, cancelable: !!cancelable, composed: !!composed, target: null, current: null, phase: NONE, stopped: false, stoppedNow: false, canceled: false, passive: false, dispatching: false, trusted: false, time: now() };
		Object.defineProperty(this, "isTrusted", isTrusted);
	}

	get type() { return this.#s.type; }
	get target() { return this.#s.target; }
	get srcElement() { return this.#s.target; }
	get currentTarget() { return this.#s.current; }
	composedPath() { return this.#s.current === null ? [] : [this.#s.current]; }
	get eventPhase() { return this.#s.phase; }
	stopPropagation() { this.#s.stopped = true; }
	get cancelBubble() { return this.#s.stopped; }

	set cancelBubble(v) {
		const s = this.#s;

		if (v)
			s.stopped = true;
	}

	stopImmediatePropagation() {
		const s = this.#s;
		s.stopped = s.stoppedNow = true;
	}

	get bubbles() { return this.#s.bubbles; }
	get cancelable() { return this.#s.cancelable; }
	get returnValue() { return !this.#s.canceled; }

	set returnValue(v) {
		const s = this.#s;

		if (!v)
			cancel(s);
	}

	preventDefault() { cancel(this.#s); }
	get defaultPrevented() { return this.#s.canceled; }
	get composed() { return this.#s.composed; }
	get timeStamp() { return this.#s.time; }

	initEvent(type, bubbles = false, cancelable = false) {
		const s = this.#s;
		need(arguments.length, 1, "initEvent");
		type = `${type}`;

		if (!s.dispatching)
			Object.assign(s, { type, bubbles: !!bubbles, cancelable: !!cancelable, target: null, stopped: false, stoppedNow: false, canceled: false, trusted: false });
	}
}

const isTrusted = Object.getOwnPropertyDescriptor({ get isTrusted() { return state(this).trusted; } }, "isTrusted");
isTrusted.configurable = false;

function cancel(s) {
	if (s.cancelable && !s.passive)
		s.canceled = true;
}

expose(Event);
["NONE", "CAPTURING_PHASE", "AT_TARGET", "BUBBLING_PHASE"].forEach((name, value) => {
	for (const o of [Event, Event.prototype])
		Object.defineProperty(o, name, { value, enumerable: true });
});

export class CustomEvent extends Event {
	#detail;

	constructor(type, init = undefined) {
		need(arguments.length, 1, "CustomEvent");
		super(type, init);
		const { detail } = dictionary(init, "CustomEvent");
		this.#detail = detail === undefined ? null : detail;
	}

	get detail() { return this.#detail; }

	initCustomEvent(type, bubbles = false, cancelable = false, detail = null) {
		need(arguments.length, 1, "initCustomEvent");

		if (!state(this).dispatching) {
			this.#detail = detail;
			this.initEvent(type, bubbles, cancelable);
		}
	}
}

expose(CustomEvent);

// ---- EventTarget ----

let listenersOf;

export class EventTarget {
	#listeners = new Map(); // of each type: { callback, capture, once, passive, removed }
	static { listenersOf = t => #listeners in t ? t.#listeners : null; }

	addEventListener(type, callback, options = undefined) {
		const all = listenersOf(this ?? globalThis);
		need(arguments.length, 2, "addEventListener");
		type = `${type}`;
		checkCallback(callback);
		let capture, once = false, passive = false, signal;

		if (typeof options === "object" && options !== null || typeof options === "function") {
			capture = !!options.capture;
			once = !!options.once;
			passive = !!options.passive;
			signal = options.signal;

			if (signal !== undefined && !(signal instanceof AbortSignal))
				throw new TypeError("addEventListener: signal is not an AbortSignal");
		} else
			capture = !!options;

		if (signal?.aborted || callback === null)
			return;

		let list = all.get(type);

		if (!list)
			all.set(type, list = []);

		if (list.some(l => l.callback === callback && l.capture === capture))
			return;

		const listener = { callback, capture, once, passive, removed: false };
		list.push(listener);
		signal && whenAborted(signal, () => remove(all, type, listener));
		this instanceof AbortSignal && stay(this, all);
	}

	removeEventListener(type, callback, options = undefined) {
		const all = listenersOf(this ?? globalThis);
		need(arguments.length, 2, "removeEventListener");
		type = `${type}`;
		checkCallback(callback);
		const capture = typeof options === "object" && options !== null || typeof options === "function" ? !!options.capture : !!options;
		const listener = all.get(type)?.find(l => l.callback === callback && l.capture === capture);
		listener && remove(all, type, listener);
		this instanceof AbortSignal && stay(this, all);
	}

	dispatchEvent(event) {
		const target = this ?? globalThis;
		need(arguments.length, 1, "dispatchEvent");
		const s = typeof event === "object" && event !== null ? state(event) : null;
		listenersOf(target);

		if (!s)
			throw new TypeError("dispatchEvent: the argument is not an Event");

		if (s.dispatching)
			throw fail("The event is already being dispatched", "InvalidStateError");

		s.trusted = false;
		return dispatch(target, event, s);
	}
}

expose(EventTarget);

function checkCallback(callback) {
	if (typeof callback !== "function" && typeof callback !== "object" || callback === undefined)
		throw new TypeError("the listener is neither a function nor an object");
}

function remove(all, type, listener) {
	const list = all.get(type), at = list ? list.indexOf(listener) : -1;
	listener.removed = true;

	if (at >= 0)
		list.length > 1 ? all.set(type, list.toSpliced(at, 1)) : all.delete(type);
}

function dispatch(target, event, s) {
	const all = listenersOf(target);
	s.dispatching = true;
	s.target = target;
	s.current = target;
	s.phase = AT_TARGET;

	for (const capture of [true, false]) {
		// remove() makes a new list, and what is added comes after the last one of now.
		const list = s.stopped ? undefined : all.get(s.type), count = list ? list.length : 0;

		for (let k = 0; k < count && !s.stoppedNow; k++) {
			const listener = list[k];

			if (listener.capture !== capture || listener.removed)
				continue;

			if (listener.once)
				remove(all, s.type, listener);

			s.passive = listener.passive;
			call(listener.callback, target, event);
			s.passive = false;
		}
	}

	s.phase = NONE;
	s.current = null;
	s.dispatching = s.stopped = s.stoppedNow = false;
	return !s.canceled;
}

// An error in a listener does not stop the others. It goes where the host hears of errors that nobody caught, as that of a promise.
function call(callback, target, event) {
	try {
		if (typeof callback === "function")
			callback.call(target, event);
		else {
			const handle = callback.handleEvent;

			if (typeof handle !== "function")
				throw new TypeError("handleEvent of the listener is not a function");

			handle.call(callback, event);
		}
	} catch (e) {
		Promise.reject(e);
	}
}

// target.onNAME = f. The listener has its place from the first function on.
function handler(C, name) {
	const all = new WeakMap(), key = "on" + name;
	Object.defineProperty(C.prototype, key, Object.getOwnPropertyDescriptor({
		get [key]() {
			listenersOf(this);
			return all.get(this)?.f ?? null;
		},
		set [key](f) {
			listenersOf(this);
			f = typeof f === "function" || typeof f === "object" ? f : null;
			let one = all.get(this);

			if (one) {
				if (f === null) {
					this.removeEventListener(name, one.listen);
					all.delete(this);
				} else
					one.f = f;
			} else if (f !== null) {
				one = { f, listen(event) { if (typeof one.f === "function" && one.f.call(this, event) === false) event.preventDefault(); } };
				all.set(this, one);
				this.addEventListener(name, one.listen);
			}
		}
	}, key));
}

// ---- AbortSignal ----

const secret = {};
let whenAborted, abort, stay;

export class AbortSignal extends EventTarget {
	#reason;
	#isAborted = false;
	#steps = new Set(); // what runs before the event
	#sources = null; // of a signal of any(): the signals that it follows, weakly
	#followers = []; // the signals of any() that follow this one, weakly
	#kept = new Set(); // those of them that somebody listens to: they stay as long as this one

	constructor(key) {
		if (key !== secret)
			throw new TypeError("Illegal constructor");

		super();
	}

	static {
		whenAborted = (signal, step) => {
			if (signal.#isAborted)
				step();
			else {
				signal.#steps.add(step);
				stay(signal);
			}

			return () => {
				signal.#steps.delete(step);
				stay(signal);
			};
		};

		stay = signal => {
			const isHeard = signal.#steps.size > 0 || listenersOf(signal).has("abort");

			for (const source of signal.#sources ?? [])
				isHeard ? source.deref()?.#kept.add(signal) : source.deref()?.#kept.delete(signal);
		};

		abort = (signal, reason) => {
			if (signal.#isAborted)
				return;

			const all = [signal];
			signal.#isAborted = true;
			signal.#reason = reason === undefined ? fail("This operation was aborted", "AbortError") : reason;

			for (const follower of signal.#followers.map(f => f.deref()))
				if (follower && !follower.#isAborted) {
					follower.#isAborted = true;
					follower.#reason = signal.#reason;
					all.push(follower);
				}

			for (const one of all) {
				const steps = one.#steps;
				one.#steps = new Set();
				one.#followers = [];
				one.#kept.clear();
				one.#sources = null;

				for (const step of steps)
					step();

				const event = new Event("abort");
				state(event).trusted = true;
				dispatch(one, event, state(event));
			}
		};
	}

	static abort(reason = undefined) {
		const signal = new AbortSignal(secret);
		signal.#isAborted = true;
		signal.#reason = reason === undefined ? fail("This operation was aborted", "AbortError") : reason;
		return signal;
	}

	static timeout(milliseconds) {
		need(arguments.length, 1, "AbortSignal.timeout");
		const time = Math.trunc(Number(milliseconds));

		if (!(time >= 0 && time <= Number.MAX_SAFE_INTEGER))
			throw new TypeError("AbortSignal.timeout: the time is not between 0 and 2 ** 53 - 1");

		const signal = new AbortSignal(secret);
		setTimeout(() => abort(signal, fail("The operation was aborted due to timeout", "TimeoutError")), time);
		return signal;
	}

	static any(signals) {
		need(arguments.length, 1, "AbortSignal.any");
		const list = [...signals], result = new AbortSignal(secret);

		for (const signal of list)
			if (!(signal instanceof AbortSignal))
				throw new TypeError("AbortSignal.any: not an AbortSignal");

		const first = list.find(signal => signal.#isAborted);

		if (first) {
			result.#isAborted = true;
			result.#reason = first.#reason;
			return result;
		}

		result.#sources = new Set();

		// What a source follows itself it stands for.
		for (const signal of list)
			for (const source of signal.#sources ? [...signal.#sources].map(s => s.deref()).filter(s => s) : [signal])
				if (![...result.#sources].some(s => s.deref() === source)) {
					result.#sources.add(new WeakRef(source));
					source.#followers = source.#followers.filter(f => f.deref());
					source.#followers.push(new WeakRef(result));
				}

		return result;
	}

	get aborted() { return this.#isAborted; }
	get reason() { return this.#reason; }

	throwIfAborted() {
		if (this.#isAborted)
			throw this.#reason;
	}
}

handler(AbortSignal, "abort");
expose(AbortSignal);
Object.defineProperty(AbortSignal, "length", { value: 0, configurable: true });

export class AbortController {
	#signal = new AbortSignal(secret);
	get signal() { return this.#signal; }
	abort(reason = undefined) { abort(this.#signal, reason); }
}

expose(AbortController);
