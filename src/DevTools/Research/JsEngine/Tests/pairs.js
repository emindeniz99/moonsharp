// const [a, b] of arrays, and loops over pairs, which the engine takes apart without the array and without an iterator.
const show = (...l) => console.log(l.map(x => typeof x === "string" ? x : JSON.stringify(x)).join(" "));
const list = [1, 2, 3];
{ const [a, b] = list; show(a, b); }
{ const [a, , b, c] = list; show(a, b, c === undefined); }
{ let [a, b] = list; [a, b] = [b, a]; show(a, b); }
{ var x = [7, 8]; var [x, y] = x; show(x, y); }
{ const [a, b] = "hi"; show(a, b); }
{ const [a, b] = new Set([5, 6]); show(a, b); }
{ const [a = 4, b = 5] = [undefined, 1]; show(a, b); }
{ const [a, ...b] = list; show(a, b); }
{ const [a, b] = [, 2]; show(a === undefined, b); }
{ Array.prototype[0] = "proto"; const l = [, 2]; const [a, b] = l; show(a, b); delete Array.prototype[0]; }
try { const [a] = undefined; } catch (e) { show(e.name, e.message); }
try { const [a] = 5; } catch (e) { show(e.name); }
// Not the result of the call before it.
function map0() { return new Map([[1, 2], [3, 4], [5, 6]]); }
function pair() { return [10, 20]; }
{ pair(); const [a, b] = list; show(a, b); }
{ const p = pair(); pair(); const [a, b] = p; show(a, b); }
{ const f = l => { pair(); const [a, b] = l; return a + b; }; show(f(list), f(list)); }
for (let [k, v, z] of map0()) { show(k, v, z === undefined); z = k + "!"; }
{ const t = [1, 2]; t.pop(); const [a, b] = t; show(a, b === undefined); }

const map = new Map([["a", 1], ["b", { n: 2 }], ["c", 3]]);
for (const [k, v] of map) show(k, v);
for (const [k] of map) show(k);
for (const [, v] of map.entries()) show(v);
for (const [k, v, z] of map) show(k, v, z === undefined);
for (const [k, v] of new Set([1, 2]).entries()) show(k, v);
for (const [k, v] of ["x", , "z"].entries()) show(k, v === undefined ? "none" : v);
for (const [k, v] of Object.entries({ p: 1, q: 2 })) show(k, v);
for (const [k, v] of [[1, 2], [3], "ab", new Map([[8, 9]]).entries()]) show(k, v === undefined ? "none" : v);
for (const [k, v] of new Uint8Array([4, 5]).entries()) show(k, v);
let k0, v0; for ([k0, v0] of map) show(k0, v0);
// What the loop does to the map meanwhile.
for (const [k, v] of map) { if (k === "a") { map.delete("b"); map.set("d", 4); } show(k, v); }
// Each round has its own variables.
const later = []; for (const [k, v] of map) later.push(() => k + v); show(later.map(f => f()));
for (const [k, v] of map) { if (k === "c") continue; if (k === "d") break; show(k, v); }
outer: for (const [k] of map) for (const [j] of map) { if (j === "c") continue outer; show(k, j); }
const it = map.entries(); for (const [k] of it) { show(k); break; } show([...it].length);
function* pairs() { try { yield [1, 2]; yield [3, 4]; } finally { show("closed"); } }
for (const [a, b] of pairs()) { show(a, b); break; }
function* inside() { for (const [k, v] of map) { const [a, b] = yield k; show(a, b, v); } }
const g = inside(); g.next(); show(g.next([1, 2]).value); show(g.next(new Set([3])).value);
(async () => { for (const [k, v] of map) { const [a, b] = await [k, v]; if (a !== k || b !== v) show("wrong"); } })();
[[1, 2], [3, 4]].forEach(([a, b]) => show(a * b));
show([[1, 2], [3, 4]].map(([a, b]) => a + b), [...map].sort(([a], [b]) => a < b ? 1 : -1).map(([k]) => k));
class List extends Array { *[Symbol.iterator]() { yield "own"; yield "too"; } }
{ const l = new List(); l.push(1, 2); const [a, b] = l; show(a, b); }
{ const l = [1, 2]; l[Symbol.iterator] = function* () { yield 9; yield 8; }; const [a, b] = l; show(a, b); }
// The end of the loop leaves its variable alone, and an error in a round goes out.
var kk = "before"; for (var [kk, vv] of new Map()) { } show(kk);
for (var [kk, vv] of map) { } show(kk, vv);
try { for (const [k, v] of map) { if (v === 3) throw new Error("at " + k); } } catch (e) { show(e.message); }
const bad = { length: 2, get 0() { throw new Error("getter"); } };
try { for (const [k, v] of Array.prototype.entries.call(bad)) show(k, v); } catch (e) { show(e.message); }
// What is taken apart and has a name of its own is still there afterwards.
{ const list = () => [1, 7], object = () => ({ a: 1, b: 7 });
  { const s = list(); const [a] = s; show(a, s); } { const s = list(), [a, b] = s; show(a, b, s.length); } { const s = object(); const { a } = s; show(a, s); } { let s; s = object(); const { a, b = 3 } = s; show(a, b, s.b); }
  { let s; const { a } = s = object(); show(a, s); } { let s; const [a] = s = list(); show(a, s); } { var s = object(), { a, s: q } = s; show(a, q, s); } { const s = { b: 5 }; for (const c of [true, false]) { const { b } = c ? s : object(); show(b, s); } }
  class A { static make() { return { a: 1, b: 7 }; } read() { const s = A.make(); const { a } = s; return [a, s.b]; } } show(new A().read());
}
for (const p of map) { const [k, v] = p; show(k, v, p, p.length); }
for (const p of list.entries()) { const [k] = p; show(k, p[1]); }
for (const p of Object.entries({ x: 1, y: 2 })) { const [k, v] = p; show(k, v, p); }
for (let p of map) { let [k, v] = p; p = 0; show(k, v, p); }
{ let p; for (p of map) { const [k, v] = p; show(k, v); } show(p); }
// Last: nobody iterates arrays or maps as before.
const old = Array.prototype[Symbol.iterator];
Array.prototype[Symbol.iterator] = function* () { for (let i = this.length - 1; i >= 0; i--) yield this[i]; };
{ const [a, b] = list; show(a, b); }
for (const [k, v] of map) show(k, v);
Array.prototype[Symbol.iterator] = old;
{ const [a, b] = list; show(a, b); }
const step = Object.getPrototypeOf(new Map().entries()), next = step.next;
step.next = function () { const r = next.call(this); return r.done ? r : { done: false, value: ["mine", r.value[1]] }; };
for (const [k, v] of map) show(k, v);
step.next = next;
for (const [k, v] of map) show(k, v);
