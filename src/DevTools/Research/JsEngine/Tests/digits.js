// Numbers to texts and back, in every way that the language has, random ones and those that are hard: one line, a hash, for 500 numbers. Other seeds and more numbers:
// sed 's/})(1, 3000, -1)/})(SEED, COUNT, -1)/'. A line that differs: the third number is its place, and then its texts are written instead of the hash.
(function (seed, count, shown) {
  "use strict";
  const out = [], f = new Float64Array(1), u = new Uint32Array(f.buffer);
  let a = seed | 0, b = 0x9e3779b9 | 0, c = 0x243f6a88 | 0, d = 1, h = 0, detail = null;
  const bits = () => { const t = (a + b | 0) + d | 0; d = d + 1 | 0; a = b ^ b >>> 9; b = c + (c << 3) | 0; c = (c << 21 | c >>> 11) + t | 0; return t >>> 0; }; // sfc32
  for (let k = 0; k < 20; k++) bits();
  const below = n => bits() % n, made = (high, low) => { u[1] = high; u[0] = low; return f[0]; }, beside = (x, by) => { f[0] = x; const low = u[0] + by; u[1] += low < 0 ? -1 : low > 4294967295 ? 1 : 0; u[0] = low; return f[0]; };
  const text = s => { for (let k = 0; k < s.length; k++) h = Math.imul(h ^ s.charCodeAt(k), 16777619); h = Math.imul(h ^ 10, 16777619); if (detail) detail.push(s); };
  const read = x => { f[0] = x; if (x !== x) u[1] = 0x7ff80000; // which NaN it is the language leaves open
    h = Math.imul(h ^ u[0], 16777619); h = Math.imul(h ^ u[1], 16777619); if (detail) detail.push('=' + u[1].toString(16) + '.' + u[0].toString(16)); };

  const kinds = [
    () => made(bits(), bits()), // any bits
    () => below(10 ** (1 + below(9))) / 10 ** below(7),
    () => (below(1 << below(24)) * 2 + 1) / 2 ** (1 + below(12)), // the middle of what toFixed can say
    () => (below(100000) * 10 + 5) / 10 ** (1 + below(6)), // as close to it as a double comes
    () => made(bits() >>> 12 + below(20), bits()), // below the normal ones
    () => beside(Number('1e' + (below(632) - 323)), below(7) - 3),
    () => beside(2 ** (below(2098) - 1074), below(7) - 3),
    () => bits() * 2 ** below(40) + below(1000), // whole
    () => 9007199254740992 + below(2000) - 1000,
    () => bits() / 7 * Number('1e' + (below(40) - 20)) + below(100), // what arithmetic leaves
    () => Math.fround(below(1000000) / 1000),
    () => below(2000) - 1000,
  ];
  const few = most => below(4) ? below(Math.min(most, 8)) : below(most);

  // The digits of the point between x and the next double, and beside it.
  function middle(x) {
    f[0] = x;
    const exponent = u[1] >>> 20 & 2047, m = (BigInt((u[1] & 0xfffff) + (exponent ? 0x100000 : 0)) << 32n | BigInt(u[0])) * 2n + 1n, q = (exponent || 1) - 1076;
    let s = String(q < 0 ? m * 5n ** BigInt(-q) : m << BigInt(q)), e = Math.min(q, 0);
    switch (below(6)) {
      case 0: break;
      case 1: s += '1'; e--; break;
      case 2: s += '0'.repeat(below(30)) + below(2); e -= s.length - s.replace(/0*[01]$/, '').length; break;
      case 3: s = String(BigInt(s) - 1n); break;
      default: { const keep = 15 + below(12); if (s.length > keep) { e += s.length - keep; s = s.slice(0, keep); } }
    }
    const point = below(s.length + 1);
    return below(3) ? s + 'e' + e : '0'.repeat(below(3)) + s.slice(0, point) + '.' + s.slice(point) + (below(2) ? 'e' : 'E+').slice(0, e + s.length - point < 0 ? 1 : 2) + (e + s.length - point);
  }

  for (let n = 0; n < count; n++) {
    if (n % 500 === 0) { h = 0x811c9dc5 | 0; detail = n / 500 === shown ? [] : null; }
    let x = kinds[n % kinds.length]();
    if (x - x !== 0) x = made(u[1] & 0xbfffffff, u[0]);
    if (below(3) === 0) x = -x;
    const base = 2 + below(35), t = String(x), decimals = few(101), digits = 1 + few(100), radix = x.toString(base), fixed = x.toFixed(decimals), precise = x.toPrecision(digits), raised = below(3) ? x.toExponential(few(101)) : x.toExponential();
    text(t); text(radix); text(fixed); text(precise); text(raised); text(JSON.stringify([x, { x: -x }])); text(x.toLocaleString('en-US', { maximumFractionDigits: few(20) }));
    read(+t); read(parseFloat(t + 'x')); read(JSON.parse(t)); read(Number(fixed)); read(parseFloat(precise)); read(+(' ' + raised + '\n')); read(parseInt(radix, base)); read(parseInt(t)); read(parseInt(fixed, 7 + below(4)));
    if (Number(t) !== x) out.push(n + ' ' + t + ' does not come back');
    if (n % 6 === 0) { const s = middle(Math.abs(x)); if (detail) detail.push(s); read(Number(s)); read(-parseFloat('-' + s)); read(JSON.parse('[' + s.replace(/^0+(?=\d)|^(?=\.)/, m => m ? '' : '0').replace(/\.(?=[eE]|$)/, '') + ']')[0]); }
    if (n % 500 === 499) out.push(detail ? detail.join('\n') : n + ' ' + (h >>> 0).toString(16));
  }
  return out.join('\n');
})(1, 3000, -1)
