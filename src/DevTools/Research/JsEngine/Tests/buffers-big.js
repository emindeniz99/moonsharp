// BigInt64Array, BigUint64Array and the methods of DataView for them.
(function () {
  const out = [], show = v => typeof v === "bigint" ? v + "n" : typeof v === "string" ? JSON.stringify(v) : Object.is(v, -0) ? "-0" : ArrayBuffer.isView(v) && !(v instanceof DataView) ? v.constructor.name + "[" + Array.from(v, show) + "]" : Array.isArray(v) ? "[" + v.map(show) + "]" : typeof v === "function" ? "fn " + v.name : v && typeof v === "object" ? "{" + Object.keys(v).map(k => k + ":" + show(v[k])) + "}" : String(v);
  const t = (name, f) => { let r; try { r = show(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name : show(e)); } out.push(name + ": " + r); };
  const S = BigInt64Array, U = BigUint64Array, big = 2n ** 63n, all = 2n ** 64n - 1n;
  // Bits that are a NaN as a double must come back as they were.
  const odd = [0x7ff0000000000001n, 0xfff8000000000001n, 0xffffffffffffffffn, 0x7ff8dead0000beefn, 0xfff4000000000000n, 0x8000000000000000n, 0x0000000080000000n, 1n, 0n];

  for (const A of [S, U]) {
    t("class", () => [A.name, A.length, A.BYTES_PER_ELEMENT, A.prototype.BYTES_PER_ELEMENT, Object.getPrototypeOf(A).name, new A(1)[Symbol.toStringTag], Object.getOwnPropertyNames(A).sort(), Object.getOwnPropertyNames(A.prototype).sort()]);
    t("made", () => [new A, new A(2), new A([1n, -1n, big, all + 2n, true, "12", " 0x10 ", ""]), new A(new Set([5n])), new A({ length: 2, 0: 1n, 1: 2n }), new A(new A([7n])), A.of(1n, -2n), A.from([1n, 2n], x => x * -3n), A.from("123")]);
    for (const v of [[1], [undefined], [null], [1.5], ["x"], ["1.5"], [Symbol()], [{}], { length: 1 }, new Uint8Array(1), new Uint8Array(0), new Float64Array(2)]) t("not made", () => new A(v));
    t("no new", () => A(1)); t("from numbers", () => A.from([1])); t("of a number", () => A.of(1)); t("a hole", () => new A([, 1n]));
    t("over a buffer", () => { const b = new ArrayBuffer(24), a = new A(b, 8, 1), whole = new A(b); a[0] = -2n; return [a, whole, new Uint8Array(b), a.byteOffset, a.byteLength]; });
    t("wrong place", () => new A(new ArrayBuffer(24), 4)); t("wrong length", () => new A(new ArrayBuffer(12))); t("too long", () => new A(new ArrayBuffer(8), 0, 2));
    t("odd bits", () => { const a = new A(odd), b = new U(a.buffer); return [a, b, a.slice(), new A(a), A.from(a), a.map(x => x), a.toReversed(), a.toSorted(), a.with(0, 5n), a.filter(x => x)].map(show); });
    t("reads", () => { const a = new A([1n, 2n]); return [a[0], a[2], a[-1], a[0.5], a["1"], a["-0"], a["1.5"], 0 in a, 2 in a, "1" in a, a.at(-1), a.at(5), a.length]; });
    t("writes", () => { const a = new A(6); a[0] = big; a[1] = -1n; a[2] = "0b11"; a[3] = true; a["4"] = { valueOf: () => 9n }; a[9] = 1n; a[-1] = 1n; a["1.5"] = 1n; return a; });
    for (const v of [1, 1.5, undefined, null, NaN, Symbol(), "x", {}]) t("refused", () => { const a = new A(1); a[0] = v; return a; });
    t("refused beyond the end", () => { const a = new A(1); a[7] = 1; }); t("refused at no place", () => { const a = new A(1); a["-0"] = 1; }); t("refused in a loop", () => { const a = new A(3); for (let k = 0; k < 3; k++) a[k] = k; return a; });
    t("counts", () => { const a = new A(2); for (let k = 0; k < 5; k++) { a[0]++; a[1] -= 1n; ++a[0]; } return a; });
    t("compound", () => { const a = new A([3n]); a[0] **= 50n; const x = a[0]; a[0] <<= 1n; return [x, a[0], a[0] & 0xffn]; });
    t("own", () => { const a = new A([4n]); return [Object.getOwnPropertyDescriptor(a, 0), Object.keys(a), Object.entries(a), Reflect.set(a, 0, 5n), a, Reflect.defineProperty(a, 0, { value: 6n }), a, Reflect.defineProperty(a, 1, { value: 6n }), delete a[1]]; });
    t("define a number", () => Object.defineProperty(new A(1), 0, { value: 1 })); t("freeze", () => Object.freeze(new A(1))); t("spread", () => [[...new A([1n, 2n])], Math.max(...new A([]))]);
    t("fill", () => [new A(3).fill(7n), new A(3).fill(-1n, 1), new A(4).fill("5", -3, -1)]); t("fill a number", () => new A(0).fill(1)); t("fill nothing", () => new A(1).fill());
    t("search", () => { const a = new A([1n, 2n, -1n, 2n]); return [a.indexOf(2n), a.lastIndexOf(2n), a.indexOf(2), a.includes(2n), a.includes(2), a.includes(undefined), a.indexOf(-1n), a.indexOf(all), a.includes(2n ** 64n + 1n), a.indexOf(-(2n ** 70n) + 1n), a.lastIndexOf(2n, -2), a.indexOf(big)]; });
    t("join", () => { const a = new A([1n, -1n]); return [a.join(), a.join("-"), String(a), new A([1n, 20n]).toLocaleString()]; });
    t("visits", () => { const a = new A([3n, 1n, 2n]); return [a.map(x => x * 2n), a.filter(x => x > 1n), a.every(x => typeof x === "bigint"), a.some(x => x === 1n), a.find(x => x < 3n), a.findIndex(x => x < 3n), a.findLast(x => x > 1n), a.findLastIndex(x => x > 5n), a.reduce((x, y) => x + y), a.reduceRight((x, y) => x - y), a.reduce((x, y) => x + String(y), "")]; });
    t("map to numbers", () => new A(1).map(x => 1)); t("each", () => { const l = []; new A([5n]).forEach((x, k, a) => l.push(x, k, a.length)); return l; });
    t("iterators", () => { const a = new A([5n, 6n]); return [[...a.keys()], [...a.values()], [...a.entries()]]; });
    t("reverse", () => [new A([1n, 2n, 3n]).reverse(), new A([1n, 2n]).toReversed()]); t("with", () => [new A([1n, 2n]).with(-1, 9n), new A([1n]).with(0, "8")]); t("with a number", () => new A(1).with(0, 1)); t("with no place", () => new A(1).with(1, 1n));
    t("sort", () => { const a = new A([3n, -1n, 0n, big, all, 1n]); return [a.toSorted(), a.toSorted((x, y) => x < y ? 1 : x > y ? -1 : 0), a.sort(), a]; }); t("sort wrongly", () => new A([2n, 1n]).sort((x, y) => x - y)); t("sort stable", () => new A([13n, 2n, 11n, 3n, 1n]).sort((x, y) => Number(x % 10n) - Number(y % 10n)));
    t("copyWithin", () => new A([1n, 2n, 3n, 4n]).copyWithin(1, 0, 3)); t("slice", () => [new A([1n, 2n, 3n]).slice(1), new A([1n, 2n, 3n]).slice(-2, -1)]); t("subarray", () => { const a = new A([1n, 2n, 3n]), s = a.subarray(1); s[0] = 8n; return [a, s, s.byteOffset]; });
    t("set", () => { const a = new A(4); a.set([1n, 2n]); a.set(new A([5n]), 3); a.set(a.subarray(0, 2), 1); return a; }); t("set numbers", () => new A(2).set([1])); t("set of numbers", () => new A(2).set(new Uint8Array(1))); t("set into numbers", () => new Float64Array(2).set(new A(1)));
    t("numbers from", () => new Float64Array(new A(1))); t("numbers from none", () => new Int8Array(new A(0))); t("numbers from a list", () => new Int8Array([1n])); t("another kind", () => { class X extends A { static get [Symbol.species]() { return Uint8Array; } } return new X(2).slice(); });
    t("class", () => { class X extends A { sum() { return this.reduce((a, b) => a + b, 0n); } } const x = new X([1n, 2n]); return [x.sum(), x.map(v => v + 1n).sum(), x instanceof A]; });
    t("shorter meanwhile", () => { const b = new ArrayBuffer(32, { maxByteLength: 64 }), a = new A(b); a.fill(1n); const l = []; a.forEach((x, k) => { if (k === 1) b.resize(16); l.push(x); }); return [l, a.length, a]; });
    t("shorter in with", () => { const b = new ArrayBuffer(32, { maxByteLength: 64 }), a = new A(b); return a.with(0, { valueOf() { b.resize(8); return 1n; } }).length; });
    t("shorter in a write", () => { const b = new ArrayBuffer(16, { maxByteLength: 64 }), a = new A(b); a[1] = { valueOf() { b.resize(8); return 1n; } }; return a; });
  }
  t("one as the other", () => [new S(new U([all, big])), new U(new S([-1n, -big])), new U(1).fill(-1n)]); t("both in one", () => { const u = new U([5n, all]); u.set(new S([-1n]), 0); return u; });
  t("view", () => { const d = new DataView(new ArrayBuffer(24)); d.setBigInt64(1, -2n); d.setBigUint64(9, 0x0102030405060708n, true); return [new Uint8Array(d.buffer), d.getBigInt64(1), d.getBigUint64(1), d.getBigInt64(1, true), d.getBigUint64(9), d.getBigUint64(9, true), d.getBigInt64()]; });
  t("view, odd bits", () => { const d = new DataView(new ArrayBuffer(8)); return odd.map(x => { d.setBigUint64(0, x); return [d.getBigUint64(0), d.getBigInt64(0), d.getBigUint64(0, true)]; }); });
  t("view, more bits", () => { const d = new DataView(new ArrayBuffer(8)); return [2n ** 64n + 3n, -(2n ** 200n) - 5n, 2n ** 128n - 1n].map(x => { d.setBigInt64(0, x); return d.getBigInt64(0); }); });
  for (const [k, ...a] of [["getBigInt64", 1], ["getBigUint64", -1], ["getBigInt64", 9], ["setBigInt64", 0], ["setBigInt64", 0, 1], ["setBigUint64", 1, 1n], ["setBigUint64", 9, 1], ["setBigInt64", -1, 1], ["setBigInt64", 0, "7"], ["setBigInt64", 0, "z"], ["setBigInt64", 0, false]]) t(k + " " + show(a), () => { const d = new DataView(new ArrayBuffer(8)); return [d[k](...a), d.getBigInt64(0)]; });
  t("view methods", () => ["getBigInt64", "getBigUint64", "setBigInt64", "setBigUint64"].map(k => [DataView.prototype[k].name, DataView.prototype[k].length])); t("not a view", () => DataView.prototype.getBigInt64.call(new S(1), 0));
  t("order", () => { const l = []; try { new DataView(new ArrayBuffer(8)).setBigInt64({ valueOf() { l.push("place"); return 99; } }, { valueOf() { l.push("value"); return 1n; } }); } catch (e) { l.push(e.name); } return l; });
  t("json", () => JSON.stringify(new S(0))); t("json of one", () => JSON.stringify(new S(1))); t("json of numbers", () => [JSON.stringify(new Uint8Array([1, 2])), JSON.stringify({ a: new Float64Array([1.5, NaN]) }, null, 1), JSON.stringify(new Uint8Array(3), ["1"])]);
  t("as an object", () => { const u = new Uint8Array([7, 8]), l = []; u.more = 1; for (const k in u) l.push(k); return [l, { ...u }, Object.assign({}, u), Object.values(u), Object.getOwnPropertyNames(u), structuredCloneLike(u)]; function structuredCloneLike(x) { const { 0: a, ...rest } = x; return [a, rest]; } }); t("equal", () => [new S([1n])[0] === 1n, new S([1n])[0] == 1, new Map([[5n, "a"]]).get(new U([5n])[0])]);
  return out.join("\n");
})()
