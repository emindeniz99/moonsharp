// Whole numbers as names on objects that hold something else already.
(function () {
const out = [], t = (n, f) => { try { out.push(n + " " + JSON.stringify(f())); } catch (e) { out.push(n + " " + e); } };
for (const [n, make] of [["map", () => new Map([[1, 2]])], ["set", () => new Set([1])], ["date", () => new Date(0)], ["regexp", () => /a/g], ["number", () => Object(5)], ["text", () => Object("ab")], ["error", () => new Error("e")], ["function", () => () => 1], ["promise", () => Promise.resolve()], ["weak map", () => new WeakMap]]) {
  t(n + " set", () => { "use strict"; const o = make(); o[3] = "a"; o["4"] = "b"; return [o[3], o["4"], o[5], 3 in o, 5 in o, Object.keys(o), Reflect.ownKeys(o).filter(k => k !== "stack").length, Object.getOwnPropertySymbols(o).length]; });
  t(n + " define", () => { "use strict"; const o = make(); Object.defineProperty(o, 7, { get() { return this === o; }, configurable: true }); return [o[7], Object.keys(o), Object.getOwnPropertyDescriptor(o, "7").enumerable, delete o[7], 7 in o]; });
  t(n + " walk", () => { const o = Object.assign(make(), { x: 1, 9: 2, 3: 3 }), l = []; for (const k in o) l.push(k); return [l, Object.entries(o), { ...o }]; });
  t(n + " frozen", () => { "use strict"; const o = make(); o[3] = 1; Object.freeze(o); o[3] = 2; }); t(n + " closed", () => { "use strict"; const o = Object.preventExtensions(make()); o[3] = 1; });
  t(n + " inherits", () => { const o = make(); o[3] = 1; const c = Object.create(o); c[3]++; return [c[3], o[3]]; });
}
const m = new Map([["k", 1]]); m[0] = 5; m.set("q", 2); t("still a map", () => [[...m], m[0], m.size]); const r = /b/g; r[0] = 1; t("still a regexp", () => ["abcb".replace(r, "x"), r[0]]); const d = new Date(5); d[1] = 1; t("still a date", () => [+d, d]);
return out.join("\n");
})()
