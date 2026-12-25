// What fuzz_parts.py found: values that a declaration of several parts, a pattern or an async arrow function lost. Compared with Node.
(function () {
const out = [], say = (name, f) => { let s; try { s = f(); } catch (e) { s = e.name; } out.push(name + ': ' + s); };
const show = v => JSON.stringify(v), f = () => [1, 2], o = () => ({ x: 1, y: 2 });

// The compiler ended with an exception of C#: the first name in the parameters counted as one of the function around.
for (const text of ['async ({ b }) => () => b', 'async ([b]) => () => b', 'async (b = 1) => () => b', 'async ({ b }, { c }) => () => [b, c]', 'async ({ b }) => { return () => b; }', 'async ({ a: { b } = {} }) => async ({ c }) => () => [b, c]'])
	for (const loop of ['for (const x of [1]) ', 'for (;;) ', 'while (true) ', 'for (const x in { a: 1 }) ', 'do '])
		say(loop + text, () => typeof new Function(`${loop}{ const f = ${text}; ${loop === 'do ' ? '' : 'return f;'} } ${loop === 'do ' ? 'while (0);' : ''}`)());

// The value of an assignment is the whole one, also when the pattern names nothing.
say('[,] of a call', () => { let a, b; a = [,] = f(); [b] = [,] = f(); return show([a, b]); });
say('[,,] of a call in a declaration', () => { let { 0: a, 1: b } = [,,] = f(), c = a; return show([a, b, c]); });
say('[] and {} of a call', () => { let a = [] = f(), b = {} = o(); return show([a, b]); });
say('[,] of an iterator', () => { let n = 0; const it = { [Symbol.iterator]() { return { next() { n++; return { value: n, done: false }; }, return() { n += 10; return {}; } }; } }; const same = ([,] = it) === it; return show([same, n]); });

// A default or a key that gives the variable another value: the pattern goes on with the first one.
say('let { a = (v = ..), b } = v', () => { let v = { b: 1 }; const { a = (v = { a: 5, b: 2 }), b } = v; return show([a, b, v]); });
say('let { [(v = ..)]: a, b } = v', () => { let v = { a: 0, b: 1 }; let { [(v = { b: 2 }, 'a')]: a, b } = v; return show([a, b, v]); });
say('in a pattern in it', () => { let v = { b: 1 }; let { a: [c] = [v = { b: 2 }], b } = v; return show([c, b, v]); });
say('with a rest', () => { let v = { b: 1, c: 3 }; let { a = (v = { d: 4 }), b, ...r } = v; return show([a, b, r, v]); });
say('a list', () => { let v = [undefined, 1]; let [a = (v = [7, 8]), b] = v; return show([a, b, v]); });
say('in a generator', () => { const g = function* () { let v = { b: 1 }, { a = (v = yield 1), b } = v; return [a, b, v]; }(); g.next(); return show(g.next({ b: 2 }).value); });

// Each item becomes a text before the next one is asked for.
const log = [], ask = (name, list) => new Proxy(list, { get(t, k) { if (typeof k === 'string') log.push(name + k); return t[k]; } });
say('join of a proxy', () => { const s = String(ask('a', [ask('b', [1, 2]), 3])); return s + ' ' + log.join(); });
say('join of a getter', () => { const l = [{ toString() { l[1] = 5; return 't'; } }, 1, 2]; Object.defineProperty(l, 2, { get() { return l[1]; } }); return l.join() + ' ' + [].join.call({ length: 3, 0: { toString() { return 'x'; } }, 2: 1 }, '-'); });
say('a list with a getter in itself', () => { const l = [1, , 2]; Object.defineProperty(l, 1, { get() { return l; } }); return String(l); });
return out.join('\n');
})()
