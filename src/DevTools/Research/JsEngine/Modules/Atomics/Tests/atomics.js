// SharedArrayBuffer and Atomics against Node. What waits, and what the engine does by the standard and V8 does not, is in Program.cs.
(function () {
  const out = [], show = v => Object.is(v, -0) ? "-0" : typeof v === "bigint" ? v + "n" : v && v.constructor === SharedArrayBuffer ? "shared " + v.byteLength : String(v);
  const log = (name, f) => { let v; try { v = f(); } catch (e) { v = e.name; } out.push(name + ": " + (Array.isArray(v) || ArrayBuffer.isView(v) ? Array.from(v, show) : show(v))); };
  const kinds = [Int8Array, Uint8Array, Int16Array, Uint16Array, Int32Array, Uint32Array, BigInt64Array, BigUint64Array], others = [Uint8ClampedArray, Float32Array, Float64Array];
  const values = [0, -0, 1, -1, 5.7, -5.7, 127, 128, 255, 256, 65535, 65536, 2147483647, 2147483648, 4294967295, 4294967296.5, 1e20, -1e300, NaN, Infinity, -Infinity, "7", "x", "", true, null, undefined, { valueOf() { return 12; } }];
  const bigs = [0n, 1n, -1n, 127n, 2n ** 31n, 2n ** 63n, 2n ** 64n - 1n, -(2n ** 63n), 2n ** 70n + 5n, "7", "x", true, 5];

  for (const C of kinds) for (const make of [n => new SharedArrayBuffer(n), n => new ArrayBuffer(n)]) {
    const big = C === BigInt64Array || C === BigUint64Array, list = big ? bigs : values, start = big ? 0x55555555n : 0x55, kind = C.name + " " + make(8).constructor.name + " ";
    for (const name of ["add", "and", "exchange", "or", "store", "sub", "xor"]) log(kind + name, () => list.map(v => {
      const a = new C(make(4 * C.BYTES_PER_ELEMENT)); a[1] = start;
      try { return show(Atomics[name](a, 1, v)) + ">" + show(a[1]) + (a[0] || a[2] ? "!" : ""); } catch (e) { return e.name; }
    }));
    log(kind + "compareExchange", () => list.map(v => { const a = new C(make(64)); try { a[1] = v; const x = show(Atomics.compareExchange(a, 1, v, big ? 9n : 9)), y = show(a[1]); return x + ">" + y + ">" + show(Atomics.compareExchange(a, 1, v, big ? 8n : 8)) + ">" + show(a[1]); } catch (e) { return e.name; } }));
    log(kind + "load", () => { const a = new C(make(32)); a.fill(big ? -3n : -3); return [Atomics.load(a, 0), Atomics.load(a, "1"), Atomics.load(a), Atomics.load(a, 1.9)]; });
    for (const at of [-1, 4, 1e10, Infinity, NaN, null, "3", {}, { valueOf() { throw new SyntaxError("no"); } }]) log(kind + "at", () => Atomics.load(new C(make(4 * C.BYTES_PER_ELEMENT)), at));
  }

  for (const C of others) for (const name of ["add", "load", "notify", "wait"]) log(C.name + " " + name, () => Atomics[name](new C(8), 0, 0));
  for (const v of [undefined, null, 5, {}, [], new ArrayBuffer(8), new SharedArrayBuffer(8), new DataView(new ArrayBuffer(8))]) log("no array", () => Atomics.load(v, 0));
  log("lock free", () => [0, 1, 2, 3, 4, 5, 8, 16, "4", NaN].map(n => Atomics.isLockFree(n)));
  log("order", () => { const seen = [], v = (name, n) => ({ valueOf() { seen.push(name); return n; } }); Atomics.compareExchange(new Int32Array(4), v("at", 1), v("expected", 0), v("new", 5)); return seen; });
  log("detached by an argument", () => { const b = new ArrayBuffer(16), a = new Int32Array(b); return Atomics.store(a, 3, { valueOf() { b.transfer(); return 1; } }); });
  log("a part", () => { const b = new SharedArrayBuffer(16), a = new Int16Array(b, 4, 3); Atomics.store(a, 2, 0x1234); return [new Uint8Array(b).join(" "), a.length, a.buffer === b]; });

  // the buffer
  for (const args of [[], [8], ["8"], [1.9], [-1], [NaN], [8, {}], [8, { maxByteLength: 16 }], [8, { maxByteLength: 4 }], [8, { maxByteLength: -1 }], [0, { maxByteLength: 0 }], [8, 5], [1e20]])
    log("new " + args.map(a => typeof a === "object" ? JSON.stringify(a) : a), () => { const b = new SharedArrayBuffer(...args); return [b.byteLength, b.maxByteLength, b.growable, Object.prototype.toString.call(b), b instanceof ArrayBuffer]; });
  log("without new", () => SharedArrayBuffer(8));
  const grown = new SharedArrayBuffer(4, { maxByteLength: 12 }), whole = new Uint8Array(grown), fixed = new Uint8Array(grown, 0, 4), data = new DataView(grown); whole.fill(7);
  for (const n of [3, 8, 8, 13, "12", NaN, 12]) log("grow " + n, () => [grown.grow(n), grown.byteLength, whole.length, fixed.length, data.byteLength, whole]);
  log("grow a fixed one", () => new SharedArrayBuffer(4).grow(4));
  for (const args of [[], [1], [-2], [1, 3], [3, 1], [0, -1], [NaN, 99]]) log("slice " + args, () => { const b = new SharedArrayBuffer(4); new Uint8Array(b).set([1, 2, 3, 4]); const s = b.slice(...args); return [s.constructor.name, s !== b, new Uint8Array(s)]; });
  const own = Object.getOwnPropertyDescriptor, both = [[ArrayBuffer, new SharedArrayBuffer(8)], [SharedArrayBuffer, new ArrayBuffer(8)]];
  for (const [C, other] of both) for (const name of Object.getOwnPropertyNames(C.prototype).sort()) { const d = own(C.prototype, name); if (name !== "constructor") log(C.name + " " + name + " of the other", () => (d.get || d.value).call(other, 1)); }
  log("species", () => { const make = B => { const b = new ArrayBuffer(8); b.constructor = { [Symbol.species]: B }; return b; }; return make(SharedArrayBuffer).slice(1); });
  log("species of a shared one", () => { const b = new SharedArrayBuffer(8); b.constructor = { [Symbol.species]: ArrayBuffer }; return b.slice(1); });
  log("a class", () => { class Mine extends SharedArrayBuffer { get half() { return this.byteLength / 2; } } const m = new Mine(8); return [m.half, m.slice(2).half, m instanceof SharedArrayBuffer]; });
  log("no prototype", () => { const f = function () { }.bind(); f.prototype = 5; return Object.getPrototypeOf(Reflect.construct(SharedArrayBuffer, [8], f)) === SharedArrayBuffer.prototype; });
  log("arrays over it", () => { const b = new SharedArrayBuffer(8), a = new Uint8Array(b); a.set([1, 2, 3]); a.copyWithin(3, 0, 3); const s = a.slice(0, 4), u = a.subarray(1, 3), c = new Uint16Array(a); return [a, s.buffer.constructor.name, u.buffer === b, c.buffer.constructor.name, a.toReversed().join("")]; });

  // what the functions are
  const shape = o => Reflect.ownKeys(o).filter(k => k !== "microwait").map(k => { const d = own(o, k), f = d.value || d.get; return String(k) + (typeof f === "function" ? "(" + f.length + ")" + f.name : "=" + String(f)) + (d.writable ? "w" : "") + (d.enumerable ? "e" : "") + (d.configurable ? "c" : ""); }).sort();
  log("Atomics", () => shape(Atomics)); log("prototype", () => shape(SharedArrayBuffer.prototype)); log("the class", () => shape(SharedArrayBuffer));
  log("Atomics is", () => [typeof Atomics, Object.prototype.toString.call(Atomics), Object.getPrototypeOf(Atomics) === Object.prototype]); log("new", () => new Atomics.add());
  log("notify", () => [Atomics.notify(new Int32Array(4), 0), Atomics.notify(new Int32Array(new SharedArrayBuffer(16)), 1, 3), Atomics.notify(new BigInt64Array(new SharedArrayBuffer(16)), 1, -3)]);
  log("notify what cannot be", () => Atomics.notify(new Int16Array(new SharedArrayBuffer(16)), 0)); log("wait on what is not shared", () => Atomics.wait(new Int32Array(4), 0, 0, 0)); log("waitAsync too", () => Atomics.waitAsync(new Int32Array(4), 0, 0, 0));
  return out.join("\n");
})()
