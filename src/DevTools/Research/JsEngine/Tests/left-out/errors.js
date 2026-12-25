// What a script gets for a part that is left out, one line for each: ../left-out.sh.
(function () {
  const out = [], log = (name, f) => { let said; try { said = String(f()); } catch (e) { said = `${e.name}: ${e.message}`; } out.push(name + ' | ' + said); };
  const run = text => { try { return (0, eval)(text); } catch (e) { return `${e.name}: ${e.message}`; } };
  log('PROXY', () => new Proxy({}, {}) && 'there');
  log('PROXY', () => typeof Proxy);
  log('EVAL', () => eval('1 + 1'));
  log('EVAL', () => new Function('return 2')());
  log('WEAKREF', () => new WeakRef({}) && 'there');
  log('WEAKREF', () => new DisposableStack() && 'there');
  log('TYPED_ARRAYS', () => new Uint8Array(2).length);
  log('BIG_INTEGERS', () => BigInt(5));
  log('REGEXP', () => new RegExp('a').test('a'));
  log('REGEXP', () => 'aXb'.match('X').index);
  log('CONSOLE_TEXT', () => typeof console.table);
  // Without a part the rest is as before.
  log('all', () => ['aXb'.replace('X', '-'), 'aXbXc'.split('X'), ' \u00a0x '.trim(), 'ΑΣ ΑΣΑ'.toLowerCase(), 'straße'.toUpperCase(), Object.keys({ b: 1, a: 2 }), 'b' in { b: 1 }, delete [1][0], Array.isArray([])].join());
  log('all', () => { let n = 0; const add = k => { n += k; return () => n; }; add(2); return add(3)() + [1, 2].map(x => x + n).join(); });
  log('all', () => Reflect.getPrototypeOf(Object.freeze(Object.create(null))) + JSON.stringify({ a: [1, { b: null }] }) + Object.isFrozen(Object.freeze({})) + Reflect.has({ a: 1 }, 'a'));
  log('all', () => { const m = new WeakMap(), k = {}; m.set(k, 1); return m.get(k) + new WeakSet([k]).has(k); });
  return out.join('\n');
})()
