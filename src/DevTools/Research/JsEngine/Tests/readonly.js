// What the errors of a write that cannot be call the object, and delete.
(function () {
const l = [], f = (o, k) => { "use strict"; try { o[k] = 1; l.push("ok"); } catch (e) { l.push(e.message); } }, g = (o, k) => { "use strict"; try { l.push("deleted " + delete o[k]); } catch (e) { l.push(e.message); } };
class K { constructor() { this.a = 1; } } class S { constructor() { this.a = 1; } toString() { return "mine"; } } class T { constructor() { this.a = 1; } get [Symbol.toStringTag]() { return "tag"; } } class U { constructor() { this.a = 1; this[Symbol.toStringTag] = "own"; } toString() { return "mine"; } }
const make = [() => ({ a: 1 }), () => [1], () => new K, () => new S, () => new T, () => new U, () => Object.assign(new Date(0), { a: 1 }), () => Object.assign(/x/, { a: 1 }), () => Object.assign(new Error("m"), { a: 1 }), () => Object.assign(new RangeError, { a: 1 }), () => Object.assign(new Number(5), { a: 1 }), () => Object.assign(function foo() { }, { a: 1 }), () => Object.assign(new Map, { a: 1 }), () => Object.assign(Object.create(null), { a: 1 }), () => Object.assign(Object(true), { a: 1 }), () => Object.assign(Object(Symbol("q")), { a: 1 }), () => Object.assign(class A { }, { a: 1 }), () => Object.assign(Promise.resolve(), { a: 1 }), () => Object.assign(Object("s"), { a: 1 })];
for (const m of make) { f(Object.freeze(m()), "a"); g(Object.freeze(m()), "a"); f(Object.freeze(m()), "new"); }
for (const v of ["ab", 5, true, 5n]) { f(v, 0); f(v, "length"); f(v, "x"); g(v, 0); g(v, "length"); g(v, "x"); g(v, 7); }
f(null, "a"); g(undefined, "a"); f({ get a() { return 1; } }, "a"); f(new Date(0), "constructor"); l.push(new Function("return [delete 'ab'[0], delete 'ab'.length, delete 'ab'[7]]")().join());
class B { } l.push(...[class A { }, class A2 { constructor() { } x() { } }, class extends B { y = 1 }, class C extends B { #x() { } }, class { static z = 1 }].map(String));
return l.join("\n");
})()
