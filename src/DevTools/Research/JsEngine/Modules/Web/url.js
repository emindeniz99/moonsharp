// URL and URLSearchParams, by https://url.spec.whatwg.org/ . The states of the standard's parser are the functions here, each for a whole piece of the text and not for a character.
// JsPackage.Global("URL URLSearchParams", () => text)
// Names outside of ASCII become xn-- with the normalization of the engine and without the tables of UTS 46: some names that a browser refuses are taken here.

const ports = { __proto__: null, "http": 80, "https": 443, "ws": 80, "wss": 443, "ftp": 21, "file": null };
const isSpecial = url => url.scheme in ports;

// ---- %XX ----

// What each part of a URL writes as %XX, in runs.
const inFragment = /[^!#-;=?-_a-~]+/g, inQuery = /[^!$-;=?-~]+/g, inSpecialQuery = /[^!$-&(-;=?-~]+/g, inPath = /[^!$-;=@-\]_a-z|~]+/g, inUser = /[^!$-.0-9A-Z_a-z~]+/g, inOpaque = /[^ -~]+/g;
const percent = c => "%" + c.charCodeAt(0).toString(16).toUpperCase().padStart(2, "0");
const encode = (s, set) => s.replace(set, run => encodeURIComponent(run).replace(/[!'()*~]/g, percent));

const isSecond = (first, b) => (b & 0xC0) === 0x80 && (first !== 0xE0 || b >= 0xA0) && (first !== 0xED || b < 0xA0) && (first !== 0xF0 || b >= 0x90) && (first !== 0xF4 || b < 0x90);

// A run of %XX as UTF-8, with U+FFFD for what is none.
function decodeRun(run) {
	let text = "";

	for (let k = 1; k < run.length;) {
		const first = parseInt(run.slice(k, k + 2), 16), more = first < 0xC2 || first > 0xF4 ? 0 : first < 0xE0 ? 1 : first < 0xF0 ? 2 : 3;
		let c = first & 0x3F >> more, n = 0;
		k += 3;

		for (; n < more; n++, k += 3) {
			const b = parseInt(run.slice(k, k + 2), 16);

			if (!(n === 0 ? isSecond(first, b) : (b & 0xC0) === 0x80))
				break;

			c = c << 6 | b & 63;
		}

		text += first < 0x80 ? String.fromCharCode(first) : more === 0 || n < more ? "\uFFFD" : String.fromCodePoint(c);
	}

	return text;
}

function decode(s) {
	if (!s.includes("%"))
		return s;

	try {
		return decodeURIComponent(s);
	} catch {
		return s.replace(/(?:%[0-9A-Fa-f]{2})+/g, decodeRun);
	}
}

// ---- hosts ----

// Punycode, RFC 3492.
function adapt(delta, count, isFirst) {
	let k = 0;
	delta = isFirst ? Math.floor(delta / 700) : delta >> 1;

	for (delta += Math.floor(delta / count); delta > 455; k += 36)
		delta = Math.floor(delta / 35);

	return k + Math.floor(36 * delta / (delta + 38));
}

const threshold = (k, bias) => Math.min(26, Math.max(1, k - bias));

function toPunycode(label) {
	const codes = [...label].map(c => c.codePointAt(0)), plain = codes.filter(c => c < 0x80);
	let out = String.fromCharCode(...plain) + (plain.length ? "-" : ""), n = 0x80, delta = 0, bias = 72;

	for (let done = plain.length; done < codes.length; n++) {
		const next = Math.min(...codes.filter(c => c >= n));
		delta += (next - n) * (done + 1);
		n = next;

		for (const c of codes) {
			if (c < n)
				delta++;

			if (c === n) {
				let q = delta;

				for (let k = 36; ; k += 36) {
					const t = threshold(k, bias), digit = q < t ? q : t + (q - t) % (36 - t);
					out += String.fromCharCode(digit < 26 ? digit + 97 : digit + 22);

					if (q < t)
						break;

					q = Math.floor((q - t) / (36 - t));
				}

				bias = adapt(delta, done + 1, done === plain.length);
				delta = 0;
				done++;
			}
		}

		delta++;
	}

	return out;
}

const ignored = /[\xAD\u034F\u180B-\u180D\u180F\u200B\u2060\u2064\uFE00-\uFE0F\uFEFF\u{E0100}-\u{E01EF}]/gu;
const isWrong = /^\p{M}|[\p{C}\p{Z}\uFFFD]/u, joiners = /[\u200C\u200D]/g;
const map = s => s.replace(ignored, "").normalize("NFKC").replace(/[^\0-\x7F]/gu, c => c.toLowerCase()).normalize("NFKC");

// The name in small letters, with xn-- for what is not ASCII; null if it is none. A name in ASCII is as it is, also when its xn-- is wrong, and beside other labels nobody looks at that.
function toAscii(name) {
	if (!/[^\0-\x7F]/.test(name))
		return name.toLowerCase();

	const labels = map(name).replace(/\u3002/g, ".").toLowerCase().split(".");

	for (let k = 0; k < labels.length; k++) {
		const label = labels[k];

		if (/[^\0-\x7F]/.test(label)) {
			if (label.startsWith("xn--") || isWrong.test(label.replace(joiners, "")))
				return null;

			labels[k] = "xn--" + toPunycode(label);
		}
	}

	return labels.join(".");
}

function parse4(name) {
	const parts = name.split(".");

	if (parts.length > 1 && parts[parts.length - 1] === "")
		parts.pop();

	if (!/^(?:\d+|0x[0-9a-f]*)$/i.test(parts[parts.length - 1]))
		return name; // no address

	if (parts.length > 4)
		return null;

	let address = 0;

	for (let k = 0; k < parts.length; k++) {
		const m = /^(?:0x([0-9a-f]*)|0([0-7]+)|(0|[1-9]\d*))$/i.exec(parts[k]);

		if (!m)
			return null;

		const n = m[1] !== undefined ? parseInt(m[1] || "0", 16) : m[2] !== undefined ? parseInt(m[2], 8) : Number(m[3]), isLast = k === parts.length - 1;

		if (n >= (isLast ? 256 ** (4 - k) : 256))
			return null;

		address += isLast ? n : n * 256 ** (3 - k);
	}

	return [24, 16, 8, 0].map(by => Math.floor(address / 2 ** by) % 256).join(".");
}

function parse6(text) {
	const m = /^(.*:)(\d+)\.(\d+)\.(\d+)\.(\d+)$/.exec(text);

	if (m) {
		if (m.slice(2).some(n => n > 255 || n.length > 1 && n[0] === "0"))
			return null;

		text = m[1] + (m[2] * 256 + +m[3]).toString(16) + ":" + (m[4] * 256 + +m[5]).toString(16);
	}

	const [left, right, more] = text.split("::").map(half => half === "" ? [] : half.split(":")), count = left.length + (right ? right.length : 0);

	if (more || (right ? count > 7 : count !== 8) || [...left, ...right ?? []].some(piece => !/^[0-9a-f]{1,4}$/i.test(piece)))
		return null;

	const pieces = [...left, ...Array(8 - count).fill("0"), ...right ?? []].map(piece => parseInt(piece, 16).toString(16));
	let from = -1, most = 1;

	// The first of the longest runs of zeros is ::
	for (let k = 0; k < 8; k++) {
		let end = k;

		while (end < 8 && pieces[end] === "0")
			end++;

		if (end - k > most) {
			most = end - k;
			from = k;
		}
	}

	return from < 0 ? pieces.join(":") : pieces.slice(0, from).join(":") + "::" + pieces.slice(from + most).join(":");
}

// null: a mistake.
function parseHost(text, special) {
	if (text[0] === "[") {
		const address = text[text.length - 1] === "]" ? parse6(text.slice(1, -1)) : null;
		return address === null ? null : `[${address}]`;
	}

	if (!special)
		return /[\0 #/:<>?@[\\\]^|]/.test(text) ? null : encode(text, inOpaque);

	let name;

	try {
		name = decodeURIComponent(text);
	} catch {
		return null; // what is no UTF-8, or a % alone, is no name
	}

	name = toAscii(name);
	return !name || /[\0- #%/:<>?@[\\\]^|\x7F]/.test(name) ? null : parse4(name);
}

// ---- paths ----

const isDrive = s => /^[A-Za-z][:|]$/.test(s), startsWithDrive = s => /^[A-Za-z][:|](?:[/\\]|$)/.test(s);

function shorten(url) {
	const path = url.path;

	if (url.scheme !== "file" || path.length !== 1 || !/^[A-Za-z]:$/.test(path[0]))
		path.pop();
}

// Adds the segments of text to the path. Without a / at the start it is all the same.
function addPath(url, text) {
	const special = isSpecial(url), path = url.path;

	if (special ? /^[/\\]/.test(text) : text[0] === "/")
		text = text.slice(1);

	const segments = text.split(special ? /[/\\]/ : "/"), last = segments.length - 1;

	for (let k = 0; k <= last; k++) {
		let segment = segments[k];
		const dots = segment.length <= 6 && /^(?:\.|%2e)(\.|%2e)?$/i.exec(segment);

		if (dots) {
			if (dots[1])
				shorten(url);

			if (k === last)
				path.push("");
		} else {
			if (url.scheme === "file" && path.length === 0 && isDrive(segment))
				segment = segment[0] + ":";

			path.push(encode(segment, inPath));
		}
	}
}

// ---- the parser ----

// The first of these characters in s, or its length.
function find(s, set) {
	const at = s.search(set);
	return at < 0 ? s.length : at;
}

// text is what follows the //
function parseAuthority(url, text) {
	const special = isSpecial(url), end = find(text, special ? /[/\\]/ : /\//), at = text.lastIndexOf("@", end - 1);
	let host = text.slice(at + 1, end);

	if (at >= 0 && end > 0) {
		const user = text.slice(0, at), colon = user.indexOf(":");
		url.username = encode(colon < 0 ? user : user.slice(0, colon), inUser);
		url.password = colon < 0 ? "" : encode(user.slice(colon + 1), inUser);

		if (host === "")
			return false;
	}

	const colon = colonOf(host);

	if (colon >= 0) {
		const port = host.slice(colon + 1);
		host = host.slice(0, colon);

		if (host === "" || !/^\d*$/.test(port) || !setPort(url, port))
			return false;
	}

	if (host === "" && special)
		return false;

	url.host = parseHost(host, special);
	return url.host !== null && startPath(url, text.slice(end));
}

// Where the port begins, not one in [::1]
function colonOf(host) {
	let isInside = false;

	for (let k = 0; k < host.length; k++)
		if (host[k] === ":" && !isInside)
			return k;
		else if (host[k] === "[")
			isInside = true;
		else if (host[k] === "]")
			isInside = false;

	return -1;
}

function setPort(url, digits) {
	if (digits !== "") {
		const port = Number(digits);

		if (port > 65535)
			return false;

		url.port = port === ports[url.scheme] ? null : port;
	}

	return true;
}

function startPath(url, text) {
	if (text !== "" || isSpecial(url))
		addPath(url, text);

	return true;
}

function parseFile(url, text, base) {
	url.host = "";

	if (/^[/\\]{2}/.test(text)) {
		text = text.slice(2);
		const end = find(text, /[/\\]/), host = text.slice(0, end);

		if (isDrive(host)) {
			addPath(url, text);
			return true;
		}

		return setFileHost(url, host) && startPath(url, text.slice(end));
	}

	if (/^[/\\]/.test(text)) {
		if (base) {
			url.host = base.host;

			if (!startsWithDrive(text.slice(1)) && /^[A-Za-z]:$/.test(base.path[0]))
				url.path.push(base.path[0]);
		}

		addPath(url, text);
		return true;
	}

	if (!base)
		return startPath(url, text);

	url.host = base.host;

	if (text === "" || !startsWithDrive(text))
		url.path = [...base.path];

	if (text === "")
		url.query ??= base.query;
	else {
		shorten(url);
		addPath(url, text);
	}

	return true;
}

function setFileHost(url, text) {
	const host = text === "" ? "" : parseHost(text, true);

	if (host === null)
		return false;

	url.host = host === "localhost" ? "" : host;
	return true;
}

function parseRelative(url, text, base) {
	const slashes = isSpecial(url) ? /^[/\\]{2}/ : /^\/\//;

	if (slashes.test(text))
		return parseAuthority(url, isSpecial(url) ? text.replace(/^[/\\]+/, "") : text.slice(2));

	url.username = base.username;
	url.password = base.password;
	url.host = base.host;
	url.port = base.port;

	if (text[0] !== "/" && !(isSpecial(url) && text[0] === "\\")) {
		url.path = [...base.path];

		if (text === "") {
			url.query ??= base.query;
			return true;
		}

		shorten(url);
	}

	addPath(url, text);
	return true;
}

const without = s => s.replace(/[\t\n\r]+/g, "");

// The parts of a URL, or null. path is a text if it has no segments, as in mailto:
function parse(text, base) {
	text = without(text.toWellFormed().replace(/^[\0- ]+|[\0- ]+$/g, ""));
	const url = { scheme: "", username: "", password: "", host: null, port: null, path: [], query: null, fragment: null };
	let at = text.indexOf("#"), ends = false; // whether there is a ? or #

	if (at >= 0) {
		url.fragment = encode(text.slice(at + 1), inFragment);
		text = text.slice(0, at);
		ends = true;
	}

	at = text.indexOf("?");
	const query = at >= 0 ? text.slice(at + 1) : null;

	if (at >= 0) {
		text = text.slice(0, at);
		url.query = "";
		ends = true;
	}

	const scheme = /^([A-Za-z][A-Za-z0-9+\-.]*):/.exec(text);
	let ok;

	if (scheme) {
		url.scheme = scheme[1].toLowerCase();
		text = text.slice(scheme[0].length);

		if (url.scheme === "file")
			ok = parseFile(url, text, base?.scheme === "file" ? base : null);
		else if (isSpecial(url))
			ok = base?.scheme === url.scheme && !/^[/\\]{2}/.test(text) ? parseRelative(url, text, base) : parseAuthority(url, text.replace(/^[/\\]+/, ""));
		else if (text.startsWith("//"))
			ok = parseAuthority(url, text.slice(2));
		else if (text[0] === "/")
			ok = startPath(url, text);
		else {
			url.path = encode(ends ? text.replace(/ $/, "%20") : text, inOpaque);
			ok = true;
		}
	} else if (!base)
		return null;
	else {
		url.scheme = base.scheme;

		if (typeof base.path === "string") {
			if (text !== "" || query !== null || url.fragment === null)
				return null;

			url.path = base.path;
			url.query = base.query;
			return url;
		}

		ok = base.scheme === "file" ? parseFile(url, text, base) : parseRelative(url, text, base);
	}

	if (!ok)
		return null;

	if (query !== null)
		url.query = encode(query, isSpecial(url) ? inSpecialQuery : inQuery);

	return url;
}

const pathOf = url => typeof url.path === "string" ? url.path : url.path.length ? "/" + url.path.join("/") : "";
const hostOf = url => url.host === null ? "" : url.host + (url.port === null ? "" : ":" + url.port);

function serialize(url, withoutFragment) {
	let text = url.scheme + ":";

	if (url.host !== null)
		text += "//" + (url.username || url.password ? url.username + (url.password ? ":" + url.password : "") + "@" : "") + hostOf(url);
	else if (typeof url.path !== "string" && url.path.length > 1 && url.path[0] === "")
		text += "/."; // or it would be a host

	return text + pathOf(url) + (url.query === null ? "" : "?" + url.query) + (url.fragment === null || withoutFragment ? "" : "#" + url.fragment);
}

function originOf(url) {
	if (url.scheme === "blob" && typeof url.path === "string") {
		const inner = parse(url.path, null);
		return inner && /^https?$/.test(inner.scheme) ? originOf(inner) : "null";
	}

	return isSpecial(url) && url.scheme !== "file" ? url.scheme + "://" + hostOf(url) : "null";
}

// ---- the classes ----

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

const plus = c => c === "%20" ? "+" : percent(c);
const toForm = s => encodeURIComponent(s).replace(/%20|[!'()~]/g, plus);
const stringify = list => list.map(pair => toForm(pair[0]) + "=" + toForm(pair[1])).join("&");
const usv = s => `${s}`.toWellFormed();

function parseForm(text) {
	const list = [];

	for (const part of text.split("&"))
		if (part !== "") {
			const pair = part.replace(/\+/g, " "), at = pair.indexOf("=");
			list.push(at < 0 ? [decode(pair), ""] : [decode(pair.slice(0, at)), decode(pair.slice(at + 1))]);
		}

	return list;
}

function listOf(init) {
	if (typeof init !== "object" && typeof init !== "function" || init === null)
		return parseForm(usv(init).replace(/^\?/, ""));

	const list = [], iterate = init[Symbol.iterator];

	if (iterate === undefined || iterate === null) {
		// A record: of two keys that are the same when they are well formed, the last value counts.
		const record = new Map();

		for (const key of Reflect.ownKeys(init))
			if (Reflect.getOwnPropertyDescriptor(init, key)?.enumerable)
				record.set(usv(key), usv(init[key]));

		return [...record];
	}

	if (typeof iterate !== "function")
		throw new TypeError("URLSearchParams: the argument cannot be iterated");

	for (const pair of { [Symbol.iterator]: () => iterate.call(init) }) {
		if (typeof pair !== "object" && typeof pair !== "function" || pair === null || typeof pair[Symbol.iterator] !== "function")
			throw new TypeError("URLSearchParams: an item is not a pair");

		const both = [...pair].map(usv);

		if (both.length !== 2)
			throw new TypeError("URLSearchParams: an item is not a pair of a name and a value");

		list.push(both);
	}

	return list;
}

let link, refresh;

export class URLSearchParams {
	#list = [];
	#url = null; // of the URL whose query this is

	static {
		link = (params, url) => { params.#url = url; };
		refresh = (params, url) => { params.#list = url.query ? parseForm(url.query) : []; };
	}

	constructor(init = "") { this.#list = listOf(init); }

	#changed() {
		if (this.#url)
			this.#url.query = this.#list.length > 0 ? stringify(this.#list) : null;
	}

	get size() { return this.#list.length; }

	append(name, value) {
		this.#list;
		need(arguments.length, 2, "append");
		this.#list.push([usv(name), usv(value)]);
		this.#changed();
	}

	delete(name, value = undefined) {
		this.#list;
		need(arguments.length, 1, "delete");
		name = usv(name);
		value = value === undefined ? undefined : usv(value);
		this.#list = this.#list.filter(pair => pair[0] !== name || value !== undefined && pair[1] !== value);
		this.#changed();
	}

	get(name) {
		this.#list;
		need(arguments.length, 1, "get");
		name = usv(name);
		return this.#list.find(pair => pair[0] === name)?.[1] ?? null;
	}

	getAll(name) {
		this.#list;
		need(arguments.length, 1, "getAll");
		name = usv(name);
		return this.#list.filter(pair => pair[0] === name).map(pair => pair[1]);
	}

	has(name, value = undefined) {
		this.#list;
		need(arguments.length, 1, "has");
		name = usv(name);
		value = value === undefined ? undefined : usv(value);
		return this.#list.some(pair => pair[0] === name && (value === undefined || pair[1] === value));
	}

	set(name, value) {
		this.#list;
		need(arguments.length, 2, "set");
		name = usv(name);
		value = usv(value);
		const first = this.#list.find(pair => pair[0] === name);

		if (first) {
			first[1] = value;
			this.#list = this.#list.filter(pair => pair === first || pair[0] !== name);
		} else
			this.#list.push([name, value]);

		this.#changed();
	}

	sort() {
		this.#list.sort((a, b) => a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0);
		this.#changed();
	}

	// What is added or taken away while it goes on counts.
	forEach(callback, that = undefined) {
		this.#list;
		need(arguments.length, 1, "forEach");

		if (typeof callback !== "function")
			throw new TypeError("forEach: the argument is not a function");

		for (let k = 0; k < this.#list.length; k++)
			callback.call(that, this.#list[k][1], this.#list[k][0], this);
	}

	toString() { return stringify(this.#list); }
	keys() { return iterate(() => this.#list, pair => pair[0]); }
	values() { return iterate(() => this.#list, pair => pair[1]); }
	entries() { return iterate(() => this.#list, pair => [pair[0], pair[1]]); }
}

function iterate(list, pick) {
	list();
	return new Pairs(list, pick);
}

const IteratorPrototype = Object.getPrototypeOf(Object.getPrototypeOf([][Symbol.iterator]()));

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
Object.setPrototypeOf(Pairs.prototype, IteratorPrototype);
Object.defineProperty(Pairs.prototype, "next", { enumerable: true });
Object.defineProperty(Pairs.prototype, Symbol.toStringTag, { value: "URLSearchParams Iterator", configurable: true });
expose(URLSearchParams);
Object.defineProperty(URLSearchParams.prototype, Symbol.iterator, { value: URLSearchParams.prototype.entries, writable: true, configurable: true });

const secret = {};

function parseWithBase(url, base) {
	url = usv(url);

	if (base === undefined)
		return parse(url, null);

	base = parse(usv(base), null);
	return base && parse(url, base);
}

const canHavePort = url => url.host !== null && url.host !== "" && url.scheme !== "file";

function setHost(url, text, withPort) {
	if (typeof url.path === "string")
		return;

	const special = isSpecial(url);
	text = without(text);
	text = text.slice(0, find(text, special ? /[/\\?#]/ : /[/?#]/));

	if (url.scheme === "file") {
		setFileHost(url, text);
		return;
	}

	const colon = colonOf(text), name = colon < 0 ? text : text.slice(0, colon);

	if (colon >= 0 && !withPort || name === "" && (colon >= 0 || special || url.username || url.password || url.port !== null))
		return;

	const host = parseHost(name, special);

	if (host !== null) {
		url.host = host;
		setPort(url, colon < 0 ? "" : /^\d*/.exec(text.slice(colon + 1))[0]);
	}
}

export class URL {
	#url;
	#params = null; // made when somebody asks

	constructor(url, base = undefined) {
		if (url === secret)
			this.#url = base;
		else {
			need(arguments.length, 1, "URL");
			this.#url = parseWithBase(url, base);

			if (!this.#url)
				throw Object.assign(new TypeError("Invalid URL"), { code: "ERR_INVALID_URL", input: `${url}` });
		}
	}

	static canParse(url, base = undefined) {
		need(arguments.length, 1, "URL.canParse");
		return parseWithBase(url, base) !== null;
	}

	static parse(url, base = undefined) {
		need(arguments.length, 1, "URL.parse");
		const parsed = parseWithBase(url, base);
		return parsed && new URL(secret, parsed);
	}

	#refresh() {
		if (this.#params)
			refresh(this.#params, this.#url);
	}

	get href() { return serialize(this.#url); }

	set href(v) {
		this.#url;
		const url = parse(usv(v), null);

		if (!url)
			throw new TypeError("Invalid URL");

		Object.assign(this.#url, url);
		this.#refresh();
	}

	get origin() { return originOf(this.#url); }
	get protocol() { return this.#url.scheme + ":"; }

	set protocol(v) {
		const url = this.#url, m = /^[A-Za-z][A-Za-z0-9+\-.]*(?=:)/.exec(without(usv(v)) + ":"), scheme = m && m[0].toLowerCase();

		if (!m || scheme in ports !== isSpecial(url) || scheme === "file" && (url.username || url.password || url.port !== null) || url.scheme === "file" && url.host === "")
			return;

		url.scheme = scheme;

		if (url.port === ports[scheme])
			url.port = null;
	}

	get username() { return this.#url.username; }

	set username(v) {
		const url = this.#url;
		v = usv(v);

		if (canHavePort(url))
			url.username = encode(v, inUser);
	}

	get password() { return this.#url.password; }

	set password(v) {
		const url = this.#url;
		v = usv(v);

		if (canHavePort(url))
			url.password = encode(v, inUser);
	}

	get host() { return hostOf(this.#url); }
	set host(v) { setHost(this.#url, usv(v), true); }
	get hostname() { return this.#url.host ?? ""; }
	set hostname(v) { setHost(this.#url, usv(v), false); }

	get port() {
		const port = this.#url.port;
		return port === null ? "" : `${port}`;
	}

	set port(v) {
		const url = this.#url;
		v = usv(v);

		if (!canHavePort(url))
			return;

		if (v === "")
			url.port = null;
		else
			setPort(url, /^\d*/.exec(without(v))[0]);
	}

	get pathname() { return pathOf(this.#url); }

	set pathname(v) {
		const url = this.#url;
		v = without(usv(v));

		if (typeof url.path === "string")
			return;

		url.path = [];

		if (v !== "" || isSpecial(url))
			addPath(url, v);
		else if (url.host === null)
			url.path.push("");
	}

	get search() {
		const query = this.#url.query;
		return query ? "?" + query : "";
	}

	set search(v) {
		const url = this.#url;
		v = usv(v);
		url.query = v === "" ? null : encode(without(v.replace(/^\?/, "")), isSpecial(url) ? inSpecialQuery : inQuery);
		this.#refresh();
	}

	get searchParams() {
		const url = this.#url;

		if (!this.#params) {
			this.#params = new URLSearchParams();
			link(this.#params, url);
			this.#refresh();
		}

		return this.#params;
	}

	get hash() {
		const fragment = this.#url.fragment;
		return fragment ? "#" + fragment : "";
	}

	set hash(v) {
		const url = this.#url;
		v = usv(v);
		url.fragment = v === "" ? null : encode(without(v.replace(/^#/, "")), inFragment);
	}

	toString() { return serialize(this.#url); }
	toJSON() { return serialize(this.#url); }
}

expose(URL);
