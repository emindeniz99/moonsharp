"""declarations-fuzz.py COUNT SEED: random functions of declarations, one file that gives a text. Several parts in one declaration, calls, patterns, assignments and short loops, each of which can use
what the ones before it made; at the end every variable is read, since what nobody reads can be wrong without a sign. Run it with Node and with the host and compare."""
import json, random, sys
count, r = int(sys.argv[1]), random.Random(int(sys.argv[2]))
pick, chance = r.choice, lambda p: r.random() < p
KEYS = ['x', 'y', 'z', 'w', 'length', '0', '1']
# What gives a value: s for a list or an object, by the shape that the pattern can expect.
OBJECTS = ['mo()', 'mv()', 'ma(%s)', 'host.o()', 'host.v(%s)', 'new C(%s)', 'mk(%s)', 'mp(%s)', '(0, mo)()', 'mo?.()', 'mt()', 'mg(() => %s)', 'mo.call(null)', 'mr(...[%s])', 'deep(2)', 'tag`a${%s}`']
LISTS = ['la()', 'lv()', 'lk()', 'host.l(%s)', 'lb(%s)', '(0, la)()', 'la?.()', 'li()', 'lg(%s)', 'lr(%s, 2)', '[%s, 8].slice()', 'Object.entries(mo())[0]', 'lt()', '[1, %s].map(v => v)', 'pair(%s)']


class Function:
    def __init__(self):
        self.names, self.next = [], 0  # (name, kind o l n, whether it can be written)

    def name(self):
        self.next += 1
        return 'q%d' % self.next

    def read(self, kind=None):
        own = [n for n, k, _ in self.names if kind is None or k == kind]
        return pick(own) if own else None

    def simple(self):
        n = self.read()
        return n if n and chance(.6) else pick(['1', '2', "'s'", 'null', '3.5', 'undefined'])

    def value(self, kind, d=0):
        n = self.read(kind)
        if n and chance(.42): return n
        if kind == 'n': return pick(['num(%s)' % self.simple(), self.simple(), '(%s, %s)' % (self.value(pick('ol'), d + 1) if d < 2 else '0', self.simple()), 'Math.max(num(1), num(2))'])
        text = pick(OBJECTS if kind == 'o' else LISTS)
        text = text.replace('%s', self.simple())
        k = r.randrange(14)
        if d < 2 and k == 0: return '(%s ? %s : %s)' % (self.simple(), text, self.value(kind, d + 1))
        if d < 2 and k == 1: return '(%s ?? %s)' % (n or 'null', text)
        if d < 2 and k == 2: return '(%s, %s)' % (self.value(pick('oln'), d + 1), self.value(kind, d + 1))
        writable = [m for m, w, free in self.names if free and w == kind]
        if d < 2 and k == 3 and writable: return '(%s = %s)' % (pick(writable), self.value(kind, d + 1))
        if k == 4: return '{ x: %s, y: %s }' % (self.simple(), self.simple()) if kind == 'o' else '[%s, %s]' % (self.simple(), self.simple())
        if k == 5: return '{ ...%s, w: 4 }' % text if kind == 'o' else '[...%s, 6]' % text
        return text

    def pattern(self, kind, d=0):
        """a pattern and what it declares"""
        made, parts = [], []

        def target():
            if d < 2 and chance(.14):
                k = pick('ol'); inner, more = self.pattern(k, d + 1); made.extend(more)
                return inner + (' = ' + ('mo()' if k == 'o' else 'la()'))
            n = self.name(); made.append((n, 'n'))
            return n + (' = ' + self.simple() if chance(.25) else '')

        for key in r.sample(KEYS, pick([1, 1, 2, 2, 3])) if kind == 'o' else range(pick([1, 1, 2, 2, 3, 4])):
            if kind == 'l': parts.append('' if chance(.12) else target())
            else: parts.append((('[%s]: ' % json.dumps(key)) if chance(.1) else key + ': ') + target())
        if chance(.12): n = self.name(); made.append((n, kind)); parts.append('...' + n)
        return ('{ %s }' if kind == 'o' else '[%s]') % ', '.join(parts) if parts != [''] else '[,]', made

    def declaration(self, word=None):
        word = word or pick(['let', 'const', 'let', 'const', 'var'])
        parts = []
        for _ in range(pick([1, 1, 2, 2, 3, 4])):
            kind = pick('oolln')
            if kind != 'n' and chance(.5):
                source = self.value(kind)
                if source[0] == '{': source = '(%s)' % source
                text, made = self.pattern(kind)
                parts.append('%s = %s' % (text, source))
            else:
                n = self.name(); made = [(n, kind)]
                parts.append('%s = %s' % (n, self.value(kind)))
            self.names += [(n, k, word != 'const') for n, k in made]
        return '%s %s;' % (word, ', '.join(parts))

    def inside(self, body):
        """statements in a block: what they declare is gone after it"""
        before = list(self.names); text = body(); self.names = before
        return text

    def body(self, d, n):
        return ' '.join(self.statement(d) for _ in range(n))

    def statement(self, d=0):
        k = r.randrange(22 if d < 2 else 14)
        if k < 9: return self.declaration()
        if k == 9: return 'out(%s);' % ', '.join(filter(None, [self.read(), self.read(), self.simple()]))
        writable = [(n, w) for n, w, free in self.names if free]
        if k == 10 and writable: n, w = pick(writable); return '%s = %s;' % (n, self.value(w))
        if k == 11 and len(writable) > 1:
            a, b = pick(writable)[0], pick(writable)[0]; kind = pick('ol')
            return '(%s = %s);' % ('{ x: %s, y: %s }' % (a, b) if kind == 'o' else '[%s, %s]' % (a, b), self.value(kind))
        if k == 12 and writable: n, w = pick(writable); return '%s %s= %s;' % (n, pick(['??', '||', '&&']), self.value(w))
        if k == 13: n = self.read(); return 'keep.push(() => %s);' % n if n else ';'
        if k < 16: return self.inside(lambda: '{ %s %s }' % (self.body(d + 1, pick([1, 2, 3])), self.all()))
        if k == 16: return 'if (%s) { %s } else { %s }' % (self.simple(), self.inside(lambda: self.body(d + 1, 2) + ' ' + self.all()), self.inside(lambda: self.body(d + 1, 1) + ' ' + self.all()))
        if k == 17:
            def loop():
                i = self.name(); head = self.declaration('let')[:-1]
                return 'for (%s, %s = 0; %s < 2; %s++) { %s %s }' % (head, i, i, i, self.body(d + 1, 2), self.all())
            return self.inside(loop)
        if k < 20:
            def loop():
                if chance(.6): e = self.name(); made = [(e, 'l')]
                else: e, made = self.pattern('l')
                source = pick(['new Map([[%s, 2], [3, 4]])', '[la(), lv(), [%s, 9]]', '[[%s, 5], lb(7)].entries()', 'Object.entries({ p: %s, q: 1 })', 'new Set([%s, 1]).entries()', 'gen(%s)']) % self.simple()
                word = pick(['const', 'let', 'var']); self.names += [(n, w, word != 'const') for n, w in made]
                first = '' if len(made) != 1 or chance(.3) else 'const %s = %s;' % (lambda p: (p[0], made[0][0], self.names.extend((n, w, False) for n, w in p[1])))(self.pattern(made[0][1] if made[0][1] in 'ol' else 'l'))[:2] if made[0][1] in 'ol' else ''
                return 'for (%s %s of %s) { %s %s %s }' % (word, e, source, first, self.body(d + 1, pick([0, 1, 2])), self.all())
            return self.inside(loop)
        if k == 20: return self.inside(lambda: 'try { %s %s throw %s; } catch (%s) { %s }' % (self.body(d + 1, 2), self.all(), self.value('o'), *(lambda p: (p[0], 'out(%s);' % ', '.join(n for n, _ in p[1])))(self.pattern('o'))))
        return self.inside(self.closure(d))

    def closure(self, d):
        def make():
            text, made = self.pattern('o'); f = self.name(); given = self.value('o'); self.names += [(n, w, True) for n, w in made]
            return '{ const %s = (%s = mo()) => { %s %s }; %s(%s); %s(); }' % (f, text, self.body(d + 1, 1), self.all(), f, given, f)
        return make

    def all(self):
        return 'out(%s);' % ', '.join(n for n, _, _ in self.names) if self.names else ''


HEAD = '''(function () {
const text = [], KINDS = {};
const show = (v, d = 0) => { if (d > 4) return '..'; if (Array.isArray(v)) return '[' + Array.from(v, w => show(w, d + 1)).join() + ']'; if (typeof v === 'function') return 'f'; if (v && typeof v === 'object') return '{' + Object.keys(v).map(k => k + ':' + show(v[k], d + 1)).join() + '}'; return typeof v === 'string' ? "'" + v + "'" : Object.is(v, -0) ? '-0' : String(v); };
let line = [], keep = [];
const out = (...all) => { if (line.length < 60) line.push(all.map(v => show(v)).join(' ')); };
const mo = () => ({ x: 1, y: 2, z: { x: 3 } }), ma = a => ({ x: a, y: [a], w: 5 }), mt = () => { try { return { x: 1, z: [2, 3] }; } finally { line.length; } }, mg = f => ({ x: f(), y: 0 }), mk = a => { const kept = { x: a, y: 6 }; host.kept = kept; return kept; };
function mv() { const o = { x: 7, y: { x: 8 }, 0: 9 }; return o; } function mp(a) { return a ? { x: a, y: 1 } : { y: a }; } function mr(...a) { return { x: a, length: a.length }; } function deep(n) { return n ? deep(n - 1) : { x: n, y: 'd' }; } function tag(t, a) { return { x: t[0], y: a }; }
const la = () => [1, [2, 5], 3], lb = a => [a, { x: a }], lt = () => { try { return [4, 5]; } finally { line.length; } }, lk = () => host.list, li = () => new Set([1, 2, 3]).values().toArray?.() ?? [1, 2, 3], lg = a => [...gen(a)], lr = (...a) => a, pair = a => [a, a];
function lv() { const l = [6, , 7]; return l; } function* gen(a) { yield [a, 1]; yield [2, [a]]; } const num = a => typeof a === 'number' ? a + 1 : 0;
const host = { list: [10, 11, 12], kept: null, o() { return { x: this.list.length, y: 1 }; }, v(a) { const o = { x: a, z: this.list }; return o; }, l(a) { return [this.list[0], a]; } };
class C { x = 1; y; constructor(a) { this.y = a; } }
const add = (kind, body) => { line = []; keep = []; try { const f = new Function('out', 'keep', 'mo', 'ma', 'mt', 'mg', 'mk', 'mv', 'mp', 'mr', 'deep', 'tag', 'la', 'lb', 'lt', 'lk', 'li', 'lg', 'lr', 'pair', 'lv', 'gen', 'num', 'host', 'C', kind === 0 ? body : kind === 1 ? 'return (() => {' + body + '})()' : kind === 2 ? 'return [...(function* () {' + body + ' yield 1; })()]' : kind === 3 ? '(async () => {' + body + '})().catch(e => out(e.name))' : '"use strict"; return new (class { #p = 1; m() {' + body + ' return this.#p; } })().m()');
  f(out, keep, mo, ma, mt, mg, mk, mv, mp, mr, deep, tag, la, lb, lt, lk, li, lg, lr, pair, lv, gen, num, host, C); } catch (e) { line.push('! ' + e.name); } text.push(text.length + ': ' + line.join(' / ') + ' // ' + keep.map(f => { try { return show(f()); } catch (e) { return e.name; } }).join(' ')); };'''
print(HEAD)
for _ in range(count):
    f = Function(); body = f.body(0, pick([2, 3, 4, 5, 7])) + ' ' + f.all()
    print('add(%d, %s);' % (r.randrange(5), json.dumps(body)))
print('return text.join("\\n");\n})()')
