// Arrays with holes that nobody has room for, against Node. Not strict.
(function () {
const out = [], say = v => { const o = Object(v); if (!Array.isArray(v)) return typeof v === "object" && v ? JSON.stringify(v) : String(v); return v.length + "{" + Object.keys(v).map(k => k + ":" + (typeof v[k] === "object" && v[k] ? "o" : String(v[k]))).join() + "}"; };
const t = (n, f) => { let v; try { v = f(); v = Array.isArray(v) && v.all ? v.map(say).join(" | ") : say(v); } catch (e) { v = "threw " + (e instanceof Error ? e.name : say(e)); } out.push(n + ": " + v); }, all = (...a) => { a.all = 1; return a; }, S = 4294967295, make = (n = 1100000) => { const a = [1, , 3]; a[n] = "x"; a[n + 7] = "y"; return a; };
t("new Array", () => all(new Array(S), Array(1100000), new Array(4294967294).length, new Array(4194305)));
t("new Array of too many", () => new Array(S + 1)); t("a length that is too large", () => { const a = []; a.length = S + 1; }); t("a length that is none", () => { const a = []; a.length = 1.5; });
t("read and write", () => { const a = make(); a[1099999] = 0; a[3000000]++; return all(a, a[1100000], a[1100001], a[1], 1 in a, 1100000 in a, 1100001 in a, a.at(-1), a.at(-2)); });
t("far from both sides", () => { const a = []; for (let k = 0; k < 40; k++) a[2000000 + k * 3] = k, a[2000200 - k * 3] = -k; return a; });
t("it becomes dense", () => { const a = new Array(4200000); for (let k = 0; k < a.length; k++) a[k] = k; let s = 0; for (const v of a) s += v; a.push(5); return all(s, a.length, a[4199999], a[4200000], a.indexOf(4199999)); });
t("dense from behind", () => { const a = []; for (let k = 30; k >= 0; k--) a[k * 100000] = k; for (let k = 0; k < 40; k++) a[k] = k; return a; });
t("shorter", () => { const a = make(); a.length = 1100003; const b = make(); b.length = 2; const c = make(); c.length = 0; const d = make(); d.length = 1099999; d[3] = 4; a[1100005] = 1; b.push(7); c[0] = 1; return all(a, b, c, d); });
t("longer", () => { const a = [1, 2]; a.length = S; const b = make(); b.length = 1500000; const c = [1]; c.length = 100000; return all(a, b, c); });
t("largest places", () => { const a = []; a[4294967294] = "z"; const b = a.length; a[4294967295] = "no"; const c = []; c[2147483648] = 1; c[2147483647] = 2; c.length = 2147483648; return all(b, a.length, c.length, c[2147483648], c[2147483647], a[4294967294]); });
t("define the largest", () => { const a = []; Object.defineProperty(a, 4294967294, { value: 1, configurable: true, writable: true, enumerable: true }); Object.defineProperty(a, 900000, { get() { return "g"; }, configurable: true, enumerable: true }); const n = a.length; delete a[4294967294]; return all(n, a, a[900000]); });
t("delete", () => { const a = make(); delete a[1100000]; delete a[0]; delete a[77]; return all(a, a.length); });
t("push at the end", () => { const a = []; a.length = S - 1; const n = a.push("p"); let e; try { a.push("q", "r"); } catch (x) { e = x.name; } return all(n, a.length, a[4294967294], a[4294967295], a[4294967296], e); });
t("pop and shift", () => { const a = make(), l = []; l.push(a.pop(), a.pop(), a.length); l.push(a.shift(), a.length, a.shift(), a.shift()); return all(...l, a); });
t("pop of the largest", () => { const a = [5]; a.length = S; return all(a.pop(), a.length); });
t("unshift", () => { const a = make(); a.unshift("n", "m"); return a; }); t("reverse", () => all(make().reverse(), make(900000).reverse()));
t("slice", () => { const a = make(); return all(a.slice(1099999), a.slice(-9, -7), a.slice(0, 4), a.slice()); });
t("splice", () => { const a = make(), b = make(), c = make(), d = make(); return all(a.splice(2, 1), a, b.splice(1, 0, "i", "j"), b, c.splice(1099990, 12, "k"), c, d.splice(1), d); });
t("concat", () => { const a = make(); return all([1, 2].concat(a, 3, [4, , 5]), a.concat(a)); }); t("concat of too much", () => { const a = [], b = []; a.length = S; b[4294967294] = 1; return b.concat([1]).length; });
t("sort", () => { const a = make(); a[1000000] = "b"; a[900000] = undefined; a[990000] = "a"; a.sort(); const b = make(); b[1050000] = 9; b.sort((x, y) => x < y ? 1 : -1); return all(a, b); });
t("look", () => { const a = make(); a[1100003] = NaN; return all(a.indexOf("x"), a.indexOf("y", 1100001), a.lastIndexOf("x"), a.lastIndexOf(3), a.lastIndexOf("no"), a.includes("y"), a.includes(undefined), a.includes(NaN), a.indexOf(undefined), a.indexOf("x", -3)); });
t("callbacks", () => { const a = make(), l = []; a.forEach((v, k) => l.push(k + "=" + v)); return all(l.join(), a.map((v, k) => k + 1), a.filter(v => v !== 3), a.some(v => v === "y"), a.every(v => v), a.reduce((x, y) => x + "," + y), a.reduceRight((x, y) => x + "," + y), a.flat(), a.flatMap(v => [v, v])); });
t("a callback that adds", () => { const a = make(), l = []; a.forEach((v, k) => { l.push(k); if (k === 2) { a[1000000] = 1; delete a[1100000]; } }); return l.join(); });
t("join", () => { const a = make(); return all(a.join("").length, a.join("").replace(/,/g, ""), a.join().length, [1, a].toString().length); }); t("join of too much", () => new Array(S).join().length); t("join of nothing", () => new Array(1100000).join(""));
t("keys", () => { const a = make(), l = []; for (const k in a) l.push(k); a.n = 1; return all(l.join(), Object.keys(a).join(), Object.entries(a).join(), Object.getOwnPropertyNames(a).join(), Reflect.ownKeys(a).length); });
t("for-in that takes away", () => { const a = make(), l = []; for (const k in a) { l.push(k); a.length = 3; } return l.join(); });
t("a prototype with a place", () => { const a = make(); Array.prototype[1000000] = "p"; try { return all(a[1000000], 1000000 in a, a.indexOf("p"), a.lastIndexOf("p"), a.slice(999999, 1000002)); } finally { delete Array.prototype[1000000]; } });
t("frozen", () => { const a = Object.freeze(make()); a[1100000] = 1; a[9] = 1; a.length = 0; let e = []; for (const f of [() => a.push(1), () => a.pop(), () => a.reverse(), () => { "use strict"; a[1] = 1; }]) try { f(); e.push("ok"); } catch (x) { e.push(x.name); } return all(a, Object.isFrozen(a), e.join()); });
t("sealed", () => { const a = Object.seal(make()); a[1100000] = 1; a[9] = 1; a.length = 3; return all(a.length, a[1100000], delete a[0], Object.isSealed(a)); });
t("closed", () => { const a = Object.preventExtensions(make()); a[1100001] = 1; a[1100000] = 2; a[1] = 2; a.length = 9; return a; });
t("an item that stays", () => { const a = make(); Object.defineProperty(a, 1100000, { configurable: false }); a.length = 0; const n = a.length; let e; try { (function () { "use strict"; a.length = 1; })(); } catch (x) { e = x.name; } return all(n, e, a); });
t("an accessor", () => { const a = make(); let s = 0; Object.defineProperty(a, 1050000, { get() { return ++s; }, set(v) { s = v; }, enumerable: true, configurable: true }); a[1050000] = 5; const l = []; a.forEach((v, k) => l.push(k + "=" + v)); return all(l.join(), a[1050000], a.indexOf(8), s, a.slice(1049999, 1050002)); });
t("a fixed length", () => { const a = make(); Object.defineProperty(a, "length", { writable: false }); a[1500000] = 1; a[1099999] = 2; a.length = 1; return a; });
t("copies", () => { const a = make(); return all(Object.assign([], a), { ...a }, a.with(1, 2).length, a.toReversed().length, a.toSorted()[0], a.toSpliced(0, 1).length); });
t("destructuring", () => { const a = make(), [x, y, z] = a, { 1100000: w, length } = a; return all(x, y, z, w, length); }); t("apply", () => Math.max.apply(null, new Array(S)));
t("fill and copyWithin", () => { const a = make(); a.fill(0, 1099998, 1100001); a.copyWithin(3, 1100005, 1100009); return a; }); t("JSON", () => JSON.stringify(Object.assign([], { 3: 1 })) + JSON.stringify(new Array(4194310)).length);
t("a class of its own", () => { class A extends Array { } const a = new A(1100000); a[1099999] = 1; return all(a.length, a.map(x => x + 1) instanceof A, a.filter(x => x), a.slice(-2)); });
t("a typed array of it", () => { const a = new Array(4200000); a[4199999] = 7; const b = new Float64Array(a); return all(b.length, b[0], b[4199999]); });
t("an object has far places", () => { const o = { 0: 1, 1100000: 2, 70: 3 }; delete o[70]; o[4294967294] = 4; o.length = 3; Array.prototype.push.call(o, 9); return o; });
// The same steps at random on arrays that have far places and holes.
let seed = 7; const r = n => { seed = Math.imul(seed ^ seed >>> 15, 1 | seed) + 0x6D2B79F5 | 0; return (seed >>> 0) % n; }, place = () => [r(12), r(3000), 1100000 + r(20), 1300000 + r(20), r(1400000)][r(5)];
const steps = [a => { a[place()] = r(100); }, a => { a[place()] = r(100); }, a => delete a[place()], a => { a.length = place(); }, a => a.push(r(9), r(9)), a => a.pop(), a => a.shift(), a => a.unshift(r(9)), a => a.splice(place(), r(3), r(9)).length, a => say(a.splice(place(), place())), a => a.reverse() === a, a => a.sort((x, y) => x - y) === a, a => a.indexOf(r(100)), a => a.lastIndexOf(r(100)), a => say(a.slice(place(), place())), a => say(a.concat(a.slice(-3)).slice(-4)), a => { let s = 0; a.forEach((v, k) => { s += v * (k % 7); }); return s; }, a => a.reduceRight((x, y) => x * 3 % 1000 + y, 0), a => { a[a.length] = r(100); }, a => { a.length = a.length + r(3) * 300000; }];
for (let n = 0; n < 2; n++) { const a = [1, 2, , 4], log = []; for (let k = 0; k < 40; k++) { const s = r(steps.length); let v; try { v = steps[s](a); } catch (e) { v = e.name; } log.push(s + ":" + (v === undefined ? "" : v)); } out.push(log.join(" ") + " " + say(a)); }
return out.join("\n");
})()
