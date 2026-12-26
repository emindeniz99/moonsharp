// Functions of more than 32,767 instructions: every kind of jump, its target behind that, forwards and back, and over it.
const out = [], filler = (n, v = 'x') => (v + " = " + v + " + 1 | 0;").repeat(n), long = 17000;
const tail = `for (let i = 0; i < 5; i++) { if (i === 3) continue; if (i > 3 && x) break; log.push(i); } let w = 3; while (w--) log.push(w); do { w++; } while (w < 2);
	for (const k of [7, 8]) { try { if (k === 8) throw k; log.push(k); } catch (e) { log.push('c' + e); } finally { log.push('f'); } } for (const k in { a: 1, b: 2 }) log.push(k);
	switch (w) { case 1: log.push('one'); case 2: log.push('two'); break; default: log.push('none'); } log.push(w ?? 1, null ?? 'n', w && 'and', 0 || 'or', undefined?.x, w > 1 ? 'yes' : 'no'); let q = null; q ??= 4; log.push(q);
	outer: for (let a = 0; a < 3; a++) for (let b = 0; b < 3; b++) { if (b === 1) continue outer; if (a === 2) break outer; log.push(a + ':' + b); }`;
out.push(new Function('log', 'let x = 0;' + filler(long) + tail + 'return x;')([]));
{ const log = []; new Function('log', 'let x = 0;' + filler(long) + tail)(log); out.push(log.join()); }
out.push(new Function('let x = 0, n = 0; for (let i = 0; i < 3; i++) {' + filler(long) + 'if (i === 1) continue; n++; } return x + "," + n;')());
out.push(new Function('a', 'let x = 0; if (a) {' + filler(long) + '} else { x = -1; } try { ' + filler(100) + ' if (!a) throw 5; } catch (e) { x += e; } return x;').toString().length > 2 * 32767);
for (const a of [true, false]) out.push(new Function('a', 'let x = 0; if (a) {' + filler(long) + '} else { x = -1; } try { ' + filler(100) + ' if (!a) throw 5; } catch (e) { x += e; } return x;')(a));
{ const g = new Function('return function* () { let x = 0;' + filler(long) + 'for (let i = 0; i < 3; i++) yield x + i; try { yield 1; } finally { yield 2; } }')()(); out.push([...g].join()); }
{ const f = new Function('try { x; ' + filler(9000, 'let_') + '} catch (e) { return e.name; }'); out.push(f()); }
{ const f = new Function('n', 'let x = 0; ' + filler(long) + ' try { return n(); } catch (e) { return e.message; }'); out.push(f(() => { throw new Error('far'); })); }
{ let x = 0; const f = new Function('o', 'return ' + 'o.a+'.repeat(20000) + 'o.b'); out.push(f({ a: 1, b: 2 })); }
{ let n = 0; globalThis.emit_ = x => { n += x; }; globalThis.one_ = 1; new Function('emit_(one_);'.repeat(60000) + 'emit_(2);')(); out.push(n); } // 240,000 instructions without a jump
{ const log = []; new Function('log', 'g', 'let x = 0;' + filler(long) + "log.push(Math.floor(g(2.5)), Math.max(1, g(7)), Math.floor(1.5), Math.floor(g('3.5')));"
	+ "for (const [k, v] of new Map([[1, 2], [3, 4]])) log.push(k, v); for (const [k, v] of [[5, 6]].entries()) log.push(k, v); const [y, z] = [8, 9]; log.push(y, z);")(log, x => x); out.push(log.join()); }
out.join("\n")
