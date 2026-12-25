// What the nine games of games.js do not ask: the same form, so the same programs run it.
(function () {
"use strict";
const games = {};
function add(name, n, f) { f.steps = n; games[name] = f; }

add("int_loop", 30000, function (n) { let s = 0; for (let i = 0; i < n; i++) s = s + i % 7; return s; });
add("int_hash", 30000, function (n) { let h = 17; for (let i = 0; i < n; i++) { h = (h ^ (i & 255)) * 16777 | 0; h = h ^ h >>> 13; } return h; });
add("float_math", 30000, function (n) { let x = 0.5; for (let i = 0; i < n; i++) x = x * 1.0001 + 0.5 / (x + 1) - 0.25; return x; });
add("calls_fib", 1, function (n) { function fib(k) { return k < 2 ? k : fib(k - 1) + fib(k - 2); } let r = 0; for (let i = 0; i < n; i++) r = fib(18); return r; });
add("array_sum", 100, function (n) { const a = []; for (let i = 0; i < 1000; i++) a[i] = i; let s = 0; for (let k = 0; k < n; k++) for (let i = 0; i < a.length; i++) s = s + a[i]; return s; });
add("array_sort", 20, function (n) { let r = 0; for (let k = 0; k < n; k++) { const a = []; let x = 7; for (let i = 0; i < 200; i++) { x = (x * 1103 + 12345) % 65536; a.push(x); } for (let i = 1; i < a.length; i++) { const v = a[i]; let j = i - 1; while (j >= 0 && a[j] > v) { a[j + 1] = a[j]; j--; } a[j + 1] = v; } r = a[100]; } return r; });
add("shapes_1", 10000, function (n) { class A { constructor() { this.v = 1; } get() { return this.v; } } const l = [new A(), new A(), new A(), new A()]; let s = 0; for (let i = 0; i < n; i++) s = s + l[i & 3].get(); return s; });
add("shapes_4", 10000, function (n) {
  class A { constructor() { this.v = 1; } get() { return this.v; } } class B { constructor() { this.a = 0; this.v = 2; } get() { return this.v; } }
  class C { constructor() { this.a = 0; this.b = 0; this.v = 3; } get() { return this.v; } } class D { constructor() { this.v = 4; this.a = 0; } get() { return this.v; } }
  const l = [new A(), new B(), new C(), new D()]; let s = 0; for (let i = 0; i < n; i++) s = s + l[i & 3].get(); return s; });
add("missing_name", 10000, function (n) { const o = { a: 1, b: 2, c: 3 }; let s = 0; for (let i = 0; i < n; i++) if (o.d === undefined) s = s + o.c; return s; });
add("text_build", 3000, function (n) { let s = ""; for (let i = 0; i < n; i++) s = s + "ab"; return s.length; });
add("text_keys", 5000, function (n) { const o = {}; for (let i = 0; i < n; i++) { const k = "key" + i % 50; o[k] = (o[k] || 0) + 1; } return o.key7; });
add("text_chars", 100, function (n) { const t = "the quick brown fox jumps over the lazy dog"; let c = 0; for (let k = 0; k < n; k++) for (let i = 0; i < t.length; i++) if (t[i] === "o") c = c + 1; return c; });
add("objects", 10000, function (n) { let o = null; for (let i = 0; i < n; i++) o = { x: i, y: i + 1, next: null }; return o.x + o.y; });
add("closures", 10000, function (n) { let s = 0; for (let i = 0; i < n; i++) { const f = function (a) { return a + i; }; s = s + f(1); } return s; });
add("two_results", 10000, function (n) { function split(v, k) { return [v % k, v + k]; } let s = 0; for (let i = 0; i < n; i++) { const [a, b] = split(i, 7); s = s + a - b; } return s; });
return games;
})()
