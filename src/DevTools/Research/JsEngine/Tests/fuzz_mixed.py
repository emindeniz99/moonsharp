"""The kind `mixed` of fuzz.py: whole functions in which the parts of the language stand inside each other: generators, async, classes with private names, destructuring, try and
finally, labels, eval, with, big integers, maps, and the calls that the engine does without a call. The maker knows the variables and roughly their types, so most code does something.
Each function writes what it sees with p(..) into its own line. Errors count by their name only."""
import json

HEAD = r'''(function () {
const out = [], G = globalThis, keep = { floor: Math.floor, abs: Math.abs, max: Math.max, push: Array.prototype.push, code: String.prototype.charCodeAt, iterator: Array.prototype[Symbol.iterator] };
let line = '', steps = 0, said = 0, fews = 0;
function show(x, d = 0) {
  if (typeof x === 'string') x = x.replace(/Error: [^]*/i, 'Error').replace(/\n/g, '/'); // the words of an error are another matter
  if (typeof x === 'string') return "'" + (x.length > 60 ? x.slice(0, 60) + '~' + x.length : x) + "'";
  if (typeof x === 'bigint') { const s = String(x); return (s.length > 60 ? s.slice(0, 60) + '~' + s.length : s) + 'n'; }
  if (Object.is(x, -0)) return '-0';
  if (typeof x === 'symbol') return 'sym';
  if (typeof x === 'function') return 'fn ' + (typeof x.name === 'string' ? x.name : '?') + (typeof x.length === 'number' ? x.length : '?');
  if (x === null || typeof x !== 'object') return String(x);
  if (x instanceof Error) return x.name;
  if (d > 2) return '..';
  if (Array.isArray(x)) { let s = '['; for (let k = 0; k < x.length && k < 12; k++) s += (k ? ',' : '') + (k in x ? show(x[k], d + 1) : ''); return s + (x.length > 12 ? '~' + x.length : '') + ']'; }
  if (x instanceof Map) return 'M' + show([...Map.prototype.entries.call(x)], d + 1);
  if (x instanceof Set) return 'S' + show([...Set.prototype.values.call(x)], d + 1);
  if (x instanceof Promise) return 'P';
  if (ArrayBuffer.isView(x)) return 'V' + show(Array.from(x), d + 1);
  let s = '{', n = 0;
  for (const k of Object.keys(x)) { if (n++ > 8) break; const at = Object.getOwnPropertyDescriptor(x, k); s += k + ':' + (at && 'value' in at ? show(at.value, d + 1) : 'get') + ' '; }
  return s + '}';
}
function p(x) { if (++said > 900 || (typeof x === 'string' || Array.isArray(x)) && x.length > 5000) throw new RangeError('said'); if (line.length < 9000) line += show(x) + ' '; return x; }
function few() { return ++fews < 50; } // before what can call itself through C#: the engines end that at other depths
function tick() { if (++steps > 4000) throw new RangeError('steps'); return true; }
function tag(t, ...v) { return t.raw.join('|') + v.map(x => typeof x).join(); }
function it(list, name) { let k = 0; return { [Symbol.iterator]() { return this; }, next(v) { p(name + k + (v === undefined ? '' : typeof v)); return k < list.length ? { value: list[k++], done: false } : { value: name, done: true }; }, return(v) { p(name + 'r'); return { value: v, done: true }; } }; }
function odd(n, name) { return { valueOf() { p('v' + name); return n; }, toString() { p('t' + name); return String(n) + name; } }; }
function restore() { Math.floor = keep.floor; Math.abs = keep.abs; Math.max = keep.max; Array.prototype.push = keep.push; String.prototype.charCodeAt = keep.code; Array.prototype[Symbol.iterator] = keep.iterator; }
class Base { #x = 1; y = 2; static made = 0; constructor(v) { this.v = v; Base.made++; } get x() { return this.#x; } set x(v) { this.#x = v; } add(n) { this.#x += n; return this; } static has(o) { return #x in o; } name() { return 'base' + this.y; } }
const tests = [];
Error.prototype.toString = function () { return this.name; }; // the words of an error are another matter
Object.assign(G, { p, tick, few, tag, it, odd, restore, Base });
function add(text) { let f; try { f = (0, eval)('(' + text + ')'); } catch (e) { const name = e.name; f = () => 'refused ' + name; } tests.push(f); }
'''
TAIL = r'''
(async () => {
  for (let k = 0; k < tests.length; k++) {
    line = ''; steps = said = fews = 0; Base.made = 0;
    // Three times with values of other kinds: what an instruction remembers of the first must not count for the next.
    for (const all of [[1, 'two', [3, 4]], [2.5, 'x' + k, [{ x: 1, y: 'q' }, , 'b']], [3, '', new Array(3).fill(null)], [{ x: 5, y: [1] }, 7, new Uint8Array(2)]]) {
      steps = said = fews = 0;
      try { p(await tests[k](...all)); } catch (e) { line += '! ' + show(e); }
      restore();
      for (let w = 0; w < 60; w++) await null;
      line += '/ ';
    }
    out.push(k + ': ' + line);
  }
})();
return () => out.join('\n');
})()'''

class Maker:
    def __init__(self, r):
        self.r, self.n = r, 0

    def pick(self, l): return self.r.choice(l)
    def chance(self, x): return self.r.random() < x
    def name(self, t):
        self.n += 1
        return t + str(self.n)

    # ---- variables: (name, type, may be written), the innermost scope last ----
    def var(self, t, written=False):
        all = [v[0] for scope in self.scopes for v in scope if v[1] == t and (v[2] or not written)]
        return self.pick(all[-6:]) if all else None
    def add(self, name, t, written=True): self.scopes[-1].append((name, t, written))

    # ---- expressions ----
    def num(self, d=0):
        r, pick = self.r, self.pick
        v = self.var('n')
        if d > 3 or self.chance(.3): return v if v and self.chance(.7) else pick(['0', '1', '2', '3', '-1', '7', '0.5', '-0', 'NaN', '1e9', '2147483647', '4294967296', '255', '1e21'])
        n, k = lambda: self.num(d + 1), r.randrange(30)
        if k < 8: return '(%s %s %s)' % (n(), pick(['+', '-', '*', '/', '%', '&', '|', '^', '<<', '>>', '>>>', '+', '-', '**' if d else '*']).replace('**', '*'), n())
        if k < 11: return 'Math.%s(%s)' % (pick(['floor', 'abs', 'ceil', 'round', 'trunc', 'sign', 'sqrt', 'fround', 'clz32', 'floor']), pick([n, n, n, n, lambda: self.any(d + 1)])())
        if k == 11: return 'Math.%s(%s)' % (pick(['max', 'min', 'imul', 'max']), pick([lambda: n() + ', ' + n(), n, lambda: '', lambda: self.spread(d + 1), lambda: ', '.join([n(), n(), n()])])())
        if k < 14: return '%s.charCodeAt(%s)' % (self.str(d + 1), pick([n, n, lambda: '']) ())
        if k == 14: return '%s.length' % pick([self.str, self.arr])(d + 1)
        if k == 15 and self.var('n', True): return pick(['(%s++)', '(--%s)', '(%s += 2)', '(%s = 5)', '(%s--)']) % self.var('n', True)
        if k == 16: return '%s.push(%s)' % (self.arr(d + 1), ', '.join(self.any(d + 2) for _ in range(pick([0, 1, 1, 1, 2]))))
        if k == 17: return '%s.%s(%s)' % (self.arr(d + 1), pick(['indexOf', 'lastIndexOf', 'unshift']), self.any(d + 1))
        if k == 18: return '(%s ? %s : %s)' % (self.cond(d + 1), n(), n())
        if k == 19: return 'Number(%s)' % self.any(d + 1)
        if k == 20 and self.var('f'): return '+%s(%s)' % (self.var('f'), self.args(d + 1))
        if k == 21: return '%s.reduce((x, y) => x + +(typeof y === "number" ? y : 1), 0)' % self.arr(d + 1)
        if k == 22 and self.var('i'): return pick(['%s.x', '%s.y', '%s.add(' + n().replace('%', '%%') + ').x', '(%s.x += 1)', '%s.v']) % self.var('i')
        if k == 23: return '%s.size' % self.map(d + 1)
        if k == 24: return '-(%s)' % n()
        if k == 25: return '(+odd(%s, "%s"))' % (n(), pick('abc'))
        if k == 26: return '~%s' % n()
        return v or '4'
    def str(self, d=0):
        pick, v = self.pick, self.var('s')
        if d > 3 or self.chance(.35): return v if v and self.chance(.7) else pick(["''", "'a'", "'abc'", "'é😀'", "'0'", "'length'", "'x'", "'12'"])
        k = self.r.randrange(14)
        if k < 3: return '(%s + %s)' % (self.str(d + 1), self.any(d + 1))
        if k == 3: return '`%s${%s}-${%s}`' % (pick(['', 'a']), self.prim(d + 1), self.prim(d + 1))
        if k == 4: return '%s.slice(%s, %s)' % (self.str(d + 1), self.num(d + 1), self.num(d + 1))
        if k == 5: return 'typeof %s' % self.any(d + 1)
        if k == 6: return 'String(%s)' % self.any(d + 1)
        if k == 7: return '%s.join(%s)' % (self.arr(d + 1), pick(['', "'-'", self.str(d + 1)]))
        if k == 8: return '%s.%s()' % (self.str(d + 1), pick(['toUpperCase', 'trim', 'toString']))
        if k == 9: return 'tag`a${%s}b${%s}`' % (self.any(d + 1), self.any(d + 1))
        if k == 10: return '(%s.at(%s) ?? "none")' % (self.str(d + 1), self.num(d + 1))
        if k == 11: return '%s.replace(/%s/g, %s)' % (self.str(d + 1), pick(['a', '[a-c]', '(.)', '$', 'x*']), pick(["'$1'", 'x => x + 1', "'<$&>'"]))
        if k == 12 and self.var('s', True): return '(%s += %s)'.replace('(', '(@.length > 999 ? "" : ').replace('@', '%s') % ((lambda v: (v, v))(self.var('s', True)) + (self.str(d + 1),))
        return v or "'z'"
    def big(self, d=0):
        pick, v = self.pick, self.var('b')
        if d > 2 or self.chance(.4): return v if v and self.chance(.7) else pick(['0n', '1n', '-1n', '7n', '4294967296n', '18446744073709551615n', '-9223372036854775808n', '340282366920938463463374607431768211456n'])
        k = self.r.randrange(8)
        if k < 5: return '(%s %s %s)' % (self.big(d + 1), pick(['+', '-', '*', '&', '|', '^', '/', '%']), self.big(d + 1))
        if k == 5: return 'BigInt.as%sN(%s, %s)' % (pick(['Int', 'Uint']), pick(['8', '64', '32', '65']), self.big(d + 1))
        if k == 6: return '(%s %s %s)' % (self.big(d + 1), pick(['<<', '>>']), pick(['1n', '31n', '64n', '-3n']))
        return 'BigInt(%s)' % pick(['Math.floor(%s)' % self.num(d + 1), '3', "'12'", 'true'])
    def arr(self, d=0):
        pick, v = self.pick, self.var('a')
        if d > 3 or self.chance(.4): return v if v and self.chance(.75) else pick(['[]', '[1, 2, 3]', "['a', 'b']", '[1, , 3]', '[[1, 2], [3, 4]]', "[0.5, 'x', null]"])
        a, k = lambda: self.arr(d + 1), self.r.randrange(17)
        if k < 3: return '[%s]' % ', '.join(pick([self.any, self.any, self.num, lambda d: self.spread(d)])(d + 1) for _ in range(self.r.randrange(4)))
        if k == 3: return '%s.map((x, k) => %s)' % (a(), self.within([('x', 'any', True), ('k', 'n', True)], lambda: self.any(d + 1)))
        if k == 4: return '%s.filter(x => %s)' % (a(), self.within([('x', 'any', True)], lambda: self.cond(d + 1)))
        if k == 5: return '%s.slice(%s)' % (a(), self.num(d + 1))
        if k == 6: return '%s.concat(%s).slice(-90)' % (a(), self.any(d + 1))
        if k == 7: return '%s.split(%s)' % (self.str(d + 1), pick(["''", "'a'", '/b/']))
        if k == 8: return 'Array.from(%s)' % self.iter(d + 1)
        if k == 9: return 'Object.%s(%s)' % (pick(['keys', 'values', 'entries']), pick([self.obj, self.arr, self.str])(d + 1))
        if k == 10: return '%s.splice(%s, %s)' % (a(), self.num(d + 1), pick(['0', '1', '2', self.num(d + 1)]))
        if k == 11: return '%s.%s' % (a(), pick(['reverse()', 'flat()', 'toReversed()', 'map(x => typeof x + (typeof x === "object" ? "" : String(x))).sort()', 'map(x => +(typeof x === "object" || x)).toSorted()', 'fill(%s, 1)' % self.any(d + 2)]))
        if k == 12: return '[...%s]' % self.iter(d + 1)
        if k == 13 and self.var('g'): return '[...%s(%s)]' % (self.var('g'), self.args(d + 1))
        if k == 14: return 'Array.of(%s)' % self.args(d + 1)
        return v or '[9]'
    def obj(self, d=0):
        pick, v = self.pick, self.var('o')
        if d > 2 or self.chance(.4): return v if v and self.chance(.8) else pick(['{ x: 1, y: 2 }', "{ a: 'q' }", '{}', "{ x: 1, get g() { p('g'); return this.x; }, set g(v) { this.x = v; } }"]) if d == 0 else (v or '({ x: 1, y: 2 })')
        k = self.r.randrange(8)
        if k < 4: s = '{ %s }' % ', '.join(self.member(d + 1) for _ in range(self.r.randrange(5)))
        elif k == 4: s = '{ ...%s, x: %s }' % (self.any(d + 1), self.any(d + 1))
        elif k == 5: return 'Object.assign({}, %s, %s)' % (self.obj(d + 1), self.any(d + 1))
        elif k == 6: return 'Object.fromEntries(Object.entries(%s))' % self.obj(d + 1)
        else: return 'Object.create(%s)' % self.obj(d + 1)
        return s if d == 0 else '(%s)' % s
    def member(self, d):
        pick, key = self.pick, self.pick(['x', 'y', 'z', 'a', "'b c'", '0', '1', '[%s]' % self.prim(d + 1)])
        k = self.r.randrange(7)
        if k == 5: return 'm(q) { return %s; }' % self.function([('q', 'any', True)], lambda: self.any(d + 1), 'this')
        if k == 6: return pick(['get', 'set']).replace('set', 'get') + ' %s() { return %s; }' % (key, self.function([], lambda: self.any(d + 1), 'this'))
        return '%s: %s' % (key, self.any(d + 1))
    def map(self, d=0):
        v = self.var('m')
        if v and self.chance(.8) or d > 3: return v or 'new Map([[1, 2], ["a", "b"]])'
        return self.pick(['new Map(%s.map((x, k) => [k, x]))' % self.arr(d + 1), 'new Map([[%s, %s], [%s, %s]])' % tuple(self.any(d + 1) for _ in range(4)), 'new Set(%s)' % self.iter(d + 1), 'new Map(Object.entries(%s))' % self.obj(d + 1)])
    def iter(self, d=0):
        k = self.r.randrange(12)
        if k < 5: return self.arr(d + 1)
        if k == 5: return self.str(d + 1)
        if k < 8: return self.map(d + 1)
        if k == 8 and self.var('g'): return '%s(%s)' % (self.var('g'), self.args(d + 1))
        if k == 9: return 'it(%s, "%s")' % (self.arr(d + 1), self.pick('jkl'))
        if k == 10: return '%s.%s()' % (self.pick([self.arr, self.map])(d + 1), self.pick(['entries', 'keys', 'values']))
        return self.arr(d + 1)
    def cond(self, d=0):
        k = self.r.randrange(13)
        if k < 5: return '%s %s %s' % (self.num(d + 1), self.pick(['<', '<=', '>', '>=', '===', '!==', '==']), self.num(d + 1))
        if k == 5: return '%s %s %s' % (self.any(d + 1), self.pick(['===', '==', '<', '>=', '!=']), self.any(d + 1))
        if k == 6: return '!(%s)' % self.cond(d + 1)
        if k == 7: return '(%s %s %s)' % (self.cond(d + 1), self.pick(['&&', '||']), self.cond(d + 1))
        if k == 8: return '%s in %s' % (self.prim(d + 1), self.pick([self.obj, self.arr])(d + 1))
        if k == 9: return '%s.has(%s)' % (self.map(d + 1), self.any(d + 1))
        if k == 10: return 'Base.has(%s)' % (self.var('i') or '{}')
        if k == 11: return '%s %s %s' % (self.big(d + 1), self.pick(['<', '>', '==', '===']), self.pick([self.big, self.num])(d + 1))
        return self.any(d + 1)
    def prim(self, d=0): return self.pick([self.num, self.num, self.str, self.str, self.big, self.cond])(d) if self.chance(.93) else self.pick(['null', 'undefined'])
    def any(self, d=0):
        k, pick, r = self.r.randrange(47), self.pick, self.r
        if d > 4: return self.var('any') or '6'
        if k < 7: return self.num(d + 1)
        if k < 11: return self.str(d + 1)
        if k < 14: return self.arr(d + 1)
        if k < 16: return '(%s)' % self.obj(d + 1)
        if k == 16: return self.big(d + 1)
        if k == 17: return self.map(d + 1)
        if k == 18: return pick(['null', 'undefined', 'true', 'false'])
        if k < 21 and self.var('any'): return self.var('any')
        if k == 21: return '%s[%s]' % (pick([self.arr, self.arr, self.str])(d + 1), self.num(d + 1))
        if k == 22: return '%s?.%s' % (self.any(d + 1), pick(['x', 'y', '[0]', 'length', 'm?.(%s)' % self.any(d + 2), 'at?.(0)']))
        if k == 23: return '(%s %s %s)' % (self.any(d + 1), pick(['??', '||', '&&', '+', ',']), self.any(d + 1)) if self.chance(.8) else '(%s, %s)' % (self.any(d + 1), self.any(d + 1))
        if k == 24 and self.var('f'): return '%s(%s)' % (self.var('f'), self.args(d + 1))
        if k == 25 and self.kind.startswith('async'): return '(await %s)' % self.any(d + 1)
        if k == 26 and self.kind.endswith('*'): return '(yield %s)' % self.any(d + 1)
        if k == 27: return self.lambda_(d + 1)
        if k == 28 and self.var('i'): return self.var('i')
        if k == 29 and self.var('any', True): return '(%s %s %s)' % (self.var('any', True), pick(['=', '??=', '||=', '&&=']), self.any(d + 1))
        if k == 30: return 'p(%s)' % self.any(d + 1)
        if k == 31: return '%s.%s' % (self.obj(d + 1) if d else '(%s)' % self.obj(d + 1), pick(['x', 'y', 'g', 'm']))
        if k == 32 and self.var('m'): return '%s.get?.(%s)' % (self.var('m'), self.any(d + 1))
        if k == 33: return 'odd(%s, "%s")' % (pick([self.num, self.str, self.big])(d + 1), pick('def'))
        if k == 34: return '(() => { try { return %s; } catch (e) { return e; } finally { p("%s"); } })()' % (self.function([], lambda: self.any(d + 1), 'arrow'), pick('uvw'))
        if k == 35: return self.evals('%s' % self.eval_text(lambda: self.any(d + 2)))
        if k == 36: return 'JSON.stringify(%s%s)' % (self.any(d + 1), pick(['', '', ', null, 1', ', (k, v) => typeof v === "bigint" ? "big" : v', ', ["x", "a", 0]']))
        if k == 37: return '%s.%s(x => %s)%s' % (self.arr(d + 1), pick(['find', 'some', 'every', 'findLast', 'flatMap', 'findIndex', 'forEach']), self.within([('x', 'any', True)], lambda: self.any(d + 1)), pick(['', '?.x']))
        if k == 38: return pick(['Object.groupBy(%s, x => typeof x)', 'Map.groupBy(%s, x => x)', 'new Set(%s).union(new Set([1, 2]))', 'new Set(%s).difference(new Set([1]))', 'new Set(%s).isSubsetOf(new Map([[1, 2]]))']) % self.iter(d + 1)
        if k == 39: return '%s.slice(0, 40).values().%s' % (self.arr(d + 1), pick(['map(x => %s).toArray()' % self.within([('x', 'any', True)], lambda: self.any(d + 1)), 'take(2).toArray()', 'drop(1).next()', 'flatMap(x => [x, 1]).toArray()', 'filter(x => %s).toArray()' % self.within([('x', 'any', True)], lambda: self.cond(d + 1)), 'reduce((x, y) => x + "," + (typeof y), "")', 'some(x => p(x) === 2)']))
        if k == 40: return 'new %s(%s)' % (pick(['Uint8Array', 'Float32Array', 'Int16Array', 'Uint8ClampedArray', 'Float64Array']), pick([self.arr, lambda d: '[%s, %s]' % (self.num(d), self.num(d))])(d + 1)) + pick(['', '.map(x => x * 2)', '[1]', '.subarray(1)', '.toSorted()', '.with(0, 1)'])
        if k == 41: return '%s.%s' % (self.str(d + 1), pick(['match(/(.)(a)?/)', 'split(/(a)/)', 'padStart(5, %s)' % self.str(d + 2), 'replaceAll("a", %s)' % self.str(d + 2), 'includes(%s)' % self.str(d + 2), 'codePointAt(%s)' % self.num(d + 2), 'matchAll(/a|b/g).toArray().length', 'search(/b/)', 'at(-1)', 'indexOf(%s, %s)' % (self.str(d + 2), self.num(d + 2)), 'substring(%s, %s)' % (self.num(d + 2), self.num(d + 2)), 'isWellFormed()']))
        if k == 42: return '%s.%s' % (self.arr(d + 1), pick(['at(%s)' % self.num(d + 2), 'with(0, %s)' % self.any(d + 2), 'copyWithin(0, 1)', 'toSpliced(%s, 1, %s)' % (self.num(d + 2), self.any(d + 2)), 'includes(%s)' % self.any(d + 2), 'reduceRight((x, y) => [x].concat(y).length, 0)', 'pop()', 'shift()', 'unshift(%s)' % self.any(d + 2), 'length', 'keys().next()', 'flat(2).length']))
        if k == 43: return 'Reflect.%s' % pick(['ownKeys(Object(%s)).filter(x => x !== "stack")' % self.any(d + 1), 'apply(%s, null, [1])' % (self.var('f') or 'Math.abs'), 'has(Object(%s), "x")' % self.any(d + 1), 'get(Object(%s), "x", { y: 1 })' % self.any(d + 1), 'set(Object(%s), "x", 1)' % self.any(d + 1), 'construct(Base, [%s])' % self.any(d + 1), 'deleteProperty(Object(%s), "x")' % self.any(d + 1)])
        if k == 44 and self.var('f'): return '%s.%s' % (self.var('f'), pick(['call(%s, %s)' % (self.any(d + 1), self.args(d + 1)), 'apply(%s, %s)' % (self.any(d + 1), self.arr(d + 1)), 'bind(null, %s)()' % self.any(d + 1), 'length', 'name']))
        if k == 45: return '(function (x, y = x) { %s return arguments.length + typeof y; })(%s)' % (pick(['', '"use strict"; '] if False else ['', 'x = 1; ', 'y = 2; ']), self.args(d + 1))
        if k == 46: return 'parseInt(%s%s)' % (self.any(d + 1), pick(['', ', 16', ', 2']))
        return self.num(d + 1)
    def evals(self, text): return '%s(%s)' % ('eval', json.dumps(text))
    def eval_text(self, make):
        kind, self.kind = self.kind, 'plain' # no yield, no await in a text
        loops, self.loops = self.loops, []
        try: return make()
        finally: self.kind, self.loops = kind, loops
    def args(self, d): return ', '.join([self.any(d + 1) for _ in range(self.r.randrange(4))] + ([self.spread(d + 1)] if self.chance(.15) else []))
    def spread(self, d): return '...%s' % self.iter(d) if self.chance(.5) else '...%s.slice(0, 40)' % self.arr(d) if self.chance(.5) else '...it([%s, %s], "s")' % (self.any(d + 1), self.any(d + 1))
    def lambda_(self, d):
        q = self.name('q')
        return '(%s => %s)' % (self.pick(['(%s)', '(%s = 5)', '(...%s)']) % q, self.function([(q, 'any', True)], lambda: '(%s)' % self.any(d + 1), 'arrow'))

    # ---- scopes ----
    def within(self, names, make):
        self.scopes.append(list(names))
        kind, self.kind, loops, self.loops = self.kind, 'arrow', self.loops, []
        try: return make()
        finally: self.scopes.pop(); self.kind, self.loops = kind, loops
    def function(self, names, make, kind='plain'):
        self.scopes.append(list(names))
        was, self.kind, loops, self.loops = self.kind, kind, self.loops, []
        try: return make()
        finally: self.scopes.pop(); self.kind, self.loops = was, loops

    # ---- statements ----
    def block(self, d, extra=()):
        self.scopes.append(list(extra))
        s = ' '.join(self.statement(d + 1) for _ in range(self.pick([1, 1, 2, 2, 3])))
        self.scopes.pop()
        return '{ %s }' % s
    def loop(self, d, extra=(), label=None):
        self.loops.append(label)
        s = self.block(d, extra)
        self.loops.pop()
        return '{ tick(); ' + s[2:]
    def value(self, t, d=0): return {'n': self.num, 's': self.str, 'b': self.big, 'a': self.arr, 'o': self.obj, 'm': self.map, 'any': self.any}[t](d)
    def declare(self, t=None):
        t = t or self.pick(['n', 'n', 's', 'a', 'a', 'o', 'b', 'm', 'any', 'any'])
        value, v, how = self.value(t), self.name('v'), self.pick(['let', 'let', 'const', 'var' if len(self.scopes) < 4 else 'let'])
        self.add(v, t, how != 'const')
        return '%s %s = %s;' % (how, v, value)
    def pattern(self, d=0):
        """(text, names)"""
        names, parts = [], []
        def target():
            if d < 1 and self.chance(.15):
                text, more = self.pattern(d + 1)
                names.extend(more)
                return text
            v = self.name('w'); names.append(v)
            return v
        if self.chance(.6):
            for _ in range(self.pick([1, 2, 2, 3])): parts.append('' if self.chance(.1) else target() + (' = ' + self.pick(['5', 'p("d")', "'x'"]) if self.chance(.25) else ''))
            if self.chance(.2): v = self.name('w'); names.append(v); parts.append('...' + v)
            return '[%s]' % ', '.join(parts), names
        rest = self.chance(.2) # not beside a name that can be a getter: Node reads that one twice then, against the standard
        for key in self.r.sample(['0', 'size'] + ([] if rest else ['length', 'x', 'y', 'a', "['x' + '']"]), self.pick([1, 2] if rest else [1, 2, 3])): parts.append('%s: %s%s' % (key, target(), ' = p("e")' if self.chance(.25) else ''))
        if rest: v = self.name('w'); names.append(v); parts.append('...' + v)
        return '{ %s }' % ', '.join(parts), names
    def statement(self, d=0):
        pick, r, k = self.pick, self.r, self.r.randrange(62)
        if d > 4 or k < 6: return 'p(%s);' % self.any()
        if k < 13: return self.declare()
        if k < 16:
            v = self.var(pick(['n', 'n', 'n', 's', 'any', 'b', 'a']), True)
            t = next((x[1] for s in self.scopes for x in s if x[0] == v), None)
            if t == 'n': return pick(['%s = %s;', '%s += %s;', '%s -= %s;', '%s *= %s;', '%s |= %s;', '%s >>>= %s;']) % (v, self.num()) if self.chance(.7) else v + pick(['++;', '--;'])
            if t == 's': return 'if (%s.length < 999) %s += %s;' % (v, v, self.value(t))
            if t == 'b': return '%s += %s;' % (v, self.value(t)) if self.chance(.6) else '%s = %s;' % (v, self.value(t))
            return '%s = %s;' % (v, self.value(t)) if v else self.declare()
        if k < 19 and self.var('a'): return pick(['%s.push(%s);', '%s[%s] = %s;', '%s.length = %s;', '%s[%s] = %s;']).replace('%s[%s]', '%s[' + pick([self.num(2) + ' & 15', self.var('a') + '.length', '0', 'Math.abs(' + self.num(2) + ') & 7']).replace('%', '%%') + ']') .replace('.length = %s', '.length = (%s) & 7') % (self.var('a'), self.any())
        if k == 19 and self.var('o'): return pick(['%s.x = %s;', '%s.y = %s;', '%s[%s] = 1;', 'delete %s.x; p(%s);', '%s.g = %s;', 'Object.freeze(%s); p(%s);']) % (self.var('o'), self.any())
        if k == 20 and self.var('m'): m = self.var('m'); return pick(['%s.set?.(%s, %s);' % (m, self.any(), self.any()), '%s.delete(%s);' % (m, self.any()), '%s.add?.(%s);' % (m, self.any())])
        if k < 23: return 'if (%s) %s%s' % (self.cond(), self.block(d), ' else ' + self.block(d) if self.chance(.4) else '')
        if k < 26:
            v, label = self.name('i'), pick([None, None, self.name('L')])
            return '%sfor (let %s = %s; %s; %s) %s' % (label + ': ' if label else '', v, pick(['0', '0', '0', '3']), v + ' < ' + pick(['3', '4', '3', 'Math.min(4, %s.length)' % self.arr(2)]), v + pick(['++', '++', ' += 1', ' += 2']), self.loop(d, [(v, 'n', False)], label))
        if k < 30:
            pattern, names = self.pattern(); label = pick([None, None, self.name('L')])
            source = pick([lambda: self.map(1), lambda: self.arr(1) + '.entries()', lambda: 'Object.entries(%s)' % self.obj(1), lambda: self.arr(1), lambda: '[[1, 2], [3, 4], [5]]', lambda: 'it([[1, 2], "ab"], "i")'])()
            c = self.name('c')
            return 'let %s = 0; %sfor (%s %s of %s) { if (++%s > 5) break; %s' % (c, label + ': ' if label else '', pick(['const', 'let', 'const', 'var']), pattern, source, c, self.loop(d, [(n, 'any', False) for n in names], label)[1:])
        if k == 30:
            v, c = self.name('e'), self.name('c')
            return 'let %s = 0; for (%s %s of %s) { if (++%s > 5) break; %s' % (c, pick(['const', 'let']), v, self.iter(), c, self.loop(d, [(v, 'any', False)])[1:])
        if k == 31:
            v = self.name('k')
            return 'for (const %s in %s) %s' % (v, pick([self.obj(1), self.arr(1)]), self.loop(d, [(v, 's', False)]))
        if k == 32:
            v = self.name('w')
            return 'let %s = 0; %s' % (v, pick(['while (%s++ < 3) %s', 'do %s while (%s++ < 2);']).replace('%s++ < 3) %s', '%s++ < 3) @') .replace('do %s', 'do @').replace('%s', v).replace('@', self.loop(d, [(v, 'n', False)])))
        if k < 37:
            e = self.name('e')
            catch = ' catch (%s) %s' % (e, self.block(d, [(e, 'any', True)])) if self.chance(.7) else ''
            return 'try %s%s%s' % (self.block(d), catch, ' finally ' + self.block(d) if not catch or self.chance(.5) else '')
        if k == 37: return 'throw %s;' % pick([self.any(), 'new TypeError("t")', '%d' % r.randrange(9)]) if d > 1 and self.chance(.6) else 'p(%s);' % self.any()
        if k == 38 and self.loops:
            label = pick(self.loops)
            return pick(['break', 'continue']) + (' ' + label if label else '') + ';'
        if k == 39 and d > 0: return 'return %s;' % self.any()
        if k < 42: return self.declare_function(d)
        if k == 42: return self.declare_class(d)
        if k == 43:
            pattern, names = self.pattern()
            source = self.iter() if pattern[0] == '[' else self.any()
            for n in names: self.add(n, 'any')
            return 'let %s = %s;' % (pattern, source)
        if k == 44 and self.var('n', True) and self.var('any', True):
            a, b = self.var('any', True), self.var('n', True)
            return pick(['[%s, %s] = [%s, %s];' % (a, b, self.any(), self.num()), '[%s, %s] = [%s, +%s];' % (a, b, b, self.var('n')), '({ x: %s, y: %s = 3 } = %s);' % (a, b, self.obj(1))])
        if k == 45 and self.kind in ('plain', 'arrow'): # Math.floor(await x) with another floor meanwhile is left out: the engine asks for it after x
            what = pick(['Math.floor = x => p("f")', 'Math.abs = undefined', 'Math.max = (...a) => a.length', 'Array.prototype.push = function (x) { this[this.length] = x; return "p"; }', 'String.prototype.charCodeAt = () => 5',
                'Array.prototype[Symbol.iterator] = function* () { for (let k = 0; k < this.length && k < 3; k++) yield this[k]; }'])
            return 'try { %s; %s } finally { restore(); }' % (what, self.block(d)) if d < 3 else 'restore();'
        if k == 46 and not self.strict: return 'with (%s) %s' % (self.obj(1), self.block(d))
        if k == 47: return self.evals(self.eval_text(lambda: self.block(d + 1)[2:-2])) + ';'
        if k == 48: return 'switch (%s) { case %s: %s; %s; case %s: %s; default: %s; }' % (self.num(), pick(['0', '1', '2']), *(self.eval_or(d, s) for s in (0, 1)), pick(['3', "'a'", 'NaN']), self.eval_or(d, 2), self.eval_or(d, 3))
        if k == 49 and self.kind == 'async': 
            v, c = self.name('e'), self.name('c')
            return 'let %s = 0; for await (const %s of %s) { if (++%s > 4) break; %s' % (c, v, pick([self.iter(), self.arr(), self.var('h') + '()' if self.var('h') else self.arr()]), c, self.loop(d, [(v, 'any', False)])[1:])
        if k == 50 and self.var('o'):
            o = self.var('o')
            return pick(['Object.defineProperty(%s, "x", { get() { p("gx"); return few() ? %s : 1; }, configurable: %s });' % (o, self.function([], lambda: self.any(2), 'this'), pick(['true', 'false'])), 'Object.setPrototypeOf(%s, { z: %s, get x() { p("px"); return 1; } });' % (o, self.any(1)), 'p(Object.getOwnPropertyDescriptor(%s, "x"));' % o])
        if k == 51: # functions that take the variables of each round with them
            f, v = self.name('l'), self.name('i')
            return 'const %s = []; for (let %s = 0; %s < 3; %s++) { %s.push(() => { %s++; return %s; }); %s } for (const f of %s) p(f()); p(%s[0]?.());' % (f, v, v, v, f, v, self.within([(v, 'n', True)], lambda: self.any(1)), self.within([(v, 'n', False)], lambda: 'p(%s);' % self.any(1)), f, f)
        if k == 52 and not self.strict and d < 4: # a function in a block, which old code sees outside too
            f = self.name('f')
            return 'p(typeof %s); %s { function %s(q) { return %s; } p(%s(1)); } p(typeof %s);' % (f, pick(['', 'if (%s)' % self.cond(2)]), f, self.function([('q', 'any', True)], lambda: self.any(2)), f, f)
        if k == 53 and self.var('a') and self.var('o'):
            a, o = self.var('a'), self.var('o')
            return pick(['[%s[0], %s.x = %s, ...%s[1]] = %s;' % (a, o, self.any(2), a, self.iter(1)), '({ q: %s[0], ...%s.y } = %s);' % (a, o, self.obj(1)), 'for (%s.x of %s) { tick(); p(%s); }' % (o, self.arr(1), o), 'for ([%s.x, %s[2]] of %s.entries()) { tick(); if (%s.x > 3) break; }' % (o, a, self.arr(1), o), 'for (%s.x in %s) p(%s.x);' % (o, self.obj(1), o)])
        if k == 54 and self.kind == 'plain':
            v = next((x[0] for x in self.scopes[-1] if x[0][0] == 'a' and x[2]), None)
            return 'p(arguments.length); arguments[0] = %s; p(%s);%s' % (self.any(1), v or 'arguments[0]', ' %s = 5; p(arguments);' % v if v else '')
        if k == 55:
            v = self.name('r')
            return 'const %s = new Proxy(%s, { get(t, k, r) { p("get " + String(k)); return Reflect.get(t, k); }, has(t, k) { p("has " + String(k)); return %s; }, set(t, k, v) { p("set " + String(k)); return Reflect.set(t, k, v); }, ownKeys(t) { p("keys"); return Reflect.ownKeys(t); } }); %s' % (v, pick([lambda: self.obj(1), lambda: self.arr(1)])(), self.function([], lambda: self.cond(2)), ' '.join(pick(['p(%s.x);' % v, '%s.y = %s;' % (v, self.any(2)), 'p("x" in %s);' % v, 'try { p({ ...%s }); } catch (e) { p(e); }' % v, 'p(%s?.[%s]);' % (v, self.prim(2)), 'for (const k in %s) p(k);' % v, '{ const { q: q1 = 3, ...q2 } = %s; p(q2); }' % v]) for _ in range(2)))
        if k == 56 and d < 4:
            v = self.name('d')
            return '{ const %s = { [Symbol.dispose]() { p("disposed"); } }; try { %s } finally { %s[Symbol.dispose](); } }' % (v, self.statement(d + 1), v)
        if k == 57: return 'label%d: { %s if (%s) break label%d; %s }' % (d, self.statement(d + 1), self.cond(1), d, self.statement(d + 1)) if d < 4 else ';'
        if k == 58 and self.kind.startswith('async'): return 'p(await Promise.%s([%s]));' % (pick(['all', 'allSettled', 'race', 'any']), ', '.join(pick([self.any, lambda d: 'Promise.resolve(%s)' % self.any(d), lambda d: '(async () => { p("in"); await null; p("out"); return %s; })()' % self.function([], lambda: self.any(d), 'arrow'), lambda d: '{ then(r) { p("then"); r(%s); } }' % self.any(d)])(2) for _ in range(pick([1, 2, 3]))))
        if k == 59 and self.kind.startswith('async'): return 'Promise.resolve(%s).then(x => p(x)).%s(() => p("later"));%s' % (self.any(1), pick(['finally', 'then', 'catch']), pick(['', ' await null;', ' await 1; await 2;']))
        return 'p(%s);' % self.any()
    def eval_or(self, d, which): return 'break' if which == 1 and self.chance(.5) else 'p(%s)' % self.any(1)
    def body(self, d, names, kind):
        def make(): return ' '.join(self.statement(d + 1) for _ in range(self.r.randrange(1, 5))) + (' return %s;' % self.any() if self.chance(.7) else '')
        return self.function(names, make, kind)
    def parameters(self):
        text, names = [], []
        for _ in range(self.r.randrange(4)):
            if self.chance(.2):
                pattern, more = self.pattern()
                text.append(pattern + self.pick([' = [1, 2]', ' = "ab"'])); names += [(n, 'any', True) for n in more]
            else:
                v = self.name('a'); names.append((v, 'any', True))
                text.append(v + self.pick(['', '', '', ' = 7', ' = p("z")']))
        if self.chance(.15): v = self.name('a'); names.append((v, 'a', True)); text.append('...' + v)
        return ', '.join(text), names
    def declare_function(self, d):
        k = self.r.randrange(10)
        head, names = self.parameters()
        kind, t, word = ('*', 'g', 'function*') if k < 4 else ('async', 'any', 'async function') if k == 4 and d < 3 else ('async*', 'h', 'async function*') if k == 5 and d < 3 else ('plain', 'f', 'function')
        f = self.name(t[0] if t != 'any' else 'as')
        use = {'*': lambda: self.pick(['p([...%s(%s)]);' % (f, self.args(2)), self.drive(f)]), 'async': lambda: ('p(await %s(%s));' if self.kind == 'async' else 'p(%s(%s));') % (f, self.args(2)), 'async*': lambda: 'p(%s().next());' % f, 'plain': lambda: 'p(%s(%s));' % (f, self.args(2))}[kind]
        extra = [('arguments', 'any', False)] if kind == 'plain' and self.chance(.3) else []
        body = self.body(d, names + extra, kind)
        self.add(f, t if kind != 'async' else 'x', False)
        return '%s %s(%s) { tick(); %s } %s' % (word, f, head, body, use())
    def drive(self, f):
        g = self.name('z')
        steps = ' '.join('p(%s.%s);' % (g, self.pick(['next(%s)' % self.any(2), 'next()', 'next()', 'return(%s)' % self.any(2), 'throw(new RangeError)', 'next(1)'])) for _ in range(self.r.randrange(1, 5)))
        return 'const %s = %s(%s); %s' % (g, f, self.args(2), steps)
    def declare_class(self, d):
        C, i, parts = self.name('C'), self.name('i'), []
        above = self.pick(['', ' extends Base', ' extends Base'])
        this = [('this', 'any', False), ('this.#p', 'any', True)]
        def method(kind='plain'): return self.body(d + 1, [('q', 'any', True)] + this, kind)
        parts.append('#p = %s;' % self.function([], lambda: self.any(2)))
        for _ in range(self.r.randrange(1, 5)):
            k = self.r.randrange(9)
            if k == 0: parts.append('f%d = %s;' % (self.r.randrange(3), self.function(this[:1], lambda: self.any(2))))
            elif k == 1: parts.append('static s = %s;' % self.function([], lambda: self.any(2)))
            elif k == 2: parts.append('static { p(%s); }' % self.function([], lambda: self.any(2)))
            elif k == 3: parts.append('get g() { return !few() ? 1 : %s; }' % self.function(this, lambda: self.any(2)))
            elif k == 4: parts.append('*gen(q) { if (!few()) return 1; %s }' % method('*'))
            elif k == 5 and above: parts.append('name() { return super.name() + %s; }' % self.function(this, lambda: self.str(2)))
            elif k == 6: parts.append('[%s](q) { %s }' % (self.str(3), method()))
            else: parts.append('m(q) { if (!few()) return 1; %s }' % method())
        if above and self.chance(.4): parts.append('constructor(q) { %s super(%s); %s }' % (self.pick(['', 'p(1);', 'if (q === 3) return { r: 1 };']), self.function([('q', 'any', True)], lambda: self.any(2)), self.function([('q', 'any', True)] + this, lambda: 'p(%s);' % self.any(1))))
        value = self.args(2)
        self.add(i, 'i' if above else 'any', False)
        return 'class %s%s { %s } const %s = new %s(%s); p(%s); p([...(%s.gen?.(2) ?? [])]); p(%s.m?.(3)); p(%s.g);' % (C, above, ' '.join(parts), i, C, value, i, i, i, i)
    def test(self):
        self.kind, self.loops, self.strict = 'async', [], self.chance(.4)
        self.scopes = [[('A', 'n', True), ('B', 's', True), ('D', 'a', True)]]
        self.scopes.append([])
        text = ' '.join(self.declare(t) for t in self.r.sample(['n', 's', 'a', 'o', 'm', 'b', 'any'], 3)) + ' ' + ' '.join(self.statement() for _ in range(self.r.randrange(2, 8)))
        return 'add(%s);' % json.dumps('async function (A, B, D) { %s%s }' % ('"use strict"; ' if self.strict else '', text))

def file(r, count):
    m = Maker(r)
    return HEAD + '\n'.join(m.test() for _ in range(count)) + TAIL
