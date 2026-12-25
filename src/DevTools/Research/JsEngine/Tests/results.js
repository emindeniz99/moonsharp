// const {a, b} = f(): the values of a literal are handed over without the object, and nobody may notice.
(function () {
const o = []; const p = (...a) => o.push(a.map(String).join(" "));
function two(x) { return { a: x, b: x + 1 }; } const arrow = x => ({ b: x, a: -x });
function either(x) { if (x > 1) return { a: "big", b: x }; return { b: "small", a: x }; } function cond(x) { return x ? { a: 1, b: 2 } : { a: 3, b: 4 }; }
function lacks() { return { a: 1 }; } function more() { return { z: 0, b: 2, y: 9, a: 1 }; } function object() { const r = { a: 5, b: 6 }; return r; }
function kept() { let r; return r = { a: 7, b: 8 }; } let out; function leaks() { return out = { a: 9, b: 10 }; } function wraps() { try { return { a: 11, b: 12 }; } finally { p("finally"); } }
function empty() { return {}; } function getter() { return { get a() { return "got"; }, b: 1 }; } function spread() { return { ...two(3), b: 0 }; } function nested() { return { a: two(1), b: two(2) }; }
function Con(x) { this.q = x; return { a: x, b: "con" }; } function tail(x) { return two(x); } function args(...r) { return { a: r.length, b: r[1] }; }
function* gen() { yield 1; return { a: 13, b: 14 }; }
for (let i = 0; i < 3; i++) for (const f of [two, arrow, either, cond, lacks, more, object, kept, leaks, wraps, empty, getter, spread, tail, args]) { const { a, b } = f(i); p(f.name, i, a, b); }
{ const { a, b } = nested(); const { b: d } = a, { a: c } = b; p(c, d); } { const { a, b } = new Con(4); p(a, b); } { const { value: { a, b } } = (() => { const g = gen(); g.next(); return g.next(); })(); p(a, b); }
{ const { a, toString } = two(1); p(a, typeof toString); } { const { a, b = 5 } = lacks(); p(a, b); } { const { a, ...r } = more(); p(a, Object.keys(r)); } { const { ["a"]: k } = two(6); p(k); }
{ const { a, b } = two(1); const f = () => a + b; p(f()); } { let a = 1, b = 2; ({ a, b } = two(20)); p(a, b); } { var { a: v, b: w } = two(30); p(v, w); } { let { a, b } = two(1); [a, b] = [b, a]; p(a, b); }
{ const { a: x, a: y } = two(40); p(x, y); } { const { a } = [1].map(two)[0]; p(a); } { const reduce = (l, f, s) => { for (const x of l) s = f(s, x); return s; }; const { a, b } = reduce([5, 6], (s, x) => ({ a: s.a + x, b: x }), { a: 1, b: 0 }); p(a, b); }
{ const h = { get v() { return { a: "in getter", b: 1 }; }, m() { return { a: this.k, b: 2 }; }, k: "method" }; const { a, b } = h.v; const { a: c } = h.m(); p(a, b, c); }
{ const { a, b } = true ? two(50) : arrow(1); p(a, b); } { const { a, b } = false ? two(50) : arrow(60); p(a, b); } { const { a, b } = null ?? two(70); p(a, b); } { const { a } = (0, two)(80), { b } = two(90); p(a, b); }
Object.prototype.b = "from the prototype"; { const { a, b } = lacks(); p(a, b); } delete Object.prototype.b; { const { a, b } = lacks(); p(a, b); }
function rec(n) { if (n === 0) return { a: 0, b: 1 }; const { a, b } = rec(n - 1); return { a: b, b: a + b }; } { const { a, b } = rec(40); p(a, b); }
function thrower() { throw new TypeError("no"); } try { const { a } = thrower(); p(a); } catch (e) { p(e.message); } p(out.a, out.b);
for (let i = 0; i < 2; i++) { for (const { a, b } of [two(i), arrow(i)]) p(a, b); }
return o.join("\n");
})()
