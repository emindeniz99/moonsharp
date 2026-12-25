// What a call gave, kept in a variable and taken apart as well: the variable has all of it. Each kind of variable, of pattern and of function that gives it, in each kind of function.
(function () {
  const out = [];
  const makers = {
    object: 'function g() { return { x: 1, y: 2, z: { x: 3 } }; }', variable: 'function g() { const o = { x: 1, y: 2, z: { x: 3 } }; return o; }', arrow: 'const g = () => ({ x: 1, y: 2, z: { x: 3 } });',
    method: 'const host = { g() { return { x: 1, y: 2, z: { x: 3 } }; } }, g = () => host.g();', array: 'function g() { return [1, 2, [3]]; }', kept: 'const o = [1, 2, [3]]; function g() { return o; }',
  };
  const objects = ['{ x }', '{ x: a }', '{ x, y }', '{ y, x }', '{ q }', '{ q = 5, x }', '{ x, ...r }', '{ z: { x } }', '{ ["x"]: a }', '{}', '{ x: a = 9, q: b = 8 }'], arrays = ['[a]', '[a, b]', '[, b]', '[a, ...r]', '[a, b, c, d]', '[a, b, c, d = 7]', '[, , [a]]', '[]'];
  const ways = {
    'one let': p => `let i = g(), ${p} = i, more = 5; out(i, NAMES, more);`, 'one let, the last': p => `let i = g(), ${p} = i; out(i, NAMES);`, 'two': p => `let i = g(); const ${p} = i; out(i, NAMES);`,
    'const': p => `const i = g(), ${p} = i, more = 5; out(i, NAMES, more);`, 'var': p => `var i = g(), ${p} = i, more = 5; out(i, NAMES, more);`, 'var before': p => `var i = g(); let ${p} = i; out(i, NAMES);`,
    'assigned': p => `let i; i = g(); let ${p} = i, more = 5; out(i, NAMES, more);`, 'in the value': p => `let i; const ${p} = i = g(); out(i, NAMES);`, 'in brackets': p => `let i; const ${p} = (i = g()); out(i, NAMES);`,
    'a comma': p => `let i; const ${p} = (i = g(), i); out(i, NAMES);`, 'a block': p => `let i = g(); { const ${p} = i; out(NAMES); } out(i);`, 'a parameter': (p, n) => `(function (i) { i = g(); const ${p} = i, more = 5; out(i, NAMES, more, arguments[0]); })(0);`,
    'a closure': p => `let i = g(), ${p} = i, more = 5; const f = () => i; out(f(), NAMES, more);`, 'closures over all': p => `let i = g(), ${p} = i; const f = () => [i, NAMES]; out(f());`, 'twice': p => `let i = g(); { const ${p} = i; out(NAMES); } { const ${p} = i; out(i, NAMES); }`,
    'a loop': p => `for (let k = 0; k < 3; k++) { const i = g(), ${p} = i; out(k, i, NAMES); }`, 'the head of a loop': p => `for (let i = g(), ${p} = i, k = 0; k < 2; k++) out(k, i, NAMES);`, 'for..of': p => `for (const i of [g(), g()]) { const ${p} = i; out(i, NAMES); }`,
    'for..of a pattern': p => `const l = [g(), g()]; for (const ${p} of l) out(NAMES); out(l);`, 'a branch': p => `let i = t ? g() : g(); const ${p} = i; out(i, NAMES);`, 'or': p => `let i = null; i ??= g(); const ${p} = i; out(i, NAMES);`,
    'a default': (p, n) => `(function (i = g(), ${p} = i) { out(i, NAMES); })();`, 'a pattern with a default': p => `(function (${p} = g()) { out(NAMES, arguments.length); })();`, 'only the pattern': p => `const ${p} = g(); out(NAMES);`,
    'try': p => `try { let i = g(); const ${p} = i; out(i, NAMES); throw i; } catch (${p.replace(/^\[\]$|^{}$/, 'e')}) { }`, 'a write to them': p => `let i = g(); let ${p} = i; FIRST = 77; out(i, NAMES);`, 'assignment': (p, n) => n.length ? `let NAMES; let i = g(); (${p} = i); out(i, NAMES);` : 'out();',
    'its value': (p, n) => n.length ? `let NAMES, i; const v = (${p} = i = g()); out(i, v, v === i, NAMES);` : 'out();', 'another call': p => `let i = g(); const j = g(), ${p} = i; out(i, j, NAMES);`, 'switch': p => `switch (1) { case 1: let i = g(); const ${p} = i; out(i, NAMES); }`,
  };
  const kinds = { function: b => `(function () { ${b} })()`, arrow: b => `(() => { ${b} })()`, generator: b => `[...(function* () { ${b} yield 1; })()]`, 'a method': b => `new (class { #p = 1; m() { ${b} return this.#p; } })().m()`, async: b => `(async () => { ${b} })().catch(() => 0)`, strict: b => `(function () { "use strict"; ${b} })()`, 'a field': b => `new (class { f = (() => { ${b} })(); })()` };
  const show = v => Array.isArray(v) ? '[' + v.map(show).join() + ']' : v && typeof v === 'object' ? '{' + Object.keys(v).map(k => k + ':' + show(v[k])).join() + '}' : String(v);
  let tries = 0;
  for (const m in makers) for (const p of m === 'array' || m === 'kept' ? arrays : objects) for (const w in ways) {
    const names = [...new Set((p.replace(/\["x"\]:|\b\w+(?=:)/g, '').match(/[a-z]+/g) || []))];
    const body = ways[w](p, names).replace(/let NAMES/g, 'let ' + names.join()).replace(/, NAMES/g, names.map(n => ', ' + n).join('')).replace(/NAMES/g, names.join() || '0').replace(/FIRST = 77;/g, names.length ? names[0] + ' = 77;' : '');
    const results = [];
    for (const k in kinds) {
      const said = [];
      try { new Function('out', 't', makers[m] + ' ' + kinds[k](body))((...v) => said.push(v.map(show).join(' ')), tries % 2 === 0); } catch (e) { said.push(e.name); }
      results.push(said.join(' / '));
      tries++;
    }
    out.push(m + ' ' + p + ' ' + w + ': ' + (results.every(r => r === results[0]) ? results[0] : JSON.stringify(results)));
  }
  // An entry of a loop, which nobody makes as an array if it is only taken apart.
  const map = 'new Map([[1, { a: 2 }], [3, [4, 5]]])', lists = [map, map + '.entries()', 'new Set([7, 8]).entries()', '["p", "q"].entries()', 'new Uint8Array([9]).entries()', 'Object.entries({ o: 1 })', '[[1, 2], [3]]'];
  for (const l of lists) for (const p of arrays) for (const head of ['const e', 'let e', 'var e', 'e']) for (const body of [`const P = e; out(e, NAMES);`, `out(e); const P = e, more = 1; out(e, NAMES, more);`, `const P = e; out(NAMES);`, `const P = e; if (t) return out(e);`, `const P = e; f.push(() => e);`]) {
    const names = [...new Set(p.match(/[a-z]/g) || [])], results = [];
    for (const k in kinds) {
      const said = [], f = [];
      try { new Function('out', 't', 'f', kinds[k](`let q; for (${head.length > 1 ? head : 'q'} of ${l}) { ${body.replace(/P/, () => p).replace(/, NAMES/, names.map(n => ', ' + n).join('')).replace('NAMES', names.join() || '0').replace(/\be\b/g, head.length > 1 ? 'e' : 'q')} }`))((...v) => said.push(v.map(show).join(' ')), k.length % 2 === 0, f); } catch (e) { said.push(e.name); }
      results.push(said.concat(f.map(g => show(g()))).join(' / '));
      tries++;
    }
    out.push(l + ' ' + p + ' ' + head + ' ' + body.length + ': ' + [...new Set(results)].join(' | '));
  }
  out.push(tries);
  return out.join('\n');
})()
