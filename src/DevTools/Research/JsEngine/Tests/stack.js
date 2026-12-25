// The stack of an error, read by a script: against Node.
(function () {
  const out = [];
  function log(name, f) { try { out.push(name + ": " + f()); } catch (e) { out.push(name + "\n" + (e && e.stack)); } }
  const o = { u: undefined, m() { return this.u.y; }, get g() { return null.x; }, f: function () { nowhere; } };
  class A { constructor(x) { if (x) throw new RangeError("in A"); } m() { throw new Error("m"); } static s() { throw new Error("s"); } }
  class B extends A { constructor() { super(1); } }
  class E extends Error { constructor(m) { super(m); this.name = "E"; this.extra = 1; } }
  function f() { throw new Error("f"); }
  const arrow = () => { throw new TypeError("arrow"); };
  log("function", () => f());
  log("arrow", () => { arrow(); });
  log("method", () => o.m());
  log("global", () => o.f());
  log("class method", () => new A().m());
  log("static", () => A.s());
  log("constructor", () => new A(1));
  log("derived", () => new B());
  log("own class", () => { throw new E("own"); });
  log("map", () => [1].map(function (x) { return x.y.z; }));
  log("map, named", () => [1].map(function named(x) { return x.y.z; }));
  log("forEach arrow", () => [1].forEach(x => { f(); }));
  log("replace", () => "a".replace(/a/, function () { f(); }));
  log("library", () => "a".repeat(-1));
  log("symbol to text", () => "" + Symbol("s"));
  log("valueOf", () => { const v = { valueOf() { throw new Error("v"); } }; return 1 + v; });
  log("toString in a method", () => { const v = { toString() { f(); } }; return "a".indexOf(v); });
  log("call", () => f.call(o));
  log("no function", () => { const x = {}; x.a.b(); });
  log("no function 2", () => { const x = {};
    return x
      .foo(1); });
  log("constant", () => { const c = 1; c = 2; });
  log("deep", () => { function r(n) { if (n) return r(n - 1); throw new Error("deep"); } r(30); });
  log("set", () => { let u; u.x = 1; });
  log("message changed", () => { const e = new Error("a"); e.message = "b"; return e.stack; });
  log("capture", () => { const x = { name: "N", message: "M" }; Error.captureStackTrace(x); return x.stack; });
  function hidden(x) { Error.captureStackTrace(x, hidden); return x; }
  log("capture until", () => hidden({}).stack);
  log("limit", () => { Error.stackTraceLimit = 1; try { f(); } catch (e) { Error.stackTraceLimit = 10; return e.stack; } });
  log("cause", () => { const e = new Error("a", { cause: 5 }); return e.cause + Object.keys(e).length + ("cause" in new Error("b")) + new Error().hasOwnProperty("message"); });
  log("after a callback", () => {
    const a = "x".replace("x", function () { f.name; return "-1"; }).repeat("-1"); });
  log("a callback that caught", () => "x".replace("x", () => { try { f(); } catch (e) { return e.stack; } }));
  log("a library function after its callback", () => "aa".repeat({ valueOf() { try { f(); } catch (e) { } return -1; } }));
  log("valueOf, then an error", () => { let v = { valueOf() { return [1].map(x => x)[0]; } };
    return v + Symbol(); });
  log("sort", () => [2, 1].sort((a, b) => { throw new Error("cmp"); }));
  log("reduce", () => [].reduce((a, b) => a));
  log("apply", () => o.m.apply({}));
  log("bind", () => f.bind(null)());
  log("json", () => JSON.parse("{", null));
  class Own extends Map { u() { f(); } }
  log("a class that extends one with a name of its own", () => new Own().u());
  class Late extends Promise { u() { f(); } }
  log("and a promise", () => Late.resolve(1).u());
  return out.join("\n");
})()
