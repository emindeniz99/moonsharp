// What bits and bytes cost: ns for one round of each line, the empty loop taken off. README.md, "Bits and bytes", has the numbers. No test: `app run Tests/bits.js`.
(function () {
  const lines = [], N = 60000;
  let empty = 0;
  const time = (name, f) => {
    let best = Infinity, check = f(N);
    for (let r = 0; r < 7; r++) { const start = Date.now(); let n = 0, now; do { f(N); n++; now = Date.now(); } while (now - start < 12); best = Math.min(best, (now - start) / n / N * 1e6); }
    lines.push(name.padEnd(46) + ' ' + Math.max(0, best - empty).toFixed(1)); if (!name.length) { empty = best; lines.pop(); }
  };
  time('', n => { for (let i = 0; i < n; i++) { } });

  time('32: f |= 1 << 5', n => { let f = 0; for (let i = 0; i < n; i++) f |= 1 << 5; return f; });
  time('32: (f & 32) !== 0', n => { let f = 33, c; for (let i = 0; i < n; i++) c = (f & 32) !== 0; return c; });
  time('32: h = Math.imul(h ^ b, P)', n => { let h = 0x811c9dc5; for (let i = 0; i < n; i++) h = Math.imul(h ^ 7, 16777619); return h >>> 0; });
  time('32: xorshift32', n => { let x = 1; for (let i = 0; i < n; i++) { x ^= x << 13; x ^= x >>> 17; x ^= x << 5; } return x; });
  time('32: sfc32', n => { let a = 1, b = 2, c = 3, d = 4, t; for (let i = 0; i < n; i++) { t = (a + b | 0) + d | 0; d = d + 1 | 0; a = b ^ b >>> 9; b = c + (c << 3) | 0; c = (c << 21 | c >>> 11) + t | 0; } return t; });

  time('64: f |= BIT', n => { const BIT = 1n << 40n; let f = 0x123456789abn; for (let i = 0; i < n; i++) f |= BIT; return f; });
  time('64: (f & BIT) !== 0n', n => { const BIT = 1n << 40n; let f = 0x123456789abn, c; for (let i = 0; i < n; i++) c = (f & BIT) !== 0n; return c; });
  time('64: two numbers, hi |= 256', n => { let hi = 5; for (let i = 0; i < n; i++) hi |= 1 << 8; return hi; });
  time('64: FNV-1a', n => { const P = 0x100000001b3n; let h = 0xcbf29ce484222325n; for (let i = 0; i < n; i++) h = BigInt.asUintN(64, (h ^ 7n) * P); return h; });
  time('64: xorshift64', n => { const M = 0xffffffffffffffffn; let x = 88172645463325252n; for (let i = 0; i < n; i++) { x ^= x << 13n & M; x ^= x >> 7n; x ^= x << 17n & M; } return x; });
  time('64: id === other', n => { const a = 76561198000000001n, b = a + 0n; let c; for (let i = 0; i < n; i++) c = a === b; return c; });
  time('64: map.get(id)', n => { const m = new Map([[76561198000000001n, 1]]), a = 76561198000000000n + 1n; let c; for (let i = 0; i < n; i++) c = m.get(a); return c; });
  time('64: map.get(text)', n => { const m = new Map([['76561198000000001', 1]]), a = '76561198000000001'; let c; for (let i = 0; i < n; i++) c = m.get(a); return c; });
  time('64: hi * 4294967296 + lo', n => { let hi = 17825792, lo = 5, c; for (let i = 0; i < n; i++) c = hi * 4294967296 + lo; return c; });

  const bytes = new ArrayBuffer(32), d = new DataView(bytes), u8 = new Uint8Array(bytes), u32 = new Uint32Array(bytes), f32 = new Float32Array(bytes), b64 = new BigUint64Array(bytes);
  time('bytes: d.setUint32(4, v)', n => { for (let i = 0; i < n; i++) d.setUint32(4, 77777); });
  time('bytes: v = d.getUint32(4)', n => { let v; for (let i = 0; i < n; i++) v = d.getUint32(4); return v; });
  time('bytes: u32[1] = v', n => { for (let i = 0; i < n; i++) u32[1] = 77777; });
  time('bytes: v = u32[1]', n => { let v; for (let i = 0; i < n; i++) v = u32[1]; return v; });
  time('bytes: 4 bytes by shifts', n => { const v = 77777; for (let i = 0; i < n; i++) { u8[4] = v >>> 24; u8[5] = v >>> 16; u8[6] = v >>> 8; u8[7] = v; } });
  time('bytes: d.setBigUint64(8, id)', n => { const id = 76561198000000001n; for (let i = 0; i < n; i++) d.setBigUint64(8, id); });
  time('bytes: id = d.getBigUint64(8)', n => { d.setBigUint64(8, 76561198000000001n); let v; for (let i = 0; i < n; i++) v = d.getBigUint64(8); return v; });
  time('bytes: b64[1] = id', n => { const id = 76561198000000001n; for (let i = 0; i < n; i++) b64[1] = id; });
  time('bytes: id = b64[1]', n => { b64[1] = 76561198000000001n; let v; for (let i = 0; i < n; i++) v = b64[1]; return v; });

  // One message: a kind, an id of 32 bits, a place, health. 15 bytes, or 49 as JSON.
  const unit = { kind: 3, id: 77777, x: 12.5, y: -3.25, hp: 100 };
  time('message: written with DataView', n => { for (let i = 0; i < n; i++) { d.setUint8(0, unit.kind); d.setUint32(1, unit.id); d.setFloat32(5, unit.x); d.setFloat32(9, unit.y); d.setUint16(13, unit.hp); } });
  time('message: read with DataView', n => { let m; for (let i = 0; i < n; i++) m = { kind: d.getUint8(0), id: d.getUint32(1), x: d.getFloat32(5), y: d.getFloat32(9), hp: d.getUint16(13) }; return m; });
  time('message: written with typed arrays', n => { for (let i = 0; i < n; i++) { u8[0] = unit.kind; u32[1] = unit.id; f32[2] = unit.x; f32[3] = unit.y; u32[4] = unit.hp; } });
  time('message: read with typed arrays', n => { let m; for (let i = 0; i < n; i++) m = { kind: u8[0], id: u32[1], x: f32[2], y: f32[3], hp: u32[4] }; return m; });
  time('message: JSON.stringify', n => { let s; for (let i = 0; i < n; i += 4) s = JSON.stringify(unit); return s; });
  time('message: JSON.parse', n => { const s = JSON.stringify(unit); let m; for (let i = 0; i < n; i += 4) m = JSON.parse(s); return m; });
  return lines.map(l => l.startsWith('message: JSON') ? l.slice(0, 46) + ' ' + (l.slice(46) * 4).toFixed(1) : l).join('\n');
})()
