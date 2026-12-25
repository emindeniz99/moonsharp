// `arguments` that needs no object, and f.call and f.apply(x, arguments) that are calls of f: what a script can see of them is as before.
(function () {
  const out = [], caught = f => { try { return f(); } catch (e) { return e.name + ": " + e.message; } };
  const show = v => typeof v === "function" ? "function " + v.name : typeof v === "symbol" ? String(v) : v === undefined ? "undefined" : typeof v === "object" && v && v.toString === Object.prototype.toString && Object.prototype.toString.call(v) === "[object Arguments]" ? "arguments" + JSON.stringify([...v]) : Object.is(v, -0) ? "-0" : JSON.stringify(v);
  const log = (name, ...v) => out.push(name + ": " + v.map(show).join(" "));
  const Global = (0, eval)("this"); function deepList(n) { return n ? deepList.apply(null, [n - 1, 1]) + 1 : 0; } log("deep list", deepList(3000)); // no call within a call of C#

  // read: fewer, as many and more than the parameters; places that are none
  function read(a, b) { return [arguments.length, arguments[0], arguments[1], arguments[2], arguments[3], a, b]; }
  log("read", read(), read(1), read(1, 2), read(1, 2, 3), read(1, 2, 3, 4, 5));
  function at(k) { return [arguments[k], arguments["1"], arguments[1.5], arguments[-1], arguments[-0], arguments[1e9], arguments["length"], arguments[k + 1], typeof arguments[Symbol.iterator]]; }
  log("at", at(0, "x"), at(1, "x", "y"), at("0"), at("callee")[0] === at, at(null), at(-0), at(NaN), at({ toString: () => "1" }, "y"));
  function sum() { let s = 0; for (let i = 0; i < arguments.length; i++) s += arguments[i]; return s; }
  log("sum", sum(), sum(1), sum(1, 2, 3), sum(...Array(300).fill(2)), sum.apply(null, Array(3000).fill(1)));
  Object.prototype[2] = "from the prototype"; log("prototype", read(1), read(1, 2, undefined)); delete Object.prototype[2];
  log("getter", (() => { let n = 0; Object.defineProperty(Object.prototype, 3, { get() { n++; return this.length; }, configurable: true }); const r = read(1); delete Object.prototype[3]; return [r, n]; })());
  function nested(a) { function inner() { return arguments[0] + arguments.length; } return inner(5, 6) + arguments[1] + inner(a); } log("nested", nested(1, 2));
  function deep(n) { return n === 0 ? arguments.length : deep(n - 1, ...Array(n).fill(0)) + arguments.length; } log("deep", deep(20), deep(20, 1));

  // what needs the object after all
  function kept(a) { const k = arguments; a = 9; k[1] = 7; return [k[0], arguments[1], k === arguments]; } log("kept", kept(1, 2));
  function mapped(a) { arguments[0] = 5; return a; } function changed(a) { a = 5; return arguments[0]; } function strict(a) { "use strict"; a = 5; return arguments[0]; } function counted(a) { a++; return [arguments[0], arguments.length]; }
  log("mapped", mapped(1), changed(1), changed(), strict(1), counted(1), counted());
  function inArrow() { return [1, 2].map(k => arguments[k] + arguments.length); } function lateArrow() { return () => arguments[0]; } log("arrow", inArrow(1, 2, 3), lateArrow(4)());
  function deleted(a) { delete arguments[0]; return [arguments[0], arguments.length, a]; } log("deleted", deleted(1, 2)); function added(a) { arguments[0]++; ++arguments[1]; return [arguments[0], arguments[1], a]; } log("added", added(1, 2));
  function own(a) { return [arguments.hasOwnProperty(0), arguments.toString(), Object.keys(arguments), arguments.propertyIsEnumerable("length")]; } log("own", own(1, 2));
  Object.prototype.push2 = function (v) { this[this.length++] = v; return this; }; function pushed() { arguments.push2(8); return [arguments.length, arguments[1]]; } log("this of a call", pushed(1)); delete Object.prototype.push2;
  function given() { return Array.prototype.slice.call(arguments, 1).concat([].map.call(arguments, x => x * 2)); } log("given", given(1, 2, 3)); function shifted() { const s = [].shift.call(arguments); return [s, arguments.length, arguments[0]]; } log("shifted", shifted(1, 2));
  function parts() { const [x, y = 5] = arguments; let all = ""; for (const v of arguments) all += v; for (const k in arguments) all += k; return [x, y, all, Math.max(...arguments), JSON.stringify(arguments)]; } log("parts", parts(1), parts(3, 4));
  function named(arguments) { return arguments; } function variable() { var arguments; return arguments.length; } function variable2() { var arguments = 3; return arguments; } function inner() { function arguments() { } return typeof arguments; } log("named", named(1), variable(1, 2), variable2(1), inner());
  function twice(a, a) { return [a, arguments[0], arguments[1], arguments.length]; } function hidden(a) { function a() { } return [typeof a, typeof arguments[0]]; } function captured(a) { const f = () => a; return [f(), arguments[0]]; } function moved(a) { const f = () => a++; f(); return [a, arguments[0]]; } log("parameters", twice(1, 2), twice(1), hidden(1), captured(1), moved(1));
  function* gen() { yield arguments.length; yield arguments[1]; } log("generator", [...gen(1, 2)]); function defaults(a = arguments[1], b) { return [a, arguments.length]; } log("defaults", defaults(undefined, 4)); function rest(...r) { return [r.length, arguments.length, arguments[1]]; } log("rest", rest(1, 2));
  class C { constructor() { this.n = arguments.length; } get g() { return arguments.length; } set s(v) { this.n = arguments[0] + arguments.length; } static m() { return arguments[0]; } } const c = new C(1, 2, 3); log("class", c.n, c.g, (c.s = 4, c.n), C.m(6)); class D extends C { constructor() { super(...arguments, 1); } } log("super", new D(1).n);
  function callee() { return arguments.callee === callee; } function strictCallee() { "use strict"; return arguments.callee; } log("callee", callee(), caught(strictCallee).slice(0, 9)); function thrown() { return arguments[0].x; } log("thrown", caught(() => thrown()), caught(() => thrown(null)));

  // f.call and f.apply(x, arguments)
  function target(a, b) { return [this === undefined ? "undefined" : this === Global ? "global" : this, a, b, arguments.length]; } function sloppy(a) { return typeof this + a; }
  function pass() { return target.apply(this, arguments); } function passTo() { return target.apply("x", arguments); } log("apply", pass.call(1), pass.call(1, 2, 3, 4), passTo(), passTo(5), sloppy.call(null, 1), sloppy.call(5, 1), sloppy.call());
  function most() { return Math.max.apply(null, arguments); } function bound() { return target.bind(7, 1).apply(null, arguments); } function made() { return Reflect.apply.apply(null, arguments); } log("native", most(1, 5, 3), most(), bound(2), made(target, 1, [2]));
  function again(n) { return n > 0 ? again.apply(this, [n - 1].concat([].slice.call(arguments, 1), n)) : arguments.length; } log("again", again(5)); function many() { return sum.apply(null, arguments); } log("many", many(...Array(255).fill(1)), many(...Array(256).fill(1)), many(...Array(257).fill(1)), many(...Array(2000).fill(1)));
  function toNone() { return undefined.apply(this, arguments); } function toOther() { return ({ apply: (x, l) => [x, l.length] }).apply(1, arguments); } function toNumber() { return (5).apply(1, arguments); } function toClass() { return C.apply(this, arguments); } log("wrong", caught(toNone), toOther(1, 2), caught(toNumber), caught(toClass));
  const own2 = function () { return "f"; }; own2.call = () => "own call"; own2.apply = () => "own apply"; function useOwn() { return own2.apply(this, arguments) + own2.call(this); } log("own call", useOwn(), Object.prototype.hasOwnProperty.call(own2, "call"));
  log("call", target.call(), target.call(1), target.call(undefined, 2), target.call({}, 1, 2, 3), Math.max.call(null, 1, 2), [].slice.call("abc", 1), Array.prototype.concat.call([1], 2, [3]), target.call.call(target, 1, 2), Function.prototype.call.apply(target, [1, 2]));
  log("call of none", caught(() => target.call.call(1)), caught(() => ({}).call(1)), caught(() => null.call(1)), caught(() => C.call({})), target?.call(1, 2), caught(() => Object.create(target).call(1)));
  const callIs = Function.prototype.call; Function.prototype.call = function () { return "changed"; }; log("changed", target.call(1)); Function.prototype.call = callIs; log("and back", target.call(1));
  function order() { const l = []; const f = { get call() { l.push("call"); return target.call; } }; caught(() => f.call(l.push("argument"))); ({ get x() { l.push("x"); return target; } }).x.call(l.push("this"), l.push("one")); return l; } log("order", order());
  function Base(a, b) { this.a = a; this.b = b; } function Derived(a) { Base.apply(this, arguments); this.c = arguments.length; } Derived.prototype = Object.create(Base.prototype); log("old classes", new Derived(1, 2, 3), new Derived());
  function grow(n) { return n ? grow.apply(null, [n - 1, 1, 2, 3]) + arguments.length : 0; } log("stack", grow(100), caught(function f() { return f.apply(this, arguments) + 1; })); function endless() { return endless.call(this, arguments[0], arguments.length); } log("endless", caught(() => endless(1, 2)));
  const stack = (function () { return thrower.apply(this, arguments); function thrower() { return new Error("here").stack; } })(1).split("\n").slice(1, 2).map(l => l.trim().split(" ")[1]); log("trace", stack, (function () { return [arguments[0].x.y.z, arguments[1].x, arguments[0].x["y"]]; })({ x: { y: { z: 1 } } }, { x: 2 }));
  { const both = []; new Promise(function () { both.push(arguments.length, typeof arguments[1]); }); new Promise(function f(a) { both.push(f.length, typeof eval("arguments[1]")); }); new Promise((...a) => both.push(a.length)); log("resolve and reject", both); }
  return out.join("\n");
})()
