// What people do wrong every day: the message, its line and its column, against Node.
(function () {
  const out = [];
  const o = { a: 1, f() { return this; }, nested: { list: [1] }, k: "a" }, frozen = Object.freeze({ a: 1 }), list = [1, 2];
  let u, n = null;
  class A { constructor() { this.x = 1; } m() { } static s() { } get only() { return 1; } #p = 1; static read(v) { return v.#p; } static write(v) { v.#p = 2; } }
  class B extends A { constructor() { } }
  class C extends A { constructor() { this.y = 1; super(); } }
  const tests = [
    // calls
    () => foo(), () => u(), () => n(), () => o.b(), () => o.a(), () => o.nested.b(), () => o.f().b(), () => o.nested.list[0](), () => o[o.k](), () => o["b"](), () => o["b c"](), () => list.b(), () => "abc".b(), () => (5).b(), () => this.b(),
    () => o.f(1, 2).nested.list.b(), () => o?.b(), () => o.b?.c.d(), () => list[5](), () => (() => 1)()(), () => o.a.b.c(), () => A(), () => o.f.b(), () => (1, o.b)(), () => o.nested
      .list
      .b(), () => { const t = 1; t(); }, () => true.b(), () => `x`.b(), () => [].b(), () => ({}).b(), () => (o.b)(),
    // new
    () => new foo(), () => new u(), () => new o.a(), () => new o.f(), () => new (() => 1)(), () => new n(), () => new o.nested.b(1), () => new Math.max(), () => new B(), () => new C(),
    // reading and writing
    () => u.x, () => n.x, () => u[0], () => u["x"], () => u[o.k], () => o.b.c, () => o.b.c.d, () => o.nested.b.c, () => { u.x = 1; }, () => { n[0] = 1; }, () => { o.b.c = 1; }, () => { o.b.c += 1; }, () => { u.x++; }, () => list[7].x, () => o.b[0].c, () => u.f(), () => u.length, () => o.f().b.c, () => delete u.x, () => "x" in "abc", () => "x" in u, () => 5 in 6,
    // names
    () => foo, () => foo.x, () => { "use strict"; foo = 1; }, () => { late; let late = 1; }, () => { late(); const late = 1; }, () => { new Late(); class Late { } }, () => { const c = 1; c = 2; }, () => { const c = 1; c++; }, () => { const c = 1; c += 1; }, () => typeof late2 + (() => { typeof late3; let late3; })(), () => foo + 1, () => { for (const i = 0; i < 2; i++); },
    // taking apart
    () => { const { a } = u; }, () => { const { a } = null; }, () => { const { } = u; }, () => { const [a] = u; }, () => { const [a] = {}; }, () => { const [a] = 5; }, () => { const { a: { b } } = {}; }, () => { (({ a }) => a)(); }, () => { (([a]) => a)(5); }, () => { let a; ({ a } = u); }, () => { const { ["x" + 1]: q } = u; }, () => { const { a, ...rest } = n; },
    // iterating
    () => { for (const x of 5); }, () => { for (const x of u); }, () => { for (const x of o); }, () => { for (const x of o.nested); }, () => [...u], () => [...5], () => [...o], () => o.f(...u), () => o.f(...5), () => { for (const x of o.b); },
    // operators
    () => 1 instanceof 5, () => 1 instanceof u, () => ({}) instanceof o, () => ({}) instanceof (() => 1), () => +Symbol("s"), () => Symbol("s") + "", () => `${Symbol("s")}`, () => Symbol() + 1, () => new Symbol(), () => +{ valueOf() { return {}; }, toString() { return {}; } },
    // classes
    () => { class X extends 5 { } }, () => { class X extends u { } }, () => { class X extends o.f { } }, () => A.read({}), () => A.write({}), () => { "use strict"; new A().only = 2; }, () => { "use strict"; frozen.a = 2; }, () => { "use strict"; frozen.b = 2; }, () => { "use strict"; delete frozen.a; }, () => { "use strict"; list.length = -1; }, () => { "use strict"; "abc".length = 1; }, () => { "use strict"; (5).x = 1; }, () => { "use strict"; "abc"[0] = "x"; }, () => { "use strict"; u = this.x; },
    // the library
    () => "a".repeat(-1), () => "a".normalize("x"), () => new RegExp("("), () => new RegExp("a", "zz"), () => new RegExp("[b-a]"), () => new RegExp("*"), () => new RegExp("a)"), () => new RegExp("\\"), () => new RegExp("[a"), () => new RegExp("(?<a"), () => new RegExp("a{2,1}"), () => new RegExp("(?<a>)(?<a>)"), () => new RegExp("\\u{110000}", "u"), () => [1].forEach(), () => [1].map(5), () => [1].forEach(u), () => [1].map({}), () => [1].map("abc"), () => o.f.call.call(1), () => Object.setPrototypeOf({}, 5), () => Object.create(5), () => Object.defineProperty(5, "x", {}), () => "x".startsWith(/a/), () => String.fromCodePoint(-1), () => Symbol.keyFor("x"), () => { o.f.b.c.d; }, () => String.prototype.trim.call(u), () => { throw { a: 1 }; }, () => { throw "text"; }, () => { throw null; },
  ];
  for (let k = 0; k < tests.length; k++) {
    try { tests[k](); out.push(k + " no error"); } catch (e) {
      const at = e && e.stack ? /mistakes\.js:(\d+:\d+)/.exec(e.stack) : null;
      out.push(k + " " + (e instanceof Error ? e.name + ": " + e.message : typeof e) + " " + (at ? at[1] : ""));
    }
  }
  return out.join("\n");
})()
