// structuredClone, by https://html.spec.whatwg.org/multipage/structured-data.html . JsWeb.StructuredClone(() => text), which adds what an object is: JavaScript alone cannot tell a
// Promise or a Proxy from {}. It takes buffers in { transfer }. With DOMException its errors are of that class.

const fail = message => typeof DOMException === "function" ? new DOMException(message, "DataCloneError") : Object.assign(new Error(message), { name: "DataCloneError" });
const errors = { __proto__: null, EvalError, RangeError, ReferenceError, SyntaxError, TypeError, URIError };
const typeOf = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(Uint8Array.prototype), Symbol.toStringTag).get;
// Of the other parts of the web, whose objects have fields that nobody sees here. Reading the name of one that no script has used yet would load it.
const classes = ["URL", "URLSearchParams", "Event", "EventTarget", "AbortController", "TextEncoder", "TextDecoder", "Headers", "Request", "Response", "Blob", "FormData"];

function isOne(v, name) {
	const C = Object.getOwnPropertyDescriptor(globalThis, name)?.value;
	return typeof C === "function" && v instanceof C;
}

function put(made, key, v) {
	if (key === "__proto__")
		Object.defineProperty(made, key, { value: v, writable: true, enumerable: true, configurable: true });
	else
		made[key] = v;
}

function copyKeys(v, made, seen) {
	const keys = Object.keys(v);

	for (let k = 0; k < keys.length; k++) {
		const key = keys[k];

		// A getter before can have taken it away.
		if (Object.hasOwn(v, key)) {
			const x = v[key];
			put(made, key, typeof x === "number" || typeof x === "string" ? x : clone(x, seen));
		}
	}
}

function cloneError(v, seen) {
	const message = Object.getOwnPropertyDescriptor(v, "message"), cause = Object.getOwnPropertyDescriptor(v, "cause");

	if (isOne(v, "DOMException"))
		return new DOMException(v.message, v.name);

	const C = errors[`${v.name}`] ?? Error, made = message && "value" in message ? new C(`${message.value}`) : new C();
	seen.set(v, made);

	if (cause && "value" in cause)
		Object.defineProperty(made, "cause", { value: clone(cause.value, seen), writable: true, configurable: true });

	return made;
}

function cloneView(v, seen, isTracking) {
	const buffer = clone(v.buffer, seen), type = typeOf.call(v), C = type === undefined ? DataView : globalThis[type];
	return isTracking ? new C(buffer, v.byteOffset) : new C(buffer, v.byteOffset, type === undefined ? v.byteLength : v.length);
}

function unbox(v) {
	for (const C of [Number, String, Boolean, typeof BigInt === "function" ? BigInt : Boolean])
		try {
			return C.prototype.valueOf.call(v);
		} catch { }

	throw fail("Object(Symbol()) could not be cloned");
}

function clone(v, seen) {
	if (typeof v !== "object" || v === null) {
		if (typeof v === "function" || typeof v === "symbol")
			throw fail(`${String(v)} could not be cloned`);

		return v;
	}

	let made = seen.get(v);

	if (made !== undefined)
		return made;

	switch (nativeKind(v)) {
		case "Object":
			if (Object.getPrototypeOf(v) !== Object.prototype)
				for (const name of classes)
					if (isOne(v, name))
						throw fail(`A ${name} object could not be cloned`);

			seen.set(v, made = {});
			copyKeys(v, made, seen);
			return made;

		case "Array": // without holes and other names
			seen.set(v, made = []);

			for (let k = 0, count = v.length; k < count; k++) {
				const x = v[k];
				made[k] = typeof x === "number" || typeof x === "string" ? x : clone(x, seen);
			}

			return made;

		case "Holes":
			seen.set(v, made = []);
			made.length = v.length;
			copyKeys(v, made, seen);
			return made;

		case "Map": {
			const list = [];
			Map.prototype.forEach.call(v, (value, key) => { list.push(key, value); });
			seen.set(v, made = new Map());

			for (let k = 0; k < list.length; k += 2)
				made.set(clone(list[k], seen), clone(list[k + 1], seen));

			return made;
		}

		case "Set": {
			const list = [];
			Set.prototype.forEach.call(v, value => { list.push(value); });
			seen.set(v, made = new Set());

			for (const value of list)
				made.add(clone(value, seen));

			return made;
		}

		case "Error": return cloneError(v, seen);
		case "Date": made = new Date(Date.prototype.getTime.call(v)); break;
		case "RegExp": made = new RegExp(v.source, v.flags); break;
		case "Boxed": made = Object(unbox(v)); break;
		case "View": made = cloneView(v, seen, false); break;
		case "Tracking": made = cloneView(v, seen, true); break;

		case "ArrayBuffer":
			made = v.resizable ? new ArrayBuffer(v.byteLength, { maxByteLength: v.maxByteLength }) : new ArrayBuffer(v.byteLength);
			new Uint8Array(made).set(new Uint8Array(v));
			break;

		default:
			throw fail(`${Object.prototype.toString.call(v)} could not be cloned`);
	}

	seen.set(v, made);
	return made;
}

export function structuredClone(value, options) {
	if (arguments.length === 0)
		throw new TypeError("structuredClone: 1 argument required, but only 0 present");

	const seen = new Map(), transfer = [...options?.transfer ?? []];

	for (const buffer of transfer) {
		if (typeof buffer !== "object" || buffer === null)
			throw new TypeError("structuredClone: transfer has something that is no object");

		if (nativeKind(buffer) !== "ArrayBuffer" || seen.has(buffer))
			throw fail("A value in transfer cannot be transferred: it is no ArrayBuffer, or an empty one, or there twice");

		seen.set(buffer, nativeTwin(buffer).buffer);
	}

	const made = clone(value, seen);

	// Only now: when something cannot be cloned they stay as they are.
	for (const buffer of transfer)
		buffer.transfer();

	return made;
}
