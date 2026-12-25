// Math.floor(x) and the others are an instruction as long as nobody changes Math.
(function () {
  const out = [], show = v => Object.is(v, -0) ? "-0" : String(v), log = (name, f) => { let v; try { v = f(); } catch (e) { v = e.name + ": " + e.message; } out.push(name + ": " + (Array.isArray(v) ? v.map(show) : show(v))); };
  const values = [0, -0, 1, -1, 0.5, -0.5, 1.5, 2.5, -1.5, -2.5, 0.49999999999999994, 4503599627370497.5, 1e300, -1e300, 5e-324, NaN, Infinity, -Infinity, 2147483648, -2147483649, 4294967301, "7", " ", "x", true, null, undefined, [2], {}, { valueOf() { return 2.5; } }, 5n, Symbol.iterator];
  const attempt = f => v => { try { return f(v); } catch (e) { return e.name + " " + e.message; } };
  const one = { floor: x => Math.floor(x), ceil: x => Math.ceil(x), round: x => Math.round(x), trunc: x => Math.trunc(x), abs: x => Math.abs(x), sign: x => Math.sign(x), sqrt: x => Math.sqrt(x), fround: x => Math.fround(x) };
  for (const name in one) log(name, () => values.map(attempt(one[name])));
  for (const [name, f] of [["sin", x => Math.sin(x)], ["cos", x => Math.cos(x)], ["exp", x => Math.exp(x)], ["log", x => Math.log(x)]]) log(name, () => values.slice(0, 12).map(v => +f(v).toPrecision(12)).concat([NaN, "1", "x", null].map(f).map(v => +v.toPrecision(12))));
  const two = { max: (x, y) => Math.max(x, y), min: (x, y) => Math.min(x, y), imul: (x, y) => Math.imul(x, y), pow: (x, y) => { const v = Math.pow(x, y); return Number.isFinite(v) ? +v.toPrecision(13) : v; } };
  for (const name in two) for (const y of [0, -0, 1, -1, 2, 0.5, NaN, Infinity, -Infinity, 65537, "3", undefined, 5n]) log(name + " " + show(y), () => values.filter(x => !(name === "pow" && (y === 0.5 || y === 65537))).map(attempt(x => two[name](x, y))));
  log("atan2", () => [[0, 1], [-0, 1], [0, -1], [-0, -1], [1, 0], [NaN, 1], [Infinity, Infinity]].map(([y, x]) => +Math.atan2(y, x).toPrecision(12)));
  log("other counts", () => [Math.floor(), Math.floor(1.5, 2), Math.max(), Math.max(1), Math.max(1, 3, 2), Math.min(...[4, 2]), Math.max(...[1], 7), Math.pow(2), Math.imul(3)]);
  log("one in another", () => Math.max(Math.floor(Math.abs(-7.5)), Math.min(3, Math.sqrt(16))) + Math.round(Math.sin(0) + 1.5));
  log("the target is an argument", () => { let x = 2.7; x = Math.floor(x); x = Math.max(x, 1); const a = [Math.ceil(x + 0.1), Math.trunc(-x)]; return [x, ...a]; });
  log("order", () => { const seen = []; Math.max((seen.push("a"), 1), { valueOf() { seen.push("c"); return 2; } }, seen.push("b")); Math.max({ valueOf() { seen.push("d"); return 2; } }, { valueOf() { seen.push("e"); return 2; } }); return seen; });
  const floor = x => Math.floor(x), max = (a, b) => Math.max(a, b);
  log("added", () => { Math.clamp = 1; const r = [floor(1.5), max(1, 2)]; delete Math.clamp; return [...r, floor(2.5)]; });
  log("replaced", () => { const old = Math.floor; Math.floor = x => "mine " + x; const r = [floor(1.5), max(1, 2)]; Math.floor = old; return [...r, floor(2.5)]; });
  log("removed", () => { const old = Math.floor; delete Math.floor; let r; try { r = floor(1.5); } catch (e) { r = e.message; } Math.floor = old; return [r, floor(2.5), Object.keys(Math)]; });
  Object.defineProperty(Math, "floor", { enumerable: false });
  log("a getter", () => { const old = Object.getOwnPropertyDescriptor(Math, "max"); let n = 0; Object.defineProperty(Math, "max", { get() { n++; return () => "got"; }, configurable: true }); const r = [max(1, 2), n]; Object.defineProperty(Math, "max", old); return [...r, max(1, 2)]; });
  log("another Math", () => { const old = globalThis.Math; globalThis.Math = { floor: () => "other" }; const r = floor(1.5); globalThis.Math = old; return [r, floor(1.5)]; });
  log("a local one", () => { const Math = { floor: () => "local" }; return Math.floor(1.5); });
  log("frozen", () => { Object.freeze(Math); return [floor(1.5), max(2, 1)]; });
  return out.join("\n");
})()
