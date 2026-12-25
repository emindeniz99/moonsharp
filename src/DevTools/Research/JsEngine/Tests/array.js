// The methods of arrays: what check.sh compares with Node, line by line. What needs symbols or iterators is in array-iterate.js.
let out = [];
function show(v) {
  if (v === null) return "null";
  if (Array.isArray(v)) { let s = "["; for (let i = 0; i < v.length; i++) s += (i ? "," : "") + (i in v ? v[i] === v ? "itself" : show(v[i]) : "hole"); return s + "]"; }
  if (typeof v === "object") return "{" + Object.keys(v).map(k => k + ":" + show(v[k])).join(",") + "}";
  if (typeof v === "string") return "'" + v + "'";
  return v === 0 && 1 / v < 0 ? "-0" : String(v);
}
function log(name, f) { let r; try { r = show(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : show(e)); } out.push(name + ": " + r); }
const each = (list, f) => list.map(x => { try { return f(x); } catch (e) { return e instanceof Error ? e.name : e; } });
const odd = [0, 1, 2, 3, 4, -1, -2, -3, -4, -9, 1.7, -1.7, -0.5, NaN, undefined, null, "1", "x", true, 1e10, -1e10, 4294967296, 4294967297, 9007199254740993, Infinity, -Infinity];
const holes = () => [1, , 3, undefined, , 6];
const abc = () => ["a", "b", "c", "d", "e"];
// ---- making ----
log("Array", () => [Array(), Array(3), Array(3).length, Array("3"), Array(1, 2), new Array(2), new Array(1, 2, 3), Array(0), Array(undefined), Array([1])]);
log("Array with a bad length", () => each([-1, 1.5, NaN, 4294967296], n => Array(n)));
log("Array with a bad length, text", () => new Array(-1));
log("Array.of values", () => [Array.of(), Array.of(7), Array.of(undefined, null)]);
log("Array.isArray", () => each([[], {}, null, undefined, "a", { length: 0 }, () => 1], x => Array.isArray(x)).concat(Array.isArray()));
log("Array.from an array-like", () => [Array.from({ length: 3, 0: "a", 2: "c" }), Array.from({ length: "2" }), Array.from({}), Array.from({ length: -5 }), Array.from(5), Array.from(true)]);
log("Array.from an array or a text", () => [Array.from([1, , 3]), Array.from("a\u{1F600}b").length, Array.from("")]);
log("Array.from with a function", () => [Array.from({ length: 3 }, (v, k) => v + ":" + k), Array.from([1, 2, 3], x => x * x), Array.from("abc", function (c) { return c + this.x; }, { x: "!" })]);
log("Array.from null", () => Array.from(null));
log("Array.from undefined", () => Array.from());
log("Array.from, not a function", () => Array.from([1], 5));
log("Array.from, the function throws", () => Array.from([1, 2], x => { throw "at " + x; }));
log("lengths of the functions", () => ["at", "concat", "copyWithin", "every", "fill", "filter", "find", "findIndex", "findLast", "findLastIndex", "flat", "flatMap", "forEach", "includes", "indexOf", "join", "lastIndexOf", "map", "pop", "push", "reduce", "reduceRight", "reverse", "shift", "slice", "some", "sort", "splice", "toString", "unshift"].map(k => k + Array.prototype[k].length).join(" "));
log("lengths of the constructor's functions", () => [Array.length, Array.from.length, Array.of.length, Array.isArray.length, Array.name, Array.prototype.length]);
log("nothing is enumerable", () => { let s = ""; for (const k in [5]) s += k; return s + Object.keys(Array.prototype).length; });
// ---- the ends ----
log("push", () => { const a = [1]; return [a.push(), a.push(2), a.push(3, 4), a.push([5]), a]; });
log("push after holes", () => { const a = [, ,]; a.push(1); return a; });
log("pop", () => { const a = [1, , 3]; return [a.pop(), a.pop(), a.pop(), a.pop(), a.length, a]; });
log("shift", () => { const a = [1, , 3]; return [a.shift(), a.shift(), a.length, a.shift(), a.shift(), a]; });
log("shift moves holes", () => { const a = holes(); return [a.shift(), a]; });
log("unshift", () => { const a = [1]; return [a.unshift(), a.unshift(2), a.unshift(3, 4), a]; });
log("unshift moves holes", () => { const a = [, 1, ,]; return [a.unshift(0), a]; });
log("a queue", () => { const q = []; let s = 0; for (let i = 0; i < 3000; i++) { q.push(i, i + 1); if (i % 3) s += q.shift(); } return [s, q.length, q[0], q[q.length - 1]]; });
log("a queue from the other end", () => { const q = []; for (let i = 0; i < 500; i++) { q.unshift(i); if (i % 3 === 0) q.pop(); } return [q.length, q[0], q[q.length - 1]]; });
// ---- parts ----
log("at", () => each(odd, k => abc().at(k)));
log("slice from", () => each(odd, k => abc().slice(k).join("")));
log("slice to", () => each(odd, k => abc().slice(1, k).join("")));
log("slice both", () => { let s = ""; for (let i = -6; i <= 6; i++) for (let k = -6; k <= 6; k++) s += abc().slice(i, k).join("") + ","; return s; });
log("slice keeps holes", () => [holes().slice(), holes().slice(1, 5), holes().slice(-2), holes().slice(0, 1) === holes()]);
log("splice from", () => each(odd, k => { const a = abc(); return a.splice(k).join("") + "|" + a.join(""); }));
log("splice count", () => each(odd, k => { const a = abc(); return a.splice(1, k).join("") + "|" + a.join(""); }));
log("splice puts in", () => { const r = []; for (let i = 0; i <= 5; i++) for (let k = 0; k <= 5; k++) { const a = abc(); const x = a.splice(i, k, 1, 2, 3); r.push(x.join("") + "|" + a.join("")); } return r; });
log("splice without arguments", () => { const a = abc(); return [a.splice(), a, a.splice(undefined), a]; });
log("splice moves holes", () => { const a = holes(), b = holes(), c = holes(); return [a.splice(1, 1), a, b.splice(0, 1, 7, 8, 9), b, c.splice(1, 4), c]; });
log("splice of its own item", () => { const a = [1, 2, 3]; a.splice(1, 1, a[1], a[2], a); return [a.length, a[3] === a]; });
log("concat", () => [[1].concat(), [1].concat(2, [3, 4], [[5]]), [].concat([], []), [1].concat("ab", null, undefined, { length: 1, 0: "x" })]);
log("concat keeps holes", () => [holes().concat([, 1, ,]), [].concat([, ,]).length]);
log("concat does not change", () => { const a = [1], b = a.concat([2]); b.push(3); return [a, b]; });
log("fill", () => [[1, 2, 3].fill(0), Array(3).fill("x"), Array(3).fill(), [1, 2, 3, 4].fill(9, 1, 3), [1, 2, 3, 4].fill(9, -2)]);
log("fill from and to", () => each(odd, k => abc().fill(0, k).join("") + "|" + abc().fill(0, 1, k).join("")));
log("fill gives itself", () => { const a = [1]; return a.fill(2) === a; });
log("copyWithin", () => { const r = []; for (let t = -6; t <= 6; t += 2) for (let f = -6; f <= 6; f += 3) r.push(abc().copyWithin(t, f).join("") + abc().copyWithin(t, f, 4).join("") + abc().copyWithin(t, f, -1).join("")); return r; });
log("copyWithin odd", () => each(odd, k => abc().copyWithin(k, 2).join("") + abc().copyWithin(0, k).join("") + abc().copyWithin(1, 2, k).join("")));
log("copyWithin moves holes", () => [holes().copyWithin(0, 3), holes().copyWithin(2, 0)]);
log("reverse", () => { const a = [1, 2, 3], b = holes(); return [a.reverse() === a, a, [1, 2, 3, 4].reverse(), [].reverse(), [1].reverse(), b.reverse(), [1, , , ,].reverse()]; });
log("flat", () => [[1, [2, [3, [4]]]].flat(), [1, [2, [3, [4]]]].flat(2), [1, [2, [3, [4]]]].flat(Infinity), [1, [2]].flat(0), [1, [2]].flat(-1), [[1], [2, [3]]].flat("1"), [[1, [2]]].flat("x")]);
log("flat leaves holes out", () => [[1, , 3, [4, , 6]].flat(), [[], [[]]].flat()]);
log("flatMap", () => [[1, 2, 3].flatMap(x => [x, x * 2]), [1, 2].flatMap(x => [[x]]), [1, , 2].flatMap(x => x), ["a b", "c"].flatMap(function (s, i) { return s + i + this; }, "!")]);
log("flatMap wants a function", () => [1].flatMap(1));
// ---- looking for something ----
log("indexOf", () => { const a = [1, "1", NaN, null, undefined, , 0, 5, 1]; a[7] = a; return [a.indexOf(1), a.indexOf(a), a.indexOf("1"), a.indexOf(NaN), a.indexOf(null), a.indexOf(undefined), a.indexOf(), a.indexOf(-0), a.indexOf(2), [].indexOf(1), [, ,].indexOf(undefined)]; });
log("indexOf from", () => each(odd, k => [1, 2, 1, 2, 1].indexOf(1, k)));
log("lastIndexOf", () => { const a = [1, "1", NaN, null, undefined, , 0, 1]; return [a.lastIndexOf(1), a.lastIndexOf(NaN), a.lastIndexOf(undefined), a.lastIndexOf(), a.lastIndexOf(-0), a.lastIndexOf(2), [].lastIndexOf(1)]; });
log("lastIndexOf from", () => each(odd, k => [1, 2, 1, 2, 1].lastIndexOf(1, k)));
log("includes", () => { const a = [1, NaN, null, , 0]; return [a.includes(1), a.includes("1"), a.includes(NaN), a.includes(undefined), a.includes(), a.includes(-0), a.includes(2), [].includes(undefined)]; });
log("includes from", () => each(odd, k => [1, 2, 3, 4, 1].includes(1, k)).concat(each(odd, k => [1, 2, 3].includes(1, k))));
log("find", () => { const a = [5, 6, , 7]; return [a.find(x => x > 5), a.find(x => x > 9), a.findIndex(x => x > 5), a.findIndex(x => x > 9), a.find(x => x === undefined), a.findIndex(x => x === undefined)]; });
log("findLast", () => { const a = [5, 6, , 7]; return [a.findLast(x => x > 5), a.findLast(x => x > 9), a.findLastIndex(x => x < 7), a.findLastIndex(x => x > 9), a.findLastIndex(x => x === undefined)]; });
log("the find family looks into holes", () => { let s = ""; [, 1, ,].find((x, i) => { s += i + ":" + x + " "; }); [, 1, ,].findLastIndex((x, i) => { s += i + ":" + x + " "; }); return s; });
// ---- functions for each ----
const callers = ["forEach", "map", "filter", "some", "every", "find", "findIndex", "findLast", "findLastIndex", "flatMap"];
log("what the function gets", () => callers.map(m => { let s = m; const a = ["x", "y"], self = { n: 1 }; a[m](function (v, i, all) { s += " " + v + i + (all === a) + (this === self) + arguments.length; }, self); return s; }));
log("this is undefined", () => callers.map(m => { "use strict"; let s; [1][m](function () { "use strict"; s = this; }); return s; }));
log("results", () => callers.map(m => [1, 2, 3, 4][m](x => x % 2 === 0)));
log("results of nothing", () => callers.map(m => [][m](x => 1)));
log("holes are left out", () => callers.map(m => { let s = m; holes()[m]((v, i) => { s += " " + i; return m === "every"; }); return s; }));
log("results keep holes", () => [holes().map(x => x), holes().filter(() => true), [, ,].map(x => 1), [, ,].every(() => false), [, ,].some(() => true)]);
log("truth of the result", () => [0, "", null, NaN, undefined, "0", [], {}].map(r => [[1].filter(() => r).length, [1].some(() => r), [1].every(() => r)].join()));
log("not a function", () => callers.map(m => { try { [][m](); } catch (e) { return e.name + ": " + e.message; } }));
log("not a function either", () => callers.map(m => { try { [1][m]({}); } catch (e) { return e.name; } }));
log("the function throws", () => callers.map(m => { let n = 0; try { [1, 2, 3][m](x => { if (++n === 2) throw m + x; return m === "every"; }); return "no"; } catch (e) { return e; } }));
log("the function throws, and is caught inside", () => [1, 2, 3].map(x => { try { throw x; } catch (e) { return -e; } }));
log("items are added", () => callers.map(m => { const a = [1, 2]; let n = 0; a[m](x => { n++; a.push(9); return m === "every"; }); return m + n + ":" + a.length; }));
log("items are taken away", () => callers.map(m => { const a = [1, 2, 3, 4]; let s = m; a[m]((x, i) => { s += " " + i + x; a.pop(); return m === "every"; }); return s + ":" + a.length; }));
log("all items are taken away", () => callers.map(m => { const a = [1, 2, 3]; let s = m; a[m]((x, i) => { s += " " + i + x; a.length = 0; return m === "every"; }); return s; }));
log("items are changed", () => callers.map(m => { const a = [1, 2, 3]; let s = m; a[m]((x, i) => { s += " " + x; a[1] = "new"; return m === "every"; }); return s; }));
log("items are deleted", () => callers.map(m => { const a = [1, 2, 3]; let s = m; a[m]((x, i) => { s += " " + i + x; delete a[1]; return m === "every"; }); return s; }));
log("items are shifted", () => { const a = [1, 2, 3, 4, 5]; let s = ""; a.forEach((x, i) => { s += i + "" + x + " "; a.shift(); }); return s + a; });
log("the map of an array that grows a lot", () => { const a = [1, 2, 3]; const r = a.map(x => { for (let i = 0; i < 1000; i++) a.push(i); return x * 2; }); return [r, a.length]; });
log("deep inside each other", () => [1, 2].map(a => [3, 4].map(b => [5, 6].filter(c => (a + b + c) % 2).map(c => a * b * c))));
log("deep recursion through map", () => { function f(n) { return n === 0 ? 0 : [n].map(x => f(x - 1) + 1)[0]; } return f(50); });
log("reduce", () => [[1, 2, 3].reduce((a, b) => a + b), [1, 2, 3].reduce((a, b) => a + b, "x"), [5].reduce(() => 9), [].reduce(() => 9, 7), [, 1, , 2].reduce((a, b) => a + b), [1].reduce((a, b) => b, undefined)]);
log("reduceRight", () => [["a", "b", "c"].reduceRight((a, b) => a + b), ["a", "b"].reduceRight((a, b) => a + b, "x"), [5].reduceRight(() => 9), [].reduceRight(() => 9, 7), [, 1, , 2, ,].reduceRight((a, b) => a + "," + b)]);
log("what reduce gets", () => { let s = ""; const a = ["x", "y", "z"]; a.reduce(function (r, v, i, all) { s += r + v + i + (all === a) + arguments.length + " "; return i; }); a.reduceRight((r, v, i) => { s += r + v + i + " "; return i; }); a.reduce((r, v, i) => { s += r + v + i + " "; return i; }, "s"); return s; });
log("reduce of nothing", () => [].reduce((a, b) => a));
log("reduce of holes", () => [, ,].reduce((a, b) => a));
log("reduceRight of nothing", () => [].reduceRight((a, b) => a));
log("reduce without a function", () => [1].reduce());
log("reduce while items go", () => { const a = [1, 2, 3, 4]; return [a.reduce((r, v) => { a.pop(); return r + v; }), a]; });
log("reduce throws", () => [1, 2].reduce((a, b) => { throw a + b; }));
// ---- join ----
log("join", () => [[1, 2].join(), [1, 2].join("-"), [1, 2].join(""), [1, 2].join(undefined), [1, 2].join(null), [].join("x"), [1].join("x"), [null, undefined, , 0, "", false].join("|"), [[1, [2, 3]], [4]].join(";"), [1, 2].join(5)]);
log("toString", () => [String([1, [2, 3]]), [] + [], [1] + "", `${[1, 2]}`, [1, 2, 3].toString(), [{}, () => 1].toString()]);
log("an array inside itself", () => { const a = [1, 2]; a.push(a); const b = [a]; a.push(b); return [a.join(), String(b), a.join("-")]; });
log("join calls toString", () => { let n = 0; const o = { toString() { return "o" + ++n; } }; return [o, o].join(o); });
log("join throws", () => { const a = [1, { toString() { throw "ts"; } }]; let r = ""; try { a.join(); } catch (e) { r += e; } a.pop(); return r + a.join(); });
log("toString uses join", () => { const a = [1, 2]; a.join = () => "own"; const o = { join: 5, toString: Array.prototype.toString }; return [String(a), String(o)]; });
// ---- sort ----
log("sort", () => [[3, 1, 2].sort(), [10, 9, 1, 100].sort(), ["b", undefined, "a", , "C"].sort(), [true, null, "m", 5, undefined].sort(), [].sort(), [1].sort(), [, , 1].sort()]);
log("sort with a function", () => [[10, 9, 1, 100].sort((a, b) => a - b), [1, 2, 3].sort((a, b) => b - a), ["bb", "a", "ccc"].sort((a, b) => a.length - b.length), [3, undefined, 1, , 2].sort((a, b) => b - a)]);
log("sort gives itself", () => { const a = [2, 1]; return a.sort() === a; });
log("sort is stable", () => { const a = []; for (let i = 0; i < 600; i++) a.push({ k: i * 7919 % 10, i }); a.sort((x, y) => x.k - y.k); let ok = true; for (let i = 1; i < a.length; i++) if (a[i - 1].k > a[i].k || a[i - 1].k === a[i].k && a[i - 1].i > a[i].i) ok = false; return ok; });
log("sort of many", () => { let x = 12345; const a = []; for (let i = 0; i < 5000; i++) { x = x * 1103515245 % 2147483648 + 12345; a.push(x % 1000); } a.sort((p, q) => p - q); let h = 0; for (let i = 0; i < a.length; i++) h = (h * 31 + a[i]) % 1000003; return h; });
log("sort of texts", () => ["é", "z", "a", "Z", "\u{1F600}", "\uFFFF", "ab", "a\u0000", ""].sort().map(s => s.length + ":" + s));
log("sort with odd results", () => [[3, 1, 2].sort(() => 0), [2, 1].sort((a, b) => a > b), [3, 1, 2].sort((a, b) => a < b ? "-1" : "1"), [1, 2, 3].sort(() => NaN), [2, 1].sort(() => undefined), [3, 2, 1].sort((a, b) => ({ valueOf() { return a - b; } }))]);
log("sort survives lies", () => [() => 1, () => -1, (a, b) => (a * 7 + b * 3) % 5 - 2, (a, b) => a === 5 ? -1 : 1].map(f => { const a = []; for (let i = 0; i < 100; i++) a.push(i); a.sort(f); const seen = a.slice().sort((x, y) => x - y); let ok = seen.length === 100; for (let i = 0; i < 100; i++) ok = ok && seen[i] === i; return ok; }));
log("sort: the function throws", () => { const a = [3, 2, 1]; try { a.sort(() => { throw "cmp"; }); } catch (e) { return [e, a.length, a]; } });
log("sort: the function changes the array", () => { const a = [3, 2, 1]; a.sort((x, y) => { a.length = 0; return x - y; }); const b = [3, 2, 1]; b.sort((x, y) => { b.push(9); return x - y; }); return [a, b.slice(0, 3)]; });
log("sort: undefined is not compared", () => { let n = 0; [undefined, 1, undefined].sort(() => { n++; return 0; }); return n; });
log("sort calls toString once or more", () => [{ toString() { return "b"; } }, { toString() { return "a"; } }].sort().map(String));
log("sort wants a function", () => [each([5, null, "x", {}], c => [2, 1].sort(c)), [2, 1].sort(undefined)]);
log("sort wants a function, text", () => [1].sort(5));
// ---- objects that are like arrays ----
const like = () => ({ length: 3, 0: "a", 2: "c" });
log("methods on what is like an array", () => { const p = Array.prototype, o = like(); return [p.map.call(o, x => x + 1), p.slice.call(o), p.join.call(o, "-"), p.indexOf.call(o, "c"), p.includes.call(o, undefined), p.filter.call(o, () => true), p.concat.call(o, 1).length, p.reduce.call(o, (a, b) => a + b), p.at.call(o, -1), p.lastIndexOf.call(o, "a"), p.some.call(o, x => x === "c"), p.find.call(o, x => x === "c")]; });
log("changing what is like an array", () => { const p = Array.prototype; return [o => p.push.call(o, "d"), o => p.pop.call(o), o => p.shift.call(o), o => p.unshift.call(o, "z"), o => p.splice.call(o, 0, 1), o => p.reverse.call(o), o => p.fill.call(o, 0), o => p.sort.call(o), o => p.copyWithin.call(o, 0, 2)].map(f => { const o = like(); const r = f(o); return [r === o ? "itself" : r, o]; }); });
log("an object without a length", () => { const o = {}; return [Array.prototype.push.call(o, 1, 2), o, Array.prototype.pop.call({}), Array.prototype.map.call({}, x => x)]; });
log("methods on a text", () => { const p = Array.prototype; return [p.map.call("abc", c => c + c), p.join.call("abc", "-"), p.filter.call("abc", c => c > "a"), p.indexOf.call("abc", "c"), p.slice.call("abc", 1), p.reduce.call("abc", (a, b) => b + a), p.map.call(5, x => x)]; });
log("changing a text", () => Array.prototype.reverse.call("ab"));
log("methods on nothing", () => each([null, undefined], v => Array.prototype.map.call(v, x => x)));
log("a length that is odd", () => each([NaN, -1, "2", 2.9, null, undefined, true, { valueOf() { return 1; } }], n => Array.prototype.join.call({ length: n, 0: "a", 1: "b", 2: "c" })));
log("a getter for the length", () => { let s = ""; const o = { get length() { s += "L"; return 2; }, 0: 1, 1: 2 }; Array.prototype.forEach.call(o, x => { s += x; }); return s; });
log("a getter for the length throws", () => Array.prototype.map.call({ get length() { throw "len"; } }, x => x));
log("a length without a setter", () => each([1], () => Array.prototype.push.call({ get length() { return 0; } }, 1)));
log("indexes are converted first", () => { let s = ""; const n = (name, v) => ({ valueOf() { s += name; return v; } }); const a = abc(); a.slice(n("a", 1), n("b", 2)); a.fill(0, n("c", 1), n("d", 2)); a.splice(n("e", 0), n("f", 1)); a.indexOf(1, n("g", 0)); a.copyWithin(n("h", 0), n("i", 1), n("j", 2)); return s; });
log("a conversion takes the items away", () => { const r = []; for (const m of ["slice", "fill", "indexOf", "includes", "lastIndexOf", "copyWithin", "splice"]) { const a = abc(); const x = a[m]({ valueOf() { a.length = 1; return 0; } }, { valueOf() { a.length = 1; return 3; } }); r.push(m, x, a); } return r; });
log("a conversion throws", () => ["slice", "at", "flat", "splice"].map(m => { try { [1][m]({ valueOf() { throw m; } }); } catch (e) { return e; } }));
// ---- classes that extend Array ----
log("a subclass", () => { class A extends Array { sum() { return this.reduce((a, b) => a + b, 0); } } const a = new A(); a.push(1, 2, 3); return [a.length, a.sum(), a instanceof A, a instanceof Array, Array.isArray(a), a]; });
log("a subclass with arguments", () => { class A extends Array { } return [new A(3).length, new A(1, 2), new A("x")]; });
log("methods give the subclass", () => { class A extends Array { } const a = new A(); a.push(3, 1, 2); return [a.map(x => x) instanceof A, a.filter(x => x) instanceof A, a.slice() instanceof A, a.splice(0, 1) instanceof A, a.concat([1]) instanceof A, a.flat() instanceof A, a.flatMap(x => x) instanceof A, a.sort() === a, a.reverse() === a]; });
log("static methods give the subclass", () => { class A extends Array { } return [A.of(1, 2) instanceof A, A.from([1, 2]) instanceof A, A.of(7).length, A.from({ length: 2 }, (v, i) => i)]; });
log("a subclass with a constructor of its own", () => { let s = ""; class A extends Array { constructor(n) { super(); s += "n" + n; this.tag = "t"; } } const a = new A(5); a.push(1, 2); const b = a.map(x => x * 2); return [s, b.length, b.tag, b[1], a.tag]; });
log("a constructor that is no function", () => { const a = [1, 2]; a.constructor = undefined; const b = [1]; b.constructor = 5; let r = [a.map(x => x)]; try { b.map(x => x); } catch (e) { r.push(e.name + ": " + e.message); } return r; });
log("sort in a subclass", () => { class A extends Array { } const a = A.of(3, 1, 2); a.sort((x, y) => x - y); return [a, a instanceof A]; });
log("fields and methods beside items", () => { class Bag extends Array { count = 0; add(x) { this.count++; this.push(x); return this; } } const b = new Bag(); b.add(1).add(2); return [b.count, b.length, b.join()]; });
// ---- newer methods that copy ----
log("toSorted, toReversed, with, toSpliced", () => { const a = [3, , 1]; return [a.toSorted(), a.toReversed(), a.with(0, 9), a.with(-1, 9), a.toSpliced(0, 1, 7, 8), a, each([3, -4], k => a.with(k, 1))]; });
// ---- properties ----
log("names beside items", () => { const a = [1, 2]; a.x = 5; a["1"] = 7; a["01"] = 8; return [a.length, a.x, a, Object.keys(a)]; });
log("length", () => { const a = [1, 2, 3]; a.length = 2; a.length = 4; return [a, a.length]; });
log("length that is bad", () => { const a = [1]; a.length = -1; });
log("methods after a change of the prototype", () => { const a = [1, , 3]; Array.prototype[1] = "p"; const r = [a[1], a.map(x => x), a.indexOf("p"), a.slice(), a.join()]; delete Array.prototype[1]; return r; });
// ---- arrays that are fixed, have getters, or are only like one ----
const changes = [a => a.push(1), a => a.push(), a => a.pop(), a => a.shift(), a => a.unshift(0), a => a.unshift(), a => a.splice(0, 1), a => a.splice(1, 0, 5), a => a.reverse(), a => a.sort(), a => a.fill(0), a => a.copyWithin(0, 1), a => a.sort((x, y) => y - x)];
function tried(make) { return changes.map(f => { const a = make(); let e = ""; try { f(a); } catch (x) { e = x.name; } return [e, a]; }); }
log("frozen", () => tried(() => Object.freeze([3, 1, 2])));
log("frozen and empty", () => tried(() => Object.freeze([])));
log("sealed", () => tried(() => Object.seal([3, 1, 2])));
log("closed", () => tried(() => Object.preventExtensions([3, , 2])));
log("length fixed", () => tried(() => Object.defineProperty([3, 1, 2], "length", { writable: false })));
log("one item fixed", () => tried(() => Object.defineProperty([3, 1, 2], 1, { writable: false })));
log("a getter among the items", () => tried(() => { let n = 5; return Object.defineProperty([3, 1, 2], 1, { get() { return n++; }, set(v) { n = v; }, configurable: true, enumerable: true }); }));
log("reading a frozen one", () => { const a = Object.freeze([3, , 1]); return [a.map(x => x), a.slice(1), a.concat(a), a.indexOf(1), a.includes(undefined), a.lastIndexOf(3), a.at(-1), a.join(), a.flat(), a.toSorted(), a.filter(x => x), Object.isFrozen(a.slice())]; });
log("a huge one that is like one", () => { const o = { length: 2 ** 53 - 1, 9007199254740990: "z" }; return [[].pop.call(o), o.length, each([() => [].push.call({ length: 2 ** 53 - 1 }, 1), () => [].unshift.call({ length: 2 ** 53 - 1 }, 1), () => [].concat.call([1], { length: 2 ** 53 - 1, [Symbol.isConcatSpreadable]: true })], f => { try { return f(); } catch (e) { return e.name; } })]; });
log("what is asked of one that is like one", () => { const asked = []; const o = { get length() { asked.push("length"); return 2; }, set length(v) { asked.push("length=" + v); }, get 0() { asked.push("0"); return "a"; }, set 0(v) { asked.push("0=" + v); }, get 1() { asked.push("1"); return "b"; }, set 1(v) { asked.push("1=" + v); } }; [].reverse.call(o); [].fill.call(o, "c", 1); [].includes.call(o, "b"); [].copyWithin.call(o, 0, 1); return asked; });
log("toLocaleString", () => [[1234.5, null, , "a", { toLocaleString() { return "own"; } }, [1, 2]].toLocaleString(), [].toLocaleString()]);
log("symbols as weak keys", () => { const s = Symbol("s"), m = new WeakMap([[s, 1]]), w = new WeakSet([s]); return [m.get(s), m.has(Symbol("s")), w.has(s), w.delete(s), w.has(s), each([Symbol.for("a"), 1, "a"], k => { try { m.set(k, 1); return "fine"; } catch (e) { return e.name; } })]; });
out.join("\n");
