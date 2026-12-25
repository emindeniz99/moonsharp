// Arrays, Map and Set through the iterator protocol, and what they do with symbols: what check.sh compares with Node, line by line.
let out = [];
function show(v) {
  if (v === null) return "null";
  if (Array.isArray(v)) return "[" + v.map(show).join(",") + "]";
  if (typeof v === "object") return "{" + Object.keys(v).map(k => k + ":" + show(v[k])).join(",") + "}";
  return typeof v === "string" ? "'" + v + "'" : String(v);
}
function log(name, f) { let r; try { r = show(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : show(e)); } out.push(name + ": " + r); }
const each = (list, f) => list.map(x => { try { return f(x); } catch (e) { return e instanceof Error ? e.name : e; } });
const steps = (n, seen, fails) => ({ [Symbol.iterator]() { let i = 0; return { next() { seen.push("n" + i); if (i === fails) throw "next"; return { done: i >= n, value: i++ }; }, return() { seen.push("r"); return {}; } }; } });
log("keys, values, entries", () => { const a = ["x", , "z"]; return [[...a.keys()], [...a.values()], [...a.entries()], [...a]]; });
log("an iterator by hand", () => { const i = ["x", "y"].entries(); return [i.next(), i.next(), i.next(), i.next(), i[Symbol.iterator]() === i, String(i)]; });
log("values is the iterator", () => [Array.prototype[Symbol.iterator] === Array.prototype.values, Map.prototype[Symbol.iterator] === Map.prototype.entries, Set.prototype[Symbol.iterator] === Set.prototype.values, Set.prototype.keys === Set.prototype.values]);
log("an array that grows under for-of", () => { const a = [1]; let n = 0; for (const x of a) { if (n++ < 5) a.push(x + 1); } return a; });
log("an array that shrinks under its iterator", () => { const a = [1, 2, 3], i = a.values(); i.next(); a.length = 1; const r = [i.next()]; a.push(7, 8); r.push(i.next()); return r; });
log("array iterators of other things", () => [[...Array.prototype.keys.call({ length: 2 })], [...Array.prototype.values.call("ab")], [...Array.prototype.entries.call({ length: 1, 0: "q" })]]);
log("Array.from", () => { const s = []; return [Array.from(new Set([1, 2])), Array.from(new Map([[1, 2]])), Array.from(steps(3, s)), Array.from(steps(2, s), x => x * 10), Array.from([7, 8].keys()), s]; });
log("Array.from closes after an error", () => { const s = []; const r = each([1], () => Array.from(steps(3, s), x => { throw "f" + x; })); return [r, s]; });
log("Array.from, next throws", () => { const s = []; return [each([1], () => Array.from(steps(3, s, 1))), s]; });
log("Array.from in a subclass", () => { class A extends Array { } const a = A.from(new Set([1, 2])); return [a instanceof A, a.length, A.from("ab") instanceof A]; });
log("Map and Set from an iterator", () => { const s = []; return [new Set(steps(3, s)).size, [...new Map(new Map([[1, 2], [3, 4]]))], [...new Set(new Set("aab"))], s]; });
log("Map closes after a bad entry", () => { const s = []; return [each([1], () => new Map(steps(2, s))), s]; });
log("a map in for-of", () => { const m = new Map([["a", 1], ["b", 2]]); let s = ""; for (const [k, v] of m) s += k + v; for (const k of m.keys()) s += k; for (const v of m.values()) s += v; for (const e of m.entries()) s += e.length; return s; });
log("a map that changes in for-of", () => { const m = new Map([[1, 1], [2, 2], [3, 3]]); let s = ""; for (const [k] of m) { s += k; if (k === 1) m.delete(2); if (k === 3) m.set(4, 4).delete(1); } return [s, [...m]]; });
log("a map that is cleared in for-of", () => { const m = new Map([[1, 1], [2, 2]]); let s = ""; for (const [k] of m) { s += k; if (k === 1) { m.clear(); m.set(5, 5); } } return s; });
log("a finished iterator stays so", () => { const s = new Set([1]), i = s.values(), r = [i.next(), i.next()]; s.add(2); r.push(i.next()); const a = [1], k = a.values(); k.next(); k.next(); a.push(2); r.push(k.next()); return r; });
log("two iterators at once", () => { const m = new Map([[1, "a"], [2, "b"]]); const r = []; for (const k of m.keys()) for (const v of m.values()) r.push(k + v); return r; });
log("a set in for-of", () => { const s = new Set("abc"); let r = ""; for (const x of s) r += x; for (const [a, b] of s.entries()) r += a + b; return [r, [...s].map(x => x + 1), Math.max(...new Set([1, 5, 2]))]; });
log("next on something else", () => new Map().keys().next.call({}));
log("next of an array iterator on something else", () => each([1], () => [].keys().next.call(new Map().keys())));
log("tags", () => [String(new Map()), String(new Set()), String(new WeakMap()), String(new WeakSet()), String(new Map().keys()), String(new Set().values()), String([].keys())]);
log("species", () => [Array[Symbol.species] === Array, Map[Symbol.species] === Map, Set[Symbol.species] === Set]);
log("species of a subclass", () => { class A extends Array { static get [Symbol.species]() { return Array; } } const a = A.of(1, 2); const b = a.map(x => x); return [a instanceof A, b instanceof A, b]; });
log("species that is nothing", () => { class A extends Array { static get [Symbol.species]() { return null; } } class B extends Array { static get [Symbol.species]() { return 5; } } return [A.of(1).slice() instanceof A, each([1], () => B.of(1).slice())]; });
log("species that is something else", () => { function F(n) { this.n = n; } class A extends Array { static get [Symbol.species]() { return F; } } const a = A.of(1, 2); return [a.map(x => x * 2), a.filter(x => x > 1), a.slice(1), a.concat(3)]; });
log("concat spreads what says so", () => { const o = { length: 2, 0: "a", [Symbol.isConcatSpreadable]: true }, a = [1, 2]; a[Symbol.isConcatSpreadable] = false; const r = [].concat(o, a); return [r.length, r[0], 1 in r, r[2] === a]; });
log("new Map calls set, and closes", () => { const s = []; class M extends Map { set(k, v) { throw "set"; } } return [each([1], () => new M({ [Symbol.iterator]() { return { next() { return { value: [1, 2] }; }, return() { s.push("closed"); } }; } })), s]; });
log("symbols as keys", () => { const a = Symbol("a"), m = new Map([[a, 1], [Symbol.iterator, 2]]), s = new Set([a, a, Symbol("a")]); return [m.get(a), m.get(Symbol.iterator), m.has(Symbol("a")), s.size, [a, 1].indexOf(a), [a].includes(a)]; });
log("sort and join of symbols", () => each([() => [Symbol("a"), Symbol("b")].sort(), () => [Symbol("a")].join()], f => f()));
log("destructuring", () => { const [a, , b = 5, ...c] = new Set([1, 2, undefined, 4, 5]); const [[k, v]] = new Map([["k", "v"]]); return [a, b, c, k, v]; });
log("entries of an object and a map", () => { const m = new Map(Object.entries({ a: 1, b: 2 })); return [[...m], Object.fromEntries(m)]; });
out.join("\n");
