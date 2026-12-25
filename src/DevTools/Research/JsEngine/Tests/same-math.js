// The module DeterministicMath: the same bits as Node, whose V8 has them from fdlibm too. A hash of the results for each function; with shown = 'sin' the arguments and results of that one.
// The power is not V8's, which asks the device: its hash is written here, and it came from V8's C++ text of fdlibm with the other last step.
(function (seed, count, shown) {
  const f = new Float64Array(1), u = new Uint32Array(f.buffer), mix = x => { x = Math.imul(x ^ x >>> 16, 0x45d9f3b); return x ^ x >>> 16; };
  let state = seed | 0;
  const bits = () => { state = state + 0x9e3779b9 | 0; return mix(mix(state)) >>> 0; };
  const hex = x => { if (x !== x) return 'NaN'; f[0] = x; return u[1].toString(16).padStart(8, '0') + u[0].toString(16).padStart(8, '0'); };
  const part = () => (bits() * 2097152 + (bits() >>> 11)) / 9007199254740992;
  const wide = (least, most) => { u[0] = bits(); u[1] = bits() & 0x800fffff | 1023 + least + bits() % (most - least) << 20; return f[0]; };
  const special = [0, -0, 1, -1, 2, -2, 0.5, -0.5, Infinity, -Infinity, NaN, 5e-324, -5e-324, 2.2250738585072014e-308, 1.7976931348623157e308, 3, 10, 1024, -1023, -1074, 709.782712893384, 710.4758600739439, 745.13, -745.1332191019411, 22, 1e-300, 1.5, -1.5,
    4503599627370497, 9007199254740992, 0.9999999999999999, 1.0000000000000002, 1e300, 4294967296, Math.PI, Math.PI / 2, Math.PI / 4, 1e22, 2.75, 0.4375, 0.6875, 1.1875, 2.4375, 6381956970095103 * 2 ** 797, 5319372648326541 * 2 ** 200, 7e22];
  const any = () => { const k = bits() % 10; return k < 1 ? special[bits() % special.length] : k < 2 ? wide(-1022, 1023) : k < 3 ? wide(-30, 40) : k < 4 ? (bits() % 200 - 100) * Math.PI / 4 * (1 + (bits() % 5 - 2) * 2 ** -(20 + bits() % 33)) : k < 7 ? part() * 2 - 1 : k < 9 ? (part() * 2 - 1) * 20 : (part() * 2 - 1) * 750; };
  const lines = [];
  for (const name of ['sin', 'cos', 'tan', 'asin', 'acos', 'atan', 'atan2', 'exp', 'log', 'log2', 'log10', 'log1p', 'expm1', 'cbrt', 'sinh', 'cosh', 'tanh', 'asinh', 'acosh', 'atanh', 'pow']) {
    let hash = 0;
    for (let k = 0; k < count; k++) {
      const x = name === 'pow' && k % 3 ? Math.abs(any()) : any(), y = k % 5 ? any() : bits() % 41 - 20, z = hex(Math[name](x, y));
      if (name === shown) lines.push(hex(x) + ' ' + hex(y) + ' ' + z);
      for (let i = 0; i < z.length; i++) hash = Math.imul(hash, 31) + z.charCodeAt(i) | 0;
    }
    lines.push(name + ' ' + (name === 'pow' && typeof process === 'object' ? -158047604 : hash));
  }
  const wrong = []; // glibc's own power has 10 ** 23 wrong
  if (typeof process !== 'object') for (let k = -200; k <= 200; k++) if (10 ** k !== Number('1e' + k)) wrong.push(k);
  let whole = 0;
  for (let b = 2; b < 200; b++) for (let e = 2, x = b * b; x < 2 ** 53; e++, x *= b) if (b ** e !== x || Math.pow(-b, e) !== (e % 2 ? -x : x)) whole++;
  lines.push('powers of ten: ' + wrong.length + ', whole ones: ' + whole + ', roots: ' + [4 ** 0.5, 2 ** 0.5 === Math.SQRT2, (-8) ** (1 / 3), 0 ** 0, 1 ** Infinity, (-2) ** 3]);
  return lines.join('\n');
})(1, 3000, '')
