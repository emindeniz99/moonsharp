// instanceof, where the engine remembers what a class was asked before.
class Base { constructor() { this.a = 1; } }
class Heir extends Base { }
class Other { }
function Old() { }
const all = [new Base(), new Heir(), new Other(), new Old(), [], new Map(), new Error("x"), new TypeError("y"), null, undefined, 1, "s", Symbol("t"), () => 1, Object.create(null)];
const types = [Base, Heir, Other, Old, Object, Array, Map, Error, TypeError, Function];
const ask = () => all.map(v => types.map(t => v instanceof t ? 1 : 0).join("")).join(" ");
console.log(ask());
console.log(ask() === ask());
// Another prototype of a function, of an object and of a class.
const old = all[3];
Old.prototype = { };
console.log(old instanceof Old, new Old() instanceof Old);
Old.prototype = 5;
try { console.log(old instanceof Old); } catch (e) { console.log(e.name + ": " + e.message); }
Old.prototype = Base.prototype;
console.log(old instanceof Old, all[0] instanceof Old, all[1] instanceof Old);
Object.setPrototypeOf(all[2], Heir.prototype);
console.log(ask());
Object.setPrototypeOf(Heir.prototype, Other.prototype);
console.log(ask());
// Symbol.hasInstance that comes later: in the class, in its base, in a getter.
Object.defineProperty(Other, Symbol.hasInstance, { value: v => v === 1, configurable: true });
console.log(ask());
delete Other[Symbol.hasInstance];
console.log(ask());
Object.defineProperty(Base, Symbol.hasInstance, { get() { return v => v === "s"; }, configurable: true });
console.log(ask());
delete Base[Symbol.hasInstance];
console.log(ask());
const Bound = Heir.bind(null);
console.log(all[1] instanceof Bound, all[1] instanceof Bound, all[4] instanceof Bound);
Bound.prototype = Array.prototype;
console.log(all[1] instanceof Bound, all[4] instanceof Bound);
for (const f of [() => 1, {}, 5, null, Math.max, new (class { m() { } })().m])
  for (let k = 0; k < 2; k++)
    try { console.log(all[0] instanceof f); } catch (e) { console.log(e.name + ": " + e.message); }
// A Symbol.hasInstance that has no value at first, and one of a base.
class Later { static [Symbol.hasInstance] = undefined; } class Under extends Later { }
const later = [new Later(), new Under()], both = () => [later[0] instanceof Later, later[1] instanceof Under, later[0] instanceof Under, 5 instanceof Under].join();
console.log(both(), both()); Later[Symbol.hasInstance] = v => v === 5; console.log(both()); Later[Symbol.hasInstance] = undefined; console.log(both());
class Alone { static [Symbol.hasInstance] = undefined; } const alone = new Alone(), is = () => alone instanceof Alone;
console.log(is(), is()); Alone[Symbol.hasInstance] = () => false; console.log(is()); Alone[Symbol.hasInstance] = undefined; console.log(is());
let given; class Asked { static get [Symbol.hasInstance]() { return given; } } class AskedToo extends Asked { } const asked = new AskedToo(), says = () => [asked instanceof Asked, asked instanceof AskedToo].join();
console.log(says(), says()); given = () => false; console.log(says()); given = undefined; console.log(says());
// Last: from the first Proxy on the engine asks each time.
const seen = [];
const P = new Proxy(Heir, { get(t, k) { seen.push(String(k)); return t[k]; } });
console.log(all[1] instanceof P, all[1] instanceof Heir, seen.join());
console.log(new Proxy({}, { getPrototypeOf() { seen.push("proto"); return Base.prototype; } }) instanceof Base, seen.join());
console.log(ask());
