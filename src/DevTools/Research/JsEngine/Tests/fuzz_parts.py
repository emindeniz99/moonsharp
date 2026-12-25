"""The kind `parts` of fuzz.py: declarations of several parts whose values are calls, patterns and what the parts before them made, in all places where a declaration can stand: functions of each
kind with await and yield between the parts, parameters, class fields and static blocks, switch, the head of a loop, the top of a script. declarations-fuzz.py has more of loops in plain functions.
Two things are new here. The functions that are called give something of another kind at each run of the same code: a literal, a list, one with getters, a proxy, null, or they throw, for a call can
hand over what a pattern names without making the object. And every call, getter and default says that it ran, so the order counts too. Every variable is read at the end."""
import json

HEAD = r'''(function () {
const text = []; let line = [], turn = 0, left = 0;
const L = (...a) => { if (line.length < 400) line.push(a.map(v => show(v)).join(' ')); return a[a.length - 1]; };
function show(v, d = 0) {
  if (d > 3) return '..'; if (typeof v === 'string') return "'" + v + "'"; if (typeof v === 'function') return 'f'; if (typeof v === 'symbol') return 'sym'; if (typeof v !== 'object' || v === null) return Object.is(v, -0) ? '-0' : String(v);
  if (v instanceof Error) return v.name; if (v instanceof Promise) return 'P'; if (Array.isArray(v)) { let s = '['; for (let k = 0; k < v.length && k < 9; k++) s += (k ? ',' : '') + (k in v ? show(v[k], d + 1) : ''); return s + ']'; }
  return '{' + Object.keys(v).slice(0, 9).map(k => { const at = Object.getOwnPropertyDescriptor(v, k); return k + ':' + (at && 'value' in at ? show(at.value, d + 1) : 'get'); }).join() + '}';
}
const it = (list, name) => { let k = 0; return { [Symbol.iterator]() { L(name + '@'); return this; }, next() { L(name + k); return k < list.length ? { value: list[k++], done: false } : { value: 9, done: true }; }, return() { L(name + 'r'); return {}; } }; };
const G = { h: null };
// What the functions give: 0 to 5 have x, y and 0, 1.
const forms = [
  function (a, b) { return { x: a, y: b, z: [a, b], 0: a, 1: b, length: 2 }; }, function (a, b) { return [a, b, { x: a, y: b }]; }, (a, b) => ({ y: b, x: a }), (a, b) => [a, [b, a]], function (a, b) { const o = { x: a, y: b, w: this === G }; G.o = o; return o; },
  function (a, b) { const l = [a, , b]; G.l = l; return l; }, function (a) { return { get x() { L('gx'); return a; }, y: 2, get 0() { L('g0'); return a; }, *[Symbol.iterator]() { L('s'); try { yield a; yield 5; } finally { L('e'); } } }; },
  (a, b) => new Proxy([a, b], { get(t, k) { if (typeof k === 'string') L('p' + k); return t[k]; } }), (a, b) => it([a, b, 7], 'i'), function () { return arguments; }, (...r) => r, function (a, b) { if (a) return { x: b }; return [b]; }, () => 'str', () => null, () => { throw new RangeError; },
  function (a, b) { try { return { x: a, y: b, 0: b }; } finally { L('fin'); a = b = 0; } }, (a, b) => new Map([[a, b], ['x', 1]]), () => 7, function (a, b) { return { x: a, y: b, ...G.o, [Symbol.iterator]: Array.prototype.values, length: 1 }; }, function (a, b) { return a ? forms[1].call(this, b, a) : forms[0].call(this, b, a); },
  function* (a, b) { yield a; yield b; }, (a, b) => { const o = { x: a }; o.self = o; o[0] = b; return o; }, class { constructor(a, b) { this.x = a; this.y = b; } },
];
for (const k in forms) { const f = forms[k]; forms[k] = Object.assign(f, {}); }
const call = function (a, b) { if (left-- < 0) throw new TypeError; const f = forms[turn % forms.length]; turn += G.step; L('c'); return f === forms[22] ? new f(a, b) : f.call(this, a, b); };
Object.defineProperties(G, Object.getOwnPropertyDescriptors({ m: call, step: 0, get g() { L('G'); return call(3, 4); }, async a(a, b) { return call(a, b); } }));
const tests = [], NAMES = ['L', 'it', 'G', 'call', 'forms', 'H'];
const add = (kind, body) => { let f; try { f = kind === 'top' ? (() => { Object.assign(globalThis, { L, it, G, call, forms, H }); let n = 0; return () => (0, eval)(body.replace(/\bq(\d+)\b/g, `q$1_${tests.length}_${n++}`)); })() : new Function(...NAMES, body); } catch (e) { f = () => { throw 'refused ' + e.name; }; } tests.push(f); };
let H = null; // the function of this run, called directly
'''
TAIL = r'''
const LISTS = [[0, 0, 0], [0, 1, 0], [2, 3, 4], [1, 1, 5]];
(async () => {
  for (let k = 0; k < tests.length; k++) {
    line = [];
    for (let run = 0; run < 12; run++) {
      // The same code with functions of one kind first, and then with each of the others.
      const at = run < 2 ? 0 : run < 4 ? 1 : (k * 7 + run * 5) % forms.length;
      turn = at; G.step = run % 3 === 2 ? 1 : 0; left = 60; H = forms[at] === forms[22] ? forms[0] : forms[at];
      try { let v = tests[k](L, it, G, call, forms, H); if (v && typeof v.next === 'function' && !(Symbol.iterator in v && Array.isArray(v))) { let one, n = 0; while (!(one = await v.next(n)).done && n++ < 30) L('y', one.value); v = one.value; } L('=', await v); }
      catch (e) { L('! ' + (e instanceof Error ? e.name : String(e))); }
      line.push('/');
    }
    text.push(k + ': ' + line.join(' '));
  }
})();
return () => text.join('\n');
})()'''


class Maker:
    def __init__(self, r, prefix='q'):
        self.r, self.count, self.prefix = r, 0, prefix

    def pick(self, l): return self.r.choice(l)
    def chance(self, x): return self.r.random() < x

    def new(self):
        self.count += 1
        return '%s%d' % (self.prefix, self.count)

    def old(self, written=False):
        own = [n for n, free in self.names if free or not written]
        return self.pick(own[-5:]) if own else None

    # ---- values ----
    def small(self): return (self.chance(.65) and self.old()) or self.pick(['1', '2', "'s'", 'null', '0', 'undefined', '-0'])

    def called(self, d):
        a, b = self.small(), self.value(d + 1) if d < 2 and self.chance(.25) else self.small()
        k = self.r.randrange(22)
        if k < 7: s = 'H(%s, %s)' % (a, b)
        elif k < 11: s = 'call(%s, %s)' % (a, b)
        elif k == 11: s = 'G.m(%s, %s)' % (a, b)
        elif k == 12: s = 'G.g'
        elif k == 13: s = 'H?.(%s, %s)' % (a, b)
        elif k == 14: s = 'H.call(G, %s, %s)' % (a, b)
        elif k == 15: s = 'H(...[%s, %s])' % (a, b)
        elif k == 16: s = 'H.apply(G, [%s, %s])' % (a, b)
        elif k == 17: s = '(0, H)(%s, %s)' % (a, b)
        elif k == 18: s = 'H`a${%s}`' % a
        elif k == 19: s = '((a, b) => ({ x: a, y: b, 0: b }))(%s, %s)' % (a, b)
        elif k == 20: s = '((a, b) => [a, b])(%s, %s)' % (a, b)
        else: s = 'new forms[22](%s, %s)' % (a, b)
        return s

    def value(self, d=0):
        k, v = self.r.randrange(24), lambda: self.value(d + 1)
        if d > 2 or k < 9: s = self.called(d)
        elif k < 14: s = self.old() or self.called(d)
        elif k == 14: s = '[%s, %s]' % (v(), self.small())
        elif k == 15: s = '({ x: %s, y: %s, 0: %s })' % (v(), self.small(), self.small())
        elif k == 16: s = '(%s ? %s : %s)' % (self.small(), v(), v())
        elif k == 17: s = '(%s %s %s)' % (v(), self.pick(['??', '||', '&&']), v())
        elif k == 18: s = '(%s, %s)' % (v(), v())
        elif k == 19 and self.old(True): s = '(%s %s %s)' % (self.old(True), self.pick(['=', '=', '??=', '||=', '&&=']), v())
        elif k == 20: s = '(%s = %s)' % (self.assigned(d + 1), v()) if self.old(True) else self.called(d)
        elif k == 21: s = 'L(%s)' % v()
        elif k == 22: s = '[...%s]' % v() if self.chance(.5) else '({ ...%s })' % v()
        else: s = '%s?.%s' % (v(), self.pick(['x', '[0]', 'y']))
        if self.waits == 'await' and self.chance(.22): s = '(await %s)' % self.pick([s, s, s, 'G.a(%s, %s)' % (self.small(), self.small())])
        if self.waits and self.gives and self.chance(.18): s = '(yield %s)' % s if self.chance(.5) else '(yield, %s)' % s
        return s

    # ---- patterns ----
    def pattern(self, target, d=0):
        def part():
            s = self.pattern(target, d + 1) if d < 2 and self.chance(.16) else target()
            return s + (' = %s' % self.value(1) if self.chance(.28) else '')
        if self.chance(.55):
            parts = []
            for key in self.r.sample(['x', 'y', 'z', '0', '1', 'length', 'w'], self.pick([1, 1, 2, 2, 3])):
                if self.chance(.13): key = '[%s]' % self.pick(["'%s'" % key, "L('%s')" % key, '%s' % self.small()])
                parts.append('%s: %s' % (key, part()))
            if self.chance(.13): parts.append('...' + target())
            return '{ %s }' % ', '.join(parts)
        parts = ['' if self.chance(.12) else part() for _ in range(self.pick([0, 1, 1, 2, 2, 2, 3]))]
        if self.chance(.13): parts.append('...' + (target() if d or self.chance(.7) else self.pattern(target, 2)))
        s = ', '.join(parts)
        return '[%s%s]' % (s, ',' if parts and not parts[-1] else '')

    def assigned(self, d=0):
        "a pattern of variables that are there"
        return self.pattern(lambda: self.pick([self.old(True)] * 5 + ['G.p', "G['r']"]), d)

    # ---- declarations ----
    def declare(self, word=None, one=False):
        word = word or self.pick(['let', 'const', 'let', 'const', 'var', 'var'])
        parts, made = [], []

        def target():
            # var can name one that is there already: var i = f(), { x: i } = i
            old = [n for n in self.vars if n in [m for m, _ in self.names]]
            n = self.pick(old) if word == 'var' and old and self.chance(.35) else self.new()
            made.append(n)
            return n

        for _ in range(1 if one else self.pick([1, 2, 2, 3, 3, 4, 5])):
            made = []
            k = self.r.randrange(12)
            if k < 6: left = target()
            else: left = self.pattern(target)
            if k == 11 and word != 'const': text = made[0] = left = target(); text = left; made = [left]
            else:
                # Now and then a name that is not there yet.
                right = self.value() if self.chance(.98) else 'q%d' % (self.count + 1)
                text = '%s = %s' % (left, right)
            parts.append(text)
            self.names += [(n, word != 'const') for n in dict.fromkeys(made) if n not in [m for m, _ in self.names]]
            if word == 'var': self.vars += made
        return '%s %s;' % (word, ', '.join(parts))

    def read(self):
        n = [n for n, _ in self.names]
        return 'L(%s);' % ', '.join(n) if n else ''

    def inside(self, body):
        names, own = list(self.names), list(self.vars)
        s = body()
        self.names, self.vars = names, own
        return s

    def statement(self, d=0):
        k = self.r.randrange(30 if d < 2 else 15)
        if k < 10: return self.declare()
        if k == 10 and self.old(True): return '(%s = %s);' % (self.assigned(), self.value())
        if k == 11 and self.old(True): return '%s = %s;' % (self.old(True), self.value())
        if k == 12: return 'G.f = () => [%s]; L(G.f());' % ', '.join(n for n, _ in self.names)  # it holds them all from here on
        if k == 13 and len(self.names) > 1: return '%s;' % self.pick(['L(eval("%s"))' % self.old(), 'L(`${typeof %s}`)' % self.old()]) if not self.isStrict else ';'
        if k < 15: return self.read()
        body = lambda n: self.inside(lambda: ' '.join(self.statement(d + 1) for _ in range(n)) + ' ' + self.read())
        if k == 15: return '{ %s }' % body(2)
        if k == 16: return 'if (%s) { %s } else { %s }' % (self.small(), body(1), body(1))
        if k == 17:
            def cases():
                # All cases have one scope, and one that did not run leaves its names empty.
                a = self.declare(self.pick(['let', 'const', 'var'])); first = self.read(); b = self.declare()
                return 'switch (%s) { case 1: %s %s default: %s %s }' % (self.small(), a, first, b, 'L(%s);' % ', '.join('typeof ' + n for n, _ in self.names[-1:]))
            return self.inside(cases)
        if k == 18:
            def loop():
                n = self.new(); head = self.declare('let')[:-1]
                return 'for (%s, %s = 0; %s < 2; %s++) { %s }' % (head, n, n, n, body(1))
            return self.inside(loop)
        if k < 22:
            def each():
                source, made = self.pick(['[%s, %s]', '[[%s, 1], %s]', 'new Map([[%s, %s]])', 'it([%s, %s], "l")', '[%s, %s].entries()', 'H(%s, %s)']) % (self.called(1), self.called(1)), []
                def target(): n = self.new(); made.append(n); return n
                word = self.pick(['let', 'const', 'var']); left = target() if self.chance(.55) else self.pattern(target)
                self.names += [(n, word != 'const') for n in made]
                return 'for (%s %s of %s) { %s }' % (word, left, source, body(self.pick([1, 1, 2])))
            return self.inside(each)
        if k == 22: return 'try { %s %s } catch ({ name, constructor: { length: n%d } }) { L(name, n%d); } finally { %s }' % (body(1), 'throw %s;' % self.pick(['new TypeError', 'H(1, 2)']) if self.chance(.4) else '', d, d, body(1))
        if k < 25: return self.inside(lambda: self.closure(d))
        if k == 25: return self.inside(self.klass)
        if k == 26: return 'w%d: { %s if (%s) break w%d; %s }' % (d, body(1), self.small(), d, body(1))
        if k == 27: return self.inside(lambda: self.declare(one=True) + ' ' + self.declare() + ' ' + self.read())
        return self.declare()

    def parameters(self):
        made, parts = [], []
        def target(): n = self.new(); made.append(n); return n
        for _ in range(self.pick([1, 2, 3])):
            made.clear()
            left = target() if self.chance(.5) else self.pattern(target)
            parts.append(left + (' = ' + self.value(1) if self.chance(.7) or left[0] in '[{' else ''))
            self.names += [(n, True) for n in made]
        return ', '.join(parts)

    def closure(self, d):
        kind = (self.waits, self.gives); self.waits, self.gives = self.pick([('', False)] * 4 + [('await', False)]) if d < 2 else ('', False)
        f, isAsync = self.new(), self.waits
        was, self.waits = self.waits, ''  # no await in the parameters
        ps = self.parameters(); self.waits = was
        s = self.statement(d + 1) + ' ' + self.read()
        self.waits, self.gives = kind
        given = ', '.join(self.small() if self.chance(.6) else 'undefined' for _ in range(self.pick([0, 1, 2])))
        run = '%s(%s)' % (f, given)
        if isAsync: run = '(await %s)' % run if kind[0] == 'await' else '%s.catch(e => L(e.name))' % run
        return '%s %s' % (self.pick(['const %s = %s(%s) => { %s };' % (f, isAsync and 'async ', ps, s), '%sfunction %s(%s) { %s }' % (isAsync and 'async ', f, ps, s)]), run + '; ' + (run + ';' if self.chance(.4) else ''))

    def klass(self):
        kind = (self.waits, self.gives); self.waits, self.gives = '', False
        c = self.new(); self.names.append((c, False))
        static = self.inside(lambda: '%s %s' % (self.declare(), self.read()))
        made = self.inside(lambda: '%s %s' % (self.declare(), self.read()))
        method = self.inside(lambda: '%s %s' % (self.declare(), self.read()))
        fields = 'a = %s; #b = %s;' % (self.value(1), self.value(1))
        self.waits, self.gives = kind
        return 'class %s { static { %s } %s constructor() { %s ({ x: this.x, y: this.#b } = %s); } m() { %s return [this.a, this.#b]; } } L(new %s().m());' % (c, static, fields, made, self.called(1), method, c)

    def test(self):
        self.names, self.vars = [], []
        kind = self.pick(['plain', 'plain', 'plain', 'arrow', '*', 'async', 'async', 'async *', 'top', 'method'])
        self.waits, self.gives = 'await' if 'async' in kind else 'yield' if '*' in kind else '', '*' in kind
        self.isStrict = kind != 'top' and self.chance(.3)
        s = ' '.join(self.statement() for _ in range(self.pick([1, 2, 2, 3, 4]))) + ' ' + self.read()
        if self.isStrict: s = "'use strict'; " + s
        if kind == 'top':
            # let and const of a script stay, so add gives them other names at each run.
            return "add('top', %s);" % json.dumps(s)
        if kind == 'plain': return 'add(0, %s);' % json.dumps(s + (' return %s;' % self.old() if self.names else ''))
        if kind == 'arrow': return 'add(0, %s);' % json.dumps('return (() => { %s })();' % s)
        if kind == 'method': return 'add(0, %s);' % json.dumps('return new (class extends forms[22] { m() { %s return super.x; } })(1, 2).m();' % s)
        return 'add(0, %s);' % json.dumps('return (%sfunction%s () { %s })();' % ('async ' if 'async' in kind else '', '*' if '*' in kind else '', s))


def file(r, count):
    m = Maker(r)
    return HEAD + '\n'.join(m.test() for _ in range(count)) + TAIL

