// WebSocket, MessageEvent and CloseEvent, by https://websockets.spec.whatwg.org/ . JsWeb.WebSocket(() => text, connect), where connect is the game's.
// Needs events.js, url.js and JsLibrary.TypedArrays. There is no Blob, so binaryType is "arraybuffer" from the start.

const fail = (message, name) => typeof DOMException === "function" ? new DOMException(message, name) : Object.assign(new Error(message), { name });

function expose(C) {
	for (const key of Object.getOwnPropertyNames(C.prototype))
		if (key !== "constructor")
			Object.defineProperty(C.prototype, key, { enumerable: true });

	Object.defineProperty(C.prototype, Symbol.toStringTag, { value: C.name, configurable: true });
}

export class MessageEvent extends Event {
	#fields;

	constructor(type, init = undefined) {
		super(type, init);
		const { data = null, origin = "", lastEventId = "", source = null, ports = [] } = init ?? {};
		this.#fields = { data, origin: `${origin}`, lastEventId: `${lastEventId}`, source, ports: Object.freeze([...ports]) };
	}

	get data() { return this.#fields.data; }
	get origin() { return this.#fields.origin; }
	get lastEventId() { return this.#fields.lastEventId; }
	get source() { return this.#fields.source; }
	get ports() { return this.#fields.ports; }
}

export class CloseEvent extends Event {
	#fields;

	constructor(type, init = undefined) {
		super(type, init);
		const { wasClean = false, code = 0, reason = "" } = init ?? {};
		this.#fields = { wasClean: !!wasClean, code: code & 0xFFFF, reason: `${reason}` };
	}

	get wasClean() { return this.#fields.wasClean; }
	get code() { return this.#fields.code; }
	get reason() { return this.#fields.reason; }
}

expose(MessageEvent);
expose(CloseEvent);
const CONNECTING = 0, OPEN = 1, CLOSING = 2, CLOSED = 3;

export class WebSocket extends EventTarget {
	#url;
	#protocol = "";
	#state = CONNECTING;
	#lost = 0; // the bytes that a script sent after the end
	#send;
	#before = null; // a promise while the bytes of a Blob are on their way: what comes after it waits
	#binaryType = "arraybuffer"; // and not "blob", because Blob comes with fetch
	#handlers = {}; // onNAME: its function and the listener that calls it

	constructor(url, protocols = []) {
		if (arguments.length < 1)
			throw new TypeError("WebSocket: 1 argument required, but only 0 present");

		super();
		const parsed = URL.parse(url, globalThis.location?.href);
		const names = typeof protocols === "object" && protocols !== null && protocols[Symbol.iterator] ? [...protocols].map(name => `${name}`) : [`${protocols}`];

		if (parsed && /^https?:$/.test(parsed.protocol))
			parsed.protocol = parsed.protocol.replace("http", "ws");

		if (!parsed || !/^wss?:$/.test(parsed.protocol) || parsed.hash || parsed.href.endsWith("#"))
			throw fail(`"${url}" is no address of a WebSocket`, "SyntaxError");

		if (names.some((name, k) => !/^[!#$%&'*+\-.^_`|~0-9A-Za-z]+$/.test(name) || names.findIndex(other => other.toLowerCase() === name.toLowerCase()) !== k))
			throw fail("The protocols are wrong, or one is there twice", "SyntaxError");

		this.#url = parsed.href;
		this.#send = nativeSocket(this.#url, names, event => this.#hear(event));
	}

	// What the game says: [kind, ..]
	#hear([kind, a, b, c]) {
		if (this.#state === CLOSED)
			return;

		if (kind === "open") {
			if (this.#state === CONNECTING) {
				this.#state = OPEN;
				this.#protocol = a;
				this.dispatchEvent(new Event("open"));
			}
		} else if (kind === "message") {
			if (this.#state === OPEN)
				this.dispatchEvent(new MessageEvent("message", { data: typeof a === "string" ? a : this.#binaryType === "blob" ? new Blob([a]) : a.buffer, origin: new URL(this.#url).origin }));
		} else {
			this.#state = CLOSED;

			if (!c)
				this.dispatchEvent(new Event("error"));

			this.dispatchEvent(new CloseEvent("close", { code: a, reason: b, wasClean: c }));
		}
	}

	get url() { return this.#url; }
	get readyState() { return this.#state; }
	get bufferedAmount() { return this.#lost; }
	get extensions() { return this.#url && ""; }
	get protocol() { return this.#protocol; }
	get binaryType() { return this.#binaryType; }

	set binaryType(v) {
		this.#binaryType;
		v = `${v}`;

		if (v === "arraybuffer" || v === "blob" && typeof Blob === "function")
			this.#binaryType = v;
	}

	#sendLater(...what) {
		if (this.#before)
			this.#before = this.#before.then(() => this.#send(...what));
		else
			this.#send(...what);
	}

	send(data) {
		const state = this.#state;

		if (arguments.length < 1)
			throw new TypeError("send: 1 argument required, but only 0 present");

		if (data instanceof ArrayBuffer)
			data = new Uint8Array(data.slice(0));
		else if (ArrayBuffer.isView(data))
			data = new Uint8Array(data.buffer, data.byteOffset, data.byteLength).slice();
		else if (typeof Blob === "function" && data instanceof Blob) {
			if (state === OPEN) {
				const before = this.#before = Promise.all([data.bytes(), this.#before]).then(([bytes]) => {
					this.#send(bytes);

					if (this.#before === before)
						this.#before = null;
				});
				return;
			}

			if (state !== CONNECTING) {
				this.#lost += data.size;
				return;
			}
		} else
			data = `${data}`.toWellFormed();

		if (state === CONNECTING)
			throw fail("The WebSocket is not open yet", "InvalidStateError");

		if (state === OPEN)
			this.#sendLater(data);
		else
			this.#lost += typeof data === "string" ? nativeEncode(data).length : data.length;
	}

	close(code = undefined, reason = "") {
		const state = this.#state;

		if (code !== undefined) {
			code = Math.trunc(Math.min(65535, Math.max(0, Number(code) || 0)));

			if (code !== 1000 && !(code >= 3000 && code <= 4999))
				throw fail(`The code ${code} is neither 1000 nor between 3000 and 4999`, "InvalidAccessError");
		}

		reason = `${reason}`.toWellFormed();

		if (nativeEncode(reason).length > 123)
			throw fail("The reason is longer than 123 bytes", "SyntaxError");

		if (state === CONNECTING || state === OPEN) {
			this.#state = CLOSING;
			this.#sendLater(code === undefined ? 1005 : code, reason);
		}
	}

	static {
		for (const name of ["open", "message", "error", "close"]) {
			const key = "on" + name;
			Object.defineProperty(WebSocket.prototype, key, Object.getOwnPropertyDescriptor({
				get [key]() { return this.#handlers[name]?.f ?? null; },
				set [key](f) {
					const one = this.#handlers[name];
					f = typeof f === "function" || typeof f === "object" ? f : null;

					if (one && f !== null)
						one.f = f;
					else if (one) {
						this.removeEventListener(name, one.listen);
						delete this.#handlers[name];
					} else if (f !== null) {
						const made = this.#handlers[name] = { f, listen(event) { if (typeof made.f === "function" && made.f.call(this, event) === false) event.preventDefault(); } };
						this.addEventListener(name, made.listen);
					}
				}
			}, key));
		}
	}
}

expose(WebSocket);
Object.defineProperty(WebSocket, "length", { value: 1, configurable: true });
["CONNECTING", "OPEN", "CLOSING", "CLOSED"].forEach((name, value) => {
	for (const o of [WebSocket, WebSocket.prototype])
		Object.defineProperty(o, name, { value, enumerable: true });
});
