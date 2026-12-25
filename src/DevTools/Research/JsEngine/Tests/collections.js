// Map, Set, WeakMap and WeakSet: what check.sh compares with Node, line by line. for-of and spread over them are in array-iterate.js.
let out = [];
function show(v) {
  if (v === null) return "null";
  if (Array.isArray(v)) return "[" + v.map(show).join(",") + "]";
  if (v instanceof Map) { let s = []; v.forEach((x, k) => s.push(show(k) + "=>" + show(x))); return "Map" + v.size + "{" + s.join(",") + "}"; }
  if (v instanceof Set) { let s = []; v.forEach(x => s.push(show(x))); return "Set" + v.size + "{" + s.join(",") + "}"; }
  if (typeof v === "object") return "{" + Object.keys(v).map(k => k + ":" + show(v[k])).join(",") + "}";
  if (typeof v === "string") return "'" + v + "'";
  return v === 0 && 1 / v < 0 ? "-0" : String(v);
}
function log(name, f) { let r; try { r = show(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : show(e)); } out.push(name + ": " + r); }
const each = (list, f) => list.map(x => { try { return f(x); } catch (e) { return e instanceof Error ? e.name : e; } });
// ---- Map ----
log("a map", () => { const m = new Map(); return [m.size, m.set("a", 1) === m, m.get("a"), m.get("b"), m.has("a"), m.has("b"), m.delete("a"), m.delete("a"), m.size, m]; });
log("from pairs", () => [new Map([["a", 1], ["b", 2], ["a", 3]]), new Map([]), new Map(null), new Map(undefined), new Map([[1], [], [2, 3, 4]]), new Map([{ 0: "k", 1: "v" }])]);
log("from something else", () => each([5, {}, true, [1], ["ab"], [null], "ab"], x => new Map(x)));
log("without new", () => Map());
log("Set without new", () => Set());
log("keys of all kinds", () => { const o = {}, f = () => 1, a = []; const m = new Map([[1, "n"], ["1", "s"], [NaN, "nan"], [null, "null"], [undefined, "undef"], [true, "t"], [false, "f"], [o, "o"], [f, "f"], [a, "a"], ["", "e"], [0, "zero"]]); return [m.get(1), m.get("1"), m.get(NaN), m.get(null), m.get(undefined), m.get(), m.get(true), m.get(false), m.get(o), m.get({}), m.get(f), m.get(a), m.get([]), m.get(""), m.get(0), m.get(-0), m.size]; });
log("-0 becomes 0", () => { const m = new Map(); m.set(-0, "x"); const s = new Set([-0]); let r = []; m.forEach((v, k) => r.push(1 / k)); s.forEach(k => r.push(1 / k)); return [r, m.has(0), s.has(-0)]; });
log("numbers as keys", () => { const m = new Map(); for (const n of [1.5, 1e300, -1, Infinity, -Infinity, 4294967296, 0.1 + 0.2, 0.3]) m.set(n, n); return [m.size, m.get(0.3), m.get(0.1 + 0.2), m.get(-1), m.get(Infinity), m.get(4294967296), m.get(0), m.has(1)]; });
log("texts made at run time", () => { const m = new Map(); let s = ""; for (let i = 0; i < 300; i++) { s += "x"; m.set(s, i); } let t = ""; let n = 0; for (let i = 0; i < 300; i++) { t = t + "x"; n += m.get(t); } return [m.size, n]; });
log("order", () => { const m = new Map([[3, 0], [1, 0], [2, 0]]); m.set(1, 1); m.delete(3); m.set(3, 2); m.set("x", 3); return m; });
log("many", () => { const m = new Map(); for (let i = 0; i < 5000; i++) m.set(i * 7 % 5000, i); for (let i = 0; i < 5000; i += 2) m.delete(i); for (let i = 0; i < 1000; i++) m.set("k" + i, i); let h = 0; m.forEach((v, k) => { h = (h * 31 + v + (typeof k === "string" ? 1 : k)) % 1000003; }); return [m.size, h, m.get(7), m.get(8), m.get("k999")]; });
log("in and out for long", () => { const m = new Map(); let n = 0; for (let i = 0; i < 20000; i++) { m.set(i, i); if (i >= 10) { n += m.get(i - 10); m.delete(i - 10); } } return [m.size, n, m]; });
log("clear", () => { const m = new Map([[1, 2]]); const r = m.clear(); m.set(3, 4); return [r, m]; });
log("forEach", () => { let s = ""; const m = new Map([["a", 1], ["b", 2]]), self = {}; const r = m.forEach(function (v, k, all) { s += v + k + (all === m) + (this === self) + arguments.length + " "; }, self); return [s, r]; });
log("forEach while it grows", () => { const m = new Map([[1, 1]]); let s = ""; m.forEach((v, k) => { s += k + " "; if (k < 5) m.set(k + 1, 0); }); return s; });
log("forEach while entries go", () => { const m = new Map([[1, 1], [2, 2], [3, 3], [4, 4]]); let s = ""; m.forEach((v, k) => { s += k + " "; m.delete(k); m.delete(k + 1); }); return [s, m]; });
log("forEach and an entry that goes and comes", () => { const m = new Map([[1, 1], [2, 2]]); let s = "", n = 0; m.forEach((v, k) => { s += k + " "; if (n++ < 4) { m.delete(k); m.set(k, v); } }); return [s, m]; });
log("forEach and clear", () => { const m = new Map([[1, 1], [2, 2], [3, 3]]); let s = ""; m.forEach((v, k) => { s += k + " "; if (k === 2) { m.clear(); m.set(9, 9); m.set(8, 8); } }); return [s, m]; });
log("forEach and many that go", () => { const m = new Map(); for (let i = 0; i < 200; i++) m.set(i, i); let n = 0; m.forEach((v, k) => { n += k; if (k === 50) for (let i = 0; i < 190; i++) m.delete(i); if (k === 195) for (let i = 300; i < 600; i++) m.set(i, i); }); return [n, m.size]; });
log("forEach inside forEach", () => { const m = new Map([[1, 1], [2, 2]]); let s = ""; m.forEach((v, k) => m.forEach((w, l) => { s += k + "" + l + " "; if (k === 1 && l === 1) m.delete(2); if (l === 1) m.set(3, 3); })); return s; });
log("forEach throws", () => { const m = new Map([[1, 1], [2, 2]]); try { m.forEach((v, k) => { throw k; }); } catch (e) { m.delete(1); return [e, m]; } });
log("forEach wants a function", () => new Map().forEach(5));
log("methods on something else", () => each(["get", "set", "has", "delete", "clear", "forEach"], k => Map.prototype[k].call({}, () => 1)).concat(each(["add", "has", "delete", "clear", "forEach"], k => Set.prototype[k].call(new Map(), () => 1))));
log("a method on something else, text", () => Map.prototype.get.call({}, 1));
log("size on something else", () => { const o = Object.create(Map.prototype); return o.size; });
log("size cannot be set", () => { "use strict"; return each([new Map()], m => { m.size = 5; }); });
log("a value is itself", () => { const m = new Map(); m.set("self", m).set(m, "key"); return [m.get("self") === m, m.get(m)]; });
log("names beside entries", () => { const m = new Map([["a", 1]]); m.a = 5; m.b = 6; return [m.get("a"), m.a, m.get("b"), Object.keys(m), m.size]; });
log("lengths and names", () => [Map.length, Set.length, Map.name, Map.prototype.set.length, Map.prototype.get.length, Map.prototype.forEach.length, Set.prototype.add.length, Map.prototype.clear.length]);
log("instanceof", () => [new Map() instanceof Map, new Map() instanceof Object, new Set() instanceof Map, typeof new Map(), new Map().constructor === Map, Array.isArray(new Set())]);
log("what new throws", () => { class M extends Map { set(k, v) { if (v === 2) throw "at " + k; return super.set(k, v); } } try { new M([["a", 1], ["b", 2]]); } catch (e) { return e; } });
log("new calls set", () => { let s = ""; class M extends Map { set(k, v) { s += k; return super.set(k, v + 1); } } const m = new M([["a", 1], ["b", 2]]); return [s, m, m instanceof M, m.get("a")]; });
log("a subclass", () => { class Count extends Map { add(k) { return this.set(k, (this.get(k) || 0) + 1); } get total() { let n = 0; this.forEach(v => { n += v; }); return n; } } const c = new Count(); c.add("x").add("y").add("x"); return [c, c.total, c instanceof Count, c instanceof Map]; });
log("a subclass with a constructor", () => { class M extends Map { constructor(n) { super([["n", n]]); this.n = n; } } const m = new M(5); return [m.n, m]; });
log("the set method is no function", () => { const set = Map.prototype.set; Map.prototype.set = 5; try { return [new Map() instanceof Map, new Map([[1, 2]])]; } finally { Map.prototype.set = set; } });
// ---- Set ----
log("a set", () => { const s = new Set(); return [s.size, s.add(1) === s, s.add(1).size, s.has(1), s.has("1"), s.delete(1), s.delete(1), s]; });
log("from an array or a text", () => [new Set([1, 2, 1, NaN, NaN, 0, -0]), new Set("hello"), new Set(), new Set(null), new Set([[], []]).size, new Set([, ,])]);
log("Set from something else", () => each([5, {}, true], x => new Set(x)));
log("Set forEach", () => { let s = ""; const x = new Set(["a", "b"]); x.forEach(function (v, k, all) { "use strict"; s += v + k + (all === x) + this; }, "t"); return s; });
log("Set while it changes", () => { const x = new Set([1, 2, 3]); let s = ""; x.forEach(v => { s += v; x.delete(v); if (v < 6) x.add(v + 3); }); return [s, x]; });
log("a subclass of Set", () => { class S extends Set { addAll(a) { a.forEach(x => this.add(x)); return this; } } const s = new S([1]).addAll([2, 3]); return [s, s instanceof S]; });
log("unique", () => { const seen = new Set(); return [3, 1, 3, 2, 1].filter(x => !seen.has(x) && seen.add(x)); });
// ---- WeakMap and WeakSet ----
log("a weak map", () => { const m = new WeakMap(), a = {}, f = () => 1; return [m.set(a, 1) === m, m.set(f, 2).get(a), m.get(f), m.has(a), m.has({}), m.get({}), m.delete(a), m.delete(a), m.has(a), m.get(1), m.has("x"), m.delete(null)]; });
log("a weak map from pairs", () => { const a = {}, b = []; const m = new WeakMap([[a, 1], [b, 2]]); return [m.get(a), m.get(b)]; });
log("a weak map and plain values", () => each([1, "a", null, undefined, true], k => new WeakMap().set(k, 1)));
log("a weak map and plain values, text", () => new WeakMap().set("a", 1));
log("a weak set", () => { const s = new WeakSet(), a = {}; return [s.add(a) === s, s.has(a), s.has({}), s.delete(a), s.has(a), s.has(1), each([1, null], x => s.add(x))]; });
log("a weak set, text", () => new WeakSet().add(1));
log("no size", () => [new WeakMap().size, new WeakSet().size, new WeakMap().forEach]);
log("private data", () => { const data = new WeakMap(); class P { constructor(n) { data.set(this, { n }); } get n() { return data.get(this).n; } } return [new P(1).n, new P(2).n]; });
log("weak ones without new", () => each([() => WeakMap(), () => WeakSet()], f => f()));
log("a weak map whose value holds its key", () => { const m = new WeakMap(); for (let i = 0; i < 1000; i++) { const k = {}; m.set(k, { k }); } return m instanceof WeakMap; });
out.join("\n");
