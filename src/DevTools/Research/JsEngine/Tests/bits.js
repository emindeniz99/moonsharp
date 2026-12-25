// Bit operators with constants, which have an instruction of their own when these are short, and places in typed arrays, which are read and written without the ways of an object.
(function () {
  const out = [], show = v => Object.is(v, -0) ? "-0" : typeof v === "bigint" ? v + "n" : String(v), log = (name, f) => { let v; try { v = f(); } catch (e) { v = e.name + ": " + e.message; } out.push(name + ": " + (Array.isArray(v) ? v.map(show) : show(v))); };
  const values = [0, -0, 1, -1, 5.7, -5.7, 255, 65535, 65536, 2147483647, -2147483648, 2147483648, 4294967295, 4294967296.5, 1e20, -1e300, NaN, Infinity, "7", "x", "", true, null, undefined, [9], { valueOf() { return 12; } }, 5n, -70000n];
  const constants = ["0", "1", "31", "32", "33", "255", "32767", "32768", "65535", "65536", "4294967295", "1.5", "-1", "-32768", "-32769", "1e10", "NaN", "3n", "'6'"];
  for (const op of ["&", "|", "^", "<<", ">>", ">>>"]) for (const c of constants) {
    const right = new Function("x", "return x " + op + " " + c), left = new Function("x", "return " + c + " " + op + " x"), assigns = new Function("x", "x " + op + "= " + c + "; return x");
    for (const f of [right, left, assigns]) log(op + " " + c, () => values.map(v => { try { return f(v); } catch (e) { return e.name; } }));
  }
  log("not", () => values.map(v => ~v)); log("an error in the middle", () => { const o = { valueOf() { throw new RangeError("no"); } }; return o & 255; });
  log("order", () => { const seen = [], o = { valueOf() { seen.push("o"); return 1; } }; (seen.push("l"), o) & 3; return seen; });
  for (const T of [Int8Array, Uint8Array, Uint8ClampedArray, Int16Array, Uint16Array, Int32Array, Uint32Array, Float32Array, Float64Array]) {
    log(T.name, () => { const a = new T(4), r = []; for (const v of [0, -0, 1.5, 2.5, -1.5, 300, -300, 70000, 1e10, -1e10, NaN, Infinity, "5", true, null, undefined]) { a[1] = v; r.push(a[1], a[0]); } return r; });
    log(T.name + " outside", () => { const a = new T(2); a[2] = 5; a[-1] = 6; a[0.5] = 7; a[1e10] = 8; a["-0"] = 9; a[-0] = 3; a[NaN] = 4; return [a[2], a[-1], a[0.5], a[1e10], a["-0"], a[-0], a[NaN], a[-5], a[-2147483648], a.length, Object.keys(a).join()]; });
    log(T.name + " a part", () => { const b = new ArrayBuffer(64), a = new T(b, 16, 2), all = new Uint8Array(b); all.fill(1); a[0] = 2; a[2] = 9; a[-1] = 9; return [a[0], a[1], a[2], a[-1], all.join("")]; });
    log(T.name + " that shrinks", () => { const b = new ArrayBuffer(16, { maxByteLength: 32 }), follows = new T(b), fixed = new T(b, 8, 1), late = new T(b, 8), r = []; for (const n of [16, 8, 4, 0, 32, 12]) { b.resize(n); follows[1] = 3; fixed[0] = 4; late[0] = 5; for (const k of [-3, -2, -1, 0, 1, 2]) r.push(follows[k], fixed[k], late[k]); } return r; });
  }
  log("bits of a NaN", () => { const b = new ArrayBuffer(8), u = new Uint32Array(b), f = new Float64Array(b), g = new Float32Array(b), r = []; for (const [lo, hi] of [[1, 0x7ff80000], [5, 0xfff80003], [0xffffffff, 0xffffffff], [7, 0xfffc0001], [0, 0x7ff00000]]) { u[0] = lo; u[1] = hi; r.push(f[0], typeof f[0], g[0], g[1], typeof g[1]); } return r; });
  log("a value that shrinks the array", () => { const b = new ArrayBuffer(8, { maxByteLength: 8 }), a = new Uint8Array(b); a[7] = { valueOf() { b.resize(2); return 5; } }; return [a[7], a.length]; });
  log("hash", () => { let h = 0; for (let i = 0; i < 1000; i++) h = h << 5 ^ h >>> 7 ^ i; let m = 0; for (let i = 0; i < 1000; i++) m = m + i * 7 & 0xffff; return [h, m]; });
  return out.join("\n");
})()
