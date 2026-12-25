// Each group here stands for a fault that the other tests did not notice when faults/check.py planted it.
(function () {
  const out = [], show = v => out.push(typeof v === "string" ? v : JSON.stringify(v, (k, x) => x === undefined ? "undefined" : x));
  const attempt = f => { try { return f(); } catch (e) { return e.name; } };

  // The stack grows while an instruction waits for what it called: each case makes it grow once more.
  let need = 512;
  const none = function () { return 7; };
  const grow = () => { need *= 2; return none.apply(null, { length: need }); };
  const get = { get x() { return grow(); } }, byName = "x", number = { valueOf: grow }, text = { toString: () => "t" + grow() };
  function field(a, b) { const c = get.x; return [a, b, c, a + b]; }
  function element(a, b) { const c = get[byName]; return [a, b, c, a + b]; }
  function plus(a, b) { const c = number + a; return [a, b, c, a + b]; }
  function less(a, b) { const c = number < b; return [a, b, c, a + b]; }
  function template(a, b) { const c = `${a}${text}${b}`; return [a, b, c, a + b]; }
  function bits(a, b) { const c = number | a; return [a, b, c, a + b]; }
  function pattern(a, b) { const { x: c, y: d = grow() } = get; return [a, b, c, d, a + b]; }
  for (const f of [field, element, plus, less, template, bits]) show([f.name, f(1, 2)]);
  need = 30000;
  for (const f of [pattern]) show([f.name, f(1, 2)]);

  // A parameter that a var writes, in a function that was made before.
  function written(a) { const g = () => a; var a = 5; return [g(), a]; }
  function writtenLater(a) { const g = () => a; if (a) { var a; } return [g(), a]; }
  function counted(a) { const g = () => a; for (var a = 0; a < 3; a++); return g(); }
  show([written(1), writtenLater(1), counted(1)]);

  // Only the first call of the two functions of a promise asks anything.
  const later = [];
  new Promise((resolve, reject) => { reject(1); resolve({ get then() { later.push("asked"); } }); }).catch(e => later.push("caught " + e));
  new Promise((resolve, reject) => { resolve({ then(good) { later.push("then"); good(2); } }); reject(3); }).then(v => later.push("got " + v), e => later.push("lost " + e));

  // What a trap may say.
  "use strict";
  const fixed = {};
  Object.defineProperty(fixed, "getOnly", { get() { return 1; } });
  Object.defineProperty(fixed, "both", { get() { return 1; }, set(v) { } });
  Object.defineProperty(fixed, "value", { value: 1 });
  Object.defineProperty(fixed, "nan", { value: NaN });
  const yes = new Proxy(fixed, { set: () => true, deleteProperty: () => true });
  show(["getOnly", "both", "value", "nan", "other"].map(k => attempt(() => Reflect.set(yes, k, 2))));
  show([attempt(() => Reflect.set(yes, "value", 1)), attempt(() => Reflect.set(yes, "nan", NaN))]);
  const closed = Object.preventExtensions({ a: 1, b: 2 });
  show([attempt(() => Reflect.deleteProperty(new Proxy(closed, { deleteProperty: () => true }), "a")), attempt(() => Reflect.deleteProperty(new Proxy(closed, { deleteProperty: () => true }), "c")),
    attempt(() => Reflect.deleteProperty(yes, "value")), attempt(() => Reflect.deleteProperty(new Proxy({ a: 1 }, { deleteProperty: () => true }), "a"))]);

  // The arguments of splice make the array shorter.
  for (const [length, start, count] of [[1, 0, 1], [0, 0, 2], [2, 1, 3], [3, 3, 1], [1, 2, 2]]) {
    const a = [1, 2, 3, 4, 5], gone = a.splice({ valueOf() { a.length = length; return start; } }, count, "n");
    show([a.length, Object.keys(a), a, gone.length, Object.keys(gone), gone]);
    const b = [1, 2, 3, 4, 5], lost = b.splice(start, { valueOf() { b.length = length; return count; } });
    show([b.length, Object.keys(b), lost.length, Object.keys(lost)]);
  }

  // Groups that stand in (?!..) have no text after it.
  for (const r of [/(?!(a)(b))x|ab/, /(?!(a))x|a/, /(z)?(?:(?!(a)(b)c)y|a(b))/, /(a)(?!(b)(c))|abc/, /(?:(?!(a)b)|(a))b?/, /(?:(a)|b)(?!(\1))c|./]) show([String(r), r.exec("abc")]);

  // A place in an array that is not whole, in an array that has something there.
  function at(a, k) { return a[k]; }
  show([at([1, 2, 3], 1.5), at([1, 2, 3], -0), at([1, 2, 3], -1), at([1, 2, 3], 4294967297), at([1, 2, 3], NaN)]);

  // delete with ?.
  const o = { a: { b: 1, c: { d: 2 } }, f() { return this.a; } };
  const n = null;
  show([delete n?.a, delete n?.a.b.c, delete n?.[show("not run")], delete o?.a.c.d, delete o.f?.().b, delete (o?.a)?.c, delete o.g?.(), o]);

  // async is a name too.
  const async = (...all) => all;
  show([async(1, ...[2, 3]), async(...[1], 2, ...[3]), async(...[1],), async()]);

  // The class of the array that splice makes sees the length as the arguments left it.
  class Seen extends Array { static get [Symbol.species]() { show(["length", seen.length]); return Array; } }
  const seen = Seen.from([1, 2, 3, 4]);
  show([seen.splice({ valueOf() { seen.length = 1; return 0; } }, 2), seen.length, Object.keys(seen)]);
  return () => out.concat(later).join("\n");
})()
