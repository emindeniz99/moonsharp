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
function pair(x) { return [x, x + 1]; } const duo = (a, b) => [b, a]; function one() { return [1]; } function holes() { return [, 2, , 4]; } function long() { return [1, 2, 3, 4, 5]; } function same() { const l = [7, 8]; return l; } function text() { return "xyz"; } function apart() { return [...pair(1), 3]; }
for (let i = 0; i < 2; i++) for (const f of [pair, duo, one, holes, long, same, text, apart]) { const [a, b, c] = f(i, 2); const [, d] = f(i, 3); const [e, ...r] = f(i); const [g = "none"] = f(); p(f.name, a, b, c, d, e, r, g); }
{ const [a, b] = pair(1), [c] = duo(a, b), { length } = pair(1), { 0: z, 1: y } = pair(5); p(a, b, c, length, z, y); } { let [a, b] = pair(1); const f = () => a + b; p(f()); a = 10; p(f()); } { var [v2, w2] = pair(8); p(v2, w2); } { let a, b; [a, b] = pair(3); p(a, b); [a, b] = [b, a]; p(a, b); }
{ const [[a, b], c] = [pair(1), 5]; p(a, b, c); } { const [a, b] = new Con(1).a ? pair(1) : one(); p(a, b); } try { const [a] = two(1); p(a); } catch (e) { p(e instanceof TypeError); } function fibs(n) { if (n < 1) return [0, 1]; const [a, b] = fibs(n - 1); return [b, a + b]; } { const [a, b] = fibs(50); p(a, b); }
{ const plain = Array.prototype[Symbol.iterator]; Array.prototype[Symbol.iterator] = function* () { yield "changed"; }; const [a, b] = pair(1); const got = a + "," + b; Array.prototype[Symbol.iterator] = plain; const [c, d] = pair(1); p(got, c, d); }
function six(k) { if (k === 0) return { a: 1, b: 2 }; if (k === 1) return { b: 3, a: 4 }; if (k === 2) return { z: 0, a: 5, b: 6 }; if (k === 3) return { a: 7 }; if (k === 4) return { b: 8, y: 0, a: 9 }; return { b: 10 }; } for (let i = 0; i < 20; i++) { const { a, b } = six(i * 5 % 6); p(a, b); }
const watched = () => { let k = 0; return { [Symbol.iterator]() { return this; }, next() { return { value: k++, done: false }; }, return() { p("closed"); return {}; } }; };
function inLoop() { for (const x of watched()) if (x === 2) return [x, "loop"]; } function inLoop2() { for (const x of watched()) if (x === 2) return { a: x, b: "loop" }; } function inTry() { try { return [1, "try"]; } finally { p("finally"); } } function inCatch() { try { throw 5; } catch (e) { return [e, "catch"]; } }
{ const [a, b] = inLoop(); p(a, b); const { a: c, b: d } = inLoop2(); p(c, d); const [e, f] = inTry(); p(e, f); const [g, h] = inCatch(); p(g, h); }
return o.join("\n");
})()
