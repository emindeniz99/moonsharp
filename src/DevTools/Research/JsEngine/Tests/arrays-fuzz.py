"""arrays-fuzz.py COUNT SEED: random calls of the methods of arrays, Map and Set, one file that gives a text. Run it with Node and with the engine and compare."""
import random, sys
count, r = int(sys.argv[1]), random.Random(int(sys.argv[2]))
place = lambda: r.choice(['0', '1', '2', '3', '5', '9', '-1', '-2', '-9', '1.5', '-1.5', 'NaN', 'undefined', '"2"', 'Infinity', '-Infinity', 'a.length', 'a.length - 1'])
item = lambda: r.choice(['1', '2', '10', '-0', 'NaN', 'undefined', 'null', '"a"', '"b"', '"10"', 'true', '[1, [2, [3]]]', '[]', 'i'])
some = lambda f, most: ', '.join(f() for _ in range(r.randrange(most + 1)))
change = lambda: r.choice(['a.pop()', 'a.push(k)', 'a.shift()', 'a.unshift(7)', 'a.length = 1', 'delete a[k + 1]', 'a[k] = 0', 'a.splice(1, 1)', '0', '0', '0', '0', '0', '0'])
def function():
    return r.choice(['x => x', '(x, k) => k % 2', 'x => typeof x === "number"', '(x, k) => { if (n++ < 9) %s; return x; }' % change(), '(x, k) => { if (n++ < 9) %s; return k < 2; }' % change(), '(x, k) => { if (k === 2) throw "t" + k; return !x; }', '(x, k) => [x, k]'])
def call():
    m = r.choice(['push', 'unshift', 'pop', 'shift', 'splice', 'splice', 'slice', 'concat', 'fill', 'copyWithin', 'reverse', 'indexOf', 'lastIndexOf', 'includes', 'at', 'join', 'flat', 'sort', 'sort', 'each', 'each', 'each', 'reduce', 'length', 'hole', 'set', 'from', 'copy', 'map', 'map', 'set of'])
    if m in ('push', 'unshift'): return 'a.%s(%s)' % (m, some(item, 3))
    if m in ('pop', 'shift', 'reverse'): return 'a.%s()' % m
    if m == 'splice': return 'a.splice(%s)' % ', '.join([place(), place()][:r.randrange(3)] or ['1', '1', item(), item()][:r.randrange(5)])
    if m in ('slice', 'copyWithin'): return 'a.%s(%s)' % (m, some(place, 3))
    if m == 'fill': return 'a.fill(%s)' % ', '.join([item(), place(), place()][:1 + r.randrange(3)])
    if m in ('indexOf', 'lastIndexOf', 'includes'): return 'a.%s(%s)' % (m, ', '.join([item(), place()][:1 + r.randrange(2)]))
    if m == 'at': return 'a.at(%s)' % place()
    if m == 'join': return 'a.join(%s)' % some(item, 1)
    if m == 'flat': return 'a.flat(%s)' % some(place, 1)
    if m == 'concat': return 'a.concat(%s)' % ', '.join(r.choice([item(), 'a', '[, 1]', '[[], , ]']) for _ in range(r.randrange(3)))
    if m == 'sort': return r.choice(['a.sort()', 'a.sort((x, y) => (+x || 0) - (+y || 0))', 'a.sort((x, y) => String(x) < String(y) ? 1 : String(x) > String(y) ? -1 : 0)', 'a.sort((x, y) => 0)', 'a.toSorted()', 'a.sort((x, y) => x > y)'])
    if m == 'each': return 'a.%s(%s)' % (r.choice(['forEach', 'map', 'filter', 'some', 'every', 'find', 'findIndex', 'findLast', 'findLastIndex', 'flatMap']), function())
    if m == 'reduce': return 'a.%s((s, x, k) => { if (n++ < 9) %s; return s + "," + x; }%s)' % (r.choice(['reduce', 'reduceRight']), change(), r.choice(['', ', "s"', ', undefined']))
    if m == 'length': return 'a.length = %s' % r.choice(['0', '2', '4', '7'])
    if m == 'hole': return 'delete a[%s]' % r.choice(['0', '1', '2', 'a.length - 1'])
    if m == 'set': return 'a[%s] = %s' % (r.choice(['0', '1', '4', 'a.length', 'a.length + 1']), item())
    if m == 'from': return r.choice(['Array.from(a)', 'Array.from(a, %s)' % function(), 'Array.from({ length: %s, 1: "q" })' % r.choice(['3', '0', '1.5', '"2"', '-1']), 'Array.of(%s)' % some(item, 3), 'new Array(%s)' % r.choice(['3', '-1', '"3"', '1, 2'])])
    if m == 'copy': return r.choice(['a.toReversed()', 'a.with(%s, 5)' % place(), 'a.toSpliced(%s)' % ', '.join([place(), place(), item()][:r.randrange(4)])])
    if m == 'map':
        k = item()
        return r.choice(['m.set(%s, i).size' % k, 'm.get(%s)' % k, 'm.delete(%s)' % k, 'm.has(%s)' % k, 'a.forEach((x, k) => m.set(x, k))', 'm.forEach((v, k) => { if (n++ < 9) { m.delete(k); m.set(%s, v); } })' % item(), 'r.randrange' and 'm.clear()' if r.random() < .2 else 'm.size'])
    return r.choice(['new Set(a).size', 'new Set(a).has(%s)' % item(), 'new Map([[%s, 1], [%s, 2]]).get(%s)' % (item(), item(), item())])
print('let out = [];\nfunction show(v) { if (Array.isArray(v)) { let s = "["; for (let i = 0; i < v.length; i++) s += (i ? "," : "") + (i in v ? v[i] === v ? "itself" : show(v[i]) : "hole"); return s + "]"; }\n'
      '  return typeof v === "string" ? "\'" + v + "\'" : v === 0 && 1 / v < 0 ? "-0" : v !== null && typeof v === "object" ? "o" : String(v); }')
print('function run(i, f) { let a = [3, , "b", 1, null], m = new Map(), n = 0; for (let j = 0; j < f.length; j++) { let r; try { r = show(f[j](a, m, i)); } catch (e) { r = "threw " + (e instanceof Error ? e.name : e); }\n'
      '  if (a.length > 40) a.length = 5; let t = ""; m.forEach((v, k) => { t += show(k) + "=" + show(v) + " "; }); out.push(i + "." + j + ": " + r + " " + show(a) + " " + t); } }')
for i in range(count):
    print('run(%d, [%s]);' % (i, ', '.join('(a, m, i) => { let n = 0; return %s; }' % call() for _ in range(6))))
print('out.join("\\n");')
