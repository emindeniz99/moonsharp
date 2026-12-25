// Calls of what a variable holds: straight from a register, a cell or the closure, and what must not go that way.
(function () {
const o = []; const p = (...a) => o.push(a.map(String).join(" ")); const t = f => { try { return f(); } catch (e) { return e.name + ": " + e.message; } };
function up(a, b) { return a + (b === undefined ? "-" : b); } const val = (a, b = 7) => a * b; let later = null; let changes = () => 1; const num = 5, nothing = undefined; const lib = Math.floor, str = String; class K { constructor(a) { this.a = a; } }
p(up(1), up(1, 2), up(1, 2, 3), val(2), val(2, 3), lib(2.7), str(12), t(() => num(1)), t(() => nothing()), t(() => K(1)), t(() => later()));
function outer(q, fn) { const own = x => x + 1; var vf = function (x) { return x * 2; }; function inner(n) { return n ? inner(n - 1) + own(n) : vf(q); } return [own(1), vf(2), inner(3), fn(4), up(q), lib(9.9)].join(); } p(outer(5, x => -x), t(() => outer(5)));
p(changes(changes = () => 2), changes()); { let f = () => "old"; const g = () => { f = () => "new"; return 1; }; p(f(g()), f(g())); } { const f = (x, y) => x + ":" + y; let i = 0; p(f(i++, i++), f(...[1, 2]), f(0, ...[1, 2]), f(...[], 3)); }
function self() { "use strict"; return this === undefined; } p(self(), (() => self())()); function sloppy() { return this === undefined ? "u" : typeof this; } p(sloppy());
function fib(k) { return k < 2 ? k : fib(k - 1) + fib(k - 2); } p(fib(15)); const even = n => n === 0 || odd(n - 1), odd = n => n !== 0 && even(n - 1); p(even(500)); p(t(() => { const deep = n => deep(n + 1); return deep(0); }).slice(0, 10));
function dflt(a, b = a(1), c = t(() => a(b))) { return b + "," + c; } p(dflt(x => x + 1)); p(t(() => { return early(); const early = () => 1; })); { p(hoisted()); function hoisted() { return "h"; } } function twice() { return 1; } function twice() { return 2; } p(twice());
const { a, b } = pair(3), [c, d] = list(4); function pair(x) { return { a: x, b: x + 1 }; } function list(x) { return [x, x + 1]; } p(a, b, c, d); (function () { const { a, b } = pair(8); const [c, d] = list(9); p(a, b, c, d); })();
function* gen(n) { const g = x => x + n; const got = yield g(1); yield g(got); } { const i = gen(10); p(i.next().value, i.next(5).value); } const boundary = up.bind(null, "bound"); p(boundary(1)); const proxy = new Proxy(up, { apply: (f, self, args) => "proxy" + args.length }); p(proxy(1, 2));
switch (1) { case 0: const sw = () => 1; break; default: p(t(() => sw())); } for (const f of [x => x, x => x * 2]) p(f(3)); for (let i = 0, f = x => x + i; i < 2; i++) p(f(1)); try { throw () => "thrown"; } catch (e) { p(e()); } p((up)(1, 1), (0, up)(1, 1), up?.(1), nothing?.(1));
return o.join("\n");
})()
