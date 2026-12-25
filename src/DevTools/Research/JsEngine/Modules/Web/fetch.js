// fetch, Headers, Request and Response, by https://fetch.spec.whatwg.org/ . JsWeb.Fetch(() => text, send), where send is the game's: UnityWebRequest, HttpClient or a cache.
// A body comes whole: there is no response.body, no Blob and no FormData. Nobody is a browser here, so every header can be set, and there is no CORS and no store for cookies.
// With URL an address is checked and can be relative to location.href; with AbortSignal { signal } works. Needs JsLibrary.TypedArrays.

const token = /^[!#$%&'*+\-.^_`|~0-9A-Za-z]+$/, empty = new Uint8Array(0);
const isObject = v => typeof v === "object" && v !== null || typeof v === "function";
const trim = s => s.replace(/^[\t\n\r ]+|[\t\n\r ]+$/g, "");

function need(given, count, what) {
	if (given < count)
		throw new TypeError(`${what}: ${count} argument${count > 1 ? "s" : ""} required, but only ${given} present`);
}

// As the interfaces of the web are: what a class has is seen by for .. in.
function expose(C) {
	for (const o of [C, C.prototype])
		for (const key of Object.getOwnPropertyNames(o))
			if (key !== "constructor" && key !== "prototype" && key !== "length" && key !== "name")
				Object.defineProperty(o, key, { enumerable: true });

	Object.defineProperty(C.prototype, Symbol.toStringTag, { value: C.name, configurable: true });
}

// ---- Headers ----

function latin(s) {
	s = `${s}`;

	if (/[^\0-\xFF]/.test(s))
		throw new TypeError(`"${s}" has a character that no header can have`);

	return s;
}

function nameOf(name) {
	name = `${name}`;

	if (!token.test(name))
		throw new TypeError(`"${name}" is no name of a header`);

	return name.toLowerCase();
}

function valueOf(value) {
	value = trim(latin(value));

	if (/[\0\n\r]/.test(value))
		throw new TypeError(`"${value}" is no value of a header`);

	return value;
}

let pairsOf, freeze;

export class Headers {
	#list = new Map(); // the values of each name in small letters
	#isFixed = false;

	static {
		// For C#: a name, its value, the next name ..
		pairsOf = headers => [...headers.#list].flatMap(([name, values]) => values.flatMap(value => [name, value]));
		freeze = headers => { headers.#isFixed = true; };
	}

	constructor(init) {
		if (init === undefined)
			return;

		if (!isObject(init))
			throw new TypeError("Headers: the argument is neither a list nor an object");

		const iterate = init[Symbol.iterator];

		if (iterate !== undefined && iterate !== null)
			for (const pair of init) {
				const both = isObject(pair) ? [...pair] : [];

				if (both.length !== 2)
					throw new TypeError("Headers: an item is not a pair of a name and a value");

				this.append(both[0], both[1]);
			}
		else
			// First all texts, then what they are.
			for (const [name, value] of Reflect.ownKeys(init).flatMap(key => Reflect.getOwnPropertyDescriptor(init, key)?.enumerable ? [[latin(key), latin(init[key])]] : []))
				this.append(name, value);
	}

	#check() {
		if (this.#isFixed)
			throw new TypeError("These headers cannot be changed");
	}

	append(name, value) {
		this.#list;
		need(arguments.length, 2, "append");
		name = nameOf(name);
		value = valueOf(value);
		this.#check();
		const values = this.#list.get(name);
		values ? values.push(value) : this.#list.set(name, [value]);
	}

	delete(name) {
		this.#list;
		need(arguments.length, 1, "delete");
		name = nameOf(name);
		this.#check();
		this.#list.delete(name);
	}

	get(name) {
		this.#list;
		need(arguments.length, 1, "get");
		return this.#list.get(nameOf(name))?.join(", ") ?? null;
	}

	getSetCookie() { return [...this.#list.get("set-cookie") ?? []]; }

	has(name) {
		this.#list;
		need(arguments.length, 1, "has");
		return this.#list.has(nameOf(name));
	}

	set(name, value) {
		this.#list;
		need(arguments.length, 2, "set");
		name = nameOf(name);
		value = valueOf(value);
		this.#check();
		this.#list.set(name, [value]);
	}

	// By the name, and each cookie for itself.
	#sorted() {
		return [...this.#list.keys()].sort().flatMap(name => name === "set-cookie" ? this.#list.get(name).map(value => [name, value]) : [[name, this.#list.get(name).join(", ")]]);
	}

	forEach(callback, that) {
		this.#list;
		need(arguments.length, 1, "forEach");

		if (typeof callback !== "function")
			throw new TypeError("forEach: the argument is not a function");

		for (const [name, value] of this.entries())
			callback.call(that, value, name, this);
	}

	keys() { return iterate(() => this.#sorted(), pair => pair[0]); }
	values() { return iterate(() => this.#sorted(), pair => pair[1]); }
	entries() { return iterate(() => this.#sorted(), pair => pair); }
}

function iterate(list, pick) {
	list();
	return new Pairs(list, pick);
}

class Pairs {
	#list;
	#pick;
	#at = 0;

	constructor(list, pick) {
		this.#list = list;
		this.#pick = pick;
	}

	next() {
		const list = this.#list();
		return this.#at < list.length ? { value: this.#pick(list[this.#at++]), done: false } : { value: undefined, done: true };
	}
}

delete Pairs.prototype.constructor;
Object.setPrototypeOf(Pairs.prototype, Object.getPrototypeOf(Object.getPrototypeOf([][Symbol.iterator]())));
Object.defineProperty(Pairs.prototype, "next", { enumerable: true });
Object.defineProperty(Pairs.prototype, Symbol.toStringTag, { value: "Headers Iterator", configurable: true });
expose(Headers);
Object.defineProperty(Headers.prototype, Symbol.iterator, { value: Headers.prototype.entries, writable: true, configurable: true });

// ---- bodies ----

// The bytes of a body, and the content type that comes with it.
function bytesOf(body) {
	if (body === undefined || body === null)
		return [null, null];

	if (body instanceof ArrayBuffer)
		return [new Uint8Array(body.slice(0)), null];

	if (ArrayBuffer.isView(body))
		return [new Uint8Array(body.buffer, body.byteOffset, body.byteLength).slice(), null];

	const isForm = Object.prototype.toString.call(body) === "[object URLSearchParams]";
	return [nativeEncode(`${body}`), isForm ? "application/x-www-form-urlencoded;charset=UTF-8" : "text/plain;charset=UTF-8"];
}

let bytesInside;

class Body {
	#bytes; // null without a body
	#isUsed = false;

	static { bytesInside = body => body.#bytes; }
	constructor(bytes) { this.#bytes = bytes; }

	#use() {
		if (this.#isUsed)
			throw new TypeError("The body has been read already");

		this.#isUsed = this.#bytes !== null;
		return this.#bytes ?? empty;
	}

	#text() {
		const bytes = this.#use(), text = nativeDecode(bytes, bytes.length, false);
		return text.charCodeAt(0) === 0xFEFF ? text.slice(1) : text;
	}

	get bodyUsed() { return this.#isUsed; }
	async text() { return this.#text(); }
	async json() { return JSON.parse(this.#text()); }
	async bytes() { return this.#use().slice(); }
	async arrayBuffer() { return this.#use().slice().buffer; }
}

// ---- Request ----

const choices = {
	cache: ["default", "no-store", "reload", "no-cache", "force-cache", "only-if-cached"],
	credentials: ["same-origin", "omit", "include"],
	mode: ["cors", "same-origin", "no-cors"],
	redirect: ["follow", "error", "manual"]
};
const secret = {};

function addressOf(input) {
	input = `${input}`;

	if (typeof URL !== "function")
		return input;

	const url = URL.parse(input, globalThis.location?.href);

	if (!url || url.username || url.password)
		throw new TypeError(url ? `The address ${input} has a name and a password` : `${input} is no address`);

	return url.href;
}

function methodOf(method) {
	method = `${method}`;

	if (!token.test(method) || /^(?:CONNECT|TRACE|TRACK)$/i.test(method))
		throw new TypeError(`"${method}" is no method for a request`);

	return /^(?:DELETE|GET|HEAD|OPTIONS|POST|PUT)$/i.test(method) ? method.toUpperCase() : method;
}

export class Request extends Body {
	#fields;
	#headers;

	constructor(input, init = {}) {
		need(arguments.length, 1, "Request");
		init ??= {};

		if (!isObject(init))
			throw new TypeError("Request: the second argument is no object");

		const from = input instanceof Request ? input : null;
		const fields = from ? { ...from.#fields } : { method: "GET", url: addressOf(input), cache: "default", credentials: "same-origin", mode: "cors", redirect: "follow", signal: null, integrity: "", keepalive: false };

		if (init.method !== undefined)
			fields.method = methodOf(init.method);

		for (const key in choices)
			if (init[key] !== undefined) {
				fields[key] = `${init[key]}`;

				if (!choices[key].includes(fields[key]))
					throw new TypeError(`Request: "${fields[key]}" is no ${key}`);
			}

		if (init.integrity !== undefined)
			fields.integrity = `${init.integrity}`;

		if (init.keepalive !== undefined)
			fields.keepalive = !!init.keepalive;

		if (init.window !== undefined && init.window !== null)
			throw new TypeError("Request: window can only be null");

		const signal = init.signal === undefined ? fields.signal : init.signal;

		if (signal !== null && !(typeof AbortSignal === "function" && signal instanceof AbortSignal))
			throw new TypeError("Request: signal is not an AbortSignal");

		// A signal of its own, which follows that one.
		fields.signal = typeof AbortSignal === "function" ? AbortSignal.any(signal ? [signal] : []) : null;
		const headers = new Headers(init.headers !== undefined ? init.headers : from ? from.#headers : undefined);
		const hasBody = init.body !== undefined && init.body !== null, source = init instanceof Request ? init : from;

		if ((hasBody || source && bytesInside(source) !== null) && (fields.method === "GET" || fields.method === "HEAD"))
			throw new TypeError(`A request with ${fields.method} has no body`);

		let [bytes, type] = bytesOf(init.body);

		if (bytes === null && source && bytesInside(source) !== null) {
			if (source.bodyUsed)
				throw new TypeError("The body has been read already");

			bytes = source.#take();
		}

		if (type !== null && !headers.has("content-type"))
			headers.set("content-type", type);

		super(bytes);
		this.#fields = fields;
		this.#headers = headers;
	}

	// The body goes to another request, and this one has been read.
	#take() {
		const bytes = bytesInside(this);
		this.bytes();
		return bytes;
	}

	get method() { return this.#fields.method; }
	get url() { return this.#fields.url; }
	get headers() { return this.#headers; }
	get destination() { return this.#fields && ""; }
	get referrer() { return this.#fields && "about:client"; }
	get referrerPolicy() { return this.#fields && ""; }
	get mode() { return this.#fields.mode; }
	get credentials() { return this.#fields.credentials; }
	get cache() { return this.#fields.cache; }
	get redirect() { return this.#fields.redirect; }
	get integrity() { return this.#fields.integrity; }
	get keepalive() { return this.#fields.keepalive; }
	get isReloadNavigation() { return !this.#fields; }
	get isHistoryNavigation() { return !this.#fields; }
	get duplex() { return this.#fields && "half"; }
	get signal() { return this.#fields.signal; }

	clone() {
		this.#fields;

		if (this.bodyUsed)
			throw new TypeError("The body has been read already");

		return new Request(this.#fields.url, { ...this.#fields, headers: this.#headers, body: bytesInside(this) });
	}
}

// ---- Response ----

export class Response extends Body {
	#fields;
	#headers;

	constructor(body = null, init = {}, key, fields) {
		if (key === secret) {
			super(body);
			this.#fields = fields;
			this.#headers = init;
			return;
		}

		init ??= {};

		if (!isObject(init))
			throw new TypeError("Response: the second argument is no object");

		const status = init.status === undefined ? 200 : Math.trunc(Number(init.status)) || 0, statusText = init.statusText === undefined ? "" : `${init.statusText}`;

		if (status < 200 || status > 599)
			throw new RangeError(`Response: the status ${status} is not between 200 and 599`);

		if (/[^\t -~\x80-\xFF]/.test(statusText))
			throw new TypeError("Response: that is no statusText");

		const headers = new Headers(init.headers), [bytes, type] = bytesOf(body);

		if (bytes !== null && (status === 204 || status === 205 || status === 304))
			throw new TypeError(`Response: one with the status ${status} has no body`);

		if (type !== null && !headers.has("content-type"))
			headers.set("content-type", type);

		super(bytes);
		this.#fields = { type: "default", url: "", redirected: false, status, statusText };
		this.#headers = headers;
	}

	static error() {
		const headers = new Headers();
		freeze(headers);
		return new Response(null, headers, secret, { type: "error", url: "", redirected: false, status: 0, statusText: "" });
	}

	static redirect(url, status = 302) {
		need(arguments.length, 1, "Response.redirect");
		url = addressOf(url);

		if (![301, 302, 303, 307, 308].includes(status = Math.trunc(Number(status))))
			throw new RangeError(`Response.redirect: ${status} is no status of a redirect`);

		const headers = new Headers({ location: url });
		freeze(headers);
		return new Response(null, headers, secret, { type: "default", url: "", redirected: false, status, statusText: "" });
	}

	static json(data, init = {}) {
		need(arguments.length, 1, "Response.json");
		const text = JSON.stringify(data);

		if (text === undefined)
			throw new TypeError("Response.json: the value has no JSON");

		const headers = new Headers(init?.headers);

		if (!headers.has("content-type"))
			headers.set("content-type", "application/json");

		return new Response(text, { status: init?.status, statusText: init?.statusText, headers });
	}

	get type() { return this.#fields.type; }
	get url() { return this.#fields.url; }
	get redirected() { return this.#fields.redirected; }
	get status() { return this.#fields.status; }
	get ok() { return this.#fields.status >= 200 && this.#fields.status <= 299; }
	get statusText() { return this.#fields.statusText; }
	get headers() { return this.#headers; }

	clone() {
		this.#fields;

		if (this.bodyUsed)
			throw new TypeError("The body has been read already");

		const bytes = bytesInside(this);
		return new Response(bytes && bytes.slice(), new Headers(this.#headers), secret, { ...this.#fields });
	}
}

for (const C of [Request, Response]) {
	for (const key of Object.getOwnPropertyNames(Body.prototype))
		if (key !== "constructor")
			Object.defineProperty(C.prototype, key, Object.getOwnPropertyDescriptor(Body.prototype, key));

	Object.setPrototypeOf(C.prototype, Object.prototype);
	expose(C);
	Object.defineProperty(C, "length", { value: C === Request ? 1 : 0, configurable: true });
}

// ---- fetch ----

export async function fetch(input, init) {
	need(arguments.length, 1, "fetch");
	const request = new Request(input, init), signal = request.signal;

	if (signal?.aborted)
		throw signal.reason;

	const [answer, abort] = nativeFetch(request.method, request.url, request.redirect, pairsOf(request.headers), bytesInside(request));
	let stop;

	try {
		const [status, statusText, url, pairs, bytes] = await new Promise((resolve, reject) => {
			answer.then(resolve, reject);
			signal?.addEventListener("abort", stop = () => reject(signal.reason));
		});
		const headers = new Headers();

		for (let k = 0; k + 1 < pairs.length; k += 2)
			headers.append(pairs[k], pairs[k + 1]);

		freeze(headers);
		return new Response(request.method === "HEAD" ? null : bytes, headers, secret, { type: "basic", url: url ?? request.url, redirected: typeof url === "string" && url !== request.url, status, statusText });
	} catch (e) {
		if (!signal?.aborted)
			throw e;

		abort();
		throw signal.reason;
	} finally {
		signal?.removeEventListener("abort", stop);
	}
}
