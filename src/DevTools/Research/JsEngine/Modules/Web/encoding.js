// TextEncoder and TextDecoder, by https://encoding.spec.whatwg.org/ . The decoder knows utf-8, utf-16le, utf-16be and windows-1252, which latin1 and ascii are names of.
// JsWeb.Encoding(() => text), which adds UTF-8 in C#, or JsPackage.Global("TextEncoder TextDecoder", () => text), which does it here. Needs JsLibrary.TypedArrays.

const labels = {
	"utf-8": "unicode-1-1-utf-8 unicode11utf8 unicode20utf8 utf-8 utf8 x-unicode20utf8",
	"utf-16be": "unicodefffe utf-16be",
	"utf-16le": "csunicode iso-10646-ucs-2 ucs-2 unicode unicodefeff utf-16 utf-16le",
	"windows-1252": "ansi_x3.4-1968 ascii cp1252 cp819 csisolatin1 ibm819 iso-8859-1 iso-ir-100 iso8859-1 iso88591 iso_8859-1 iso_8859-1:1987 l1 latin1 us-ascii windows-1252 x-cp1252"
};
const high1252 = "\u20AC\x81\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\x8D\u017D\x8F\x90\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\x9D\u017E\u0178";
const none = new Uint8Array(0), REPLACED = 0xFFFD;

// ---- UTF-8 ----

// Writes s into bytes as far as it fits. What it has read and written is in done.
const done = { read: 0, written: 0 };

function write(s, bytes) {
	const length = s.length, room = bytes.length;
	let k = 0, n = 0;

	for (; k < length; k++) {
		let c = s.charCodeAt(k);

		if (c < 0x80) {
			if (n >= room)
				break;

			bytes[n++] = c;
		} else if (c < 0x800) {
			if (n + 2 > room)
				break;

			bytes[n++] = 0xC0 | c >> 6;
			bytes[n++] = 0x80 | c & 63;
		} else {
			const next = (c & 0xFC00) === 0xD800 && k + 1 < length ? s.charCodeAt(k + 1) : 0;

			if ((next & 0xFC00) === 0xDC00) {
				if (n + 4 > room)
					break;

				c = 0x10000 + ((c & 0x3FF) << 10 | next & 0x3FF);
				k++;
				bytes[n++] = 0xF0 | c >> 18;
				bytes[n++] = 0x80 | c >> 12 & 63;
			} else {
				if (n + 3 > room)
					break;

				if ((c & 0xF800) === 0xD800)
					c = REPLACED;

				bytes[n++] = 0xE0 | c >> 12;
			}

			bytes[n++] = 0x80 | c >> 6 & 63;
			bytes[n++] = 0x80 | c & 63;
		}
	}

	done.read = k;
	done.written = n;
}

const encode = typeof nativeEncode === "function" ? nativeEncode : s => {
	const bytes = new Uint8Array(3 * s.length);
	write(s, bytes);
	return bytes.slice(0, done.written);
};

const isSecond = (first, b) => (b & 0xC0) === 0x80 && (first !== 0xE0 || b >= 0xA0) && (first !== 0xED || b < 0xA0) && (first !== 0xF0 || b >= 0x90) && (first !== 0xF4 || b < 0x90);
const lengthOf = first => first < 0xC2 || first > 0xF4 ? 0 : first < 0xE0 ? 2 : first < 0xF0 ? 3 : 4;

// The text of the first count bytes; undefined if there is a mistake and fatal.
const decode = typeof nativeDecode === "function" ? nativeDecode : (bytes, count, fatal) => {
	const codes = [];
	let text = "";

	for (let k = 0; k < count;) {
		const first = bytes[k++];

		if (first < 0x80)
			codes.push(first);
		else {
			const more = lengthOf(first) - 1;
			let c = first & 0x3F >> more, n = 0;

			while (n < more && k < count && (n === 0 ? isSecond(first, bytes[k]) : (bytes[k] & 0xC0) === 0x80)) {
				c = c << 6 | bytes[k++] & 63;
				n++;
			}

			if (more < 0 || n < more) {
				if (fatal)
					return undefined;

				c = REPLACED;
			}

			if (c > 0xFFFF)
				codes.push(0xD7C0 + (c >> 10), 0xDC00 | c & 0x3FF);
			else
				codes.push(c);
		}

		if (codes.length >= 4000) {
			text += String.fromCharCode.apply(null, codes);
			codes.length = 0;
		}
	}

	return text + String.fromCharCode.apply(null, codes);
};

// How many of the last bytes are the beginning of a character that the next ones can complete.
function unfinished(bytes) {
	const count = bytes.length;

	for (let k = 1; k <= 3 && k <= count; k++) {
		const b = bytes[count - k];

		if ((b & 0xC0) !== 0x80)
			return lengthOf(b) > k && (k === 1 || isSecond(b, bytes[count - k + 1])) ? k : 0;
	}

	return 0;
}

// ---- the others ----

function decode16(bytes, count, fatal, high) {
	const codes = [];
	let text = "";

	for (let k = 0; k + 1 < count; k += 2) {
		codes.push(bytes[k + high] << 8 | bytes[k + 1 - high]);

		if (codes.length === 4096) {
			text += String.fromCharCode.apply(null, codes);
			codes.length = 0;
		}
	}

	text += String.fromCharCode.apply(null, codes);
	const isOdd = count % 2 === 1;

	if (fatal && (isOdd || !text.isWellFormed()))
		return undefined;

	// Half a pair and half a unit at the end are one mistake.
	return text.toWellFormed() + (isOdd && (text.charCodeAt(text.length - 1) & 0xFC00) !== 0xD800 ? "\uFFFD" : "");
}

function decode1252(bytes, count) {
	let text = "";

	for (let k = 0; k < count; k += 4096)
		text += String.fromCharCode.apply(null, bytes.subarray(k, Math.min(count, k + 4096)));

	return text.replace(/[\x80-\x9F]/g, c => high1252[c.charCodeAt(0) - 0x80]);
}

// ---- the classes ----

export class TextEncoder {
	#isOne = true;

	get encoding() {
		this.#isOne;
		return "utf-8";
	}

	encode(input = "") {
		this.#isOne;
		return encode(`${input}`);
	}

	encodeInto(source, destination) {
		this.#isOne;
		source = `${source}`;

		if (!(destination instanceof Uint8Array))
			throw new TypeError("encodeInto: the destination is not a Uint8Array");

		write(source, destination);
		return { read: done.read, written: done.written };
	}
}

function bytesOf(input) {
	if (input === undefined)
		return none;

	if (ArrayBuffer.isView(input))
		return input instanceof Uint8Array ? input : new Uint8Array(input.buffer, input.byteOffset, input.byteLength);

	if (input instanceof ArrayBuffer || typeof SharedArrayBuffer === "function" && input instanceof SharedArrayBuffer)
		return new Uint8Array(input);

	throw new TypeError("decode: the argument is neither an ArrayBuffer nor a view of one");
}

export class TextDecoder {
	#encoding;
	#fatal;
	#ignoreBOM;
	#rest = none; // the bytes of an unfinished character
	#isInside = false; // the last call said that there is more to come
	#isFirst = true; // no character yet, so a byte order mark can come

	constructor(label = "utf-8", options) {
		label = `${label}`;
		const name = label.replace(/^[\t\n\f\r ]+|[\t\n\f\r ]+$/g, "").toLowerCase();
		this.#encoding = Object.keys(labels).find(key => labels[key].split(" ").includes(name));

		if (options !== undefined && options !== null && typeof options !== "object" && typeof options !== "function")
			throw new TypeError("TextDecoder: the options are not an object");

		if (!this.#encoding)
			throw new RangeError(`TextDecoder: there is no encoding "${label}"`);

		this.#fatal = !!options?.fatal;
		this.#ignoreBOM = !!options?.ignoreBOM;
	}

	get encoding() { return this.#encoding; }
	get fatal() { return this.#fatal; }
	get ignoreBOM() { return this.#ignoreBOM; }

	decode(input = undefined, options = undefined) {
		const kind = this.#encoding, stream = !!options?.stream;
		let bytes = bytesOf(input);

		if (!this.#isInside) {
			this.#rest = none;
			this.#isFirst = true;
		}

		this.#isInside = stream;

		if (this.#rest.length > 0) {
			const all = new Uint8Array(this.#rest.length + bytes.length);
			all.set(this.#rest);
			all.set(bytes, this.#rest.length);
			bytes = all;
			this.#rest = none;
		}

		const high = kind === "utf-16le" ? 1 : 0;
		let count = bytes.length, text;

		if (stream && kind !== "windows-1252") {
			let rest = kind === "utf-8" ? unfinished(bytes) : count % 2;

			if (kind !== "utf-8" && count - rest >= 2 && (bytes[count - rest - 2 + high] & 0xFC) === 0xD8)
				rest += 2;

			if (rest > 0)
				this.#rest = bytes.slice(count - rest);

			count -= rest;
		}

		text = kind === "utf-8" ? decode(bytes, count, this.#fatal) : kind === "windows-1252" ? decode1252(bytes, count) : decode16(bytes, count, this.#fatal, high);

		if (text === undefined) {
			this.#isInside = false;
			throw new TypeError("The encoded data was not valid for encoding " + kind);
		}

		if (this.#isFirst && text.length > 0) {
			this.#isFirst = false;

			if (!this.#ignoreBOM && kind !== "windows-1252" && text.charCodeAt(0) === 0xFEFF)
				text = text.slice(1);
		}

		return text;
	}
}

for (const C of [TextEncoder, TextDecoder]) {
	for (const key of Object.getOwnPropertyNames(C.prototype))
		if (key !== "constructor")
			Object.defineProperty(C.prototype, key, { enumerable: true });

	Object.defineProperty(C.prototype, Symbol.toStringTag, { value: C.name, configurable: true });
}
