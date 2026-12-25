// Object, Function, Reflect, Boolean: what check.sh compares with Node, line by line. The value is one text.
let out = [];
function show(v) {
  if (typeof v === "string") return "'" + v + "'";
  if (typeof v === "symbol") return v.toString();
  if (typeof v === "function") return "function " + v.name + "/" + v.length;
  if (typeof v !== "object" || v === null) return Object.is(v, -0) ? "-0" : String(v);
  let s = "", d = Object.getOwnPropertyDescriptors(v);
  Reflect.ownKeys(v).forEach(function (k) {
    const p = d[k];
    s += (s ? ", " : "") + String(k) + (p.writable === false ? "!w" : "") + (p.enumerable ? "" : "!e") + (p.configurable ? "" : "!c") + ":" + ("value" in p ? show(p.value) : (p.get ? "get" : "") + (p.set ? "set" : ""));
  });
  return (Array.isArray(v) ? "[" : "{") + s + (Array.isArray(v) ? "]" : "}") + (Object.isExtensible(v) ? "" : "!x");
}
function log(name, f) {
  let r;
  try { r = show(f()); } catch (e) { r = "threw " + e.name + ": " + e.message; }
  out.push(name + ": " + r);
}
const sym = Symbol("s");
function sample() { return { b: 1, a: 2, 2: "two", 1: "one", [sym]: 3, get g() { return this.b + 10; } }; }
// ---- keys and values ----
log("keys", () => Object.keys(sample()));
log("values", () => Object.values(sample()));
log("entries", () => Object.entries(sample()));
log("keys of a text", () => Object.keys("abc"));
log("entries of a text", () => Object.entries("ab"));
log("keys of a number", () => Object.keys(5));
log("keys of null", () => Object.keys(null));
log("names", () => Object.getOwnPropertyNames([1, 2]));
log("names of a function", () => { const names = []; for (const x of Object.getOwnPropertyNames(function (a, b) { })) if (x !== "arguments" && x !== "caller") names.push(x); return names; });
log("names of an arrow", () => Object.getOwnPropertyNames((a) => 1));
log("symbols", () => Object.getOwnPropertySymbols(sample()));
log("ownKeys", () => Reflect.ownKeys(sample()));
log("values, one deletes the next", () => Object.values({ get a() { delete this.b; return 1; }, b: 2, c: 3 }));
log("assign", () => Object.assign({ x: 1 }, sample(), null, [7, 8], "hi", 5));
log("assign to a getter", () => Object.assign({ get x() { return 1; } }, { x: 2 }));
log("assign calls setters", () => { let s = 0; Object.assign({ set x(v) { s = v; } }, { x: 2 }); return s; });
log("fromEntries", () => Object.fromEntries([["a", 1], ["b", 2], [sym, 3], [1, 4]]));
log("fromEntries of numbers", () => Object.fromEntries([1]));
log("groupBy", () => Object.groupBy([1, 2, 3, 4, 5], (x, k) => x % 2 ? "odd" : k));
log("groupBy has no prototype", () => Object.getPrototypeOf(Object.groupBy([], () => 1)));
log("is", () => [Object.is(NaN, NaN), Object.is(0, -0), Object.is("a", "a"), Object.is({}, {})]);
// ---- defineProperty ----
log("define", () => Object.defineProperty({}, "a", { value: 1 }));
log("define a getter", () => Object.defineProperty({}, "a", { get() { return 5; }, enumerable: true }).a);
log("define again", () => { const o = Object.defineProperty({}, "a", { value: 1 }); return Object.defineProperty(o, "a", { value: 2 }); });
log("define the same again", () => { const o = Object.defineProperty({}, "a", { value: NaN }); return Object.defineProperty(o, "a", { value: NaN }); });
log("writable may go", () => { const o = Object.defineProperty({}, "a", { value: 1, writable: true }); Object.defineProperty(o, "a", { value: 3, writable: false }); return o; });
log("writable may not come", () => { const o = Object.defineProperty({}, "a", { value: 1 }); return Object.defineProperty(o, "a", { writable: true }); });
log("value to getter", () => { const o = { a: 1, b: 2 }; Object.defineProperty(o, "a", { get() { return 9; } }); return o; });
log("getter to value", () => { const o = { get a() { return 1; }, b: 2 }; Object.defineProperty(o, "a", { value: 5 }); return o; });
log("half of an accessor", () => { const o = { get a() { return 1; } }; Object.defineProperty(o, "a", { set(v) { } }); return o; });
log("both", () => Object.defineProperty({}, "a", { get() { }, value: 1 }));
log("a getter that is none", () => Object.defineProperty({}, "a", { get: 5 }));
log("a descriptor that is none", () => Object.defineProperty({}, "a", 5));
log("on a number", () => Object.defineProperty(5, "a", {}));
log("an inherited descriptor", () => Object.defineProperty({}, "a", Object.create({ value: 4, enumerable: 1 })));
log("defineProperties", () => Object.defineProperties({}, { a: { value: 1, enumerable: true }, [sym]: { value: 2 } }));
log("create with properties", () => Object.create({ z: 1 }, { a: { value: 1 } }));
log("create null", () => Object.getPrototypeOf(Object.create(null)));
log("create 5", () => Object.create(5));
log("descriptor", () => Object.getOwnPropertyDescriptor({ a: 1 }, "a"));
log("descriptor of nothing", () => Object.getOwnPropertyDescriptor({ a: 1 }, "b"));
log("descriptor of a text", () => Object.getOwnPropertyDescriptor("abc", 1));
log("descriptor of length", () => Object.getOwnPropertyDescriptor([1, 2], "length"));
// ---- elements ----
log("define an element", () => Object.defineProperty([1, 2, 3], 1, { value: 5, enumerable: false }));
log("an element with a getter", () => { const a = [1, 2, 3]; Object.defineProperty(a, 1, { get() { return this.length * 10; } }); return a[1]; });
log("an element with a setter", () => { let got; const a = [1, 2, 3]; Object.defineProperty(a, 0, { set(v) { got = v; } }); a[0] = 7; return got; });
log("behind the end", () => Object.defineProperty([1], 3, { value: 5, writable: false }));
log("a fixed element", () => { "use strict"; const a = Object.defineProperty([1, 2], 0, { writable: false }); a[0] = 5; return a; });
log("a fixed element, not strict", () => { const a = Object.defineProperty([1, 2], 0, { writable: false }); a[0] = 5; a[1] = 6; return a; });
log("length stops at a fixed one", () => { const a = [1, 2, 3, 4]; Object.defineProperty(a, 1, { configurable: false }); a.length = 0; return a; });
log("a fixed length", () => { const a = Object.defineProperty([1, 2], "length", { writable: false }); a[2] = 3; return a; });
log("a fixed length and push", () => { const a = Object.defineProperty([1, 2], "length", { writable: false }); try { a.push(3); } catch (e) { return [e.name, a]; } });
log("length by descriptor", () => Object.defineProperty([1, 2, 3], "length", { value: 1 }));
log("a bad length", () => Object.defineProperty([1, 2, 3], "length", { value: -1 }));
log("delete a fixed one", () => { const a = Object.defineProperty([1, 2], 0, { configurable: false }); return [delete a[0], delete a[1], a]; });
log("Object.keys skips", () => Object.keys(Object.defineProperty([1, 2, 3], 1, { enumerable: false })));
log("for-in skips", () => { let s = ""; for (const k in Object.defineProperty([1, 2, 3], 1, { enumerable: false })) s += k; return s; });
log("for-in has getters", () => { let s = ""; for (const k in Object.defineProperty([1, 2, 3], 1, { get() { return 1; } })) s += k; return s; });
log("elements of an object", () => Object.defineProperty({ 0: "a", x: 1 }, 1, { value: "b" }));
log("in", () => { const a = Object.defineProperty([1], 1, { get() { } }); return [0 in a, 1 in a, 2 in a]; });
log("a setter in the prototype", () => { let got; const p = Object.defineProperty({}, 3, { set(v) { got = v; } }), o = Object.create(p); o[3] = 8; return [got, o]; });
log("a fixed one in the prototype", () => { const o = Object.create(Object.freeze(["a"])); o[0] = 8; o[1] = 9; return o; });
log("a getter with a number in a literal", () => { const o = { get 5() { return "five"; }, 6: 6 }; return [o[5], o]; });
log("a getter with a number in a class", () => { class C { get 5() { return "five"; } static 7() { return 7; } } return [new C()[5], C[7]()]; });
// ---- freeze, seal, preventExtensions ----
log("freeze", () => Object.freeze(sample()));
log("freeze an array", () => Object.freeze([1, [2], , 4]));
log("write to a frozen one", () => { "use strict"; Object.freeze({ a: 1 }).a = 2; });
log("add to a frozen one", () => { "use strict"; Object.freeze({ a: 1 }).b = 2; });
log("delete from a frozen one", () => { "use strict"; delete Object.freeze({ a: 1 }).a; });
log("write to a frozen array", () => { "use strict"; Object.freeze([1])[0] = 2; });
log("write to a frozen array, not strict", () => { const a = Object.freeze([1, 2]); a[0] = 5; a[2] = 6; a.length = 0; return a; });
log("push to a frozen array", () => { Object.freeze([1]).push(2); });
log("read a frozen array", () => { const a = Object.freeze([1, 2, 3]); let s = 0; for (let i = 0; i < a.length; i++) s += a[i]; for (const x of a) s += x; return s + a.map((x) => x * 2).join(); });
log("seal", () => { const o = Object.seal({ a: 1 }); o.a = 2; o.b = 3; return [delete o.a, o]; });
log("seal an array", () => { const o = Object.seal([1, , 3]); o[0] = 2; o[1] = 3; return o; });
log("preventExtensions", () => { const o = Object.preventExtensions({ a: 1 }); o.b = 2; delete o.a; o.a = 5; return o; });
log("preventExtensions of an array", () => { const a = Object.preventExtensions([1, , 3]); a[1] = 2; a[0] = 7; a[3] = 4; return a; });
log("states", () => [Object.isFrozen({}), Object.isFrozen(5), Object.isFrozen(Object.freeze([1])), Object.isSealed(Object.freeze({ a: 1 })), Object.isFrozen(Object.seal({ a: 1 })), Object.isFrozen(Object.preventExtensions({})), Object.isExtensible([])]);
log("a frozen function", () => { const f = Object.freeze(function f(a) { }); f.x = 1; return [f.x, Object.isFrozen(f)]; });
log("a field on a closed object", () => { class A { constructor() { Object.preventExtensions(this); } } class B extends A { x = 1; } new B(); });
// ---- prototypes ----
log("setPrototypeOf", () => { const o = Object.setPrototypeOf({ a: 1 }, { b: 2 }); return [o.b, o]; });
log("a cycle", () => { const a = {}, b = Object.create(a); Object.setPrototypeOf(a, b); });
log("a closed one", () => Object.setPrototypeOf(Object.preventExtensions({}), {}));
log("Object.prototype", () => Object.setPrototypeOf(Object.prototype, {}));
log("setPrototypeOf null", () => Object.setPrototypeOf(null, {}));
log("setPrototypeOf to 5", () => Object.setPrototypeOf({}, 5));
log("__proto__", () => { const p = { a: 1 }, o = {}; o.__proto__ = p; return [o.a, o.__proto__ === p, "x".__proto__ === String.prototype, Object.keys(o).length]; });
log("isPrototypeOf", () => { const p = {}; return [p.isPrototypeOf(Object.create(p)), p.isPrototypeOf({}), p.isPrototypeOf(5)]; });
log("own ones", () => { const o = Object.create({ a: 1 }); o.b = 2; return [o.hasOwnProperty("a"), o.hasOwnProperty("b"), Object.hasOwn(o, "b"), Object.hasOwn([1], 0), Object.hasOwn([1], "length"), Object.hasOwn("ab", 1)]; });
log("propertyIsEnumerable", () => [[1].propertyIsEnumerable(0), [1].propertyIsEnumerable("length"), ({ a: 1 }).propertyIsEnumerable("a")]);
log("toString", () => [{}, [], null, undefined, 5, "a", true, function () { }, /a/, new Error("x"), { [Symbol.toStringTag]: "T" }, { [Symbol.toStringTag]: 5 }].map((x) => Object.prototype.toString.call(x)).join());
log("toLocaleString", () => ({ toString() { return "mine"; } }).toLocaleString());
log("define a getter the old way", () => { const o = {}; o.__defineGetter__("a", () => 5); o.__defineSetter__("a", (v) => { }); return [o.a, o, typeof o.__lookupGetter__("a"), o.__lookupSetter__("b")]; });
// ---- Object(value) and Boolean ----
log("Object of a text", () => { const s = Object("abc"); return [typeof s, s.length, s[1], s instanceof String, Object.keys(s), Object.getOwnPropertyNames(s)]; });
log("Object of a number", () => { const s = Object(5); return [typeof s, s.valueOf(), s + 1]; });
log("Object of an object", () => { const o = {}; return Object(o) === o; });
log("Object of nothing", () => [Object(), Object(null), new Object(undefined)]);
log("Boolean", () => [Boolean(""), Boolean("a"), Boolean([]), new Boolean(false) ? 1 : 2, new Boolean(false).valueOf(), new Boolean(1).toString(), true.toString(), String(new Boolean(true))]);
log("a class extends Object", () => { class A extends Object { constructor() { super(5); this.a = 1; } } return [new A(), new A() instanceof A]; });
// ---- functions ----
function sum(a, b, c) { return this + ":" + a + b + c + "/" + arguments.length; }
log("call", () => sum.call("t", 1, 2));
log("apply", () => sum.apply("t", [1, 2, 3, 4]));
log("apply with holes", () => sum.apply("t", [1, , 3]));
log("apply with something like an array", () => sum.apply("t", { length: 2, 0: "x", 1: "y" }));
log("apply without", () => sum.apply("t"));
log("apply with 5", () => sum.apply("t", 5));
log("apply many", () => { const a = []; for (let k = 0; k < 5000; k++) a.push(k); return (function () { return arguments.length + arguments[4999]; }).apply(null, a); });
log("bind", () => { const f = sum.bind("t", 1); return [f(2, 3), f, Object.getOwnPropertyNames(f)]; });
log("bind twice", () => sum.bind("t", 1).bind("u", 2)(3));
log("bind a class", () => { class P { constructor(x, y) { this.x = x; this.y = y; this.t = new.target === P; } } const B = P.bind(null, 1); const p = new B(2); return [p, p instanceof P, p instanceof B]; });
log("extends a bound one", () => { class P { constructor(x) { this.x = x; } } class Q extends Object.assign(P.bind(null, 1), { prototype: P.prototype }) { } return [new Q(), new Q() instanceof Q]; });
log("bind of 5", () => Function.prototype.bind.call(5));
log("the length of a bound one", () => [sum.bind(0, 1, 2, 3, 4).length, Object.defineProperty(function () { }, "length", { value: 2.7 }).bind().length, Object.defineProperty(function () { }, "name", { value: 5 }).bind().name]);
log("uncurried", () => Function.prototype.call.bind(Array.prototype.join)([1, 2], "-"));
log("new Function", () => [new Function("a", "b", "return a * b")(3, 4), Function("return this === undefined || typeof this")(), new Function().name, String(new Function("a,b", "c", "return 1"))]);
log("new Function that is wrong", () => { try { new Function("a", "return }"); } catch (e) { return e.name; } });
log("new Function with a trick", () => { try { new Function("/*", "*/){"); } catch (e) { return e.name; } });
log("hasInstance", () => [Function.prototype[Symbol.hasInstance].call(Array, []), Function.prototype[Symbol.hasInstance].call(5, [])]);
log("own hasInstance", () => { class Even { static [Symbol.hasInstance](n) { return n % 2 === 0; } } return [2 instanceof Even, 3 instanceof Even]; });
log("caller", () => { const d = Object.getOwnPropertyDescriptor(Function.prototype, "caller"); try { d.get(); } catch (e) { return [e.name, d.get === d.set, d.enumerable, Object.isFrozen(d.get)]; } });
log("toString of 5", () => Function.prototype.toString.call({}));
// ---- Reflect ----
log("Reflect.apply", () => Reflect.apply(sum, "t", [1, 2, 3]));
log("Reflect.apply without a list", () => Reflect.apply(sum, "t"));
log("Reflect.construct", () => { class A { constructor(x) { this.x = x; this.n = new.target.name; } } class B { } const o = Reflect.construct(A, [5], B); return [o, o instanceof B, o instanceof A]; });
log("Reflect.construct a library class", () => { class E { } const e = Reflect.construct(Error, ["m"], E); return [e.message, e instanceof E, e instanceof Error]; });
log("Reflect.construct a method", () => { try { Reflect.construct({ m() { } }.m, []); } catch (e) { return e.name; } });
log("Reflect.defineProperty", () => { const o = Object.freeze({ a: 1 }); return [Reflect.defineProperty(o, "a", { value: 2 }), Reflect.defineProperty(o, "a", { value: 1 }), Reflect.defineProperty({}, "a", {})]; });
log("Reflect.deleteProperty", () => { const o = Object.freeze({ a: 1 }); return [Reflect.deleteProperty(o, "a"), Reflect.deleteProperty(o, "b"), Reflect.deleteProperty({ a: 1 }, "a"), Reflect.deleteProperty(Object.freeze([1]), 0)]; });
log("Reflect.get", () => { const o = { get a() { return this.b; }, b: 1 }; return [Reflect.get(o, "a"), Reflect.get(o, "a", { b: 2 }), Reflect.get([5], 0), Reflect.get({}, "x")]; });
log("Reflect.set", () => { const o = { set a(v) { this.b = v; }, b: 1 }, r = {}; return [Reflect.set(o, "a", 5), o.b, Reflect.set(o, "a", 6, r), r, Reflect.set(o, "c", 7, r), r, Reflect.set(Object.freeze({ a: 1 }), "a", 2), Reflect.set({ get a() { return 1; } }, "a", 2), Reflect.set({}, "a", 1, 5)]; });
log("Reflect.set on a prototype that is fixed", () => { const p = Object.freeze({ a: 1 }), o = Object.create(p); return [Reflect.set(o, "a", 2), o]; });
log("Reflect.setPrototypeOf", () => { const a = {}, b = Object.create(a); return [Reflect.setPrototypeOf(a, b), Reflect.setPrototypeOf(a, null), Reflect.setPrototypeOf(Object.freeze({}), a), Reflect.getPrototypeOf(b) === a]; });
log("Reflect.has", () => [Reflect.has({ a: 1 }, "a"), Reflect.has([1], 0), Reflect.has({}, "toString"), Reflect.has({}, "x")]);
log("Reflect and closed objects", () => { const o = {}; return [Reflect.isExtensible(o), Reflect.preventExtensions(o), Reflect.isExtensible(o), String(Reflect)]; });
log("Reflect of 5", () => Reflect.ownKeys(5));
log("Reflect.construct with a getter for the prototype", () => {
  const t = (function () { }).bind(), p = {}; Object.defineProperty(t, "prototype", { get() { return p; } }); class A { constructor() { this.a = 1; } }
  const o = Reflect.construct(A, [], t), e = Reflect.construct(Error, ["m"], t); return [o, Object.getPrototypeOf(o) === p, Object.getPrototypeOf(e) === p];
});
log("Reflect.construct with a getter that throws", () => { const t = (function () { }).bind(); Object.defineProperty(t, "prototype", { get() { throw new RangeError("no"); } }); return Reflect.construct(class { }, [], t); });
log("fromEntries closes its iterator", () => { let closed = 0; try { Object.fromEntries({ [Symbol.iterator]() { return { next() { return { value: 5, done: false }; }, return() { closed++; return {}; } }; } }); } catch (e) { return [e.name, closed]; } });
log("groupBy of a generator", () => Object.groupBy((function* () { yield 1; yield 2; yield 3; })(), (x) => x & 1));
log("a bound function as new.target", () => { let t; function A() { t = new.target; } const B = A.bind(), C = B.bind(); const c = Reflect.construct(C, [], B); return [t === A, Object.getPrototypeOf(c) === A.prototype]; });
log("Boolean.prototype", () => [Boolean.prototype.valueOf(), Object.prototype.toString.call(Boolean.prototype)]);
const top = this;
log("this at the top", () => top === globalThis);
// ---- the caches of the loop see all of it ----
log("a field frozen in a loop", () => { const o = { a: 0 }; for (let i = 0; i < 6; i++) { if (i === 3) Object.freeze(o); o.a = i; } return o; });
log("an element frozen in a loop", () => { const o = [0]; for (let i = 0; i < 6; i++) { if (i === 3) Object.freeze(o); o[0] = i; } return o; });
log("a prototype changed in a loop", () => { let s = ""; const p = { f() { return 1; } }, o = Object.create(p); for (let i = 0; i < 6; i++) { if (i === 3) Object.defineProperty(p, "f", { get() { return () => 2; } }); if (i === 5) Object.setPrototypeOf(o, { f: () => 3 }); s += o.f(); } return s; });
log("new after freezing the prototype", () => { class A { } Object.freeze(A.prototype); const a = new A(); a.x = 1; a.toString = 5; return a; });
log("a symbol from an object", () => { const w = { [Symbol.toPrimitive]() { return sym; } }; return [Object.hasOwn({ [sym]: 1 }, w), ({ [sym]: 4 })[w]]; });
out.join("\n");
