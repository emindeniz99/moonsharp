const out = [], log = (name, f) => { let v; try { v = f(); } catch (e) { v = e.name; } out.push(name + ": " + (typeof v === "string" ? v : JSON.stringify(v))); };
class A { #f = 1; #m() { return "m" + this.#f; } get #g() { return this.#f; } set #g(v) { this.#f = v; } get #r() { return 1; } set #w(v) { } static #s() { return "s"; }
  static m(o) { return o.#m(); } static g(o) { return o.#g; } static set(o, v) { o.#g = v; return o.#f; } static s(o) { return o.#s(); } static isM(o) { return #m in o; } static isF(o) { return #f in o; }
  static setM(o) { o.#m = 1; } static setR(o) { o.#r = 1; } static getW(o) { return o.#w; } static add(o) { return [o.#g++, ++o.#g, o.#g += 5]; } static opt(o) { return o?.#m(); } }
class B extends A { }
log("own", () => [A.m(new A), A.g(new A), A.set(new A, 5), A.s(A), A.add(new A), A.opt(null), A.opt(new A)]);
log("of a subclass", () => [A.m(new B), A.set(new B, 3), A.isM(new B)]);
log("a static one of a subclass", () => B.s(B)); log("a static one of a subclass, by the class", () => { class C { static #x() { return 1; } static f() { return this.#x(); } } class D extends C { } return [C.f(), D.f()]; });
log("made by hand", () => A.m(Object.create(A.prototype))); log("in", () => [A.isM(Object.create(A.prototype)), A.isM(new A), A.isF({}), A.isF(new A)]);
log("another prototype", () => { const a = new A; Object.setPrototypeOf(a, null); return [A.m(a), A.g(a), A.isM(a)]; });
log("not writable", () => A.setM(new A)); log("no setter", () => A.setR(new A)); log("no getter", () => A.getW(new A)); log("a number", () => A.m(5));
log("before super()", () => { class C { constructor() { this.f(); } f() { } } class D extends C { #m() { return 1; } f() { return this.#m(); } } return new D; });
log("another object", () => { class Give { constructor(o) { return o; } } class S extends Give { #x = 1; #m() { return this.#x; } static m(o) { return o.#m(); } } const o = {}; new S(o); return [S.m(o), Object.getOwnPropertyNames(o), JSON.stringify(o)]; });
log("twice", () => { class Give { constructor(o) { return o; } } class S extends Give { #m() { } } const o = {}; new S(o); new S(o); });
const make = () => class { #f = 1; #m() { return this.#f; } static #s = 2; static f(o) { return o.#f; } static m(o) { return o.#m(); } static s(o) { return o.#s; } static is(o) { return #f in o; } ["later"]() { return this.#m(); } static { this.block = this.#s; }
  inner() { const outer = this; return new class { #f = 2; sum() { return this.#f + outer.#m(); } }; } };
const X = make(), Y = make(), Z = make();
log("made again", () => [X, Y, Z].map(C => [C.f(new C), C.m(new C), C.s(C), C.is(new C), new C().later(), C.block, new C().inner().sum()]));
log("made again, a field of the other", () => X.f(new Y)); log("made again, a method of the other", () => Y.m(new X)); log("made again, a static one of the other", () => Z.s(Y)); log("made again, in", () => [X.is(new Y), Y.is(new Z)]);
log("a mixin", () => { const Counted = (Base) => class extends Base { #n = 0; count() { return ++this.#n; } }; class C extends Counted(Counted(Object)) { both() { return [this.count(), super.count(), this.count()]; } } return new C().both(); });
log("in a loop", () => { let s = 0; for (let i = 0; i < 100; i++) { const C = class { #v = i; #get() { return this.#v; } static of(o) { return o.#get(); } }; s += C.of(new C) + C.of(new C); } return s; });
log("a proxy", () => A.m(new Proxy(new A, {})));
log("a function as the object", () => { class Give { constructor(o) { return o; } } class S extends Give { #x = 1; #m() { return this.#x; } static m(o) { return o.#m(); } } const f = () => 1; new S(f); return S.m(f); });
out.join("\n");
