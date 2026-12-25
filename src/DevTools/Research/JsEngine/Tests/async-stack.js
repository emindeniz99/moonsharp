// The stack of an error after an await: the functions that waited, against Node.
(function () {
  const out = [];
  const tick = () => new Promise(r => r(1));
  async function inner() { await tick(); throw new Error("in"); }
  async function middle() { await inner(); }
  async function outer() { try { await middle(); } catch (e) { out.push(e.stack); } }
  async function direct() { throw new Error("before"); }
  async function callsDirect() { await direct(); }
  async function returns() { return inner(); }
  async function awaitsReturns() { await returns(); }
  const arrow = async () => { await inner(); };
  class A { async m() { await inner(); } static async s() { await inner(); } }
  async function all() { await Promise.all([tick(), middle()]); }
  async function any() { await Promise.any([middle()]); }
  async function race() { await Promise.race([middle()]); }
  async function settled() { const r = await Promise.allSettled([middle()]); throw r[0].reason; }
  async function then() { await inner().then(x => x); }
  async function thenFn() { await tick().then(function named() { throw new Error("t"); }); }
  async function fin() { await inner().finally(() => {}); }
  async function* gen() { await tick(); yield 1; await inner(); }
  async function loop() { for await (const x of gen()) await tick(); }
  async function made() { await new Promise((r, j) => { inner().catch(j); }); }
  async function resolver() { await new Promise(r => r(inner())); }
  async function deep(n) { if (n) return await deep(n - 1); await tick(); throw new Error("deep"); }
  async function notWaiting() { const p = inner(); await tick(); await p; }
  async function sync() { await tick(); helper(); } function helper() { throw new Error("h"); }
  async function mistake() { await tick(); null.x; }
  async function two() { const p = inner(); const a = (async () => { await p; })(); await a; }
  async function anon() { await (async function () { await inner(); })(); }
  const o = { async f() { await inner(); } };
  async function stackNow() { await tick(); out.push(new Error("now").stack); }
  async function callsNow() { await stackNow(); }
  async function run() {
    for (const f of [outer, callsDirect, awaitsReturns, arrow, () => new A().m(), () => A.s(), all, any, race, settled, then, thenFn, fin, loop, made, resolver, () => deep(3), () => deep(20), notWaiting, sync, mistake, two, anon, () => o.f(), callsNow, () => middle()])
      try { await f(); out.push(f.name + " ok"); } catch (e) { out.push((f.name || String(f)) + ":\n" + (e.errors ? e.errors[0].stack : e.stack)); }
  }
  let done = false; run().then(() => { done = true; });
  return function () { return out.join("\n"); };
})()
