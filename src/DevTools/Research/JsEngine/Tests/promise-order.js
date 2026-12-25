// The order of everything that waits, also with own thens, species, subclasses and thenables.
const out = [], say = x => out.push(x);
const tick = (n, name) => { let p = Promise.resolve(); for (let i = 0; i < n; i++) p = p.then(() => { say(name + i); }); };
tick(8, "t");
const inner = Promise.resolve(1), late = new Promise(r => { Promise.resolve().then(() => 0).then(() => r("late")); });
new Promise(r => r(inner)).then(v => say("a" + v)); new Promise(r => r(late)).then(v => say("b" + v));
(async () => inner)().then(v => say("c" + v)); (async () => { throw 1; })().catch(e => say("d" + e)); (async () => late)().then(v => say("e" + v));
Promise.resolve().then(() => Promise.reject(7)).catch(e => say("f" + e));
class P extends Promise { } new Promise(r => r(new P(q => q(2)))).then(v => say("g" + v)); P.resolve(3).then(v => say("h" + v + (P.resolve(3).then(() => 0) instanceof P)));
new Promise(r => r({ then(a, b) { say("then"); a(4); a(5); b(6); throw 7; } })).then(v => say("i" + v)); new Promise(r => r({ then(a, b) { say("then2"); throw 7; } })).catch(v => say("j" + v));
new Promise(r => { r(1); throw 2; }).then(v => say("k" + v), e => say("no")); new Promise(r => { throw 2; }).catch(e => say("l" + e));
new Promise((r, j) => { j(1); r(2); }).catch(e => say("m" + e)); new Promise(function (r) { say("n" + arguments.length); arguments[1](8); }).catch(e => say("o" + e)); new Promise((...x) => say("p" + x.length)); new Promise((r, x = 5) => say("q" + typeof x)); new Promise(r => say("r" + eval("typeof r")));
new Promise(function (r) { say("s" + eval("arguments.length")); });
const own = Promise.resolve(9); own.then = function (a, b) { say("own then"); return Promise.prototype.then.call(this, a, b); }; (async () => own)().then(v => say("u" + v)); (async () => { say("v" + await own); })();
const other = Promise.resolve(10); other.constructor = { [Symbol.species]: function (f) { say("species"); f(() => say("settled"), () => 0); } }; try { new Promise(r => r(other)).then(v => say("w" + v)); } catch (e) { say(e.message); }
Promise.all([1, inner, late, { then(f) { f(3); } }]).then(v => say("x" + v)); Promise.race([late, inner]).then(v => say("y" + v)); Promise.any([Promise.reject(1), inner]).then(v => say("z" + v)); Promise.allSettled([Promise.reject(1), inner]).then(v => say("A" + JSON.stringify(v)));
const p1 = Promise.resolve(1); for (let i = 0; i < 4; i++) p1.then(() => say("B" + i)); (async () => { for (let i = 0; i < 3; i++) { await p1; say("C" + i); } })();
let go; const gate = new Promise(r => go = r); for (let i = 0; i < 3; i++) { gate.then(v => say("D" + i + v)); (async () => { say("E" + i + await gate); say("F" + i + await gate); })(); } go("!");
(async function* () { yield late; yield* [inner]; })().next().then(v => say("G" + JSON.stringify(v)));
const { promise, resolve, reject } = Promise.withResolvers ? Promise.withResolvers() : {}; if (promise) { promise.then(v => say("H" + v)); resolve(inner); reject(1); }
const seen = new Set(); class Q extends Promise { then(a, b) { seen.add(b); return super.then(a, b); } } Promise.all.call(Promise, [new Q(r => r(1)), new Q(r => r(2))]).then(() => say("I" + seen.size));
Promise.resolve().then(async () => { for (let i = 0; i < 40; i++) await 0; const s = Object.getOwnPropertyDescriptor(Promise, Symbol.species); Object.defineProperty(Promise, Symbol.species, { get() { say("asked"); return Promise; }, configurable: true });
  inner.then(() => 0); new Promise(r => r(inner)).then(() => 0); await 0; await 0; Object.defineProperty(Promise, Symbol.species, s); const c = Promise.prototype.constructor; Promise.prototype.constructor = P; say(inner.then(() => 0) instanceof P); new Promise(r => r(inner)).then(() => say("J")); await 0; await 0; await 0; Promise.prototype.constructor = c; const t = Promise.prototype.then; Promise.prototype.then = function (a, b) { say("my then"); return t.call(this, a, b); }; await 0; (async () => inner)(); await new Promise(r => r(inner)); Promise.prototype.then = t; for (let i = 0; i < 20; i++) await 0; });
() => out.join("\n")
