// Big integers: what the language says about them beside other values, and long ones. Random expressions are in fuzz.py bigints.
(function () {
  const out = [];
  const show = v => typeof v === 'bigint' ? v + 'n' : Array.isArray(v) ? '[' + v.map(show).join() + ']' : typeof v === 'object' && v !== null ? '{' + v + '}' : typeof v + ' ' + String(v);
  // Node says "undefined must be positive" of a negative exponent and writes a long text in full.
  const t = (name, f) => { let s; try { s = show(f()); } catch (e) { s = e.name + ': ' + (e.message.includes('must be positive') ? 'Exponent must be non-negative' : e.message.slice(0, 90)); } out.push(name + ' ' + s); };

  t('literals', () => [0n, 00000 + 0, 1_000n, 0xFFn, 0Xffn, 0o17n, 0b101n, -0n, - -5n, 123456789012345678901234567890n, 0xfedcba9876543210fedcba98n]);
  t('typeof', () => [typeof 1n, typeof Object(1n), typeof BigInt, typeof -1n]);
  t('mix', () => 1n + 1); t('mix', () => 1 - 1n); t('mix', () => 1n * undefined); t('mix', () => null / 1n); t('mix', () => true % 1n); t('mix', () => 1n - '1'); t('mix', () => 1n & 1); t('mix', () => 1n ^ -1); t('mix', () => -1 ^ 1n); t('mix', () => 1n ^ 4294967295);
  t('mix', () => 1n << 1); t('mix', () => 1n ** 1); t('mix', () => 1n + Symbol()); t('mix', () => 1n * Symbol()); t('mix', () => { let a = 1n; a += 1; });
  t('text', () => [1n + '1', '1' + 1n, 1n + 2n + 'x' + 3n + 4n, `${1n}${2n}`, [1n] + 1n, 'x' + -5n]);
  t('objects', () => [Object(1n) + 1n, { valueOf: () => 2n } * 3n, 5n - { [Symbol.toPrimitive]: () => 2n }, [] + 1n, { valueOf: () => 2n } + '']);
  t('order of the conversions', () => { const seen = []; const o = (n, v) => ({ valueOf() { seen.push(n); return v; } }); try { o(1, 1n) + o(2, 1); } catch (e) { seen.push(e.name); } try { o(3, 1) * o(4, 1n); } catch (e) { seen.push(e.name); } o(5, 1n) < o(6, 2); return seen; });
  t('+', () => +1n); t('+', () => +Object(1n)); t('>>>', () => 1n >>> 0n); t('>>>', () => 1n >>> 1); t('/', () => 1n / 0n); t('%', () => 1n % 0n); t('**', () => 2n ** -1n); t('**', () => 0n ** 0n);
  t('**', () => [2n ** 0n, (-2n) ** 63n, 0n ** 5n, 1n ** 100000000000000000000n, (-1n) ** 100000000000000000001n, 0n ** 100000000000000000000n, 3n ** 100n, (-4n) ** 33n, 10n ** 40n]);
  t('**', () => 2n ** 10000000000n); t('**', () => 3n ** 1000000000000000000000n); t('<<', () => 1n << 10000000000n); t('<<', () => 1n << 100000000000000000000n); t('>>', () => 1n >> -100000000000000000000n);
  t('largest', () => { const a = 1n << 1073741823n; try { a + a; } catch (e) { return e.message + (a > 0n) + (a - 1n < a); } }); t('largest', () => typeof (1n << 1073741824n));
  t('shifts', () => [1n << 0n, 0n << 10000000000n, 1n << 32n, -1n << 31n, 5n >> 1n, -5n >> 1n, -4n >> 1n, -1n >> 100n, 1n >> 100000000000000000000n, -7n >> 100000000000000000000n, 5n << -1n, 5n >> -1n, -4294967296n >> 32n, -4294967297n >> 32n, -(2n ** 64n) + 1n >> 64n]);
  t('~', () => [~0n, ~1n, ~-1n, ~4294967295n, ~-4294967296n, ~(2n ** 64n - 1n), ~~5n, ~Object(5n), ~~5.5, ~'7', ~{}, -1 ^ 5]);
  t('bits', () => [-4n & -4294967295n, -4294967296n ^ 4294967295n, 5n & -1n, -5n | 3n, -5n ^ -3n, 0n & -1n, -1n & 0xffffffffffffffffn, -18446744073709551616n | 1n, 5n ^ 5n, -5n ^ -5n]);
  t('++', () => { let a = 1n, b = -1n; const o = { x: 9n }; return [a++, a, ++a, -a, a--, --a, b++, b++, b--, b, o.x++, o.x, --o.x, -b]; });
  t('++', () => { let a = Object(1n), b = '5', c = { valueOf: () => 7n }; a++; b++; return [a, b, c++, c, typeof c]; });
  t('loops', () => { let n = 0n, s = ''; for (let i = 0n; i < 5n; i++) n += i; for (let i = 0n; i < 3; i++) s += i; for (let i = 5n; i > 2; i -= 2n) s += i; for (let i = -1; i < 2n; i++) s += i; return [n, s]; });
  t('compound', () => { let a = 7n; a += 5n; a *= 3n; a -= 1n; a /= 4n; a %= 5n; a <<= 70n; a |= 1n; a ^= 3n; a &= ~1n; a >>= 3n; a **= 2n; return a; });
  t('truth', () => [!0n, !1n, !-1n, !!0n, 0n || 1n, 1n && 2n, 0n ?? 1n, 0n ? 1 : 2, 1n ? 1 : 2, Boolean(0n)]);
  t('===', () => [1n === 1n, 2n ** 70n === 2n ** 70n, 1n === 1, 1n === -1n, 0n === -0n, 1n !== 2n, 1n === '1', Object(1n) === Object(1n), (a => a === a)(Object(1n))]);
  t('==', () => [1n == 1, 1n == '1', 1n == ' 0x1 ', 1n == true, 0n == false, 0n == '', 0n == null, 0n == undefined, 1n == 1.5, 1n == NaN, 1n == 'x', 1n == Symbol(), 1n == Object(1n), 2n == [2], 9007199254740993n == 9007199254740992, 9007199254740993n == 9007199254740993, 1n != 2]);
  t('<', () => [1n < 2, 2 < 1n, 1n < 1.5, 1.5 < 2n, 1n <= 1, 1n < NaN, 1n >= NaN, NaN > 1n, 1n < Infinity, -Infinity < 1n, -1n < -0.5, 1n < '2', '10' > 9n, 1n < 'x', 1n >= 'x', null < 1n, undefined < 1n, 10n ** 400n < Infinity, 10n ** 400n > 1e308, -(10n ** 400n) < -1e308, 2n ** 1024n > Number.MAX_VALUE, 0n < 5e-324, 0n > -5e-324]);
  t('<', () => 1n < Symbol()); t('sort', () => [3n, 1, 2n, 10, 4n, 0.5].sort((a, b) => a < b ? -1 : a > b ? 1 : 0)); t('sort', () => [3n, 1, 10n, 9n].sort()); t('sort', () => [3n, 1n].sort((a, b) => a - b));
  t('switch', () => { switch (5n) { case 5: return 'number'; case 5n: return 'big'; } });
  t('BigInt', () => ['', ' ', '0', '-0', '+7', '-7', ' 0x1F\n', '0XfF', '0o17', '0B101', '\u00a07\ufeff', '000123', '9'.repeat(40), 5, -0, 1e21, -(2 ** 70), 2 ** 1023, true, false, [7], { valueOf: () => 5 }, Object(9n)].map(v => BigInt(v)));
  for (const v of ['1.5', '1e3', '1n', '1_0', '-0x1', '+0b1', '0x', '0o8', '0b2', '- 7', '+', '-', '--1', '1 2', 'x', 'Infinity', '\u0661', 1.5, NaN, Infinity, 5e-324, undefined, null, Symbol('s'), {}, () => 1]) t('BigInt', () => BigInt(v));
  t('BigInt', () => new BigInt(5)); t('BigInt', () => BigInt()); t('BigInt', () => new (class extends BigInt { })()); t('BigInt', () => [BigInt.name, BigInt.length, BigInt.prototype.constructor === BigInt, Object.keys(BigInt).length, 'BigInt' in globalThis]);
  t('names', () => [...Reflect.ownKeys(BigInt), ...Reflect.ownKeys(BigInt.prototype)].map(String).sort().join());
  t('lengths', () => [BigInt.asIntN, BigInt.asUintN, BigInt.prototype.toString, BigInt.prototype.valueOf, BigInt.prototype.toLocaleString].map(f => f.name + f.length));
  t('asIntN', () => [0, 1, 8, 32, 33, 63, 64, 65, 200].map(b => [255n, -255n, 128n, -128n, -129n, 2n ** 63n, -(2n ** 63n), 2n ** 64n - 1n, 0n, 2n ** 31n, -(2n ** 32n)].map(n => [BigInt.asIntN(b, n), BigInt.asUintN(b, n)])));
  t('asIntN', () => [BigInt.asIntN('3', '7'), BigInt.asIntN(3.9, 12n), BigInt.asIntN(undefined, 1n), BigInt.asIntN(2 ** 53 - 1, -7n), BigInt.asUintN(2 ** 53 - 1, 7n), BigInt.asUintN(3, true), BigInt.asUintN(-0.5, 5n)]);
  for (const a of [[-1, 1n], [2 ** 53, 1n], [Infinity, 1n], [3, 5], [3], [], [3, null], [1n, 1n], [3, 'x'], [2 ** 53 - 1, -1n], [Symbol(), 1n]]) { t('asIntN', () => BigInt.asIntN(...a)); t('asUintN', () => BigInt.asUintN(...a)); }
  t('toString', () => { const n = 2n ** 100n - 12345678901234567890n, a = []; for (let r = 2; r <= 36; r++) a.push(n.toString(r), (-n).toString(r), (0n).toString(r), BigInt(r).toString(r), (BigInt(r) ** 40n).toString(r), (BigInt(r) ** 40n - 1n).toString(r)); return a; });
  t('toString', () => [(5n).toString(), (5n).toString(undefined), (255n).toString('16'), (5n).toString(2.9), Object(255n).toString(36), (10n ** 9n).toString(), (10n ** 18n + 1n).toString(), (1234567n).toLocaleString().replace(/,/g, ''), BigInt.prototype.toString.call(Object(5n))]);
  for (const r of [1, 37, 0, null, NaN, 2n, Symbol()]) t('toString', () => (5n).toString(r)); t('toString', () => BigInt.prototype.toString.call(5)); t('valueOf', () => BigInt.prototype.valueOf.call('5')); t('valueOf', () => [Object(5n).valueOf(), (5n).valueOf()]); t('valueOf', () => BigInt.prototype.valueOf());
  t('Number', () => [Number(5n), Number(-(2n ** 64n)), Number(9007199254740993n), Number(9007199254740995n), Number(2n ** 1024n - 2n ** 970n - 1n), Number(2n ** 1024n - 2n ** 970n), Number(-(10n ** 400n)), Number(Object(3n)), new Number(3n), Number(2n ** 64n + 2n ** 11n), Number(2n ** 64n + 2n ** 11n + 1n), Number(0n)]);
  t('numbers', () => [parseInt(12n), parseFloat(12n), Number.isInteger(5n), Number.isNaN(5n), String(5n), Number.parseInt('5', 8n > 7 ? 10 : 2)]); for (const f of [Math.max, isNaN, isFinite, Math.abs, n => new Date(n), n => 'a'.repeat(n), n => [1].at(n), n => 'abc'.slice(n), n => Array.from({ length: n }), n => new Uint8Array(1).fill(n)]) t('numbers', () => f(1n));
  t('keys', () => { const o = { 1n: 'a', 0x10n: 'b', [2n]: 'c', 12345678901234567890n: 'd', 0b11n() { return 'e'; }, get 7n() { return 'f'; } }; o[3n * 3n] = 'g'; const { 1n: x, 0x10n: y } = o; return [Object.keys(o).join(), o[1], o[16n], o['2'], o[12345678901234567890n], o[3n](), o[7n], o[9], x, y, 2n in o, delete o[2n], 2n in o]; });
  t('keys', () => { class A { 1n = 5; static 2n() { return 6; } 0x3n() { return 7; } } return [new A()[1], A[2](), new A()[3](), [1, 2][1n], 'abc'[2n], [1, 2][-1n]]; });
  t('collections', () => { const m = new Map([[1n, 'a'], [1, 'b'], [2n ** 70n, 'c'], [-1n, 'd']]), s = new Set([1n, 1n, 1, 0n, -0n, 2n ** 64n, 2n ** 64n]); return [m.get(1n), m.get(1), m.get(2n ** 70n), m.get(-1n), m.has(3n), s.size, [1n].includes(1n), [1n].indexOf(1n), [1n].includes(1), [5n, 2n ** 80n].lastIndexOf(2n ** 80n), Object.is(1n, 1n), Object.is(0n, -0n)]; });
  t('weak', () => new WeakSet([1n])); t('weak', () => new WeakMap([[1n, 1]]));
  t('JSON', () => JSON.stringify(1n)); t('JSON', () => JSON.stringify({ a: [1n] })); t('JSON', () => JSON.stringify(Object(1n))); t('JSON', () => JSON.stringify({ a: 1n }, (k, v) => typeof v === 'bigint' ? v + 'n' : v));
  t('JSON', () => { BigInt.prototype.toJSON = function () { 'use strict'; return typeof this + this; }; try { return JSON.stringify([1n, Object(2n), { a: 3n }]); } finally { delete BigInt.prototype.toJSON; } });
  t('Object', () => [Object.prototype.toString.call(1n), Object.prototype.toString.call(Object(1n)), Object(1n) instanceof BigInt, 1n instanceof BigInt, Object.getPrototypeOf(1n) === BigInt.prototype, (1n).x, (1n).constructor === BigInt, Object.keys(1n).length, Object.assign({}, 5n) !== null, 1n?.toString()]);
  t('properties', () => { 'use strict'; (1n).x = 5; }); t('properties', () => { BigInt.prototype.half = function () { return this / 2n; }; Object.defineProperty(BigInt.prototype, 'twice', { configurable: true, get() { return this * 2n; } }); try { return [(9n).half(), (9n).twice]; } finally { delete BigInt.prototype.half; delete BigInt.prototype.twice; } });
  t('mistakes', () => { const a = 1n; a(); }); t('mistakes', () => { const a = 1n; a.b(); }); t('mistakes', () => (1n).x.y); t('mistakes', () => 'a' in 1n); t('mistakes', () => ({}) instanceof 1n); t('mistakes', () => { const a = 1n; return [...a]; });
  t('syntax', () => ['1.5n', '1e3n', '01n', '08n', '.5n', '1nn', '1n2', '0xn', '1_n', '1n.5', '--1n', '1n++', '-1n ** 2n', '1n.toString()', '-(1n) ** 2n', '0b12n'].map(s => { try { new Function('return ' + s); return 'yes'; } catch (e) { return e.name; } }));
  t('eval', () => [new Function('a', 'return a + 5n')(1n), (0, eval)('0xffn ** 3n')]);

  // Around 32, 53, 64 and 128 bits: up to 128 the engine has ways of their own, and what they cannot hold goes another one.
  const edges = [0n, 1n, 5n, 2n ** 31n, 2n ** 32n - 1n, 2n ** 32n + 1n, 2n ** 53n - 1n, 2n ** 53n, 2n ** 53n + 1n, 2n ** 63n - 1n, 2n ** 63n, 2n ** 63n + 1025n, 2n ** 64n - 1n, 2n ** 64n, 2n ** 64n + 1n, 0xff00000000000001n,
    0x80000001ffffffffn, 0x8000000000000001ffffffffn, 2n ** 127n - 1n, 2n ** 127n, 2n ** 127n + 2n ** 74n + 1n, 2n ** 128n - 1n, 2n ** 128n, 2n ** 128n + 1n, 2n ** 128n - 2n ** 64n];
  edges.push(...edges.slice(1).map(n => -n));
  for (const a of edges) {
    const line = [a, Number(a), -a, ~a, String(a), a.toString(16), BigInt(String(a)) === a, Object.is(a, a + 1n - 1n), new Map([[a + 1n, 1]]).has(a - 1n + 2n)];
    for (const b of edges)
      line.push([a + b, a - b, a * b, b ? a / b : 0n, b ? a % b : 0n, a & b, a | b, a ^ b, BigInt.asUintN(64, a * b), BigInt.asIntN(64, a + b)].map(n => n.toString(36)).join(), a < b, a >= b, a === b, a < Number(b), a > Number(b), a == Number(b));
    for (const n of [1, 31, 32, 63, 64, 65, 96, 127, 128, 129]) line.push(a << BigInt(n), a >> BigInt(n), a << BigInt(-n), BigInt.asUintN(n, a), BigInt.asIntN(n, a));
    out.push(line.join(' '));
  }

  // Long ones: every pair of lengths around those where a multiplication takes another way, with digits that are all ones or zeros among them.
  let seed = 12345;
  const random = () => seed = (Math.imul(seed, 1103515245) + 12345) >>> 0;
  const digit = () => { const k = random() >>> 28; return k < 3 ? 0n : k < 6 ? 0xffffffffn : k === 6 ? 0x80000000n : k === 7 ? 1n : BigInt((random() >>> 16) * 65536 + (random() >>> 16)); };
  const make = n => { let s = '0x1'; for (let k = 1; k < n; k++) s += digit().toString(16).padStart(8, '0'); return BigInt(s) << BigInt(random() >>> 27) | digit(); };
  const prime = 2n ** 61n - 1n, sum = n => (n % prime).toString(36) + ':' + (n & 0xffffffffn) + ':' + (n >> 90n) % 1000n;
  const lengths = [1, 2, 3, 5, 31, 47, 48, 49, 50, 64, 95, 96, 97, 98, 99, 100, 150, 193, 260, 401, 800, 1601], numbers = lengths.map(make);
  numbers.forEach((a, i) => numbers.forEach((b, j) => {
    const product = a * b, quotient = a / b, rest = a % b, near = product - 1n;
    out.push(lengths[i] + ' ' + lengths[j] + ' ' + [product, quotient, rest, a - b, a ^ -b, -a & b, near / b, near % b].map(sum).join(' ') + ' ' + (product === b * a) + (quotient * b + rest === a) + (product / a === b) + (near / b === a - 1n && near % b === b - 1n));
  }));
  numbers.forEach((a, i) => { const s = a.toString(), h = (-a).toString(16), x = a.toString(7), y = a.toString(32); out.push(lengths[i] + ' ' + s.length + s.slice(0, 20) + s.slice(-20) + ' ' + h.length + h.slice(-9) + ' ' + x.length + x.slice(-20) + ' ' + y.length + y.slice(-20) + ' ' + (BigInt(s) === a) + (BigInt('-' + s) === -a) + (BigInt('0x' + h.slice(1)) === a) + Number(a) + ' ' + Number(a >> 3000n)); });
  t('powers', () => [3n ** 5000n, 12345678901234567890n ** 200n, (-7n) ** 4001n, (2n ** 200n - 1n) ** 77n, 1000n ** 3000n].map(sum));
  t('factorial', () => { let n = 1n; for (let k = 1n; k <= 1500n; k++) n *= k; const s = n.toString(); return s.length + s.slice(0, 30); });
  t('pi', () => { let q = 1n, r = 0n, t = 1n, k = 1n, m = 3n, x = 3n, s = ''; while (s.length < 300) { if (4n * q + r - t < m * t) { s += m; const a = 10n * (r - m * t); m = 10n * (3n * q + r) / t - 10n * m; q *= 10n; r = a; } else { const a = (2n * q + r) * x; m = (q * (7n * k) + 2n + r * x) / (t * x); q *= k; t *= x; x += 2n; k += 1n; r = a; } } return s; });
  return out.join('\n');
})()
