// What the random programs of `fuzz.py mixed` found: small programs, each with something that only showed when two parts of the language met.
(function () {
  const out = [], show = v => out.push(typeof v === 'string' ? v : JSON.stringify(v));
  const attempt = f => { try { return f(); } catch (e) { return e.name; } };
  let seen = [];
  const odd = (v, name) => ({ valueOf() { seen.push('v' + name); return v; }, toString() { seen.push('t' + name); return name; } });
  const with_ = (name, f) => { seen = []; const v = attempt(f); show([name, typeof v === 'bigint' ? v + 'n' : v, seen]); };
  const call = (name, v) => { seen.push(name); return v; };

  // An object in a text is asked before the next part runs.
  const list = [3, 1, 2];
  show(`${list} sorted ${list.sort()} with 4 ${list.push(4), list}`);
  show('now ' + list + ' then ' + list.reverse() + ' and ' + list);
  with_('sum', () => '' + odd(1, 'a') + call('b', 1) + odd(2, 'c') + call('d', 2));
  with_('first two', () => odd(1, 'a') + '' + odd(2, 'b') + call('c', 1));
  with_('first two of a sum', () => odd(1, 'a') + (call('b', 'x') + odd(2, 'c')) + 'text' + call('d', 1));
  with_('template', () => `${odd(1, 'a')}${call('b', 1)}${odd(2, 'c')}`);
  with_('not declared', () => 'x' + odd(1, 'a') + notDeclared);
  with_('getter', () => { const o = { n: 1, get next() { return { toString: () => String(o.n) }; }, get more() { return o.n++; } }; return '' + o.next + o.more + o.next + o.more + o.next; });
  with_('no text', () => 'x' + Object.create(null) + call('a', 1));
  with_('many', () => { let s = 0; const n = () => ({ toString: () => s++ }); return eval('`' + '${n()}${s}'.repeat(70) + '`'); });

  // The number that x++ gives is asked once.
  with_('x++', () => { let x = odd(3, 'a'); const y = x++; return [x, y]; });
  with_('x--', () => { let x = odd(3n, 'a'); const y = x--; return String([x, y]); });
  with_('o.x++', () => { const o = { x: odd(3, 'a') }; const y = o.x++; return [o.x, y]; });
  with_('o[k]--', () => { const o = [odd(3, "a")], k = 0; const y = o[k]--; return [o[0], y]; });
  with_('x = x++', () => { let x = odd(3, 'a'); x = x++; return x; });
  with_('++x', () => { let x = odd(3, 'a'); const y = ++x; return [x, y]; });

  // eval in a function in the condition of a loop, which is compiled twice.
  with_('eval in while', () => { let v = 1; while ((() => eval('v'))() < 4) v++; return v; });
  with_('eval in for', () => { let v = 3; const all = []; for (let i = 0; i < [1].map(() => eval('v + i - i'))[0]; i++) all.push(i); return all; });
  with_('var by eval in while', () => { let v = 1; while ((() => eval('var w = v; w'))() < 4) v++; return v; });
  with_('with in while', () => Function('let n = 0; while ((() => { with ({ m: n }) return (() => eval("m"))(); })() < 3) n++; return n;')());

  // Whole numbers that are too large for a place are among the places all the same.
  const large = { b: 1, 3000000000: 2, 1000000000: 3, 5: 4, 4294967294: 5, 4294967295: 6, 2147483647: 7, '01000000000': 8, 999999999: 9, 4294967296: 10, '-1': 11, a: 12, 1999999999: 13 };
  large[2000000001] = 14;
  show([Object.keys(large), Object.values(large), Object.entries(large), Object.getOwnPropertyNames(large), Reflect.ownKeys(large)]);
  show(large); show({ ...large, c: 1 }); show(Object.assign({}, large)); show(JSON.parse(JSON.stringify(large)));
  { const names = []; for (const k in Object.create(large, { 4000000000: { enumerable: true }, z: { enumerable: true }, 7: { enumerable: true } })) names.push(k); show(names); }
  show(Object.keys(new Proxy(large, {}))); show(Object.keys(Object.assign(() => 1, { x: 1, 3000000000: 2, 4: 1 }))); show(Object.keys(Object.assign([7, 8], { x: 1, 4294967295: 1 })));
  { const { b, ...rest } = large; show(rest); }

  // for (k in list): what is not there any more does not come, also when the list was shorter for a while.
  with_('shorter and longer', () => { const l = [1, 2, 3, 4], all = []; for (const k in l) { all.push(k); if (k === '0') { l.length = 1; l.length = 4; } } return all; });
  with_('shorter and one far', () => { const l = [1, 2, 3, 4], all = []; for (const k in l) { all.push(k); if (k === '0') { l.length = 1; l[3] = 1; } } return all; });

  with_('holes that move', () => { const l = [1, , 3], all = []; for (const k in l) { all.push(k); l.reverse(); l.unshift(0); } return all; });
  with_('another prototype', () => { const o = Object.create({ a: 1, b: 2 }), all = []; for (const k in o) { all.push(k); Object.setPrototypeOf(o, { b: 3 }); } return all; });
  with_('no prototype', () => { const o = Object.create({ a: 1, b: 2 }), all = []; for (const k in o) { all.push(k); Reflect.setPrototypeOf(o, null); } return all; });

  // f() as the variable of a loop is an error when the loop gets there.
  with_('for (f() of [])', () => { for (call('f', 1) of []); return 'fine'; });
  with_('for (f() of [1])', () => { for (call('f', 1) of [1]); return 'fine'; });
  with_('for (f() in {})', () => { for (call('f', 1) in {}); return 'fine'; });
  with_('for (f() in o)', () => { for (call('f', 1) in { a: 1 }); return 'fine'; });
  return out.join('\n');
})()
