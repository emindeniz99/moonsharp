// Typed arrays and DataView with elements of 64 bits, line by line against Node, with the messages of errors. Node is not asked where V8 leaves the language: a species
// whose elements are of the other sort is an error as soon as it is made, also for subarray, and set looks at the sort before the length.
(function () {
  const out = [];
  const show = v => typeof v === 'bigint' ? v + 'n' : typeof v === 'string' ? "'" + v + "'" : Object.is(v, -0) ? '-0' : v && typeof v === 'object' && typeof v.length === 'number' ? '[' + Array.from({ length: v.length }, (_, k) => show(v[k])).join(' ') + ']' : String(v);
  const line = (name, f) => { let r; try { r = show(f()); } catch (e) { r = e instanceof Error ? e.name + ': ' + e.message : 'threw ' + show(e); } out.push(name + ': ' + r); };
  const kind = f => { try { return show(f()); } catch (e) { return e.name; } }; // where the messages are another
  const kinds = [BigInt64Array, BigUint64Array];
  const values = [0n, 1n, -1n, 5n, 255n, 2n ** 31n, 2n ** 32n - 1n, 2n ** 53n + 1n, 2n ** 63n - 1n, 2n ** 63n, 2n ** 63n + 1n, 2n ** 64n - 1n, 2n ** 64n, 2n ** 64n + 7n, -(2n ** 63n), -(2n ** 63n) - 1n, -(2n ** 64n) + 3n, 2n ** 130n + 9n, -(2n ** 130n) - 9n, 0x0102030405060708n];

  for (const C of kinds) {
    const P = C.name + ' ', a = () => new C(values);
    line(P + 'values', a);
    line(P + 'bytes', () => new Uint8Array(new C([0x0102030405060708n, -2n]).buffer));
    line(P + 'names', () => [C.length, C.name, C.BYTES_PER_ELEMENT, C.prototype.BYTES_PER_ELEMENT, new C(3).byteLength, new C(1)[Symbol.toStringTag], Object.prototype.toString.call(new C(1)), Object.getPrototypeOf(C) === Object.getPrototypeOf(Int8Array), Object.keys(new C(2)).join(), 1 in new C(1), 0 in new C(1), delete new C(1)[5]]);
    line(P + 'zeros', () => new C(2));
    for (const v of [5, 1.5, undefined, null, 'x', '1.5', Symbol('s'), NaN, {}, [1, 2]]) {
      line(P + 'refuses ' + String(v), () => new C([v]));
      line(P + 'element refuses ' + String(v), () => { new C(1)[0] = v; });
      line(P + 'fill refuses ' + String(v), () => new C(1).fill(v));
      line(P + 'with refuses ' + String(v), () => new C(1).with(0, v));
      line(P + 'DataView refuses ' + String(v), () => new DataView(new ArrayBuffer(8))['set' + C.name.slice(0, -5)](0, v));
    }
    line(P + 'takes', () => new C([true, false, '12', ' -7 ', '0xff', '', Object(3n), { valueOf() { return 4n; } }, [6n], [[8]]]));
    line(P + 'element', () => { const b = a(), o = []; b[0] = 77n; b[1] = '5'; b[2] = true; b[99] = 1n; b[-1] = 2n; b['1.5'] = 3n; b['-0'] = 4n; return [b[0], b[1], b[2], b[99], b[-1], b['1.5'], b.length]; });
    line(P + 'element outside still converts', () => { new C(1)[7] = 5; });
    line(P + '-0 still converts', () => { new C(1)['-0'] = 5; });
    line(P + 'arithmetic', () => { const b = new C([5n, 7n]); b[0]++; b[1] += b[0] * 2n; b[0] <<= 62n; --b[1]; return b; });
    line(P + 'mixed', () => { const b = new C([5n]); b[0] += 1; });
    line(P + 'of', () => [...C.of(1n, '2', true)]); line(P + 'of a number', () => C.of(1));
    line(P + 'from', () => [C.from([1n, 2n]), C.from({ length: 2, 0: 1n, 1: '9' }), C.from([1, 2, 3], x => BigInt(x) * 10n), C.from(new Set([4n])), C.from('123'), C.from(new kinds[0]([-1n]))]);
    line(P + 'from numbers', () => C.from([1, 2])); line(P + 'from holes', () => C.from([1n, , 2n]));
    line(P + 'an array-like without elements', () => new C({ length: 1 })); line(P + 'an iterable', () => new C({ *[Symbol.iterator]() { yield 1n; yield 2n; } }));
    line(P + 'converting shortens the source', () => { const s = [{ valueOf() { s.length = 1; return 1n; } }, 2n, 3n]; return new C(s); });
    for (const N of [Int8Array, Uint8ClampedArray, Float32Array, Float64Array]) {
      line(P + 'over ' + N.name, () => new C(new N(1))); line(P + 'into ' + N.name, () => new N(new C(1)));
      line(P + 'set from ' + N.name, () => new C(2).set(new N(1))); line(P + 'set to ' + N.name, () => new N(2).set(new C(1)));
      line(P + 'the buffer of ' + N.name, () => new C(new N(16).buffer).length);
      for (const m of ['slice', 'map', 'filter']) line(P + m + ' with a species ' + N.name, () => kind(() => { const b = new C([1n, 2n]); b.constructor = { [Symbol.species]: N }; return b[m](x => x); }));
    }
    line(P + 'each other', () => [new BigInt64Array(a()), new BigUint64Array(a())]);
    line(P + 'set each other', () => { const b = new BigUint64Array(4), c = new BigInt64Array(4); b.set(new C([-1n, 2n]), 1); c.set(new C([-1n, 2n]), 2); c.set([7n, '8']); return [b, c]; });
    line(P + 'set over itself', () => { const b = a(), c = new kinds[1](b.buffer, 8, 6); b.set(c, 3); c.set(b.subarray(4, 8)); return b; });
    line(P + 'set a number', () => { const b = new C(3); try { b.set([1n, 2, 3n]); } catch (e) { return [b, e.message]; } });
    line(P + 'species each other', () => { const b = a(); b.constructor = { [Symbol.species]: kinds[1] }; return [b.slice(1, 4), b.map(x => -x), b.filter(x => x > 5n)]; });
    line(P + 'at', () => [a().at(-1), a().at(2), a().at(99), a().at()]);
    line(P + 'fill', () => [new C(3).fill(-7n), new C(4).fill('9', 1, 3), new C(4).fill(2n ** 65n + 1n, -2)]);
    line(P + 'with', () => [new C(3).with(1, -7n), new C(2).with(-1, '5')]); line(P + 'with, outside', () => new C(3).with(3, 1n));
    line(P + 'with shortens', () => { const b = new ArrayBuffer(32, { maxByteLength: 32 }), c = new C(b).fill(3n); return kind(() => c.with(0, { valueOf() { b.resize(16); return 9n; } }).length); });
    line(P + 'reverse', () => [a().reverse(), a().toReversed(), new C([1n, 2n, 3n]).reverse()]);
    line(P + 'copyWithin', () => [a().copyWithin(1, 4, 9), a().copyWithin(4, 1, 9)]);
    line(P + 'slice, subarray', () => [a().slice(2, 5), a().slice(-3), a().subarray(-4, -1), a().subarray(3).byteOffset]);
    line(P + 'sort', () => [a().sort(), a().toSorted(), a().sort((x, y) => x < y ? 1 : x > y ? -1 : 0), a().sort((x, y) => Number(BigInt.asIntN(8, x - y)))]);
    line(P + 'a comparator that gives big integers', () => a().sort((x, y) => x - y));
    line(P + 'indexOf', () => [a().indexOf(-1n), a().indexOf(2n ** 64n - 1n), a().indexOf(2n ** 64n), a().indexOf(5), a().indexOf(5n), a().indexOf(0n, 1), a().lastIndexOf(0n), a().lastIndexOf(7n, -3), a().indexOf('5'), a().indexOf(2n ** 130n), a().indexOf(-(2n ** 63n)), a().indexOf(2n ** 63n), a().indexOf(Object(5n)), a().indexOf()]);
    line(P + 'includes', () => [a().includes(-1n), a().includes(2n ** 64n - 1n), a().includes(5), a().includes(NaN), a().includes(undefined), a().includes(255n, 5), new C(1).includes(-0n), new C(1).includes(false)]);
    line(P + 'numbers do not find it', () => [new Float64Array([5]).includes(5n), new Float64Array([5]).indexOf(5n), new Uint8Array([5]).lastIndexOf(5n)]);
    line(P + 'join', () => [a().join(), a().join('-'), a() + '', new C([1n, 2n]).toLocaleString(), [...new C(2).entries()].join(), [...new C(2).keys()].join(), [...a()].join('/')]);
    line(P + 'functions', () => { const b = a(), s = []; b.forEach((x, k, o) => s.push(typeof x + k + (o === b))); return [s.join(), b.map((x, k) => x + BigInt(k)), b.filter(x => x < 0n), b.every(x => typeof x === 'bigint'), b.some(x => x === 5n), b.find(x => x > 100n), b.findIndex(x => x > 100n), b.findLast(x => x > 100n), b.findLastIndex(x => x === 77n), b.reduce((x, y) => x + y), b.reduce((x, y) => x + y, 100n), b.reduceRight((x, y) => x * 3n - y)]; });
    line(P + 'map to a number', () => a().map(x => 5)); line(P + 'reduce nothing', () => new C(0).reduce((x, y) => x));
    line(P + 'JSON', () => JSON.stringify(a())); line(P + 'JSON of none', () => JSON.stringify(new C(0)));
    line(P + 'JSON with a function', () => JSON.stringify(a(), (k, v) => typeof v === 'bigint' ? String(v) : v));
    line(P + 'properties', () => { const b = a(), d = Object.getOwnPropertyDescriptor(b, 1); Object.defineProperty(b, 0, { value: 9n }); return [d.value, d.writable, d.enumerable, d.configurable, b[0], Object.values(new C([1n, 2n])), Object.entries(new C([1n])).join(), { ...new C([3n]) }[0], Object.assign([], new C([4n]))]; });
    line(P + 'defines a number', () => Object.defineProperty(a(), 0, { value: 9 })); line(P + 'freeze', () => Object.freeze(a()));
    line(P + 'Reflect', () => { const b = a(); return [Reflect.set(b, 0, 5n), Reflect.set(b, 99, 5n), Reflect.get(b, 0), Reflect.has(b, 0), Reflect.ownKeys(new C(2)).join()]; });
    line(P + 'destructuring', () => { const [x, , y, ...z] = a(); return [x, y, z.length, Math.max(...new C([1n, 2n]).map(q => q).join().split(','))]; });
    line(P + 'a class', () => { class A extends C { sum() { return this.reduce((x, y) => x + y, 0n); } } const b = new A([1n, 2n, 3n]); return [b.sum(), b.map(x => x * 2n).sum(), b.slice(1).sum(), b.filter(x => x > 1n) instanceof A, A.from([5n]).sum(), A.of(6n).sum()]; });
    line(P + 'lengths', () => [new C(new ArrayBuffer(24), 8).length, new C(new ArrayBuffer(24), 8, 1).length]); line(P + 'an offset', () => new C(new ArrayBuffer(24), 4)); line(P + 'a buffer', () => new C(new ArrayBuffer(12)));
    line(P + 'over the end', () => new C(new ArrayBuffer(16), 8, 2)); line(P + 'without new', () => C(2));
    // The buffer goes or becomes shorter while a function runs.
    const lose = (method, ...rest) => line(P + method + ' loses the buffer', () => { const b = new ArrayBuffer(32), c = new C(b).fill(3n), seen = []; return kind(() => { const r = c[method]((...x) => { seen.push(typeof x[method.startsWith('red') ? 1 : 0]); if (seen.length === 2) b.transfer(); return true; }, ...rest); return show(r) + seen.join() + c.length; }); });
    for (const m of ['forEach', 'every', 'some', 'find', 'findIndex', 'findLast', 'findLastIndex']) lose(m); lose('reduce', 0); lose('reduceRight', 0);
    line(P + 'filter keeps what is gone', () => { const b = new ArrayBuffer(32, { maxByteLength: 32 }), c = new C(b).fill(3n); let n = 0; return kind(() => c.filter(() => { if (++n === 2) b.resize(16); return true; })); });
    line(P + 'an element whose value detaches', () => { const b = new ArrayBuffer(16), c = new C(b); c[0] = { valueOf() { b.transfer(); return 5n; } }; return [c.length, c[0]]; });
    line(P + 'fill detaches', () => { const b = new ArrayBuffer(16), c = new C(b); return kind(() => c.fill({ valueOf() { b.transfer(); return 5n; } })); });
    line(P + 'sort detaches', () => { const b = new ArrayBuffer(32), c = new C(b); c.set([3n, 1n, 2n, 0n]); let n = 0; return kind(() => c.sort((x, y) => { if (++n === 2) b.transfer(); return x < y ? -1 : 1; }).length); });
    line(P + 'resizable', () => { const b = new ArrayBuffer(8, { maxByteLength: 40 }), c = new C(b), r = [c.length]; b.resize(24); c[2] = -1n; r.push(c.length, c[2]); b.resize(20); r.push(c.length, c[2]); return r; });

    const get = 'get' + C.name.slice(0, -5), set = 'set' + C.name.slice(0, -5);
    line(P + 'DataView', () => { const d = new DataView(new ArrayBuffer(24), 3), r = [d[get].length, d[set].length, d[get].name]; values.forEach((v, k) => { d[set](k % 13, v, k % 2 === 1); r.push(d[get](k % 13, k % 2 === 1), d[get](k % 13, k % 2 === 0), d.getUint8(k % 13), d.getInt32((k * 5) % 17)); }); return r; });
    line(P + 'DataView, order', () => { const d = new DataView(new ArrayBuffer(8)); d[set](0, 0x0102030405060708n); return [new Uint8Array(d.buffer), d[get](0), d[get](0, true), d.getFloat64(0) > 0]; });
    line(P + 'DataView converts', () => { const d = new DataView(new ArrayBuffer(8)); return [d[set]('0', '-5'), d[get](), d[set](0, true), d[get]({}), d[set](undefined, Object(9n)), d[get](null)]; });
    for (const at of [1, -1, 8, 2 ** 53, Infinity, 1n, 'x']) { line(P + 'DataView at ' + String(at), () => kind(() => new DataView(new ArrayBuffer(8))[get](at))); line(P + 'DataView writes at ' + String(at), () => kind(() => new DataView(new ArrayBuffer(8))[set](at, 1n))); }
    line(P + 'DataView, first the place, then the value', () => { const s = []; try { new DataView(new ArrayBuffer(1))[set]({ valueOf() { s.push('place'); return 5; } }, { valueOf() { s.push('value'); return 5n; } }); } catch (e) { s.push(e.name); } return s; });
    line(P + 'DataView of another', () => kind(() => DataView.prototype[get].call(new C(1), 0)));
    line(P + 'DataView detached', () => { const b = new ArrayBuffer(8), d = new DataView(b); return kind(() => d[set](0, { valueOf() { b.transfer(); return 5n; } })); });
  }

  line('halves', () => { const b = new BigUint64Array([0x1122334455667788n]), w = new Uint32Array(b.buffer); w[1] += 1; return [w[0], w[1], b[0]]; });
  line('a double as bits', () => { const f = new Float64Array([1.5, -0, Infinity]); return new BigUint64Array(f.buffer); });
  line('bits as a double', () => { const u = new BigUint64Array([0x7ff8000000000001n, 0xffffffffffffffffn, 0xfff4000000000005n, 0x3ff0000000000000n]); return new Float64Array(u.buffer); });

  // Random calls on two arrays over the same bytes: what is there after each is one number.
  let seed = 99;
  const random = n => (seed = (Math.imul(seed, 1103515245) + 12345) >>> 0, (seed >>> 8) % n);
  const pick = l => l[random(l.length)], place = () => pick([undefined, 0, 1, 2, 3, 5, 8, -1, -2, -5, 1.5, 20]);
  const bytes = new ArrayBuffer(128), views = [new BigInt64Array(bytes), new BigUint64Array(bytes, 8, 12), new BigInt64Array(bytes, 40), new BigUint64Array(16)];
  const value = () => pick([...values, BigInt(random(1 << 30)) * BigInt(random(1 << 30)) * 77n]), sum = v => { let h = 7n; for (const x of v) h = BigInt.asUintN(64, (h ^ BigInt.asUintN(64, x)) * 0x100000001b3n); return h.toString(36); };
  for (let k = 0; k < 3000; k++) {
    const v = pick(views), w = pick(views);
    let r;
    try {
      switch (random(16)) {
        case 0: v[random(18)] = value(); break;
        case 1: v.fill(value(), place() ?? 0, place()); break; // V8 takes undefined and an end for the whole array
        case 2: v.copyWithin(place(), place(), place()); break;
        case 3: v.set(w.subarray(place(), place()), random(6)); break;
        case 4: r = sum(v.slice(place(), place())); break;
        case 5: v.sort(random(2) ? undefined : (a, b) => a % 5n < b % 5n ? -1 : a % 5n > b % 5n ? 1 : 0); break;
        case 6: v.reverse(); break;
        case 7: r = [v.indexOf(pick([...w]), place()), v.lastIndexOf(value()), v.includes(value(), place())]; break;
        case 8: r = sum(v.map((x, k) => x * BigInt(k) - 5n)); break;
        case 9: r = sum(v.with(random(9), value())); break;
        case 10: r = sum(v.filter(x => x & 1n)); break;
        case 11: { const d = new DataView(bytes, random(9)); d[pick(['setBigInt64', 'setBigUint64'])](random(100), value(), !random(2)); r = [d.getBigInt64(random(100)), d.getBigUint64(random(100), true)]; break; }
        case 12: new Int32Array(bytes)[random(32)] = random(1 << 30) * 5; break;
        case 13: r = sum(new (pick(kinds))(v)) + sum(w.toSorted()); break;
        case 14: v[random(9)] ^= v[random(9)]; break;
        case 15: v.set([value(), value()], random(9)); break;
      }
    } catch (e) { r = e.name; }
    if (k % 20 === 0) out.push(k + ' ' + views.map(sum).join(' ') + ' ' + show(r)); else if (r !== undefined) out.push(k + ' ' + show(r));
  }
  return out.join('\n');
})()
