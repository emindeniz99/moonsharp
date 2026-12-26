#!/usr/bin/env python3
"""fuzz_modules.py COUNT SEED: random programs of two to six modules, one JSON object of names and texts in each line. They import one another, in circles too, with every form of import and export;
what a name has is read at the top, in functions, later and through the object of the module, and each read that can fail says how. globalThis.LOG takes what they say. Ways/Graph.cs runs them with each
module from another source (text, bytecode, cache), and Ways/node.mjs in Node."""
import json, random, sys

class Graph:
    def __init__(self, r):
        self.r, self.n = r, 0
        self.mods = ['m%d.mjs' % k for k in range(r.randrange(2, 7))]
        self.exports = {}  # what each module says that it has: name -> kind
        self.own = {}

    def pick(self, l): return self.r.choice(l)
    def chance(self, p): return self.r.random() < p
    def name(self, p='v'): self.n += 1; return p + str(self.n)

    def declare(self, m):
        """What it exports itself: (kind, inner name, outer names), before the texts are made, since circles need both."""
        out = []
        for _ in range(self.r.randrange(1, 5)):
            kind = self.pick(['let', 'const', 'var', 'function', 'class', 'function*', 'async function'])
            i = self.name('v')
            outer = [i] if self.chance(.6) else [self.pick(['a', 'b', 'c', '"a text"', 'class', 'x']) for _ in range(self.r.randrange(1, 3))]
            out.append([kind, i, outer])
        if self.chance(.5): out.append([self.pick(['default expression', 'default function', 'default named', 'default class', 'default as']), self.name('d'), ['default']])
        seen, all_ = set(), {}
        for one in out:
            one[2] = [o for o in one[2] if not (o in seen or seen.add(o))]
            for o in one[2]: all_[o] = one[0]
        self.own[m], self.exports[m] = out, all_

    def text(self, m, isMain):
        r, s, local = self.r, [], []  # local: expressions that read something of another module
        others = [x for x in self.mods if self.chance(.5)] or [self.pick(self.mods)]
        if isMain: others = [x for x in self.mods if x != m and self.chance(.8)] or others
        head, again = [], set(self.exports[m])
        for o in others:
            spec = json.dumps('./' + o)
            for _ in range(r.randrange(1, 4)):
                names, k = list(self.exports[o]), r.randrange(10)
                one = self.pick(names) if names else None
                if self.chance(.02): one = 'missing'
                i = self.name('i')
                if k < 4 and one: head.append('import { %s as %s } from %s;' % (one, i, spec)); local.append(i)
                elif k == 4: head.append('import * as %s from %s;' % (i, spec)); local += ['NS(%s)' % i, i + '.' + self.pick([e for x in self.mods for e in self.exports[x] if e[0] == 'v'] or ['b'])]  # not b or "a text": Node has one that is there twice
                elif k == 5 and 'default' in names: head.append('import %s from %s;' % (i, spec)); local.append(i)
                elif k == 6: head.append('import %s;' % spec)
                elif k == 7 and one:
                    new = self.pick(['a', 'b', 'c', 'x', 'y', 'z', i])
                    if new not in again: again.add(new); head.append('export { %s as %s } from %s;' % (one, new, spec)); self.exports[m].setdefault(new, 'again')
                elif k == 8: head.append('export * from %s;' % spec)
                elif i not in again: again.add(i); head.append('export * as %s from %s;' % (i, spec)); self.exports[m].setdefault(i, 'space')
        def reads(): return self.pick(local) if local and self.chance(.7) else self.pick([o[1] for o in self.own[m] if not o[0].startswith('default e')] or ['1'])
        def say(): return 'T(%s, () => %s);' % (json.dumps(m[:-4]), reads())
        body = []
        for kind, i, outer in self.own[m]:
            code = 'return [%s, typeof this];' % json.dumps(i) if self.chance(.4) else 'return [%s, R(() => %s)];' % (json.dumps(i), reads())
            value = self.pick(['%d' % r.randrange(9), json.dumps(i + '!'), 'R(() => %s)' % reads(), '() => R(() => %s)' % reads(), '{ get g() { return R(() => %s); } }' % reads(), 'function () { return 1; }'])
            inline = outer == [i] and self.chance(.6)
            if kind in ('let', 'const', 'var'): t = '%s %s = %s;' % (kind, i, value)
            elif kind == 'class': t = 'class %s { static s = R(() => %s); m() { %s } }' % (i, reads(), code)
            elif kind == 'default expression': t = 'export default (%s);' % value; outer = []
            elif kind == 'default function': t = 'export default function () { %s }' % code; outer = []
            elif kind == 'default named': t = 'export default function %s() { %s }' % (i, code); outer = []
            elif kind == 'default class': t = 'export default class %s { m() { %s } }' % (i, code); outer = []
            elif kind == 'default as': t = 'let %s = %s;' % (i, value)
            else: t = '%s %s() { %s }' % (kind, i, code)
            if inline and outer: t = 'export ' + t; outer = []
            if outer: t += ' export { %s };' % ', '.join('%s as %s' % (i, o) for o in outer)
            body.append(t)
            if kind in ('let', 'var', 'function', 'default named') and self.chance(.5): body.append(self.pick(['%s = "new " + %s;' % (i, json.dumps(i)), 'later(() => { %s = "late"; });' % i, 'T(%s, () => { %s = 7; return %s; });' % (json.dumps(m[:-4]), i, i)]))
            if self.chance(.5): body.append(say())
        body += [say() for _ in range(r.randrange(1, 4))]
        if self.chance(.3) and local: body.append('T("write", () => { "use strict"; return Reflect.set(%s, "a", 1); });' % self.pick(['{}', *[l[3:-1] for l in local if l.startswith('NS(')]]))
        if self.chance(.04): body.insert(r.randrange(len(body) + 1), 'throw new RangeError(%s);' % json.dumps(m))
        r.shuffle(head)
        cut = r.randrange(len(head) + 1)  # an import can stand anywhere
        if self.chance(.7): body = head + body
        else: body = head[:cut] + body + head[cut:]
        if isMain:
            body.append('runLater();'); body += [say() for _ in range(4)]
            for l in dict.fromkeys(local): body.append('T("end", () => %s);' % l)
            if self.chance(.3): body.append('await null; ' + say())
            # Not awaited: a module that waits for one of its own circle waits for ever.
            if self.chance(.5): body.append('import(%s).then(n => T("then", () => NS(n)), e => T("then", () => { throw e; }));' % json.dumps('./' + self.pick(self.mods + ['missing.mjs', 'm5.mjs'])))
        return '\n'.join(body) + '\n'

    def make(self):
        for m in self.mods: self.declare(m)
        # Those at the end first: what one gives on from another one is known then.
        texts = {m: self.text(m, k == 0) for k, m in reversed(list(enumerate(self.mods)))}
        return {m: texts[m] for m in self.mods}

# What the programs use, before the first module.
HEAD = r"""globalThis.LOG = [];
globalThis.shown = 0; globalThis.show = (v, d = 0) => { if (d > 3 || ++shown > 100) return '..'; if (typeof v === 'function') { if (/^class/.test(kinds.call(v))) return 'class ' + v.name; if (d > 1) return 'f ' + v.name; let r; try { r = v(); } catch (e) { return 'f ' + v.name + '!' + e.name; }
  if (r && typeof r.next === 'function') r = r.next().value; if (r instanceof Promise) { r.catch(() => 0); return 'f ' + v.name + '=P'; } return 'f ' + v.name + '=' + show(r, d + 1); }
  if (Array.isArray(v)) return '[' + v.map(x => show(x, d + 1)).join() + ']'; if (v && typeof v === 'object') return v[Symbol.toStringTag] === 'Module' ? NS(v, d + 1) : '{' + Object.keys(v).map(k => { try { return k + ':' + show(v[k], d + 1); } catch (e) { return k + '!' + e.name; } }).join() + '}'; return typeof v + ' ' + String(v); };
globalThis.kinds = { call(f) { return Object.getOwnPropertyDescriptor(f, 'prototype')?.writable === false ? 'class' : ''; } };
globalThis.NS = (n, d = 0) => { if (d > 3 || ++shown > 100) return '..'; return 'N{' + Reflect.ownKeys(n).map(k => { if (typeof k === 'symbol') return 'S'; try { return k + ':' + show(n[k], d + 1); } catch (e) { return k + '!' + e.name; } }).join() + '}'; };
globalThis.R = f => { try { return f(); } catch (e) { return '! ' + e.name; } };
globalThis.T = (w, f) => { globalThis.HIT?.(); shown = 0; const s = w + ': ' + R(() => show(f())); if (w === 'then') LOG.last = s; else if (LOG.length < 300) LOG.push(s); }; // LOG.last: when an import() ends is another matter. shown: the engines end what calls itself through C# at other depths
{ const all = []; globalThis.later = f => { all.push(f); }; globalThis.runLater = () => { for (const f of all.splice(0)) T('late', f); }; }
"""

if __name__ == '__main__':
    print(json.dumps(HEAD))
    r = random.Random(int(sys.argv[2]))
    for _ in range(int(sys.argv[1])): print(json.dumps(Graph(random.Random(r.random())).make()))
