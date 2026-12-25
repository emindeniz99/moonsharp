// Functions that are only checked when the text is loaded and compiled at their first call: what each takes from outside, what can be seen of it before that
// call, and the errors that still have to come at the load. A function under 100 characters is not late, nor any in a short text: check.sh runs all tests once more with `late`.
(function () {
  const out = [], pad = "/* so many characters that the function is long enough for it: ........................................................ */";
  const log = (name, ...v) => out.push(name + ": " + v.map(x => typeof x === "string" ? x : typeof x === "function" ? "f " + x.name : JSON.stringify(x)).join(" "));
  const caught = f => { try { return f(); } catch (e) { return e.name + ": " + e.message; } };

  // what is taken from outside: values, cells, parameters, more than nine names, writes
  function outer(p, q) {
    const a = 1, b = 2, c = 3; let d = 4, e = 5, f = 6; var g = 7, h = 8;
    function inner(x) { /* .................................................................................................... */
      function deeper(y) { /* .................................................................................................. */
        d += y; e = d + a; g++; [f, h] = [h, f];
        return [a, b, c, d, e, f, g, h, p, q, x, y, typeof nobody, outer.length].join();
      }
      q = q + 1;
      return deeper;
    }
    d++;
    return [inner(9), () => { /* ................................................................................................... */ return [d, e, f, g, h, q].join(); }];
  }
  const [one, two] = outer("p", 10); log("taken", one(1), two(), one(2), two());
  { const [x, y] = outer("r", 20); log("taken again", y(), x(5), two()); }

  // rounds of a loop, and a function that is made in a late one
  const rounds = []; for (let i = 0; i < 3; i++) rounds.push(function () { /* ........................................................................... */ return i++ + [1].map(z => { /* ........................................................................................................... */ return z + i; })[0]; });
  log("rounds", rounds.map(f => f()), rounds.map(f => f()));

  // this, arguments, new.target and super of an arrow function
  const o = {
    v: 5,
    get late() { /* ........................................................................................................ */ return [this.v, (() => { /* .................................................................................................. */ return this.v; })()]; },
    set late(x) { /* ........................................................................................................ */ this.v = x; },
    m(a) { /* ................................................................................................................. */ const f = (b) => { /* ............................................................................................... */ arguments[0] = b; return [this.v, a, arguments.length, arguments[0]]; }; return f; },
    n() { /* ................................................................................................................. */ return (() => { /* ............................................................................................... */ return super.toString === Object.prototype.toString; })(); },
    async *g(n) { /* .......................................................................................................... */ for (let i = 0; i < n; i++) yield i * this.v; },
    ["c" + 1](x = 3, ...r) { /* ................................................................................................. */ return x + r.length; },
  };
  log("arrows", o.late, (o.late = 6, o.late), o.m(1, 2)(3), o.n(), o.c1(), o.c1(1, 2, 3));
  function Target() { /* ............................................................................................................. */ const f = () => { /* .......................................................................................... */ return new.target === Target; }; this.is = f(); }
  log("new.target", new Target().is, caught(() => Target.call({})) === undefined);

  // what can be asked before the first call
  function shape(a, b = 1, c) { /* ................................................................................................. */ return "called"; }
  log("shape", shape.length, shape.name, "prototype" in shape, String(shape).length, Object.getOwnPropertyDescriptor(o, "late").get.name, o.g.name, o.c1.length, "prototype" in o.m, typeof o.g.prototype, shape());
  log("text", String(Object.getOwnPropertyDescriptor(o, "late").set).slice(0, 12), String(o.c1).slice(0, 14), String(o.g).slice(0, 11), String(rounds[0]).slice(0, 14));
  log("new of a method", caught(() => new o.m()).slice(0, 9), caught(() => new (() => { /* .............................................................................................. */ return 1; })()).slice(0, 9));

  // classes: private names, one class made twice, its name inside, a constructor with fields
  function make(k) { /* ................................................................................................................. */
    return class Box { #v = k; static made = 0; f = () => { /* ................................................................................... */ return this.#v; };
      get v() { /* ................................................................................................................ */ return this.#v; }
      #secret() { /* ............................................................................................................... */ return "s" + this.#v; }
      tell(other) { /* .............................................................................................................. */ Box.made++; return [#v in other, this.#secret(), (() => { /* ............................................................................... */ return this.#v + Box.made; })()]; } };
  }
  const A = make(1), B = make(2), a = new A(), b = new B(); log("classes", a.v, b.v, a.tell(b), b.tell(b), a.tell(a), a.f(), caught(() => Object.getOwnPropertyDescriptor(A.prototype, "v").get.call(b)).slice(0, 9), a.tell !== b.tell);
  class Child extends A { constructor() { const early = () => { /* ........................................................................................... */ return this; }; super(); this.me = early() === this; } tell(x) { /* ................................................................................................... */ return super.tell(x).length; } }
  log("child", new Child().me, new Child().tell(a));

  // the first call by all ways
  const later = () => function (x, y) { /* .................................................................................................. */ return [this === undefined || this === globalThis ? "none" : typeof this, x, y, arguments.length].join(); };
  log("ways", later()(1), later().call({}, 1, 2, 3), later().apply(5, [1]), later().bind({}, 7)(8), [1].map(later()), Reflect.apply(later(), {}, [1]), typeof new (later())(1), String({ toString: later() }), new Proxy(later(), {})(4));
  log("sort", [3, 1, 2].sort(function (x, y) { /* ................................................................................................ */ return y - x; }), "abc".replace(/b/, function (m) { /* .................................................................................... */ return m + m; }));
  function* gen(n) { /* ................................................................................................................... */ const t = yield n; try { yield t * 2; } finally { out.push("finally"); } } const it = gen(1); log("generator", it.next(), it.next(4), it.return(9), [...gen(3)].length);

  // names that are declared below, twice, in blocks, or not yet
  log("hoisted", below(3), caught(() => soon()), typeof inBlock); function below(n) { /* ............................................................................................... */ return n ? below(n - 1) + "." : ""; }
  function soon() { /* ....................................................................................................................... */ return notYet; } let notYet = 5; log("now", soon());
  { function inBlock() { /* ................................................................................................................ */ return inBlock === undefined; } } log("block", inBlock());
  const named = function self(n) { /* ....................................................................................................... */ self = 1; return n ? self(n - 1) : typeof self; }; log("own name", named(2), caught(() => { self; }));
  function defaults(a, b = () => a, c = function () { /* ..................................................................................... */ return a; }) { var a; const before = a; a = "body"; return [before, a, b(), c()]; } log("defaults", defaults("parameter"));
  function patterns({ x, y: [z = 5] = [] } = {}, ...[w]) { /* ................................................................................ */ return () => { /* ............................................................................. */ return [x, z, w]; }; } log("patterns", patterns()(), patterns({ x: 1, y: [2] }, 3)());
  const later2 = async (a = { b: 1 }, [c] = [2]) => { /* ....................................................................................... */ return a.b + c; }; log("async arrow", later2.length, later2() instanceof Promise);
  function mapped(a) { /* ...................................................................................................................... */ arguments[0] = 2; const f = () => { /* .................................................................... */ a++; return arguments[0]; }; return [a, f()]; } log("mapped", mapped(1));

  // what a text holds that looks like the end of a function
  function braces() { /* ......... } ............ ' ..... " .............................................................................. */ const r = /[}/]\}{/g, t = `}${"`}" + `${"}"}`}{`; // }
    return [r.source, t, "}", '\'}', 4 / 2 / 1, () => { /* } ............................................................................... */ return /}/.test("}"); }]; } log("braces", ...braces().map(x => typeof x === "function" ? x() : x));
  const list = [x => { /* ..................................................................................................................... */ return x + 1; }, (x) => ({ /* ....................................................................................... */ x }), x => x ? y => { /* .......................................................................... */ return x + y; } : null]; log("list", list[0](1), list[1](2), list[2](3)(4));

  // the nodes of a function that is only read are those of the next one
  function never(a) { /* ...................................................................................................................... */ "use strict"; a?.b?.c?.[1]?.(2); if ((a.b) && (!a)) { const x = { get y() { return 1; }, a, [a]: 1 }; return (x), -x++, typeof x; } else return `x`; }
  const next = (() => { let o = { p: { q: [4] } }, n = null; const y = 2; var u = 5; if (o.p.q[0]) n = [o.p.q[0], y - -u, !u, { u, y: o }.u]; else return 1; o.p = null; return [n, typeof o.p, (() => { try { return o.p.q; } catch (e) { return e.name; } })(), u++, ++u]; })(); log("after a late one", next);

  // the errors come at the load, though nobody calls the function
  const wrong = ["let a; let a;", "let a; var a;", "return 1 +;", "if (x) { ", "break;", "yield 1; yield = 2; 'use strict'; let let = 1;", "x = { __proto__: 1, __proto__: 2 };", "(a, a) => 1;", "await 1;", "super();", "({ a = 1 });", "for (const x;;) ;",
    "continue nowhere;", "/[/;", "'use strict'; with (x) ;", "'use strict'; 010;", "function f() { 'use strict'; arguments = 1; }", "class A { #a; #a; }", "class A { m() { return this.#nobody; } }", "class A { constructor() {} constructor() {} }", "class A { x = arguments; }",
    "new.target = 1;", "1 = 2;", "`${`", "import.meta;", "const c;", "try { }", "async () => { for await (x in y) ; };", "function* g() { function f(a = yield) { 'use strict'; } }", "label: label: ;", "\\u{110000};", "/(/;", "const f = () => { return /a/gg; };", "[/\\u{110000}/u];"];
  for (const text of wrong) for (const [from, to] of [["function never() { ", " }"], ["const never = () => { ", " };"], ["class Never { m() { ", " } }"]])
    out.push(text + " " + from.slice(0, 5) + ": " + caught(() => { (0, eval)("(function () { " + from + pad + text + to + " })"); return "no error"; }).split(":")[0]);
  log("no error", caught(() => (0, eval)("function never2() { " + pad + " return nobody.knows; } 5")), caught(() => never2()));
  return out.join("\n");
})()
