"""hostile.py SEED COUNT: a script that calls the functions of the library with things nobody should give them. It must end with "done": an exception of .NET ends the host."""
import random, sys
r = random.Random(int(sys.argv[1]))
print('''(function () {
const seen = new Set, all = [];
function find(o, path, depth) {
  if (o === null || typeof o !== 'object' && typeof o !== 'function' || seen.has(o) || depth > 4) return;
  seen.add(o);
  if (typeof o === 'function') all.push([path, o]);
  for (const k of Reflect.ownKeys(o)) { const d = Object.getOwnPropertyDescriptor(o, k); for (const x of [d.value, d.get, d.set]) find(x, path + '.' + String(k), depth + 1); }
  find(Object.getPrototypeOf(o), path + '^', depth + 1);
}
find(globalThis, '', 0);
for (const x of [[].values(), [].values().map(x => x), Iterator.from({ next() { } }), new Map().entries(), new Set().values(), 'a'[Symbol.iterator](), 'a'.matchAll(/a/g), (function* () { })(), (async function* () { })()]) find(x, 'it', 0);
let calls = 0;
const odd = [() => undefined, () => null, () => NaN, () => -1, () => 0, () => 1.5, () => 2 ** 31, () => 2 ** 53, () => -Infinity, () => Infinity, () => 'a', () => '', () => '\\ud800', () => Symbol('s'), () => Symbol.iterator, () => true,
  () => [], () => [1, , 3], () => Object.freeze([3, 1, 2]), () => { const a = [1, 2]; a[9000] = 1; return a; }, () => Object.defineProperty([1, 2], 0, { get() { a0.length = 0; return 1; } }), () => ({}), () => Object.create(null), () => ({ length: 3, 0: 1, 2: 5 }), () => ({ length: -5 }), () => ({ length: 1000 }), () => ({ length: Symbol() }),
  () => ({ next: 1 }), () => ({ next() { return 1; } }), () => ({ next() { return { value: 1, done: calls++ %% 5 === 0 }; }, return: 1 }), () => ({ [Symbol.iterator]: 1 }), () => ({ [Symbol.iterator]() { return { next: 0 }; } }), () => ({ size: 1, has() { return true; }, keys() { return { next: 1 }; } }), () => ({ size: 2, has() { a0.clear?.(); }, keys: () => [1, 2].values() }),
  () => ({ valueOf() { throw 1; }, toString() { throw 2; } }), () => ({ valueOf: 1, toString: () => ({}) }), () => ({ [Symbol.toPrimitive]() { return {}; } }), () => ({ get constructor() { throw 3; } }), () => ({ constructor: { [Symbol.species]: function () { return Object.freeze({}); } } }),
  () => new Map([[1, 2], [NaN, 3]]), () => new Set([1, 2, 3]), () => new WeakMap, () => new WeakSet, () => /(a)|b/gy, () => { const x = /a/; x.exec = () => ({ length: -1 }); return x; }, () => [1, 2, 3].values(), () => [1].values().map(x => x), () => (function* () { yield 1; yield 2; })(), () => Promise.resolve(1), () => new WeakRef({}), () => new FinalizationRegistry(() => { }),
  () => function () { return this; }, () => () => { throw 4; }, () => x => x, () => class { constructor() { throw 5; } }, () => class A extends Array { }, () => Object.defineProperty(function () { }, 'prototype', { value: 1 }), () => (function () { return arguments; })(1, 2), () => Object('text'), () => Object(1), () => globalThis === undefined ? 1 : Object.create([1, 2, 3]), () => new Error('x'), () => Array.prototype, () => a0];
let a0 = [];
let n = 0, state = %d;
function pick(l) { state = Math.imul(state ^ state >>> 15, 1 | state) + 0x6D2B79F5 | 0; return l[(state >>> 0) %% l.length]; }
const left = new Set(['.print', '.eval', '.queueMicrotask', '.RegExp', '.Object.prototype.__proto__', '.Object.setPrototypeOf', '.Reflect.setPrototypeOf']);
const usable = all.filter(([p]) => !left.has(p));
for (let i = 0; i < %d; i++) {
  const [path, f] = pick(usable), self = a0 = pick(odd)(), args = [];
  if (self === Array.prototype && !/includes|indexOf|slice|map|filter|at$|join|toString/.test(path)) continue;
  while (args.length < 4 && pick([1, 1, 1, 0])) { const x = pick(odd)(); if (x !== Array.prototype) args.push(x); }
  if (args.includes(2 ** 31) && /repeat|pad/.test(path)) continue;
  try { const x = pick([0, 1, 2, 3]) ? Reflect.apply(f, self, args) : Reflect.construct(f, args, pick([f, f, function () { }])); n++; if (x && typeof x.next === 'function') { x.next(); if (typeof x.return === 'function') x.return(); } if (x && typeof x.catch === 'function') x.catch(() => { }); } catch (e) { n += 0.001; }
}
return 'done ' + (n > %d / 10);
})()''' % (r.randrange(1 << 30), int(sys.argv[2]), int(sys.argv[2])))
