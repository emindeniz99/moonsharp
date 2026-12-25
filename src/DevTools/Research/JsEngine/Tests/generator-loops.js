// A for-of over a generator runs it above the loop, without a call of C#: every way in and out, against Node.
(function () {
  const out = [], log = (name, ...v) => out.push(name + ": " + v.map(x => x === undefined ? "undefined" : JSON.stringify(x)).join(" "));
  const caught = f => { try { return f(); } catch (e) { return e && e.name ? e.name + ": " + e.message : "threw " + e; } };
  const steps = []; const step = s => { steps.push(s); return s; }; const took = () => steps.splice(0).join(" ");
  function* count(n, last) { try { for (let i = 0; i < n; i++) step("got " + (yield step(i))); return last; } finally { step("finally"); } }

  // to the end, and what is left then
  { const g = count(3, "last"); let v = "before"; for (v of g) step("body " + v); log("whole", v, took(), g.next(), [...g]); }
  { let v = "before"; for (v of count(0)); log("empty", v, took()); }
  { const l = []; for (const x of count(3)) l.push(() => x); log("closures", l.map(f => f()), took()); }

  // out of the loop
  { const g = count(5); for (const x of g) { if (x === 1) continue; if (x === 2) break; step("body " + x); } log("break", took(), g.next()); }
  { const f = g => { for (const x of g) if (x === 1) return "returned " + x; }; const g = count(5); log("return", f(g), took(), g.next()); }
  { const g = count(5); log("throw in the body", caught(() => { for (const x of g) if (x) throw new TypeError("body"); }), took(), g.next()); }
  { const f = () => { a: for (const x of count(3)) { for (const y of count(3)) { step(x + "," + y); if (y === 1) continue a; if (x === 2) break a; } } return "end"; }; log("labels", f(), took()); }
  { function* stubborn() { try { yield 1; } finally { yield "from finally"; step("after"); } } const g = stubborn(); for (const x of g) break; log("yield in finally", took(), g.next(), took()); }
  { function* bad() { try { yield 1; } finally { throw new RangeError("cleanup"); } } log("throw in finally", caught(() => { for (const x of bad()) break; }), caught(() => { for (const x of bad()) throw "mine"; }), caught(() => { for (const x of bad()); })); }

  // out of the generator
  function* fails(n) { try { yield 1; if (n) null.x; yield 2; } catch (e) { step("caught " + e.name); if (n > 1) throw new RangeError("again"); yield 3; } finally { step("done"); } }
  log("throw inside", [...(function* () { for (const x of fails(1)) yield x; })()], took(), caught(() => { for (const x of fails(2)) step(x); }), took());
  { const g = fails(2), seen = []; for (let k = 0; k < 2; k++) try { for (const x of g) seen.push(x); seen.push("end"); } catch (e) { seen.push(e.name); } log("after an error", seen, g.next(), took()); }
  { function* late(a = (() => { throw new TypeError("default"); })()) { yield a; } log("error before it starts", caught(() => { for (const x of late()); }), [...late(5)]); }
  { const f = () => { try { for (const x of fails(2)) try { step("in " + x); } finally { step("body finally"); } } catch (e) { return e.message; } finally { step("outer finally"); } }; log("finally everywhere", f(), took()); }

  // in one another
  function* tree(n) { if (n) { yield* tree(n - 1); yield n; for (const x of tree(n - 1)) yield -x; } } { let s = "", k = 0; for (const x of tree(5)) { s += x; k++; } log("tree", s, k); }
  function* over(g) { for (const x of g) yield x * 2; } { const l = []; for (const x of over(over(over(count(3))))) l.push(x); log("chain", l, took()); } { let g = count(2); for (let k = 0; k < 150; k++) g = over(g); log("deep chain", caught(() => { let s = 0; for (const x of g) s += x; return s; }) > 1e40, took()); }
  { let g; function* self() { yield 1; for (const x of g) yield x; } g = self(); const l = []; log("itself", caught(() => { for (const x of g) l.push(x); }), l, g.next()); }
  { const g = count(6), l = []; for (const x of g) { l.push(x); if (x < 5) l.push(g.next("by hand").value); if (l.length > 5) g.return(); } log("next in the body", l, took()); }
  { const g = count(4), l = []; for (const x of g) for (const y of g) l.push([x, y]); log("one in two loops", l, took()); }

  // yield* of another iterator: its result objects are read by the loop
  const reads = []; const other = (n, more) => ({ [Symbol.iterator]() { let k = 0; return { next() { k++; return { get done() { reads.push("done"); return k > n; }, get value() { reads.push("value"); return k * 10; } }; }, ...more }; } });
  function* delegates(n, more) { const r = yield* other(n, more); step("result " + r); yield "own"; } { const l = []; for (const x of delegates(2)) l.push(x); log("delegate", l, took(), reads.splice(0).join(" ")); }
  { let k = 0; const odd = { [Symbol.iterator]: () => ({ next: () => ({ get done() { return k++ % 2 === 1; }, value: "v" + k }) }) }; function* g() { yield* odd; yield "not reached"; } const l = []; const it = g(); for (const x of it) { l.push(x); if (l.length > 3) break; } log("done for the loop only", l, k); }
  { const thrower = { [Symbol.iterator]: () => ({ next: () => ({ get done() { return false; }, get value() { throw new SyntaxError("value"); } }), return() { step("closed"); return {}; } }) }; function* g() { try { yield* thrower; } catch (e) { step("never here " + e); } } log("error in the result", caught(() => { for (const x of g()); }), took(), caught(() => { try { for (const x of g()); } finally { step("finally of the loop"); } }), took()); }

  // what the generator is given and sees
  { const o = { n: 5, *g(a, ...r) { yield this.n; yield a; yield r.length; yield arguments.length; yield (() => this.n + arguments[0])(); } }; const l = []; for (const x of o.g(1, 2, 3)) l.push(x); log("this and arguments", l); }
  { function* g() { const a = [yield 1, yield 2]; yield a.length; yield typeof a[0]; } const l = []; for (const x of g()) l.push(x); log("sent", l); }
  { function* pairs() { yield [1, "a"]; yield [2]; yield { *[Symbol.iterator]() { yield 7; yield 8; yield 9; } }; } const l = []; for (const [k, v = "none"] of pairs()) l.push([k, v]); log("pairs", l); }
  { function* many() { let a = 1, b = 2, c = 3, d = "d", e = [5]; for (let i = 0; i < 3; i++) { const f = a + b + i; yield [f, c, d, e[0], ((x, y) => x + y)(yield* [i], f)]; a = b; b = f; } } const l = []; for (const x of many()) l.push(x); log("registers", l); }
  { class List { constructor(...v) { this.v = v; } *[Symbol.iterator]() { for (const x of this.v) yield x; } } const [a, , b = 9, ...c] = new List(1, 2, undefined, 4, 5); let s = 0; for (const x of new List(1, 2, 3)) s += x; log("class", a, b, c, s, Math.max(...new List(3, 8)), new Map(Object.entries({ q: 1 })).size); }

  // somebody changed what the loop asks
  { const proto = Object.getPrototypeOf(Object.getPrototypeOf(count(0))), own = proto.next; let k = 0; proto.next = function (v) { k++; return own.call(this, v); }; const l = []; for (const x of count(2)) l.push(x); proto.next = own; log("changed next", l, k, took()); }
  { const g = count(3); g.next = () => ({ done: true }); let k = 0; for (const x of g) k++; log("own next", k, took()); g.next = undefined; log("no next", caught(() => { for (const x of g); }).slice(0, 9)); }

  function* natural() { let n = 0; for (; ;) yield n++; } { let s = 0; for (const x of natural()) { if (x > 5000) break; s += x; } log("without an end", s); }
  function* where() { yield 1; throw new Error("here"); } function loops() { for (const x of where()); } log("trace", (() => { try { loops(); } catch (e) { return e.stack.split("\n").slice(1, 4).map(l => l.trim().split(" ")[1]).filter(n => n !== "where.next"); } })().slice(0, 2));
  { const r = []; (async () => { for (const x of natural()) { if (x > 2) break; r.push(await x); } r.push(took()); })(); log("async", r); }
  { function endless() { for (const x of (function* () { yield endless(); })()); } log("no end of loops", caught(endless)); }
  return out.join("\n");
})()
