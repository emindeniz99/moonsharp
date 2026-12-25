// ArrayBuffer, typed arrays and DataView, line by line against Node. Float16Array is not in Node 22: test262 judges it.
(function () {
  var out = [];
  function show(v) {
    if (v !== v) return "NaN";
    if (v === 0) return 1 / v < 0 ? "-0" : "0";
    if (typeof v === "string") return JSON_(v);
    if (v && typeof v === "object" && typeof v.length === "number") { var s = []; for (var i = 0; i < v.length; i++) s.push(show(v[i])); return "[" + s.join(" ") + "]"; }
    return "" + v;
  }
  function JSON_(s) { return "'" + s + "'"; }
  function line(name, f) { var r; try { r = show(f()); } catch (e) { r = e instanceof Error ? e.name : "threw " + e; } out.push(name + ": " + r); }
  var kinds = { Int8Array, Uint8Array, Uint8ClampedArray, Int16Array, Uint16Array, Int32Array, Uint32Array, Float32Array, Float64Array };
  var numbers = [0, -0, 1, -1, 1.5, 2.5, 0.5, 127, 128, 255, 256, -129, 32768, 65535, 65536, 2147483648, 4294967296.5, 1e10, 1e300, -1e300, NaN, Infinity, -Infinity, 0.1, 5e-324, 16777217, 3.4028235677973366e38];

  // ---- values ----
  for (const name in kinds) {
    const C = kinds[name];
    line(name + " of numbers", () => new C(numbers));
    line(name + " size", () => C.BYTES_PER_ELEMENT + new C(3).byteLength + new C(2).BYTES_PER_ELEMENT);
    line(name + " tag", () => new C(1)[Symbol.toStringTag] + C.name + C.length);
    line(name + " bytes", () => new Uint8Array(new C([1, -2, 3.75]).buffer));
    line(name + " sort", () => new C([3, -1, 2, NaN, -0, 0, 200, -Infinity]).sort());
  }
  // V8 writes the bits that the processor made, others on each kind; here they are the same.
  line("bits of NaN", () => { const z = Math.min(0, 1), l = [NaN, z / z, -(z / z), Math.sqrt(-1), Infinity - Infinity], hex = b => new Uint8Array(b).join("."); for (const x of l) { const d = new DataView(new ArrayBuffer(12)); d.setFloat64(0, x); d.setFloat32(8, x); if (typeof process !== "object" && hex(d.buffer) + hex(new Float64Array([x]).buffer) + hex(new Float32Array(new Float64Array([x])).buffer) !== "127.248.0.0.0.0.0.0.127.192.0.00.0.0.0.0.0.248.1270.0.192.127") return hex(d.buffer); } return "one"; });
  line("bits of a float", () => new Uint8Array(new Float64Array([Math.PI]).buffer));
  line("a value from another kind", () => new Int16Array(new Float64Array([1.9, -70000, NaN])));
  line("clamped from ints", () => new Uint8ClampedArray(new Int16Array([-5, 300, 7])));
  line("texts and objects", () => new Float32Array(["1.5", { valueOf() { return 7; } }, null, undefined, true, []]));

  // ---- a NaN with any bits is a number and nothing else ----
  line("every NaN is a number", () => {
    const b = new Uint8Array(8), f = new Float64Array(b.buffer), g = new Float32Array(b.buffer), d = new DataView(b.buffer), seen = [];
    for (let k = 0; k < 256; k++) {
      b.fill(255); b[4] = k; b[0] = k; b[1] = 0; b[2] = 0; b[3] = 0; b[5] = 0; b[6] = 252 + (k & 3);
      for (const v of [f[0], g[1], d.getFloat64(0, true), d.getFloat32(4, true), f.at(0), f.slice()[0], [...f][0], f.find(() => true), f.map(x => x)[0]])
        if (typeof v !== "number" || v === v) seen.push(typeof v);
    }
    return seen.length + typeof f[0];
  });

  // ---- making ----
  line("no length", () => new Uint8Array().length);
  line("a negative length", () => new Uint8Array(-1));
  line("a fraction", () => new Uint8Array(2.9).length);
  line("too long", () => new Float64Array(2 ** 53));
  line("without new", () => Uint8Array(2));
  line("an offset", () => new Int16Array(new Uint8Array([1, 0, 2, 0, 3, 0]).buffer, 2));
  line("an offset and a length", () => new Int16Array(new Uint8Array([1, 0, 2, 0, 3, 0]).buffer, 2, 1));
  line("a crooked offset", () => new Int16Array(new ArrayBuffer(6), 1));
  line("a crooked buffer", () => new Int16Array(new ArrayBuffer(5)));
  line("over the end", () => new Int16Array(new ArrayBuffer(6), 2, 3));
  line("an offset behind the end", () => new Uint8Array(new ArrayBuffer(6), 7));
  line("array-like", () => new Uint8Array({ length: 3, 0: 5, 2: 7 }));
  line("iterable", () => new Uint8Array({ *[Symbol.iterator]() { yield 4; yield 5; } }));
  line("an iterator that throws", () => new Uint8Array({ *[Symbol.iterator]() { yield 4; throw 5; } }));
  line("from", () => Uint8Array.from([1, 2, 3], (x, i) => x * 10 + i));
  line("from with this", () => Uint8Array.from({ length: 2 }, function (x, i) { return this.a + i; }, { a: 5 }));
  line("of", () => Float32Array.of(1, 2.5, "3"));
  line("of without a class", () => Uint8Array.of.call(undefined, 1));
  line("the class above", () => { const T = Object.getPrototypeOf(Uint8Array); return T.name + T.length + (Object.getPrototypeOf(Int8Array) === T) + (Object.getPrototypeOf(Int8Array.prototype) === T.prototype); });
  line("the class above does nothing", () => new (Object.getPrototypeOf(Uint8Array))());
  line("a class of a script", () => { class A extends Uint8Array { sum() { return this.reduce((a, b) => a + b, 0); } } const a = new A([1, 2, 3]); return a.sum() + " " + (a.map(x => x * 2) instanceof A) + a.slice(1).sum() + a.subarray(1).sum() + a.filter(x => x > 2).sum(); });
  line("species", () => { class A extends Uint8Array { static get [Symbol.species]() { return Float32Array; } } return new A([1, 2]).map(x => x / 2); });
  line("a species that is too short", () => { const a = new Uint8Array(4); a.constructor = { [Symbol.species]: function () { return new Uint8Array(1); } }; return a.slice(); });

  // ---- elements ----
  line("write and read", () => { const a = new Int8Array(3); a[0] = 200; a[1] = "7"; a[2] = 1.9; a[3] = 5; a[-1] = 6; a[1.5] = 7; a["-0"] = 8; return show(a) + a[3] + a[-1] + a[1.5] + a["-0"] + Object.keys(a).join(); });
  line("a name", () => { const a = new Int8Array(1); a.name = 5; a["1x"] = 6; return a.name + a["1x"] + Object.keys(a).join(); });
  line("in", () => { const a = new Int8Array(2); return "" + (0 in a) + (2 in a) + ("1" in a) + ("1.5" in a) + ("-0" in a) + ("length" in a) + (-1 in a); });
  line("numerals of the prototype", () => { Uint8Array.prototype[5] = 1; Uint8Array.prototype["1.5"] = 2; const a = new Uint8Array(1), r = "" + a[5] + a["1.5"] + a["5"]; delete Uint8Array.prototype[5]; delete Uint8Array.prototype["1.5"]; return r; });
  line("delete", () => { const a = new Int8Array(2); return "" + (delete a[5]) + (delete a[0]) + a.length; });
  line("delete, strict", () => { "use strict"; const a = new Int8Array(2); delete a[0]; });
  line("for in", () => { const a = new Int8Array(3), s = []; a.x = 1; for (const k in a) s.push(k); return s.join(); });
  line("for of", () => { let s = 0; for (const v of new Int16Array([1, 2, 300])) s += v; return s; });
  line("spread", () => ((...x) => x.length)(...new Int16Array([1, 9, 3])) + [...new Uint8Array([1, 2])].length);
  line("entries", () => { const s = []; for (const [k, v] of new Uint8Array([7, 8]).entries()) s.push(k + "=" + v); for (const k of new Uint8Array(2).keys()) s.push(k); return s.join(); });
  line("a pattern", () => { const [a, , b = 5, c = 6] = new Uint8Array([1, 2, 3]); return a + b + c; });
  line("a typed array as a prototype", () => { const o = Object.create(new Uint8Array([1, 2])); o[5] = 7; o[0] = 9; o.z = 1; return "" + o[0] + o[1] + o[5] + (5 in o) + Object.keys(o).join(); });
  line("a value that throws", () => { const a = new Int8Array(1); a[0] = { valueOf() { throw 5; } }; });
  line("a symbol", () => { const a = new Int8Array(1); a[0] = Symbol(); });
  line("+=", () => { const a = new Uint8Array([250]); a[0] += 10; a[0]++; const b = a[0]++; return a[0] * 100 + b; });

  // ---- methods ----
  const base = [5, 1, 4, 2, 3], T = () => new Int16Array(base);
  line("at", () => [T().at(-1), T().at(0), T().at(9), T().at("1"), T().at(NaN)].join());
  line("copyWithin", () => [T().copyWithin(0, 3), T().copyWithin(1, 0, 3), T().copyWithin(-2, -4, -1), T().copyWithin(3, 0)].map(show).join());
  line("fill", () => [T().fill(9), T().fill(7, 1, 3), T().fill(6, -2), T().fill("5", 9)].map(show).join());
  line("every and some", () => "" + T().every(x => x > 0) + T().every(x => x > 1) + T().some(x => x > 4) + T().some(x => x > 5));
  line("find", () => [T().find(x => x < 3), T().findIndex(x => x < 3), T().findLast(x => x < 3), T().findLastIndex(x => x < 3), T().find(x => x > 9), T().findIndex(x => x > 9)].join());
  line("forEach", () => { const s = []; T().forEach(function (x, k, a) { s.push(x + k + a.length + this.y); }, { y: 1 }); return s.join(); });
  line("map and filter", () => show(T().map((x, k) => x * k)) + show(T().filter(x => x & 1)));
  line("reduce", () => T().reduce((a, b) => a + "" + b) + T().reduceRight((a, b) => a + "" + b, "x"));
  line("reduce of nothing", () => new Uint8Array().reduce((a, b) => a));
  line("indexOf", () => [T().indexOf(4), T().indexOf(9), T().indexOf(5, 1), T().indexOf(3, -1), T().lastIndexOf(5), T().lastIndexOf(3, -2), T().indexOf("4"), T().lastIndexOf(5, -9)].join());
  line("includes", () => "" + T().includes(4) + T().includes(9) + new Float32Array([NaN]).includes(NaN) + new Float32Array([NaN]).indexOf(NaN) + new Float32Array([-0]).includes(0));
  line("join", () => T().join() + T().join("-") + new Float32Array([0.5, NaN, -0]).join(" ") + new Uint8Array().join());
  line("reverse", () => T().reverse());
  line("set", () => { const a = new Uint8Array(6); a.set([1, 2, 3]); a.set(new Float32Array([4.5, 5.5]), 4); a.set({ length: 1, 0: "9" }, 3); return a; });
  line("set over itself", () => { const b = new ArrayBuffer(8), a = new Uint8Array(b), c = new Int16Array(b, 0, 3); a.set([1, 2, 3, 4, 5, 6, 7, 8]); a.set(a.subarray(0, 6), 2); const s = show(a); c.set(a.subarray(0, 3)); return s + show(a); });
  line("set too much", () => new Uint8Array(2).set([1, 2], 1));
  line("set below 0", () => new Uint8Array(2).set([1], -1));
  line("slice", () => [T().slice(1, 3), T().slice(-2), T().slice(3, 1), T().slice()].map(show).join());
  line("subarray", () => { const a = T(), b = a.subarray(1, 3); b[0] = 77; return show(a) + show(b) + b.byteOffset + a.subarray(-2).length + a.subarray(4, 2).length; });
  line("sort by", () => T().sort((a, b) => b - a));
  line("sort stable", () => new Uint8Array([31, 12, 11, 32, 22, 21]).sort((a, b) => (a / 10 | 0) - (b / 10 | 0)));
  line("sort by nothing", () => T().sort(null));
  line("sort that throws", () => T().sort(() => { throw 1; }));
  line("a long sort", () => { const a = new Float64Array(1000); let x = 1; for (let i = 0; i < 1000; i++) { x = x * 16807 % 2147483647; a[i] = x - 1e9; } const b = a.toSorted((p, q) => p - q); a.sort(); for (let i = 0; i < 1000; i++) if (a[i] !== b[i] || i && a[i] < a[i - 1]) return "wrong " + i; return "right"; });
  line("toSorted, toReversed, with", () => { const a = T(); return show(a.toSorted()) + show(a.toReversed()) + show(a.with(1, 9)) + show(a.with(-1, 8)) + show(a); });
  line("with that shrinks", () => { const b = new ArrayBuffer(16, { maxByteLength: 16 }), a = new Float32Array(b); return a.with({ valueOf() { b.resize(4); return 0; } }, 9); });
  line("an array that changes while it is read", () => { const a = [{ valueOf() { a[1] = 9; return 1; } }, 2]; return show(new Uint8Array(a)) + show(Uint8Array.from(a)); });
  line("with outside", () => T().with(5, 1));
  line("a method on something else", () => T().fill.call([1], 1));
  line("length of something else", () => Object.getPrototypeOf(Uint8Array.prototype).length);

  // ---- ArrayBuffer ----
  line("isView", () => "" + ArrayBuffer.isView(T()) + ArrayBuffer.isView(new DataView(new ArrayBuffer(1))) + ArrayBuffer.isView(new ArrayBuffer(1)) + ArrayBuffer.isView());
  line("buffer slice", () => new Uint8Array(new Uint8Array([1, 2, 3, 4]).buffer.slice(1, -1)));
  line("one buffer", () => { const a = new Uint8Array(4); return "" + (a.buffer === a.buffer) + (new Uint8Array(a.buffer).buffer === a.buffer) + a.buffer.byteLength + a.buffer[Symbol.toStringTag]; });
  line("resize", () => { const b = new ArrayBuffer(4, { maxByteLength: 8 }), a = new Uint8Array(b), c = new Uint8Array(b, 2, 2), s = []; a.fill(1); for (const n of [8, 3, 4, 0]) { b.resize(n); s.push(a.length + " " + c.length + " " + c.byteOffset + " " + b.byteLength + show(a)); } return s.join("; ") + b.resizable + b.maxByteLength; });
  line("resize too much", () => new ArrayBuffer(4, { maxByteLength: 8 }).resize(9));
  line("resize a fixed one", () => new ArrayBuffer(4).resize(2));
  line("a buffer that shrinks in a callback", () => { const b = new ArrayBuffer(4, { maxByteLength: 4 }), a = new Uint8Array(b), s = []; a.fill(3); a.forEach((x, k) => { if (k === 1) b.resize(2); s.push(x); }); return s.join() + a.length; });
  line("a buffer that shrinks while it sorts", () => { const b = new ArrayBuffer(4, { maxByteLength: 4 }), a = new Uint8Array(b); a.set([4, 3, 2, 1]); a.sort((x, y) => { b.resize(2); return x - y; }); return a; });
  line("a buffer that shrinks while it is written", () => { const b = new ArrayBuffer(4, { maxByteLength: 4 }), a = new Uint8Array(b); a[3] = { valueOf() { b.resize(1); return 5; } }; a.set({ length: 1, 0: { valueOf() { b.resize(0); return 1; } } }); return a.length; });
  line("transfer", () => { const a = new Uint8Array([1, 2, 3]), b = a.buffer.transfer(5); return show(new Uint8Array(b)) + a.length + a.byteOffset + a[0]; });
  line("a detached one", () => { const a = new Uint8Array(3); a.buffer.transfer(); a.fill(1); });
  line("an iterator over a detached one", () => { const a = new Uint8Array(3); for (const x of a) a.buffer.transfer(); });
  line("a buffer that is detached while it is filled", () => { const a = new Uint8Array(3); return a.fill({ valueOf() { a.buffer.transfer(); return 1; } }); });

  // ---- DataView ----
  line("DataView", () => {
    const d = new DataView(new ArrayBuffer(16), 2, 12), s = [];
    for (const [kind, v] of [["Int8", -5], ["Uint8", 300], ["Int16", -300], ["Uint16", 65000], ["Int32", -70000], ["Uint32", 4e9], ["Float32", 1.1], ["Float64", 1.1]])
      for (const little of [true, false]) { d["set" + kind](1, v, little); s.push(d["get" + kind](1, little), d["get" + kind](1, !little), new Uint8Array(d.buffer).join("")); }
    return s.join(" ") + d.byteOffset + d.byteLength;
  });
  line("DataView over the end", () => new DataView(new ArrayBuffer(4)).getInt32(1));
  line("DataView below 0", () => new DataView(new ArrayBuffer(4)).getInt8(-1));
  line("DataView of something else", () => new DataView([1]));
  line("DataView behind the end", () => new DataView(new ArrayBuffer(4), 5));
  line("DataView of a buffer that shrinks", () => { const b = new ArrayBuffer(4, { maxByteLength: 8 }), d = new DataView(b), e = new DataView(b, 1, 2); b.resize(8); const s = d.byteLength; b.resize(1); return s + " " + d.byteLength; });

  // ---- programs ----
  line("a sieve", () => { const n = 10000, s = new Uint8Array(n + 1); let c = 0; for (let i = 2; i <= n; i++) { if (s[i]) continue; c++; for (let j = i * i; j <= n; j += i) s[j] = 1; } return c; });
  line("a checksum", () => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ c >>> 1 : c >>> 1; t[n] = c; } let c = -1; for (let k = 49; k < 58; k++) c = t[(c ^ k) & 255] ^ c >>> 8; return (c ^ -1) >>> 0; });
  line("matrices", () => { const a = new Float32Array(16), b = new Float32Array(16), r = new Float32Array(16); for (let i = 0; i < 16; i++) { a[i] = i / 3; b[i] = 16 - i; } for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) { let s = 0; for (let k = 0; k < 4; k++) s += a[i * 4 + k] * b[k * 4 + j]; r[i * 4 + j] = s; } return r; });
  return out.join("\n");
})()
