// What the nine games can see of the language and a little around it. The last value is a text: Node and the trial have to give the same one.
(function () {
"use strict";
const out = [];
function p(name, ...values) { let s = name + ":"; for (let i = 0; i < values.length; i++) s = s + " " + values[i]; out.push(s); }
// numbers and text
p("text", 1 / 3, 0.1 + 0.2, 1e21, 1e-7, 123456789012, -0, 1 / 0, 5e-324, 1.7976931348623157e308, 4.35, 0.000001, -1.5e-9, 123456789.125, 1e300, 2 / 3 * 1e20);
p("plus", "a" + 1 + 2, 1 + 2 + "a", 1 + "2", true + 1, null + 1, undefined + 1, [1, 2] + "x", {} + "x", 1 + 2 + 3 + "b" + 1 + 2 + (3 + 4));
p("minus", "5" * "2", "3" - 1, "x" - 1, +"", +" 12 ", +"1e3", +"1e", +".5", +"5.", +".", +"-7", +"+7", +"1 2", +null, +true, -"3", +"Infinity");
p("mod", -5 % 3, 5 % -3, 5.5 % 2, -1 % 1, 1 / (-4 % 2), 7.25 % 1, -7.25 % 1, 5 % 0, 1e17 % 7, 0 % 5, 1 / (0 % -5), 2147483648 % 10, -2147483648 % 10);
p("bits", 5 & 3, 5 | 3, 5 ^ 3, 1 << 31, -8 >> 1, -8 >>> 28, 4294967297 | 0, 2147483648 | 0, -2147483649 | 0, 1e20 | 0, 1.9 | 0, -1.9 | 0, NaN | 0, "7" & 6, 1 << 33, 1e300 | 0, 12345678901 ^ 98765432109, -1 >>> 0, 123456789 * 1103515245 | 0);
p("logic", "" || "e", 0 || 7, 0 && 7, "a" && "b", null || undefined, NaN || "n", !"" , !"0", !NaN, ![], !{});
// equality and order
const o1 = {}, o2 = {};
p("same", 1 === 1, "1" === 1, NaN === NaN, 0 === -0, null === undefined, o1 === o1, o1 === o2, "ab" === "a" + "b", undefined === undefined, 1 !== 2);
let r = "";
if (null == undefined) r = r + "a"; if (null == 0) r = r + "b"; if ("1" == 1) r = r + "c"; if (0 == "") r = r + "d"; if (true == "1") r = r + "e"; if (o1 == o2) r = r + "f"; if ("1,2" == [1, 2]) r = r + "g"; if (undefined != 0) r = r + "h";
p("loose", r);
p("order", 1 < 2, "a" < "b", "10" < "9", 10 < "9", null < 1, undefined < 1, NaN <= NaN, "b" >= "a", null >= 0, [2] > 1);
r = ""; if (!(NaN < 1)) r = r + "a"; if (!(NaN >= 1)) r = r + "b"; if (NaN < 1) r = r + "c"; else r = r + "d"; if (!(1 > NaN) && !(1 <= NaN)) r = r + "e"; while (!(undefined > 0)) { r = r + "f"; break; }
p("nan", r);
// variables
const fs = [];
for (let i = 0; i < 3; i++) fs.push(function () { i = i + 10; return i; });
p("each iteration", fs[0](), fs[1](), fs[2](), fs[0]());
const gs = [];
for (let i = 0; i < 6; i++) { if (i === 1) { i++; } gs.push(function () { return i; }); if (i === 4) break; }
p("changed in the body", gs[0](), gs[1](), gs[2](), gs[3]());
for (const v of [1, 2, 3]) { let w = v * 2; fs.push(function () { return v + w; }); w++; }
p("for of", fs[3](), fs[4](), fs[5]());
{ let x = 1; { let x = 2; r = x; } p("blocks", x, r); }
p("hoisted", later(2)); function later(n) { return n * k2(); } function k2() { return 21; }
let u; p("undefined", u, u === undefined, o1.missing, o1["missing"], [1][5], "ab"[7], "ab"[1]);
let c = 0; function next() { c = c + 1; return c; }
let i1 = 5; p("before", i1 + (i1 = 7), i1, i1 - next() * next(), next() - next());
let j = 3; const post = j++ + j, pre = --j + j; p("++", post, pre, j); let t9 = "9"; t9++; p("++ of a text", t9 + 1);
let a1 = 4; a1 += a1; a1 *= 3; a1 -= 1; a1 /= 2; a1 %= 5; p("op=", a1); let s1 = "x"; s1 += 1; s1 += 2; p("op= text", s1);
let lo; lo = lo || 3; let hi = 0; hi = hi || lo; let q1 = 5; q1 = q1 > 4 ? q1 + 1 : q1 - 1; p("own value", lo, hi, q1);
// objects and arrays
const obj = { b: 1, a: 2, "c d": 3 }; obj.z = 4; obj["y"] = 5; obj.b = 6; obj[3] = "three"; obj["1"] = "one";
p("object", obj.b, obj.a, obj["c d"], obj.z, obj.y, obj[3], obj["3"], obj[1], obj[2]);
const far = {}; far[5] = 1; far[100000] = 2; far[7] = 3; far[-1] = 4; far[1.5] = 5; p("far", far[5], far[100000], far[7], far[6], far[-1], far["-1"], far[1.5], far["100000"]);
const arr = [1, 2, 3]; arr[5] = 6; p("holes", arr.length, arr[3], arr[4] === undefined, arr.join("-"), arr["length"], arr["5"]);
p("join", [null, undefined, 1, "a", [2, [3]], true].join(), [].join("x"), [1].join("x"), [1, 2].join(""), [1, 2].join(undefined));
p("push", arr.push(7, 8), arr.push(), arr.length, arr[7]);
let sum = 0; for (const x of arr) { if (x === undefined) continue; if (x === 8) break; sum += x; } p("for of holes", sum);
let grows = ""; const g1 = [1, 2]; for (const x of g1) { grows += x; if (g1.length < 5) g1.push(x * 10); } p("grows", grows);
const { a: ra, z } = { a: 7, z: 8, k: 9 }; p("taken apart", ra, z);
// classes
class P { constructor(x) { this.x = x; if (x < 0) return { x: "other" }; if (x === 0) return 5; } get() { return this.x; } twice() { return this.get() * 2; } static make(x) { return new P(x); } }
class E {} ;
p("class", new P(4).get(), new P(-1).x, new P(0).x, P.make(3).twice(), new E().x, new E() === new E());
const one = new P(1); one.get = function () { return "own"; }; p("own before prototype", one.get(), one.twice(), new P(1).get());
function Old(n) { this.n = n; } Old.prototype.get = function () { return this.n; }; const old = new Old(3); p("prototype", old.get()); Old.prototype.get = function () { return -this.n; }; p("changed", old.get()); Old.prototype.more = 9; p("added", old.more); old.more = 8; p("shadowed", old.more, new Old(1).more);
p("constructor", old.constructor === Old, one.constructor === P);
const many = []; for (let i = 0; i < 4; i++) { const m = i % 2 ? { x: 1, y: 2 } : { y: 3, x: 4 }; many.push(m.x + "" + m.y); } p("two shapes", many.join());
let keys = ""; for (let i = 0; i < 12; i++) { const m = {}; for (let k = 0; k <= i; k++) m["k" + k] = k; keys += m["k" + i] + (m["k" + (i + 1)] === undefined ? "" : "!"); } p("many names", keys);
// calls
function count(...l) { return l.length; } function three(a, b, c) { return a + "," + b + "," + c; }
p("arguments", count(), count(1, 2), count(...[1, 2, 3]), three(1), three(1, 2, 3, 4), three(...[1, 2]), three(0, ...[1, 2, 3]), Math.floor(...[1.5]), count(...[]));
function self() { return this === undefined; } p("this", self(), ({ self: self }).self() === false, [self][0]());
function fib(n) { return n < 2 ? n : fib(n - 1) + fib(n - 2); } p("recursion", fib(15));
function curry(a) { return function (b) { return function (c) { a = a + 1; return a + b + c; }; }; } const cu = curry(1)(2); p("closures", cu(3), cu(3));
let made = 0; function side(n) { made = made * 10 + n; return n; } side(1) + side(2) * side(3); [side(4), side(5)]; three(side(6), side(7), side(8)); p("order of evaluation", made);
p("text methods", "hello".substring(1, 3), "hello".substring(3, 1), "hello".substring(-2, 99), "hello".substring(2), "hello".substring(NaN, 1), "aé".toUpperCase(), "abc".length, "abc"["length"]);
p("Number", Number("12"), Number(""), Number(), Number("x"), Number("0x1F"), Number("0b101"), Number("0o17"), Number("0b2"), Number("-0x1"), Number([5]), Number.isNaN("x"), Number.isNaN(NaN), Math.floor(-1.5), Math.floor("7.9"), String(1.50));
const re = /(\d+)(x)?/g; let m; r = ""; while ((m = re.exec("1 22x 3")) !== null) r += m[0] + "/" + m[1] + "/" + m[2] + "@" + m.index + ">" + re.lastIndex + " "; p("exec", r, re.lastIndex, /a/.exec("b") === null);
return out.join("\n");
})()
