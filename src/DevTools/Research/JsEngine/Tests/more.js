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
add("text_codes", 200, function (n) { const t = "the quick brown fox jumps over the lazy dog"; let h = 7; for (let k = 0; k < n; k++) for (let i = 0; i < t.length; i++) h = (h * 31 + t.charCodeAt(i)) | 0; return h; });
add("text_cut", 5000, function (n) { const t = "player:12;health:90;speed:7"; let c = 0; for (let i = 0; i < n; i++) { const at = t.indexOf(":", i % 10); c = c + t.substring(at + 1, at + 3).length + t.slice(-2).length; } return c; });
add("text_split", 1000, function (n) { let c = 0; for (let i = 0; i < n; i++) { const l = "sword,shield,potion,map,key".split(","); c = c + l.length + l.join(";").length; } return c; });
add("text_append", 3000, function (n) { let s = "", c = 0; for (let i = 0; i < n; i++) { s += i % 10; if (i % 100 === 99) c = c + s.charCodeAt(i >> 1); } return c; });
add("text_same", 10000, function (n) { const l = ["idle", "walk", "attack", "jump"]; const m = "at"; const w = m + "tack"; let c = 0; for (let i = 0; i < n; i++) { const s = l[i & 3]; if (s === "attack") c = c + 1; if (s === w) c = c + 2; if (s < "j") c = c + 3; } return c; });
add("text_map", 5000, function (n) { const m = new Map(), l = []; for (let i = 0; i < 50; i++) l.push("item" + i); let c = 0; for (let i = 0; i < n; i++) { const k = l[i % 50]; m.set(k, (m.get(k) || 0) + 1); if (m.has("item7")) c = c + 1; } return c + m.size; });
add("text_label", 3000, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + `hp ${i % 100}/${100} x${i & 7}`.length; return c; });
add("small_calls", 10000, function (n) { function lerp(a, b, t) { return a + (b - a) * t; } function clamp(v, lo, hi) { return v < lo ? lo : v > hi ? hi : v; } const sq = x => x * x; let s = 0; for (let i = 0; i < n; i++) s = clamp(s + lerp(1, 3, 0.25) - sq(0.5), 0, 1000); return s; });
add("regexp_scan", 100, function (n) { const l = "12:00:01 Bob took 12 damage from goblin#7; hp=88/100, pos=(12.5, 8.25)"; let c = 0; for (let i = 0; i < n; i++) c = c + l.match(/\d+/g).length + l.replace(/[a-z]+#\d/g, "x").length; return c; });
add("regexp_test", 1000, function (n) { const r = /^\s*(\w+)\s*:\s*(\d+)\s*$/; let c = 0; for (let i = 0; i < n; i++) if (r.test("  health : 120 ")) c = c + 1; return c; });
add("text_replace", 1000, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + "Hello {name}, welcome".replace("{name}", "Bob").length + String(i & 63).padStart(6, "0").length; return c; });
add("number_text", 1000, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + ("" + i / 8).length + (i / 7).toFixed(2).length + Number("12.5") + parseInt("37em"); return c; });
const save = { level: 3, name: "Dark Forest", size: [64, 48], open: true, boss: null, items: [] }; for (let i = 0; i < 40; i++) save.items.push({ id: i, name: "item " + i, price: i * 1.25, tags: ["a", "b"], pos: { x: i, y: i * 2 }, note: "say \"hi\"\n" }); const saved = JSON.stringify(save);
add("json_read", 20, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + JSON.parse(saved).items.length; return c; });
add("json_write", 20, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + JSON.stringify(save).length; return c; });
class Being { constructor(x) { this.x = x; this.hp = 10; } move(d) { this.x += d; return this; } alive() { return this.hp > 0; } } class Orc extends Being { constructor(x) { super(x); this.rage = 1; } } class Elf extends Being { constructor(x) { super(x); this.bow = 2; } } class Rat extends Being { constructor(x) { super(x); this.tail = 3; this.quick = true; } move(d) { return super.move(d * 2); } }
const beings = []; for (let i = 0; i < 12; i++) beings.push([new Orc(i), new Elf(i), new Rat(i)][i % 3]);
add("classes_update", 300, function (n) { let c = 0; for (let i = 0; i < n; i++) for (let k = 0; k < beings.length; k++) { const e = beings[k]; e.move(1); if (e.alive()) c = c + 1; if (e.shield) c = c + 1; } return c; });
add("classes_new", 300, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + new Orc(i).x + new Elf(i).x + new Rat(i).x; return c; });
add("list_functions", 300, function (n) { let c = 0; for (let i = 0; i < n; i++) { beings.forEach(e => { c = c + e.hp; }); c = c + beings.filter(e => e.hp > 5).map(e => e.hp).length + beings.find(e => e.bow === 2).bow; } return c; });
add("objects_copy", 300, function (n) { const o = { a: 1, b: 2, c: 3, d: 4 }; let c = 0; for (let i = 0; i < n; i++) { const p = { ...o, e: i }; for (const k in p) c = c + p[k]; c = c + Object.keys(p).length; } return c; });
add("pairs", 100, function (n) { const m = new Map(); for (let i = 0; i < 20; i++) m.set("id" + i, i); const at = [3, 4]; let c = 0; for (let i = 0; i < n; i++) { for (const [k, v] of m) c = c + v + k.length; const [x, y] = at; c = c + x * y; } return c; });
add("generators", 100, function (n) { function* wait(k) { for (let i = 0; i < k; i++) yield i; return k; } function* walk(k) { const a = yield* wait(k); const b = yield a; yield b; } let c = 0; for (let i = 0; i < n; i++) for (const v of walk(10)) c = c + (v || 0); return c; });
add("math_calls", 3000, function (n) { let c = 0; for (let i = 0; i < n; i++) c = c + Math.floor(i / 7) + Math.max(i, 9) + Math.sqrt(i) + Math.sin(i) + Math.hypot(i, 3) + Math.floor(Math.random() * 2) * 0; return c; });
return games;
})()
