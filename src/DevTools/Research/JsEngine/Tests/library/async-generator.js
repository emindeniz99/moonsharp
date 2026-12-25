// A getter on Object.prototype asks an async generator for more while that one answers: it waits for its turn.
// Node runs the generator again inside the getter, before the first promise has its answer; the standard has a state for this (draining-queue, executing).
  (async function () {

  for (const requests of [1, 2, 3]) {
    let asks = 1, n = 0;
    const g = (async function* () { while (n < 6) { out.push("runs " + n); yield n++; } })(), all = [];
    const next = name => all.push(g.next().then(r => out.push(name + " " + r.value + " " + r.done)));
    Object.defineProperty(Object.prototype, "then", { configurable: true, get() { if (Object.hasOwn(this, "done") && asks-- > 0) next("inner"); return undefined; } });
    for (let k = 0; k < requests; k++) next("outer " + k);
    for (let k = 0; k < 40; k++) await 0;
    delete Object.prototype.then;
    await Promise.all(all);
    out.push("--");
  }
  })();
return () => out.join("\n");
