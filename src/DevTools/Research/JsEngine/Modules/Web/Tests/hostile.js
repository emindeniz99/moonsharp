// For Hostile.cs, which puts `const SEED = ..;` before it: random calls of the parts of the web with values that do harm, now and then after a script has put something else in the place of what the parts use.
let state = Math.imul(SEED, 0x9e3779b1) | 1;
const next = n => { state ^= state << 13; state ^= state >>> 17; state ^= state << 5; return (state >>> 0) % n; };
const pick = all => all[next(all.length)], { log } = console, keep = [];
const apply = Reflect.apply, construct = Reflect.construct, describe = Reflect.getOwnPropertyDescriptor, own = Reflect.ownKeys, protoOf = Reflect.getPrototypeOf, then = Promise.prototype.then, define = Reflect.defineProperty;
const urls = ["http://a/b?c=d#e", "//x", "../..", "ws://a/", "wss://[::1]:99999", "http://[1:2:3:4:5:6:7:8]/", "http://1.2.3.4.5/", "http://0x7f.1/", "file:///C|/a/../..", "data:,x", "http://%00/", "http://ü.ß/", "http://xn--a/", "http://u:p@h:80", "a:b", ":", "", "?&&==&%zz", "http://a/%ff%fe"];
const bits = ["a", "%", "%f", "..", "/", "\\", "?", "#", "@", ":", "[", "]", "\0", "\ud800", "\udc00", "\n", "ß", "😀", "\u3002", "xn--", "=", "&", "+", "0x", "=", "A", "Zg==", "____", "-", " ", "\u0301", "\uFEFF"];
const text = () => { let s = next(2) ? pick(urls) : ""; for (let k = next(8); k > 0; k--) { const at = next(s.length + 1); s = s.slice(0, at) + (next(9) ? pick(bits) : pick(bits).repeat(next(3000))) + s.slice(next(3) ? at : at + next(4)); } return s; };
const boom = () => { throw pick([1, null, undefined, new Error("boom"), Symbol("boom"), "text"]); };
const names = ["signal", "headers", "body", "method", "mode", "redirect", "status", "statusText", "detail", "once", "capture", "passive", "reason", "aborted", "ignoreBOM", "fatal", "stream", "transfer", "name", "message", "cause", "length", "0", "constructor", "then", "toString", "valueOf", "toJSON", "href", "type", "protocol", "code", "wasClean", "handleEvent", "buffer", "byteLength", "byteOffset", "source", "flags", "lastIndex", "size", "stack", "url", "window", "integrity"];
let depth = 0;

function bag(some) {
	const o = next(6) ? {} : next(2) ? [] : function () { return act(); };
	for (let k = next(6); k > 0; k--) {
		const name = pick(names);
		next(6) ? define(o, name, { value: some(), writable: true, enumerable: true, configurable: true }) : define(o, name, { get: next(2) ? boom : act, enumerable: true, configurable: true });
	}
	if (!next(4)) define(o, pick([Symbol.iterator, Symbol.toPrimitive, Symbol.toStringTag, Symbol.species, Symbol.hasInstance]), { value: pick([boom, act, null, 1, function* () { while (true) yield value(); }]), configurable: true });
	return o;
}

function trap() {
	const handler = {};
	for (const name of ["get", "has", "set", "ownKeys", "getOwnPropertyDescriptor", "getPrototypeOf", "defineProperty", "deleteProperty", "apply", "construct"])
		if (!next(4)) handler[name] = next(3) ? act : boom;
	return new Proxy(pick([{}, [], function () { }, ...keep.slice(-3).filter(v => typeof v === "object" && v !== null)]), handler);
}

function value() {
	if (++depth > 6) { depth--; return 1; }
	try {
		switch (next(24)) {
			case 0: case 1: case 2: case 3: return text();
			case 4: return pick([0, -0, -1, 1, 200, 404, 999, 1e9, 2 ** 31, 2 ** 53, 1e300, NaN, Infinity, 0.5, 1000, 3000, 4999]);
			case 5: return pick([undefined, null, true, false, Symbol("s"), Symbol.iterator, 10n ** 30n]);
			case 6: case 7: case 8: return bag(value);
			case 9: return trap();
			case 10: return new (pick([Uint8Array, Float64Array, BigInt64Array, Uint16Array, Uint8ClampedArray]))(next(70));
			case 11: { const b = new ArrayBuffer(next(99), next(2) ? { maxByteLength: 200 } : undefined), v = next(2) ? new Uint8Array(b) : new DataView(b); if (!next(3)) b.transfer(); else if (b.resizable && next(2)) b.resize(next(200)); return next(2) ? v : b; }
			case 12: return [value(), value()];
			case 13: return pick([boom, act, () => value(), async () => value(), function* () { yield value(); }]);
			case 14: { const a = [1]; a[pick([0, 5, 1000, 4294967290])] = a; return a; }
			case 15: return pick([new Map([[value(), value()]]), new Set([value()]), new Date(next(3) ? 0 : NaN), /a+/g, new Error("e"), new WeakMap, Object(1), Object("s"), Object(Symbol()), new WeakRef({}), Promise.resolve(value()), globalThis, console, (function () { return arguments; })(1)]);
			case 16: return pick([4, 40, 4000]) && "x".repeat(pick([10, 1000, 300000]));
			default: return keep.length ? pick(keep) : make(pick(classes));
		}
	}
	finally { depth--; }
}

const classes = ["URL", "URLSearchParams", "Headers", "Request", "Response", "WebSocket", "Event", "CustomEvent", "EventTarget", "AbortController", "TextEncoder", "TextDecoder", "DOMException", "MessageEvent", "CloseEvent", "Blob", "File", "FormData"];
const functions = ["fetch", "atob", "btoa", "structuredClone"], real = {}, methods = [];
for (const name of [...classes, "AbortSignal"]) {
	const C = real[name] = globalThis[name];
	for (const [o, isStatic] of [[C, true], [C.prototype, false]])
		for (const key of own(o)) if (key !== "constructor" && key !== "prototype" && key !== "length" && key !== "name") methods.push({ name, key, isStatic, it: describe(o, key) });
}
for (const name of functions) real[name] = globalThis[name];
const { crypto, performance } = globalThis;

function good(name) {
	switch (name) {
		case "URL": return next(3) ? [pick(urls), "http://a/"] : [text(), "http://a/"];
		case "URLSearchParams": return [next(2) ? text() : bag(text)];
		case "Headers": return [next(2) ? [["a", "b"], ["set-cookie", text()]] : { a: 1, "x-y": "z" }];
		case "Request": return ["http://a/", { method: pick(["GET", "POST", "x"]), body: next(2) ? undefined : value() }];
		case "Response": return [value(), { status: pick([200, 204, 301, 599]), headers: { a: "b" } }];
		case "WebSocket": return ["ws://a/", pick([[], "a", ["a", "b"], undefined])];
		case "TextDecoder": return [pick(["utf-8", "utf-16le", "latin1", "utf-16be", "x"]), { fatal: !next(2), stream: true }];
		case "DOMException": return [text(), pick(["AbortError", "SyntaxError", text()])];
		default: return ["x", bag(value)];
	}
}

function hold(v) {
	if (keep.length < 60) keep[keep.length] = v; else keep[next(60)] = v;
	return v;
}

function make(name) { return hold(construct(real[name], next(4) ? good(name) : some())); }
function some() { const all = []; for (let k = next(4); k > 0; k--) all[all.length] = value(); return all; }

// One call of something, and what it gives goes into the bag.
function act() {
	if (depth > 5) return 1;
	depth++;
	try {
		switch (next(12)) {
			case 0: return make(pick(classes));
			case 1: { const name = pick(functions); return hold(apply(real[name], undefined, next(3) ? name === "fetch" ? good("Request") : [value()] : some())); }
			case 2: return next(2) ? crypto.getRandomValues(value()) : next(2) ? crypto.randomUUID() : performance.now();
			case 3: for (const v of keep.length ? pick(keep) : []) if (!next(5)) break; return 1;
			case 4: { const p = keep.length ? pick(keep) : 0; if (p instanceof Promise) apply(then, p, [hold, next(4) ? () => 0 : act]); return p; }
			case 5: { const t = keep.length ? pick(keep) : 0; for (const key of ["onopen", "onmessage", "onerror", "onclose", "onabort", "binaryType", "href", "host", "search", "port"]) if (key in Object(t)) t[key] = next(2) ? act : value(); return t; }
			case 6: return `${pick(keep)}`;
			default: {
				const m = pick(methods), on = m.isStatic ? real[m.name] : next(8) ? (keep.find(v => next(2) && v instanceof real[m.name]) ?? make(m.name === "AbortSignal" ? "AbortController" : m.name)) : value();
				const f = m.it.value ?? (m.it.set && next(2) ? m.it.set : m.it.get);
				return typeof f === "function" ? hold(apply(f, on, next(3) ? some() : [text(), next(2) ? act : value()])) : f;
			}
		}
	}
	finally { depth--; }
}

// Something of the library is another thing from now on.
function spoil() {
	const o = pick([Array.prototype, Map.prototype, Set.prototype, String.prototype, RegExp.prototype, Object, Object.prototype, Promise.prototype, Promise, Function.prototype, Reflect, Uint8Array.prototype, protoOf(Uint8Array.prototype), ArrayBuffer.prototype, ArrayBuffer, Symbol, JSON,
		Math, globalThis, protoOf([][Symbol.iterator]()), protoOf(new Map().entries()), Error, Error.prototype, Array, Number.prototype, WeakMap.prototype, Date.prototype, Proxy, ...classes.map(name => real[name].prototype)]);
	const key = next(12) ? pick(own(o)) : pick(["0", "1", "get", "set", "value", "enumerable", "configurable", "then", "done", "next", "return", "raw", "status", "signal"]);
	if (key === "console" || key === "send" || key === undefined) return;
	define(o, key, next(3) ? { value: pick([boom, act, value(), undefined, null, 5]), writable: true, configurable: true } : { get: next(2) ? act : boom, set: next(2) ? act : undefined, configurable: true });
}

let threw = 0;
function step(n) { for (let k = 0; k < n; k++) try { !next(SEED % 3 ? 1e9 : 40) ? spoil() : act(); } catch { threw++; } return threw; }
