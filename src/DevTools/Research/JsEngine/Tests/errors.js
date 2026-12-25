// Errors, try, prototypes that change under the caches, accessors: what check.sh compares with Node, line by line. The value is one text.
let out = [];
function log(name, f) {
  let r;
  try { r = String(f()); } catch (e) { r = "threw " + (e instanceof Error ? e.name + ": " + e.message : typeof e + " " + String(e)); }
  out.push(name + ": " + r);
}
// ---- throw, catch, finally ----
log("throw a number", function () { throw 5; });
log("throw an object", function () { throw new TypeError("no"); });
log("catch gives", function () { try { throw 1; } catch (e) { return e + 1; } });
log("catch without a name", function () { try { throw 1; } catch { return "caught"; } });
log("finally after return", function () { let s = ""; function f() { try { s += "a"; return s; } finally { s += "b"; } } return f() + s; });
log("finally overrides", function () { try { return 1; } finally { return 2; } });
log("finally drops an error", function () { try { throw 1; } finally { return "dropped"; } });
log("finally throws", function () { try { throw 1; } finally { throw 2; } });
log("an error passes finally", function () { let s = ""; try { try { throw "x"; } finally { s += "f"; } } catch (e) { s += e; } return s; });
log("catch throws, finally runs", function () { let s = ""; try { try { throw "x"; } catch (e) { s += e; throw "y"; } finally { s += "f"; } } catch (e) { s += e; } return s; });
log("break through finally", function () { let s = ""; for (let i = 0; i < 5; i++) { try { if (i === 1) continue; if (i === 3) break; s += i; } finally { s += "f"; } } return s; });
log("break in finally", function () { let s = ""; while (true) { try { throw 1; } finally { s += "f"; break; } } return s; });
log("two finallys", function () { let s = ""; function f() { for (const x of [1, 2, 3]) { try { try { if (x === 2) return x; } finally { s += "a"; } } finally { s += "b"; } } } return f() + s; });
log("loop inside try", function () { let s = 0; try { for (let i = 0; i < 3; i++) { if (i === 2) break; s += i; } s += 10; } finally { s += 100; } return s; });
log("return keeps its value", function () { let x = 1; function f() { try { return x; } finally { x = 5; } } return f() + "," + x; });
log("return of a variable of its own", function () { let x = 1; try { return x; } finally { x = 5; } });
log("over calls", function () { function g(n) { if (n === 0) throw new RangeError("deep"); return g(n - 1) + 1; } try { g(20); } catch (e) { return e.message; } });
log("over library functions", function () { try { [1, 2, 3].forEach(function (x) { if (x === 2) throw "at " + x; }); } catch (e) { return e; } });
log("catch in a library function", function () { return [1, 2, 3].map(function (x) { try { if (x === 2) throw x; return x; } catch (e) { return "c" + e; } }).join(); });
log("a closure over the error", function () { let f = []; for (let i = 0; i < 3; i++) { try { throw i; } catch (e) { f.push(function () { return e; }); } } return f[0]() + "" + f[1]() + f[2](); });
log("assignment that fails", function () { let x = 1; function bad() { throw 0; } try { x = x + bad(); } catch (e) { } try { x = false || bad(); } catch (e) { } try { x = true ? bad() : 2; } catch (e) { } return x; });
log("assignment that fails 2", function () { let x = 1, y = 0; function bad() { throw 0; } try { x = y || bad(); } catch (e) { } try { x = (y, bad()); } catch (e) { } try { x += bad(); } catch (e) { } return x; });
log("a pattern in catch", function () { try { throw { a: 1, b: 2 }; } catch ({ a, b }) { return a + b; } });
log("many", function () { let n = 0; for (let i = 0; i < 1000; i++) { try { if (i % 3 === 0) throw i; n++; } catch (e) { n += 2; } } return n; });
// ---- errors of the engine ----
log("undefined.x", function () { let u; return u.x; });
log("null.x = 1", function () { let u = null; u.x = 1; });
log("null[0]", function () { let u = null; return u[0]; });
log("call undefined", function () { let u = {}; try { u.foo(); } catch (e) { return e.name; } });
log("a name that is not there", function () { return nowhere; });
log("a constant", function () { const c = 1; c = 2; });
log("before its declaration", function () { try { return f(); } catch (e) { return e.name; } let x = 1; function f() { return x; } });
log("class without new", function () { class A { constructor() { } } A(); });
log("too deep", function () { function f() { return f() + 1; } try { f(); } catch (e) { return e.name + ": " + e.message; } });
log("too deep in the library", function () { function f() { [1].forEach(f); } try { f(); } catch (e) { return e.name; } });
log("too deep in toString", function () { const o = { toString: function () { return "" + o; } }; try { return "" + o; } catch (e) { return e.name; } });
log("after too deep", function () { let n = 0; function f() { n++; f(); } try { f(); } catch (e) { n = 0; } return n + 1; });
log("no primitive", function () { return "" + { toString: function () { return {}; }, valueOf: function () { return {}; } }; });
log("error as text", function () { return "" + new RangeError("r") + new Error() + new Error("m"); });
log("error in fields", function () { const e = new TypeError("t"); return e.name + e.message + (e instanceof TypeError) + (e instanceof Error) + (e instanceof RangeError) + Object.keys(e).length; });
// ---- conversions that call a script ----
log("valueOf", function () { const o = { valueOf: function () { return 7; } }; return (o + 1) + "," + o * 2 + "," + (o < 8) + "," + (o == 7) + "," + (o | 8) + "," + -o + "," + (o + "x"); });
log("valueOf throws", function () { const o = { valueOf: function () { throw "v"; } }; let s = ""; try { s += o + 1; } catch (e) { s += e; } try { s += o < 1; } catch (e) { s += e; } try { s += o & 1; } catch (e) { s += e; } try { if (o == 1) s += 1; } catch (e) { s += e; } return s; });
log("toString in keys", function () { const o = {}; o[{ toString: function () { return "k"; } }] = 3; return o.k; });
log("toString in join", function () { return [1, { toString: function () { return "t"; } }, [2, 3]].join("-"); });
log("counter as an object", function () { let s = 0; const n = { valueOf: function () { return 3; } }; for (let i = 0; i < n; i++) s += i; return s; });
// ---- typeof, in, instanceof, delete, void ----
log("typeof", function () { return typeof 1 + typeof "a" + typeof true + typeof undefined + typeof null + typeof {} + typeof [] + typeof function () { }; });
log("in", function () { const o = { a: undefined }, p = Object.create(o); return ("a" in o) + "," + ("b" in o) + "," + ("a" in p) + "," + (0 in [1]) + "," + (1 in [1]) + "," + ("length" in [1]); });
log("in a number", function () { return "a" in 5; });
log("instanceof", function () { class A { } const a = new A(); return (a instanceof A) + "," + ({} instanceof A) + "," + (a instanceof Object) + "," + (5 instanceof A) + "," + ([] instanceof Array) + "," + (function () { } instanceof Object); });
log("instanceof something else", function () { return {} instanceof 5; });
log("delete", function () { const o = { a: 1, b: 2, c: 3 }; delete o.b; o.b = 4; return Object.keys(o).join() + o.b + (delete o.zz); });
log("delete an element", function () { const a = [1, 2, 3]; delete a[1]; return a.join() + a.length + (1 in a); });
log("void", function () { return void 5; });
log("comma", function () { let x = 1; return (x = 2, x + 1); });
log("== as a value", function () { return (1 == "1") + "," + (null == undefined) + "," + (null == 0) + "," + (1 != "1"); });
// ---- caches and prototypes that change ----
function P() { this.own = 1; }
P.prototype.get = function () { return this.x; };
P.prototype.x = "proto";
function readX(o) { return o.x; }
function writeX(o, v) { o.x = v; }
log("read from the prototype", function () { const p = new P(); let s = ""; for (let i = 0; i < 3; i++) s += readX(p); P.prototype.x = "new"; return s + readX(p); });
log("a nearer prototype gets the name", function () {
  const a = { x: "far" }, b = Object.create(a), c = Object.create(b); let s = "";
  for (let i = 0; i < 3; i++) s += readX(c);
  b.x = "near"; return s + readX(c);
});
log("a name that was missing", function () { const a = {}, b = Object.create(a), c = Object.create(b); let s = ""; for (let i = 0; i < 3; i++) s += readX(c) + " "; a.x = "there"; return s + readX(c); });
log("delete on a prototype", function () { const a = { x: "far" }, b = Object.create(a); b.x = "near"; const c = Object.create(b); let s = ""; for (let i = 0; i < 3; i++) s += readX(c); delete b.x; return s + readX(c); });
log("an object becomes a prototype", function () {
  const a = { x: "a" }, b = { y: 1 }, c = Object.create(b); let s = "";
  for (let i = 0; i < 3; i++) s += readX(c);
  Object.setPrototypeOf(b, a); s += readX(c); Object.setPrototypeOf(b, { x: "other" }); return s + readX(c);
});
log("the prototype of an object changes", function () { const c = Object.create({ x: 1 }); let s = ""; for (let i = 0; i < 3; i++) s += readX(c); Object.setPrototypeOf(c, { x: 2 }); s += readX(c); Object.setPrototypeOf(c, null); return s + readX(c); });
log("a cycle", function () { const a = {}, b = Object.create(a); Object.setPrototypeOf(a, b); });
log("a value becomes a getter", function () { const a = { x: 1 }, c = Object.create(a); let s = ""; for (let i = 0; i < 3; i++) s += readX(c); Object.defineProperty(a, "x", { get: function () { return "got"; } }); return s + readX(c) + readX(a); });
log("a getter becomes a value", function () { const a = {}; Object.defineProperty(a, "x", { get: function () { return "got"; }, configurable: true }); const c = Object.create(a); let s = readX(c); Object.defineProperty(a, "x", { value: 5 }); return s + readX(c); });
log("adding, then a setter in the prototype", function () {
  const a = {}; let s = "";
  for (let i = 0; i < 3; i++) { const c = Object.create(a); writeX(c, i); s += c.x; }
  Object.defineProperty(a, "x", { set: function (v) { s += "set" + v; }, configurable: true });
  const d = Object.create(a); writeX(d, 9); return s + d.x;
});
log("adding, then read only in the prototype", function () { "use strict"; const a = {}, c = Object.create(a), d = Object.create(a); writeX(c, 1); Object.defineProperty(a, "x", { value: 1, configurable: true }); try { (function () { "use strict"; d.y = 1; })(); } catch (e) { return e.name; } return Object.keys(d).join(); });
log("another prototype for new", function () { function Q() { } const a = new Q(); Q.prototype = { x: "second" }; const b = new Q(); return readX(a) + "," + readX(b); });
log("prototype object of a class gets a method", function () { class A { m() { return 1; } } const a = new A(); let s = ""; for (let i = 0; i < 3; i++) s += a.m(); A.prototype.m = function () { return 2; }; return s + a.m(); });
log("a method of a text", function () { let s = ""; for (let i = 0; i < 3; i++) s += "ab".substring(0, 1); String.prototype.shout = function () { return this + "!"; }; return s + "ab".shout(); });
log("an object as a map", function () {
  const o = Object.create({ x: "proto" }); let s = readX(o) + readX(o);
  for (let i = 0; i < 300; i++) o["k" + i] = i;
  s += readX(o) + readX(o) + o.k0 + o.k299 + o.k300; o.x = "own"; s += readX(o) + readX(o); delete o.x; delete o.k5; s += readX(o) + o.k5 + o.k6 + Object.keys(o).length;
  let n = 0; for (const k of Object.keys(o)) n += o[k]; return s + n;
});
log("many first names", function () { let n = 0; for (let i = 0; i < 1000; i++) { const o = {}; o["k" + i] = i; o.x = 1; n += readX(o) + o["k" + i]; } return n; });
// ---- getters, setters, flags ----
log("getter in a class", function () { class A { constructor() { this.n = 1; } get twice() { return this.n * 2; } set twice(v) { this.n = v / 2; } static get s() { return "st"; } } const a = new A(); a.twice = 10; return a.n + "," + a.twice + "," + A.s + "," + Object.keys(a).join(); });
log("getter in a literal", function () { const o = { a: 1, get b() { return this.a + 1; }, set b(v) { this.a = v; } }; o.b = 5; return o.b + Object.keys(o).join(); });
log("getter throws", function () { const o = { get b() { throw "g"; } }; let s = ""; try { s += o.b; } catch (e) { s += e; } try { o.b(); } catch (e) { s += e; } return s; });
log("getter in a loop", function () { let n = 0; const o = { get b() { return ++n; } }; let s = 0; for (let i = 0; i < 10; i++) s += o.b; return s; });
log("getter grows the stack", function () { function deep(k) { return k === 0 ? 1 : deep(k - 1) + 1; } const o = { get b() { return deep(3000); } }; let x = 1; const y = o.b + x; return y + "," + [o.b, x, o.b].join(); });
log("not enumerable", function () { const o = { a: 1 }; Object.defineProperty(o, "b", { value: 2, enumerable: false }); return Object.keys(o).join() + o.b; });
log("not configurable", function () { const o = {}; Object.defineProperty(o, "b", { value: 2 }); Object.defineProperty(o, "b", { get: function () { return 1; } }); });
log("own", function () { const o = Object.create({ a: 1 }); o.b = 1; return o.hasOwnProperty("a") + "," + o.hasOwnProperty("b"); });
log("call", function () { function f(a, b) { return this.x + a + b; } return f.call({ x: 1 }, 2, 3); });
log("length of an array", function () { const a = [1, 2, 3]; a.length = 1; a[2] = 5; return a.join() + a.length; });
out.join("\n");
