// What a function takes from the ones around it: by value where nobody can tell, else shared.
(function () {
const o = []; const p = (...a) => o.push(a.map(String).join(" "));
{ const fs = []; for (let i = 0; i < 3; i++) { const k = i * 2; let m = i; const { d } = { d: i + 5 }; fs.push(() => k + ":" + i + ":" + d, () => ++m); } p(fs.map(f => f())); p(fs.map(f => f())); }
{ const fs = []; for (const x of ["a", "b"]) fs.push(() => x); for (const k in { u: 1, v: 2 }) fs.push(() => k); p(fs.map(f => f())); }
{ let late; const get = () => late; p(get()); late = 1; p(get()); } { const early = () => { try { return after; } catch (e) { return e.message; } }; p(early()); const after = 2; p(early()); }
{ p(hoisted()); function hoisted() { try { return c; } catch (e) { return "not yet"; } } const c = 3; p(hoisted()); const again = () => c; p(again()); }
function par(a, b) { const f = () => a + b; b = 10; return f() + "," + (() => a)(); } p(par(1, 2)); function dup(a) { var a = a + 1; return () => a; } p(dup(1)()); function dup2(a) { var a; return () => a; } p(dup2(1)());
function fn(a) { function a() { return 1; } return () => typeof a; } p(fn(1)()); function args(a) { const f = () => a; return f() + arguments[0]; } p(args(1)); function rest(...r) { const f = () => r; return f().length + r[r.length - 1] + f()[0]; } p(rest(4, 5));
function def(a, b = () => a, c = a + 1, d = () => c) { return b() + "," + d(); } p(def(1), def(1, () => 7)); function pat({ x, y = 2 }, [z]) { return () => x + y + z; } p(pat({ x: 1 }, [3])());
function deep(a) { const b = a + 1; return () => { const c = b + 1; return () => { const d = c + 1; return () => [a, b, c, d].join("/"); }; }; } p(deep(1)()()()); function deepLet(a) { let n = a; return () => () => () => n++; } const dl = deepLet(1)()(); p(dl(), dl());
class A { constructor() { this.v = 1; this.f = () => this.v; this.g = () => () => this; } m() { return [1, 2].map(x => x + this.v); } static s() { return () => this === A; } } { const a = new A(); a.v = 5; p(a.f(), a.g()() === a, a.m(), A.s()()); }
class B extends A { constructor() { const f = () => this; let e = "none"; try { f(); } catch (x) { e = "early"; } super(); this.w = f() === this; this.e = e; this.h = () => this.w; } n() { return (() => super.m())(); } } { const b = new B(); p(b.w, b.e, b.h(), b.n()); }
const obj = { v: 3, m() { const f = () => { const g = () => this.v; return g(); }; return f(); }, k: 2 }; p(obj.m()); (function () { "use strict"; p((() => this)()); })(); p((function () { return (() => typeof this)(); }).call({}));
{ const make = n => ({ get: () => n, twice: () => make(n * 2) }); p(make(3).twice().twice().get()); } { const rec = n => n < 2 ? n : rec(n - 1) + rec(n - 2); p(rec(15)); } { const even = n => n === 0 ? true : odd(n - 1), odd = n => n === 0 ? false : even(n - 1); p(even(9)); }
{ const l = []; for (let i = 0, step = 2; i < 6; i += step) l.push(() => i + step); p(l.map(f => f())); } { let i = 0; const l = []; while (i < 3) { const j = i++; l.push(() => j * 10); } p(l.map(f => f())); }
{ const l = []; for (let i = 0; i < 3; i++) { let v; if (i === 1) v = "set"; l.push(() => v); } p(l.map(f => f())); } { const l = []; for (let i = 0; i < 3; i++) { let v; l.push(() => v); } p(l.map(f => f())); }
switch (2) { case 1: const sw = 1; case 2: try { (() => sw)(); } catch (e) { p("in switch"); } } try { throw 7; } catch (e) { const f = () => e; p(f()); } { const f = function self(n) { return n ? self(n - 1) : typeof self; }; p(f(3)); }
function* gen(a) { const b = yield () => a; const f = () => a + b; yield f; yield () => f() * 2; } { const g = gen(1); const f0 = g.next().value, f1 = g.next(10).value, f2 = g.next().value; p(f0(), f1(), f2()); }
{ const n = "v"; class C { [n] = n + "1"; static s = () => n; get q() { return n; } } p(new C().v, C.s(), new C().q); } { const x = 1; { const x = 2; p((() => x)()); } p((() => x)()); } { const f = () => { const y = z => y2 + z; const y2 = 5; return y(1); }; p(f()); }
{ const l = []; for (let i = 0, f = () => i; i < 3; i++) { l.push(f, () => i, () => () => i); } p(l.map(f => typeof f() === "function" ? f()() : f())); } { const l = []; for (let i = 0; i < 3; l.push(() => i), i++) ; p(l.map(f => f())); } { const l = []; for (let i = 0; i < 6; i++) { l.push(() => i); i++; } p(l.map(f => f())); }
{ const l = []; for (let i = 0; i < 3; i++) l.push(() => i++); p(l.map(f => f()), l.map(f => f())); } { const l = []; for (let i = 5; l.push(() => i) && i > 2; i--) ; p(l.map(f => f())); } { let i = 9; const f = () => i; for (i = 0; i < 3; i++) ; p(f()); } { const l = []; for (let i = 0, n = 2; i < n; i++) for (let k = 0; k < n; k++) { if (k === i) continue; l.push(() => i + "-" + k); } p(l.map(f => f())); }
return o.join("\n");
})()
