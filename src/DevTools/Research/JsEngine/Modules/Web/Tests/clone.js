// structuredClone of 3,000 random values with cycles, and of what cannot be cloned: check.sh compares what this prints with Node.
(() => {
	let seed = 99;
	const random = n => (seed = Math.imul(seed, 1103515245) + 12345 >>> 0) % 65536 % n, lines = [];

	// A text for each value, with a number for each object, so that one that is there twice and a cycle show.
	function show(v, seen = new Map()) {
		if (typeof v !== "object" || v === null)
			return typeof v === "string" ? JSON.stringify(v) : Object.is(v, -0) ? "-0" : typeof v === "bigint" ? v + "n" : String(v);

		if (seen.has(v))
			return "#" + seen.get(v);

		seen.set(v, seen.size);
		const inner = x => show(x, seen), type = Object.prototype.toString.call(v).slice(8, -1);
		let own = Object.keys(v).slice(0, 40).map(key => key + ":" + inner(v[key])).join();

		switch (type) {
			case "Map": own += "|" + [...v].map(([key, value]) => inner(key) + "=>" + inner(value)).join(); break;
			case "Set": own += "|" + [...v].map(inner).join(); break;
			case "Date": own += "|" + v.getTime(); break;
			case "RegExp": own += "|" + v + v.lastIndex; break;
			case "Error": own += "|" + v.name + "|" + v.message + "|" + Object.hasOwn(v, "message") + "|" + (Object.hasOwn(v, "cause") ? inner(v.cause) : ""); break;
			case "Array": own += "|" + v.length; break;
			case "ArrayBuffer": own += "|" + new Uint8Array(v).join() + "|" + v.maxByteLength; break;
			case "Number": case "String": case "Boolean": case "BigInt": own += "|" + show(v.valueOf()); break;
			default: if (ArrayBuffer.isView(v)) own += "|" + v.byteOffset + "," + v.byteLength + inner(v.buffer);
		}

		return `${seen.get(v)}${type}${Object.getPrototypeOf(v) === globalThis[type]?.prototype ? "" : "?"}{${own}}`;
	}

	const all = [];

	function make(depth) {
		if (all.length > 0 && random(12) === 0)
			return all[random(all.length)];

		const kind = random(depth > 0 ? 24 : 11), few = random(4), some = () => make(depth - 1), keep = o => { all.push(o); return o; };

		switch (kind) {
			case 0: return random(1000) - 500;
			case 1: return [NaN, -0, Infinity, 1.5, 2 ** 60][random(5)];
			case 2: return ["", "a", "ç\u{1F600}", "\uD800", "__proto__"][random(5)];
			case 3: return [true, false, null, undefined][random(4)];
			case 4: return BigInt(random(1000)) ** 9n;
			case 5: return keep(new Date(random(3) ? random(60000) * 1e7 : NaN));
			case 6: { const r = /a(b)?/gi; r.lastIndex = 3; return keep(r); }
			case 7: return keep(Object([5, "text", false, 7n][random(4)]));
			case 8: return keep(new [Uint8Array, Int16Array, Float64Array, BigInt64Array, Uint8ClampedArray][random(5)](few));
			case 9: { const b = new Uint8Array([1, 2, 3, 4, 5, 6, 7, 8]); return keep(random(2) ? b.buffer : new DataView(b.buffer, 1, few)); }
			case 10: return keep(new Uint8Array(new ArrayBuffer(8, { maxByteLength: 16 }), few));
			case 11: case 12: case 13: { const o = keep(random(5) ? {} : Object.create({ above: 1 })); for (let k = 0; k <= few; k++) Object.defineProperty(o, ["a", "b", "7", "__proto__", "c d"][random(5)], { value: some(), enumerable: random(6) > 0, configurable: true, writable: true }); return o; }
			case 14: case 15: case 16: { const a = keep([]); for (let k = 0; k <= few; k++) a.push(some()); return a; }
			case 17: { const a = keep([]); a[random(9)] = some(); if (random(2)) a.name = some(); if (random(2)) a.length += random(5); return a; }
			case 18: case 19: { const m = keep(new Map()); for (let k = 0; k <= few; k++) m.set(some(), some()); m.own = 1; return m; }
			case 20: { const s = keep(new Set()); for (let k = 0; k <= few; k++) s.add(some()); return s; }
			case 21: { const e = keep(new [Error, TypeError, RangeError, class Mine extends SyntaxError { }][random(4)](few ? "m" : undefined, random(2) ? { cause: some() } : undefined)); e.stack = ""; if (random(3) === 0) e.name = "Own"; return e; }
			case 22: return keep({ get a() { return some(); }, set b(v) { } });
			default: return random(3) === 0 ? [() => { }, Symbol("s"), Promise.resolve(), new WeakMap(), new Proxy({}, {}), (function* () { })(), new URL("http://a/"), Object(Symbol("o"))][random(8)] : random(9);
		}
	}

	for (let k = 0; k < 3000; k++) {
		all.length = 0;
		const v = make(4);
		let out;

		try {
			out = show(structuredClone(v));
		} catch (e) {
			out = e.name;
		}

		lines.push(out.length > 2000 ? out.slice(0, 2000) : out);
	}

	return lines.join("\n");
})()
