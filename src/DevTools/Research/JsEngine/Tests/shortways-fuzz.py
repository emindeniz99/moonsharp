"""shortways-fuzz.py COUNT SEED: random programs around the short ways of the loop and the library: destructuring, pairs, callbacks, push, Math, instanceof, weak maps, while a script
changes functions of the library and puts them back. One file that gives a text."""
import json, random, sys
R = random.Random(int(sys.argv[2])); P = R.choice
def num(): return P(['1', '2', '0', '-1', '2.5', '-0', 'NaN', 'n', 'k', 'a', 'b', 'l.length', 'l[0]', 'o.x', 'n + k', 'a * 2', 'Math.floor(a / 2)', 'Math.max(a, b)', '(r.length, 3)', 'o.g', '+v', '7n === 7n'])
def lit(): return P([num(), num(), '"s"', '"xy"', 'null', 'undefined', 'o', 'l', 'true', '[a, b]', '{ x: a }', '1n'])
def src(): return P(['[%s, %s]' % (lit(), lit()), '[%s, , %s]' % (num(), num()), 'l', 'l.slice(1)', '[]', '"pq"', 'new Set([%s, %s])' % (num(), num()), 'm', 'm.keys()', 'gen(%s)' % num(), 'new Uint8Array([4, 5, 6])', 'sub', 'args(a, b)', '[l, l]', 'odd'])
def pairs(): return P(['m', 'm.entries()', 'l.entries()', 'new Set([1, "z"]).entries()', '[[a, b], [b, a]]', 'Object.entries(o2)', 'new Map([[a, b], [k, n]])', 'new Uint8Array([9, 8]).entries()', '[[1, [2, 3]], ["xy", "zw"]]', 'sub.entries()', 'gp()', 'new Map([[[1, 2], { x: 5 }]])'])
def target(d): return P(['a', 'b', 'o.x', 'l[%d]' % R.randrange(4), 'n', 'o["k" + a]'] + ([] if d else ['[a, b]', '{ x: b }', 'a = %s' % num(), '...rest']))
def pat(decl):
    v = ['p', 'q', 's', 't']; R.shuffle(v); n = R.randrange(0, 4); out = []
    for k in range(n):
        c = R.random()
        if not decl: t = target(0)
        else: t = v[k] if c < .55 else v[k] + ' = ' + num() if c < .75 else '' if c < .85 else '...' + v[k] if k == n - 1 else '[%s]' % v[k] if c < .95 else '{ x: %s = 4 }' % v[k]
        if t.startswith('...') and k < n - 1: t = 'a' if not decl else v[k]
        out.append(t)
    return '[' + ', '.join(out) + ']', [x for x in v if any(x in o.replace('...', '').split(' ')[0].strip('[]{') or x in o for o in out)]
def cb():
    ps = P(['()', 'x', '(x, i)', '(x, i, all)', '(...z)', '(x = 3)', '([x, y] = [1, 2])', '(x, ...z)', '{f}', '{f2}', '{fx}']); body = P(['x', 'x > 1', 'i', 'typeof i', 'a++', 'x === a', '[x, i]', 'l.push(9) < 12', 'r.length', '(x = 5, true)', '!x', 'all.length', 'Math.round(+x || 0)'])
    if ps == '{f}': return 'function () { return arguments.length > %d }' % R.randrange(5)
    if ps == '{f2}': return 'function (x) { "use strict"; x = 1; return String(arguments[0]) + arguments[1] + this }'
    if ps == '{fx}': return P(['Boolean', 'String', 'Number', 'parseInt', 'bnd', 'Math.max', 'isNaN'])
    have = [w for w in ('x', 'i', 'all') if w in ps.replace('...', '')]
    for w in ('all', 'i', 'x'):
        if w not in have and (w in body.replace('Math', '').replace('typeof i', 'i')): body = P(['a', 'true', 'b > 0', 'r.length > 3'])
    return ps + ' => ' + ('(%s)' % body if body.startswith('{') else body)
patches = [('Array.prototype[Symbol.iterator]', 'function* () { yield "pi"; yield this.length }'), ('AI.next', 'function () { const x = oAI.call(this); return x.done ? x : { value: typeof x.value, done: false } }'), ('MI.next', 'function () { const x = oMI.call(this); return x.done ? x : { value: ["pm", x.value], done: false } }'),
  ('Map.prototype[Symbol.iterator]', 'function () { return [["pk", "pv"]][Symbol.iterator]() }'), ('Array.prototype.push', 'function (...x) { this[this.length] = "pp"; return x.length }'), ('Math.floor', 'x => "pf" + typeof x'), ('Math.max', '() => 77'), ('Math.random', '() => 0.25'), ('String.prototype.charCodeAt', 'function (i) { return "pc" + i }'),
  ('WeakMap.prototype.get', 'function () { return "pw" }'), ('Array.prototype.map', 'function (f) { return ["pmap", typeof f] }')]
def stat(d=0):
    c = R.random()
    if c < .16: p, v = pat(True); return '{ const %s = %s; r.push(%s) }' % (p, src(), ', '.join('show(%s)' % x for x in v) or '"-"')
    if c < .26: p, v = pat(False); return '%s = %s; r.push(show(a), show(b), show(l), show(o), show(rest))' % (p, P([src(), '[%s, %s]' % (target(1), target(1)), '[%s, %s]' % (target(1), target(1))]))
    if c < .44:
        p, v = pat(True); kind = P(['const', 'let', 'var']); inner = P(['', 'if (r.length % 5 === 0) break; ', 'if (r.length % 3 === 0) continue; ', 'm.set(r.length % 7, a); ', 'm.delete(a); ', 'l.length = 2; ', 'l.push(r.length); ', 'fs.push(() => show(a)); ', patch() + ' '])
        return 'g = 0; for (%s %s of %s) { if (g++ > 8) break; %sr.push(%s) }' % (kind, p, pairs(), inner, ', '.join('show(%s)' % x for x in v) or 'g')
    if c < .6: return 'r.push(show(%s.%s))' % (P(['l', 'l.slice()', 'sub', '[a, b, 3]', '[1, , 3]', 'Array.from(m.keys())']), P(['map', 'filter', 'find', 'findIndex', 'some', 'every', 'forEach', 'findLast', 'flatMap']) + '(' + cb() + ')')
    if c < .66: return 'r.push(show(%s.%s(%s, %s)))' % (P(['l', '[a, b, 3]']), P(['reduce', 'reduceRight']), P(['(x, y) => x + "," + y', '(x, y, i) => i', 'function () { return arguments.length }', '(...z) => z.length', 'Math.max']), lit())
    if c < .74: return 'r.push(show(%s.push(%s)), show(l))' % (P(['l', 'l', 'sub', '[1]', 'frozen']), ', '.join(lit() for _ in range(P([1, 1, 1, 0, 2]))))
    if c < .76: return 'r.push(show(Math.%s))' % P(['floor((%s, %s))' % (late(), num()), 'max(%s, (%s, %s))' % (num(), late(), num()), 'max((%s, %s), %s)' % (late(), num(), num()), 'round((%s, 2.5))' % late()])
    if c < .82: return 'r.push(show(Math.%s))' % P(['floor(%s)' % lit(), 'max(%s, %s)' % (num(), lit()), 'min(%s, %s)' % (num(), num()), 'round(%s)' % num(), 'pow(%s, %s).toFixed(9)' % (num(), num()), 'trunc(%s)' % num(), 'sign(%s)' % num(), 'abs(%s)' % lit(), 'hypot(3, 4)', 'atan2(%s, %s).toFixed(9)' % (num(), num()), 'imul(%s, 3)' % num()])
    if c < .87: return 'r.push(%s %s %s, show("abc".charCodeAt(%s)))' % (lit(), P(['===', '!==']), lit(), num())
    if c < .91: return 'r.push(ask(%s, %s)); %s' % (P(['inst', 'sub', 'l', 'o', 'a']), P(['A', 'B', 'Array', 'Sub', 'Object']), P(['', 'Object.setPrototypeOf(inst, %s.prototype);' % P(['A', 'B', 'Array']), 'Object.defineProperty(A, Symbol.hasInstance, { value: x => x === a, configurable: true });', 'delete A[Symbol.hasInstance];', 'B.prototype.z = a;']))
    if c < .95: return P(['w.set(o, a)', 'w.set(l, b)', 'w.delete(o)', 'w.set(frozen, r.length)']) + '; r.push(show(w.get(o)), w.has(l), show(w.get(frozen)))'
    return patch() if d else 'for (let k = 0; k < 4; k++) { %s; if (k === %d) { %s } }' % (stat(1), R.randrange(4), stat(1))
def late(): k = P([5, 6, 5, 6, 7]); return '%s = %s' % (patches[k][0], P(['old[%d]' % k, '(%s)' % patches[k][1]])) # in the arguments of the call that it changes
def patch(): k = R.randrange(len(patches)); t, f = patches[k]; return P(['%s = %s;' % (t, f), '%s = old[%d];' % (t, k)])
HEAD = '''const oAI = Object.getPrototypeOf([][Symbol.iterator]()).next, oMI = Object.getPrototypeOf(new Map().entries()).next, AI = Object.getPrototypeOf([][Symbol.iterator]()), MI = Object.getPrototypeOf(new Map().entries());
const old = [%s];
const oPush = old[4], oMap = old[10];
class A { } class B extends A { } class Sub extends Array { } const inst = new B(), sub = Sub.from([4, 5]), frozen = Object.freeze([1]), w = new WeakMap(), fs = [];
const r = []; r.push = (...x) => { for (let i = 0; i < x.length; i++) r[r.length] = x[i]; };
let a = 1, b = 2, n = 3, k = 0, g = 0, rest; let l = [1, 2, 3]; const o = { x: 6, get g() { return a } }, o2 = { q: 1, w: 2 }, m = new Map([[1, "one"], ["two", 2], [3, 3]]), v = { valueOf() { return 1.5 } };
const odd = { *[Symbol.iterator]() { try { yield 1; yield 2; yield 3 } finally { r.push("closed") } } }; function* gen(x) { yield x; yield x + 1 } function* gp() { try { yield [1, 2]; yield "ab"; yield m } finally { r.push("gp closed") } }
function args() { return arguments } const bnd = function (...x) { return x.length }.bind(null, 0); const ask = (x, C) => { try { return x instanceof C } catch (e) { return e.constructor.name } };
let depth = 0; function show(x) { if (depth > 3) return ".."; depth++; try { if (typeof x === "string") return x; if (typeof x === "bigint") return x + "n"; if (Object.is(x, -0)) return "-0"; if (typeof x === "function") return "fn"; if (x === null || typeof x !== "object") return String(x); let t = Array.isArray(x) ? "[" : "{"; const names = Object.keys(x); for (let i = 0; i < names.length && i < 12; i++) t += names[i] + ":" + show(x[names[i]]) + " "; return t + (Array.isArray(x) ? "]" + x.length : "}"); } finally { depth--; } }
''' % ', '.join(t for t, f in patches)
print('const all = [];')
for i in range(int(sys.argv[1])):
    body = '\n'.join('try { %s } catch (e) { r.push(e.constructor.name); }' % stat() for _ in range(R.randrange(6, 16)))
    text = HEAD + body + '\n' + ' '.join('%s = old[%d];' % (t, k) for k, (t, f) in enumerate(patches)) + '\nfor (let i = 0; i < fs.length; i++) r.push(fs[i]());\nlet out = ""; for (let i = 0; i < r.length; i++) out += show(r[i]) + ";"; return out.replaceAll("\\n", " ");'
    print('try { all.push("%d: " + new Function(%s)()); } catch (e) { all.push("%d: " + e.name); }' % (i, json.dumps(text), i))
print('all.join("\\n");')
