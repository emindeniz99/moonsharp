// Node 22 has no `using`: check.sh compares with using.txt, whose lines were checked by hand against the standard.
const out = [], log = (...a) => out.push(a.join(" "));
const res = (name, fail) => ({ name, [Symbol.dispose]() { log("dispose", name); if (fail) throw new Error("dispose " + name); } });
const ares = (name, fail) => ({ name, async [Symbol.asyncDispose]() { log("async dispose", name); await null; log("done", name); if (fail) throw new Error("dispose " + name); } });
const attempt = (name, f) => { try { log(name, f()); } catch (e) { const show = (e) => e instanceof SuppressedError ? "Suppressed(" + show(e.error) + ", " + show(e.suppressed) + ")" : String(e); log(name, "threw", show(e)); } };

attempt("block", () => { { using a = res("a"), b = res("b"); log(a.name, b.name); } return "after"; });
attempt("return", () => { using a = res("a"); return (log("value"), "returned"); });
attempt("null", () => { using a = null, b = undefined; return "fine"; });
attempt("no object", () => { using a = 5; });
attempt("no method", () => { using a = res("a"); using b = {}; });
attempt("throw", () => { using a = res("a", true), b = res("b", true); throw new Error("body"); });
attempt("only dispose", () => { using a = res("a", true); });
attempt("loop", () => { for (const n of [1, 2, 3, 4]) { using a = res("a" + n); if (n === 2) continue; if (n === 3) break; log("body", n); } return "end"; });
attempt("for of", () => { for (using a of [res("x"), res("y"), null]) log("in", a && a.name); return "end"; });
attempt("for", () => { for (using a = res("head"); out.length < 1000;) { log("once"); break; } return "end"; });
attempt("closure", () => { let f; { using a = res("a"); f = () => a.name; } return f(); });
attempt("const", () => { using a = null; a = 1; });
attempt("a name", () => { var using = 1, of = [2]; for (using of of) { } using
x = 5; return [using, x].join(); });
attempt("generator", () => { function* g() { using a = res("a"); yield 1; yield 2; } for (const v of g()) { log("got", v); break; } return "end"; });
attempt("name of a function", () => { using f = Object.assign(() => 1, { [Symbol.dispose]() { } }); using g = null; return typeof f; });
attempt("stack", () => { const s = new DisposableStack(); s.use(res("a")); s.adopt("v", (v) => log("adopted", v)); s.defer(() => log("deferred")); const t = s.move(); log(s.disposed, t.disposed); t.dispose(); t.dispose(); return t.disposed; });
attempt("used after the end", () => { const s = new DisposableStack(); s.dispose(); s.defer(() => { }); });
attempt("iterator", () => { function* g() { try { yield 1; } finally { log("closed"); } } using i = g(); return i.next().value; });
var x;
(async () => {
  { await using a = ares("a"), b = ares("b"); log("body"); }
  { await using a = null; log("null"); }
  log("after null");
  try { await using a = ares("a", true), b = res("sync", true); throw new Error("body"); } catch (e) { log(e.constructor.name, e.error.message, e.suppressed.error.message, e.suppressed.suppressed.message); }
  for (await using a of [ares("x"), res("y")]) log("in", a.name);
  await using s = new AsyncDisposableStack(); s.use(ares("in the stack")); s.defer(async () => { throw new Error("deferred"); });
})().catch((e) => log("rejected", e.message));
() => out.join("\n");
