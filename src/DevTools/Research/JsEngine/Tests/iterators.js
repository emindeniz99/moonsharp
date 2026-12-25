// Iterators, generators, promises and async functions against Node. The value is a function that both ask for the text when all jobs are done.
let out = [];
function show(v) { return v === null ? "null" : Array.isArray(v) ? "[" + v.map(show).join(",") + "]" : v instanceof Error ? v.name + "(" + v.message + ")" : typeof v === "object" ? "{" + Object.keys(v).map(k => k + ":" + show(v[k])).join(",") + "}" : typeof v === "string" ? "'" + v + "'" : String(v); }
function log(name, f) { let r; try { r = show(f()); } catch (e) { r = "threw " + show(e); } out.push(name + ": " + r); }
function count(n, s, result) { let i = 0; return { [Symbol.iterator]() { return this; }, next(v) { s.push("n"); return i < n ? { value: i++, done: false } : { done: true, value: result }; }, return(v) { s.push("r"); return {}; } }; }
// ---- the protocol ----
log("for-of", () => { const s = []; let t = 0; for (const x of count(3, s)) t += x; return [t, s]; });
log("for-of, break", () => { const s = []; for (const x of count(3, s)) { if (x === 1) break; } return s; });
log("for-of, return", () => { const s = []; const f = () => { for (const x of count(3, s)) return x; }; return [f(), s]; });
log("for-of, throw", () => { const s = []; try { for (const x of count(3, s)) throw "t"; } catch (e) { s.push(e); } return s; });
log("for-of, continue outer", () => { const s = []; o: for (let i = 0; i < 2; i++) for (const x of count(3, s)) continue o; return s; });
log("for-of, finally and break", () => { const s = []; for (const x of count(3, s)) { try { break; } finally { s.push("f"); } } return s; });
log("for-of, error in return()", () => { const it = { [Symbol.iterator]() { return { next() { return { value: 1, done: false }; }, return() { throw "in return"; } }; } }; const r = []; try { for (const x of it) break; } catch (e) { r.push(e); } try { for (const x of it) throw "body"; } catch (e) { r.push(e); } return r; });
log("for-of, error in next()", () => { const s = []; const it = { [Symbol.iterator]() { return { next() { throw "next"; }, return() { s.push("never"); } }; } }; try { for (const x of it); } catch (e) { s.push(e); } return s; });
log("for-of over nothing iterable", () => { const r = []; for (const x of [5, {}, null, undefined]) try { for (const y of x); } catch (e) { r.push(e.name); } return r; });
log("not an object", () => { for (const x of { [Symbol.iterator]() { return { next() { return 1; } }; } }); });
log("patterns take what they need", () => { const s = []; const [a, , b = 9] = count(9, s); const t = []; const [...c] = count(3, t); const u = []; const [d, e, f] = count(1, u); return [a, b, s, c, t, d, e, f, u]; });
log("error in a pattern", () => { const s = []; try { const [a = (() => { throw "d"; })()] = { [Symbol.iterator]() { return { next() { return { value: undefined }; }, return() { s.push("r"); } }; } }; } catch (e) { s.push(e); } return s; });
log("spread", () => { const s = []; return [[...count(3, s), ..."ab"], Math.floor(...count(1, s)), ((...a) => a.length)(...count(4, s), 1), s.length]; });
log("array iterators", () => [[...[5, 6].keys()], [...[5, 6].entries()], [...[5, 6].values()], [][Symbol.iterator] === [].values, String([].keys()) === "x", [1].values()[Symbol.iterator]().next(), [].values().next()]);
log("an array that changes", () => { const a = [1, 2, 3], r = []; for (const x of a) { r.push(x); if (x < 3) a.push(x * 10); if (r.length > 8) break; } return r; });
log("another iteration of arrays", () => { const a = [1, 2, 3]; a[Symbol.iterator] = function* () { yield "own"; }; const [x] = a; return [x, [...a], ((...r) => r)(...a)]; });
log("a class that iterates", () => { class L { constructor(...a) { this.a = a; } *[Symbol.iterator]() { for (const x of this.a) yield x * 2; } } return [...new L(1, 2, 3)]; });
// ---- generators ----
log("a generator", () => { function* g(a) { const b = yield a; const c = yield b + 1; return c; } const i = g(1); return [i.next("lost"), i.next(5), i.next(7), i.next()]; });
log("fibonacci", () => { function* f() { let [a, b] = [0, 1]; while (true) { yield a; [a, b] = [b, a + b]; } } const r = []; for (const x of f()) { if (x > 50) break; r.push(x); } return r; });
log("return() runs finally", () => { const s = []; function* g() { try { yield 1; yield 2; } finally { s.push("f"); } } const i = g(); i.next(); return [i.return(9), s, i.next()]; });
log("yield in finally", () => { function* g() { try { yield 1; } finally { yield "f"; } } const i = g(); i.next(); return [i.return(9), i.next(), i.next()]; });
log("return() before the start", () => { let s = 0; function* g() { s = 1; yield 1; } const i = g(); return [i.return(3), i.next(), s]; });
log("throw() into it", () => { function* g() { while (true) try { yield 1; } catch (e) { yield "c" + e; } } const i = g(); i.next(); return [i.throw("x"), i.next(), i.throw("y")]; });
log("throw() that it does not catch", () => { function* g() { yield 1; } const i = g(); i.next(); const r = []; try { i.throw("x"); } catch (e) { r.push(e); } r.push(i.next()); return r; });
log("an error ends it", () => { function* g() { yield 1; throw "e"; } const i = g(); const r = [i.next()]; try { i.next(); } catch (e) { r.push(e); } r.push(i.next()); return r; });
log("running already", () => { let i; function* g() { i.next(); yield 1; } i = g(); i.next(); });
log("yield*", () => { function* a() { const x = yield 1; return "r" + x; } function* b() { const r = yield* a(); yield r; yield* [7, 8]; yield* "hi"; } const i = b(); return [i.next(), i.next("in"), [...i]]; });
log("yield* passes throw and return", () => { const s = []; function* a() { try { yield 1; yield 2; } catch (e) { s.push("c" + e); yield 3; } finally { s.push("f"); } } function* b() { yield* a(); yield "after"; } let i = b(); i.next(); const r = [i.throw("t"), i.next(), i.next()]; i = b(); i.next(); r.push(i.return("q"), i.next(), s); return r; });
log("yield* over one without throw", () => { const s = []; function* b() { yield* count(3, s); } const i = b(); i.next(); try { i.throw("x"); } catch (e) { s.push(e.name); } return s; });
log("arguments, this, defaults", () => { const o = { x: 5, *g(a, b = a) { yield [this.x, a, b, arguments.length]; } }; return [...o.g(1)]; });
log("a default that throws", () => { function* g(a = (() => { throw "d"; })()) { yield 1; } g(); });
log("generators of a class", () => { class A { static *s() { yield 1; } *m() { yield this.v; } constructor() { this.v = 3; } } return [...A.s(), ...new A().m()]; });
log("prototype of a generator", () => { function* g() { } g.prototype.hi = function () { return "hi"; }; const i = g(); return [i.hi(), i instanceof g, Object.keys(g.prototype)]; });
log("new of a generator", () => { function* g() { } try { new g(); } catch (e) { return e.name; } });
log("rest in generators", () => { function* g(...r) { yield 1; yield Math.floor(...r); yield (function (...a) { return a.length; })(...r); } return [...g(4.5, 2, 3)]; });
log("a tree", () => { function* walk(n) { if (n) { yield* walk(n.l); yield n.v; yield* walk(n.r); } } return [...walk({ v: 2, l: { v: 1 }, r: { v: 4, l: { v: 3 } } })]; });
log("yield everywhere", () => { function* g() { const o = { a: yield 1, [yield 2]: [yield 3, ...(yield 4)] }; return `${yield 5}${o.a}` + (yield 6); } const i = g(), r = []; let v; for (const x of [0, "a", "k", 3, [4], 5, 6]) { v = i.next(x); r.push(v.value); } return r; });
log("closures in a generator", () => { function* g() { for (let i = 0; i < 3; i++) yield () => i; } return [...g()].map(f => f()); });
log("tagged templates", () => { const t = (s, ...v) => [s, s.raw, v]; const o = { k: 2, t(s, v) { return this.k + s.length + v; } }; const f = () => (s => s)`a`; return [t`a${1}\n${2}`, o.t`x${5}`, f() === f(), t`\unicode`[0][0]]; });
// ---- promises: the order of everything ----
const order = [];
const say = x => { order.push(x); };
const later = (v, n) => n ? Promise.resolve().then(() => later(v, n - 1)) : v;
Promise.resolve(1).then(v => { say("a" + v); return 2; }).then(v => say("b" + v)).finally(() => say("fin")).then(v => say("c" + v));
Promise.reject("no").then(() => say("never")).catch(e => { say("d" + e); throw "again"; }).then(null, e => say("e" + e));
new Promise((ok, no) => { ok("first"); no("second"); throw "third"; }).then(v => say("f" + v));
new Promise(() => { throw "thrown"; }).catch(e => say("g" + e));
new Promise(ok => ok(Promise.resolve("inner"))).then(v => say("h" + v));
new Promise(ok => ok({ then(f) { say("then called"); f("thenable"); } })).then(v => say("i" + v));
queueMicrotask(() => say("micro"));
(async () => { say("start"); say(await 1); say(await later("late", 3)); try { await Promise.reject("r"); } catch (e) { say("caught " + e); } finally { say("finally"); } return "end"; })().then(say);
(async () => { throw "async throw"; })().catch(say);
(async (a = nothing) => { })().catch(e => say(e.name));
(async () => { for (const x of [1, 2]) say("l" + await later(x, x)); for (const f of [async () => "x", async () => { throw "y"; }]) try { say(await f()); } catch (e) { say("c" + e); } })();
(async function f(n) { return n ? n + await f(n - 1) : 0; })(10).then(v => say("sum " + v));
const self = Promise.resolve().then(() => self); self.catch(e => say(e.name));
Promise.all([1, later(2, 2), Promise.resolve(3)]).then(v => say(show(v)));
Promise.all([]).then(v => say("empty" + show(v)));
Promise.all([1, Promise.reject("one")]).catch(e => say("all " + e));
Promise.all(5).catch(e => say("all " + e.name));
Promise.allSettled([1, Promise.reject(2)]).then(v => say(show(v)));
Promise.any([Promise.reject(1), later(2, 1)]).then(v => say("any " + v));
Promise.any([Promise.reject(1), Promise.reject(2)]).catch(e => say("any " + e.name + show(e.errors)));
Promise.race([later(1, 5), later(2, 2)]).then(v => say("race " + v));
{ const { promise, resolve } = Promise.withResolvers(); promise.then(v => say("with " + v)); resolve(1); }
class P extends Promise { static n = 0; constructor(f) { super(f); P.n++; } }
P.resolve(1).then(v => v + 1).then(v => say("sub " + v + (P.resolve(1) instanceof P) + (P.resolve(1).then(() => 1) instanceof P)));
// ---- async generators ----
async function* ag(n) { try { for (let i = 0; i < n; i++) yield later(i, 1); return "done"; } finally { say("ag finally"); } }
(async () => { const r = []; for await (const x of ag(3)) r.push(x); for await (const x of [later("p", 2), "q"]) r.push(x); for await (const x of ag(5)) if (x === 1) break; say("for await " + show(r)); })();
(async () => { const i = ag(1); const all = await Promise.all([i.next(), i.next(), i.next()]); say(show(all)); const k = ag(1); say(show(await k.return(later("ret", 1)))); try { const m = ag(2); await m.next(); await m.throw("into"); } catch (e) { say(e); } })();
(async () => { try { for await (const x of { [Symbol.asyncIterator]() { return { next() { return Promise.resolve({ value: 1, done: false }); }, return() { say("async return"); return Promise.resolve({}); } }; } }) throw "body"; } catch (e) { say("for await " + e); } })();
Promise.reject(new Error("nobody"));
() => [...out, ...order].join("\n");
