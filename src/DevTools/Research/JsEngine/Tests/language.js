// The language beyond what the games use: what check.sh compares with Node, line by line.
let out = [];
function show(v) { return v === null ? "null" : Array.isArray(v) ? "[" + v.map(show).join(",") + "]" : typeof v === "object" ? "{" + Object.keys(v).map(k => k + ":" + show(v[k])).join(",") + "}" : typeof v === "string" ? "'" + v + "'" : String(v); }
function log(name, f) { let r; try { r = show(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : show(e)); } out.push(name + ": " + r); }
// ---- functions ----
log("arrows", () => [(x => x + 1)(1), ((a, b) => { return a * b; })(2, 3), (() => ({ a: 1 }))()]);
log("this in arrows", function () { const o = { x: 1, f() { return [1, 2].map(v => v + this.x); }, g() { return () => () => this.x; } }; return [o.f(), o.g()()()]; });
log("arguments", function () { function f(a) { return [arguments.length, arguments[1], (() => arguments[0])()]; } return [f(1, 2, 3), f().length]; });
log("arguments and rest", function () { function f(a, ...r) { return [arguments.length, a, r]; } return f(1, 2, 3); });
log("defaults", () => { function f(a, b = a + 1, c = () => a + b) { a = 10; return [a, b, c()]; } return [f(1), f(1, 5), f(1, undefined, () => 7), f.length]; });
log("default that is too early", () => { function f(a = b, b) { return a; } return f(undefined, 1); });
log("default closure over a later one", () => { function f(a = () => b, b = 2) { return a(); } return f(); });
log("patterns as parameters", () => { function f({ a, b: [c, d = 4] = [3] } = {}, [e, ...g] = "xyz") { return [a, c, d, e, g]; } return [f({ a: 1, b: [2] }), f({}, [1]), f()]; });
log("name of a function expression", () => { const f = function fact(n) { return n < 2 ? 1 : n * fact(n - 1); }; return [f(5), f.name]; });
log("own name is read only", () => { const f = function g() { g = 1; return typeof g; }; return f(); });
log("own name is read only, strict", () => { const f = function g() { "use strict"; g = 1; }; return f(); });
log("names", () => { const a = () => 1, o = { b() { }, c: function () { }, ["d" + 1]: 5 }; let e = class { }; return [a.name, o.b.name, o.c.name, e.name, (() => { }).name]; });
log("hoisting", () => { return [f(), typeof g]; function f() { return h(); } function h() { return 1; } var g = 1; });
log("function in a block", () => { "use strict"; let r = []; { r.push(f()); function f() { return "in"; } } r.push(typeof f); return r; });
log("undeclared", () => { try { zzz = 1; return zzz; } finally { } });
log("undeclared, strict", () => { "use strict"; yyy = 1; });
log("typeof of nothing", () => typeof nothing);
log("this in sloppy and strict", function () { function f() { return typeof this; } function g() { "use strict"; return typeof this; } return [f(), g()]; });
log("closures in loops", () => { const f = []; for (let i = 0; i < 3; i++) f.push(() => i++); f[0](); return f.map(g => g()); });
log("closures in for-of", () => { const f = []; for (const x of [1, 2, 3]) f.push(() => x); return f.map(g => g()); });
log("early read of let", () => { const f = () => x; let r = []; try { f(); } catch (e) { r.push(e.name); } let x = 5; r.push(f()); return r; });
log("early assignment of let", () => { x = 1; let x; });
log("new.target", () => { function F() { this.t = new.target === F; } return [new F().t, (function () { return new.target; })()]; });
log("new of an arrow", () => { const a = () => 1; try { new a(); } catch (e) { return e.name; } });
log("returning an object from a constructor", () => { function F() { return { a: 1 }; } function G() { this.b = 2; return 5; } return [new F(), new G()]; });
// ---- statements ----
log("switch", () => { function f(x) { let s = ""; switch (x) { case 1: s += "1"; case 2: s += "2"; break; default: s += "d"; case 3: s += "3"; } return s; } return [f(1), f(2), f(3), f(4)]; });
log("switch with let", () => { switch (1) { case 0: let a = 1; break; case 1: a = 2; } });
log("switch in a loop", () => { let s = 0; for (let i = 0; i < 5; i++) { switch (i) { case 1: continue; case 3: break; default: s += i; } s += 10; } return s; });
log("do", () => { let i = 0; do { i++; if (i === 2) continue; } while (i < 5); return i; });
log("labels", () => { let s = ""; outer: for (let i = 0; i < 4; i++) { for (let k = 0; k < 4; k++) { if (k === 2) continue outer; if (i === 2) break outer; s += i + "" + k + " "; } } block: { s += "b"; if (s) break block; s += "no"; } return s; });
log("label through finally", () => { let s = ""; a: while (true) { try { while (true) { try { break a; } finally { s += "1"; } } } finally { s += "2"; } } return s; });
log("for-in", () => { const p = { z: 1, y: 2 }, o = Object.create(p); o.a = 1; o[2] = 1; o[1] = 1; o.y = 5; let s = ""; for (const k in o) s += k + " "; for (const k in "ab") s += k; for (const k in null) s += "no"; for (var q in [5, 6]); return s + q; });
log("for-of over a text", () => { let r = []; for (const c of "a\u{1F600}b") r.push(c.length); return r; });
log("for-of with patterns", () => { let s = 0; for (const [a, { b }] of [[1, { b: 2 }], [3, { b: 4 }]]) s += a * b; let o = {}; for (o.x of [1, 2]) s += o.x; return s; });
log("for with two variables", () => { let s = ""; for (let i = 0, j = 5; i < j; i++, j--) s += i + "" + j + " "; return s; });
log("var in loops", () => { for (var i = 0; i < 3; i++) { var k = i; } return [i, k]; });
log("comma", () => { let a, b; a = (b = 2, b + 1); return [a, b]; });
// ---- operators ----
log("logical assignment", () => { let a = null, b = 0, c = 1; const o = { x: 0, y: null }; a ??= 5; b ||= 6; c &&= 7; o.x ||= 8; o.y ??= 9; o.z ??= 10; b ??= 100; return [a, b, c, o]; });
log("??", () => [null ?? 1, undefined ?? 2, 0 ?? 3, "" ?? 4]);
log("?.", () => { const o = { a: { b() { return this.c; }, c: 5 }, n: null }; return [o?.a?.c, o.n?.x.y.z, o.zz?.(), o.a.b?.(), o.a?.b(), o?.["a"].c, (o.n?.x), (o?.a.b)(), delete o.a.c]; });
log("?. ends at a parenthesis", () => { const o = { n: null }; return (o.n?.x).y; });
log("**", () => [2 ** 10, 2 ** 3 ** 2, (-2) ** 3, 1 ** Infinity, 2 ** -1, NaN ** 0]);
log("~", () => [~5, ~-1, ~~7.9, ~"3"]);
log("compound", () => { let a = 5; a -= 2; a *= 4; a /= 3; a %= 3; a **= 2; a <<= 3; a |= 1; a ^= 2; a &= 7; a >>= 1; a >>>= 0; return a; });
log("++ on members", () => { const o = { a: 1, b: [1, 2] }; let i = 0; const r = [o.a++, ++o.a, o.b[i++]--, --o.b[i], o.a]; return [r, o, i]; });
log("++ on texts", () => { let a = "5"; const b = a++; return [a, b, typeof b]; });
log("x = x++", () => { let x = 1; x = x++; let y = 1; y += y++ + ++y; return [x, y]; });
log("order", () => { let s = ""; const f = x => { s += x; return x; }; const o = {}; o[f("a")] = f("b"); f(1) + f(2) * f(3); f(1) < f(0); [f("x"), f("y")]; return s; });
log("old values", () => { let i = 1; const a = [10, 20, 30]; return [i + (i = 5), a[i = 1] + a[i = 2], i++ + i++, i]; });
log("assigning in a condition", () => { let m, n = 0; while ((m = n++) < 3); return [m, n]; });
log("typeof of a class and null", () => [typeof class { }, typeof null, typeof Object]);
log("void and in", () => [void 0, "a" in { a: 1 }, !("b" in {})]);
log("templates", () => { const a = 1, o = { toString() { return "T"; }, valueOf() { return "V"; } }; return [`${a}${2}`, `x${o}y`, "" + o, ``, `a${`b${a}`}`, `${null} ${undefined} ${[1, 2]}`]; });
log("a long template", () => { let s = ""; const a = 1; s = `${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}${a}`; return s.length; });
// ---- literals, patterns, spread ----
log("object literals", () => { const a = 1, k = "key"; return { a, [k + 1]: 2, "s t": 3, 5: 4, 1: 5, m() { }, ...{ b: 6, a: 7 }, ..."hi", ...null }; });
log("the same name twice", () => ({ a: 1, b: 2, a: 3 }));
log("getters among others", () => { const o = { a: 1, get b() { return this.a; }, c: 2, set b(v) { this.a = v; }, get [`d`]() { return 9; } }; o.b = 4; return [o.b, o]; });
log("__proto__", () => { const p = { x: 1 }, o = { __proto__: p, y: 2 }, q = { ["__proto__"]: 3 }; return [o.x, Object.keys(o), Object.keys(q)]; });
log("array holes", () => { const a = [1, , 3]; return [a.length, 1 in a, a]; });
log("spread", () => { const a = [1, 2]; function f(...r) { return r; } return [[0, ...a, 3, ...a], f(...a, 3, ..."xy"), f(0, ...a), [..."ab"], Math.floor(...[1.5])]; });
log("new with spread", () => { class A { constructor(...a) { this.a = a; } } return new A(1, ...[2, 3], 4); });
log("destructuring", () => { const { a, b: { c = 5, ...d }, ...e } = { a: 1, b: { x: 2, y: 3 }, f: 4, g: 5 }; const [h, , i = 7, ...j] = [1, 2, undefined, 4, 5]; return [a, c, d, e, h, i, j]; });
log("destructuring assignment", () => { let a = 1, b = 2; const o = {}; [a, b] = [b, a]; ({ x: o.p, y: o["q"] = 3 } = { x: 4 }); [o.r, ...o.s] = [5, 6, 7]; return [a, b, o]; });
log("destructuring nothing", () => { try { const { a } = null; } catch (e) { return e.name; } });
log("destructuring nothing 2", () => { const {} = undefined; });
log("destructuring keys", () => { let k = "a"; const { [k]: x, ["b"]: y = 2, 0: z } = { a: 1, 0: 9 }; return [x, y, z]; });
log("defaults run late", () => { let n = 0; const f = () => ++n; const { a = f(), b = f() } = { a: 1 }; return [a, b, n]; });
log("swap in a loop", () => { let a = 0, b = 1; for (let i = 0; i < 10; i++) [a, b] = [b, a + b]; return a; });
// ---- symbols ----
log("symbols as keys", () => { const s = Symbol("s"), t = Symbol("s"), o = { [s]: 1, a: 2 }; o[t] = 3; return [o[s], o[t], s === t, Object.keys(o), typeof s, String(s), s.toString(), s.description, Symbol().description, s in o, delete o[t], o[t]]; });
log("symbols are no texts", () => { const r = []; const s = Symbol("q"); for (const f of [() => s + "", () => `${s}`, () => +s, () => new Symbol()]) try { r.push(f()); } catch (e) { r.push(e.name); } return [r, !s, s == s, s == Object]; });
log("Symbol.for", () => [Symbol.for("a") === Symbol.for("a"), Symbol.keyFor(Symbol.for("a")), Symbol.keyFor(Symbol("a")), Symbol.iterator.description, Symbol.iterator === Symbol.iterator]);
log("symbols in classes and spread", () => { const s = Symbol("m"); class A { [s]() { return 1; } static [s] = 2; get [Symbol.toStringTag]() { return "A"; } } const o = { ...{ [s]: 3 } }; return [new A()[s](), o[s], A.prototype[s].name]; });
log("Symbol.toPrimitive", () => { const o = { [Symbol.toPrimitive](h) { return h; } }; return [o + "", `${o}`, o * 1, o == "default", [o] + ""]; });
log("Symbol.hasInstance", () => { class Even { static [Symbol.hasInstance](n) { return n % 2 === 0; } } return [2 instanceof Even, 3 instanceof Even]; });
log("length and name of library functions", () => [[].push.length, [].push.name, Object.keys.length, Symbol.length, Object.keys([].push)]);
log("computed fields", () => { let n = 0; const k = "k"; class A { [k + ++n] = n; static [k] = this.name; [Symbol.for("f")] = 5; } return [new A(), new A(), A.k, new A()[Symbol.for("f")], n]; });
// ---- classes ----
class Shape { constructor(n) { this.n = n; } area() { return 0; } describe() { return this.n + ":" + this.area(); } static make(...a) { return new this(...a); } get kind() { return "shape"; } }
class Square extends Shape { constructor(s) { super("sq"); this.s = s; } area() { return this.s ** 2; } describe() { return super.describe() + "!"; } get kind() { return "sq/" + super.kind; } static make(s) { return super.make(s + 1); } }
class Unit extends Square { }
log("inheritance", () => { const s = new Square(3), u = new Unit(2); return [s.describe(), u.describe(), s.kind, u instanceof Shape, Square.make(1).s, Unit.make(1) instanceof Unit, Object.keys(s), Unit.name, Square.length]; });
log("super in an arrow", () => { class A { f() { return 1; } } class B extends A { f() { return (() => super.f() + 1)(); } } return new B().f(); });
log("super in a literal", () => { const p = { f() { return "p" + this.x; } }, o = { __proto__: p, x: 1, f() { return super.f() + "o"; } }; return o.f(); });
log("this before super", () => { class A { } class B extends A { constructor() { this.x = 1; super(); } } new B(); });
log("no super", () => { class A { } class B extends A { constructor() { } } new B(); });
log("super twice", () => { class A { } class B extends A { constructor() { super(); super(); } } new B(); });
log("super in a condition", () => { class A { constructor(x) { this.x = x; } } class B extends A { constructor(y) { if (y) super(1); else super(2); this.y = y; } } return [new B(true), new B(false)]; });
log("derived that returns", () => { class A { } class B extends A { constructor() { return { q: 1 }; } } return new B(); });
log("extends something else", () => { class A extends 5 { } });
log("extends null", () => { class A extends null { static f() { return 1; } } return [A.f(), Object.getPrototypeOf(A.prototype)]; });
log("extends an old function", () => { function F(a) { this.a = a; } F.prototype.g = function () { return this.a; }; class B extends F { constructor() { super(4); } } return new B().g(); });
log("extends Error", () => { class E extends Error { constructor(m, c) { super(m); this.code = c; } get name() { return "E"; } } try { throw new E("bad", 3); } catch (e) { return [e instanceof E, e instanceof Error, e.message, e.code, String(e)]; } });
log("extends Array", () => { class L extends Array { last() { return this[this.length - 1]; } } const l = new L(); l.push(1, 2); return [l.last(), l.length, l instanceof L, Array.isArray(l)]; });
log("fields", () => { let n = 0; class A { a = ++n; b = this.a + 1; c; static s = 5; static t = this.s + 1; f = () => this.a; "x y" = 1; 5 = 2; } const o = new A(), p = new A(); return [o, p.a, p.f(), A.s, A.t]; });
log("fields with inheritance", () => { class A { x = 1; constructor() { this.seen = this.y; } } class B extends A { y = this.x + 1; } class C extends B { z = this.y + 1; constructor() { super(); this.w = this.z + 1; } } return [new B(), new C()]; });
log("a field and a setter", () => { let s = ""; class A { set v(x) { s += "set"; } } class B extends A { v = 1; } return [new B().v, s]; });
log("static block", () => { class A { static x = 1; static { this.y = this.x + 1; let q = 5; this.z = () => q; } } return [A.y, A.z()]; });
log("private", () => { class C { #n = 1; static #count = 0; get #twice() { return this.#n * 2; } #m(x) { return x + this.#n; } inc() { this.#n++; this.#n += 2; C.#count++; return this; } all() { return [this.#n, this.#twice, this.#m(10), C.#count]; } static has(o) { return #n in o; } } const c = new C().inc(); return [c.all(), C.has(c), C.has({}), Object.keys(c)]; });
log("private of another", () => { class C { #n = 1; read(o) { return o.#n; } write(o) { o.#n = 1; } } const c = new C(); const r = []; try { c.read({}); } catch (e) { r.push(e.name); } try { c.write({}); } catch (e) { r.push(e.name); } return r; });
log("two classes with the same private name", () => { class A { #x = 1; static get(o) { return o.#x; } } class B { #x = 2; } return A.get(new B()); });
log("computed methods", () => { const k = "go"; class A { [k + 1]() { return 1; } static [k]() { return 2; } get [k + 2]() { return 3; } 7() { return 4; } } const a = new A(); return [a.go1(), A.go(), a.go2, a[7](), Object.keys(a)]; });
log("class name inside", () => { let A = class B { f() { return B.name; } }; const a = new A(); A = null; return a.f(); });
log("a class before its declaration", () => { new K(); class K { } });
log("assignment to the class name inside", () => { class A { f() { A = 1; } } new A().f(); });
log("accessor pairs and inheritance", () => { class A { get v() { return this._v || 0; } set v(x) { this._v = x; } } class B extends A { get v() { return super.v + 1; } set v(x) { } } const b = new B(); b.v = 5; return b.v; });
log("sloppy writes that fail", () => { const o = Object.freeze({ a: 1 }); o.a = 2; o.b = 3; delete o.a; "abc".x = 1; const g = { get x() { return 1; } }; g.x = 5; return [o, g.x]; });
log("strict writes that fail", () => { "use strict"; const o = Object.freeze({ a: 1 }), r = []; for (const f of [() => { o.a = 2; }, () => { o.b = 3; }, () => { delete o.a; }, () => { "abc".x = 1; }]) try { f(); } catch (e) { r.push(e.name); } return r; });
log("many arguments", () => { const a = []; for (let i = 0; i < 3000; i++) a.push(i); function f() { return arguments.length + arguments[2999]; } return f(...a); });
log("old values of parameters", () => { function f(a, ...r) { return [(a = a + 1) !== (a = 1), a / (a += 1)]; } return f(5); });
log("in a try", () => { let x = 1; try { x = (() => { throw 2; })() ? 3 : 4; } catch (e) { x += e; } try { [x, x.y.z] = [9, 9]; } catch (e) { } return x; });
out.join("\n");
