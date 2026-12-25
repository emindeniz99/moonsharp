// Elements with flags, and arrow functions that take super() and new.target with them.
let out = [];
function log(name, f) { let r; try { r = f(); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : e); } out.push(name + ": " + (Array.isArray(r) ? r.map(String).join(" ") : r)); }
log("super in arrows", () => { class A { constructor(x) { this.x = x; } } class B extends A { y = this.x + 1; constructor() { const f = () => super(5); f(); const g = () => this.y; this.z = g(); } } const b = new B(); return [b.x, b.y, b.z]; });
log("super twice in arrows", () => { class A { } class B extends A { constructor() { const f = () => super(); f(); f(); } } new B(); });
log("this in an arrow before super", () => { class A { } class B extends A { constructor() { const f = () => this; f(); super(); } } new B(); });
log("this in an arrow after super", () => { class A { } class B extends A { constructor() { const f = () => this; super(); this.same = f() === this; } } return new B().same; });
log("arrow with super that is never called", () => { class A { } class B extends A { constructor() { const f = () => super(); } } new B(); });
log("new.target in arrows", () => { function F() { this.t = (() => (() => new.target)())() === F; } class A { constructor() { this.n = (() => new.target.name)(); } } class B extends A { } return [new F().t, new B().n, (function () { return (() => new.target)(); })()]; });
log("numeric accessors", () => { let s = 0; class A { get 1() { return "g" + s; } set 1(v) { s = v; } static get [2]() { return "two"; } } const o = { get 0() { return "zero"; }, 1: "one", get [2]() { return "two"; }, a: 1 }; const a = new A(); a[1] = 7; return [a[1], A[2], o[0], o["2"], Object.keys(o).join(), 0 in o, 5 in o, "1" in a, delete o[0], o[0]]; });
log("getter for an element in the prototype", () => { const p = { get 3() { return this.v; }, set 4(x) { this.w = x; } }, o = Object.create(p); o.v = 9; o[4] = 8; return [o[3], o.w, Object.keys(o).join()]; });
log("key is asked once", () => { let n = 0; const k = { toString() { n++; return "k"; } }, o = { k: 1 }; o[k] += 1; o[k]++; o[k] ||= 5; return [o.k]; }); // Node asks more than once for some of them, against the standard
log("indirect eval", () => { const e = eval; e("var fromEval = 1; let hidden = 2; function alsoFromEval() { return hidden; }"); const r = [fromEval, alsoFromEval(), typeof hidden, e("1 + 1"), e(5), delete globalThis.fromEval, typeof fromEval]; try { e("let let = 1"); } catch (x) { r.push(x.name); } return r; });
var asVar = 1; let asLet = 2; function asFunction() { return asLet++ + asVar; } class AsClass { }
log("the top of a script", () => [globalThis.asVar, globalThis.asLet, typeof globalThis.asFunction, globalThis.AsClass, delete globalThis.asVar, asFunction(), asLet, "asVar" in globalThis]);
log("globals through their object", () => { globalThis.asVar = 5; globalThis.neu = 6; const r = [asVar, neu]; neu = 7; r.push(globalThis.neu, delete globalThis.neu, typeof neu); return r; });
(async () => { })();
async function* inner() { try { const x = yield 1; yield "got " + x; } catch (e) { yield "caught " + e; } finally { out.push("inner finally"); } return "inner end"; }
async function* outer() { out.push("result " + (yield* inner())); yield* [Promise.resolve(7), 8]; yield "last"; }
(async () => { const i = outer(), r = []; r.push((await i.next()).value, (await i.next("in")).value); for await (const x of i) r.push(x); out.push(r.join()); const k = outer(); await k.next(); const t = await k.throw("t"); out.push(t.value); const q = await k.return("q"); out.push(q.value + q.done); })().catch(e => out.push("async " + e));
() => out.join("\n");
