"""fuzz.py regexp|programs|numbers|dates|strings|bigints|mixed|parts COUNT SEED: random JavaScript for this trial, one file that gives a text. Run it with Node and with the trial and compare."""
import random, re, sys, json
kind, count, r = sys.argv[1], int(sys.argv[2]), random.Random(int(sys.argv[3]))

def atom(d):
    k = r.randrange(12)
    if k < 4: return r.choice('abc1 _')
    if k == 4: return '.'
    if k == 5: return r.choice(['\\d', '\\w', '\\s', '\\D', '\\W', '\\S'])
    if k == 6: return '[' + r.choice(['', '^']) + r.choice(['a', 'ab', 'a-c', '\\d', '1a', ' _', '\\w', '^a', 'b-c1', '\\s-']) + ']'
    if k == 7: return r.choice(['^', '$', '\\b', '\\B'])
    if d > 2: return 'a'
    return ('(' if r.random() < .7 else '(?:') + either(d + 1) + ')'

def sequence(d):
    s = ''
    for _ in range(r.choice([0, 1, 1, 2, 2, 3, 4])):
        a = atom(d); s += a
        if a not in ('^', '$', '\\b', '\\B') and r.random() < .45: s += r.choice(['*', '+', '?', '*?', '+?', '??', '{2}', '{1,2}', '{0,2}?', '{1,}'])
    return s

def either(d): return '|'.join(sequence(d) for _ in range(r.choice([1, 1, 1, 2, 3])))

names = 0
VARS = ['a', 'b', 'c', 'n', 's', 't', 'o', 'l']
def literal(): return r.choice(['0', '1', '2', '-1', '0.5', '7', '100', "''", "'x'", "'5'", 'true', 'false', 'null', 'undefined', 'NaN', '1e21'])
def expression(d=0):
    k = r.randrange(26)
    if d > 3 or k < 3: return literal()
    if k < 7: return r.choice(VARS)
    e = lambda: expression(d + 1)
    if k < 11: return '(%s %s %s)' % (e(), r.choice(['+', '+', '-', '*', '/', '%', '&', '|', '^', '<<', '>>', '>>>']), e())
    if k < 13: return '(%s %s %s)' % (e(), r.choice(['<', '<=', '>', '>=', '===', '!==']), e())
    if k < 15: return '(%s %s %s)' % (e(), r.choice(['&&', '||']), e())
    if k == 15: return '(%s ? %s : %s)' % (e(), e(), e())
    if k == 16: return '%s(%s)' % (r.choice(['!', '-', '+']), e())
    if k == 17: return 'f(%s, %s)' % (e(), e())
    if k == 18: return '[%s, %s][%s]' % (e(), e(), r.choice(['0', '1', '2', e()]))
    if k == 19: return '({ x: %s, y: %s }).%s' % (e(), e(), r.choice('xyz'))
    if k == 20: return 'o.%s' % r.choice('xyzw')
    if k == 21: return 'l[%s]' % r.choice(['0', '1', '2', 'n', e()])
    if k == 22: return '(%s = %s)' % (r.choice(VARS[:6]), e())
    if k == 23: return '(%s)' % r.choice(['n++', '++n', 'n--', 'a = a + 1', 'b += 1', "s += 'q'"])
    if k == 24: return 'new K(%s).%s' % (e(), r.choice(['v', 'm()', 'q']))
    return "('' + %s)" % e()

def block(d, inner): return '{ ' + ' '.join(statement(d + 1, inner) for _ in range(r.choice([1, 2, 3]))) + ' }'
def statement(d=0, loop=False):
    k = r.randrange(16)
    if k < 4 or d > 3: return 'p(%s);' % expression()
    if k < 6: return '%s = %s;' % (r.choice(VARS[:6]), expression())
    if k == 6: return 'o.%s = %s;' % (r.choice('xyzw'), expression())
    if k == 7: return 'l[%s] = %s;' % (r.choice(['0', '1', '3', '(n > 0 && n < 9 ? Math.floor(n) : 0)']), expression())
    if k < 10: return 'if (%s) %s%s' % (expression(), block(d, loop), ' else ' + block(d, loop) if r.random() < .5 else '')
    if k == 10: v = 'i%d' % d; return 'for (let %s = 0; %s < %s; %s++) %s' % (v, v, r.choice(['2', '3', 'l.length && ' + v + ' < 3']), v, block(d, True))
    if k == 11: return 'for (const e%d of l) { if (++steps > 200) break; %s }' % (d, statement(d + 1, True))
    if k == 12:
        global names
        names += 1
        return 'let v@ = %s; { let v@ = %s; p(v@); } h.push(function () { v@ = v@ + 1; return v@; });'.replace('@', str(names)) % (expression(), expression())
    if k == 13 and loop: return 'if (%s) %s;' % (expression(), r.choice(['break', 'continue']))
    if k == 14: return "{ let w = 0; while (w < 3) { w++; %s } }" % statement(d + 1, True)
    return 'p(h.length ? h[h.length - 1]() : 0);'

if kind == 'parts':
    import fuzz_parts
    print(fuzz_parts.file(r, count))
elif kind == 'mixed':
    import fuzz_mixed
    print(fuzz_mixed.file(r, count))
elif kind == 'regexp':
    print('(function () { const out = []; function t(re, s) { let r = "", n = 0, m; while (n++ < 6 && (m = re.exec(s)) !== null) { r += m.index + "[" + m.join("|") + "]" + (m[1] === undefined) + re.lastIndex + " "; if (m[0] === "") re.lastIndex = re.lastIndex + 1; } out.push("#" + out.length + " " + r + re.lastIndex); }')
    for _ in range(count):
        p = either(0)
        if p: print('t(/%s/%s, %s);' % (p, r.choice(['g', 'g', 'gm']), json.dumps(''.join(r.choice('aaabbbc1 _\n') for _ in range(r.randrange(14))))))
    print('return out.join("\\n"); })()')
elif kind == 'numbers':
    def number():
        k = r.randrange(6)
        if k == 0: return repr(r.randrange(10 ** r.randrange(1, 9)) / 10 ** r.randrange(5))
        if k == 1: return '%se%d' % (r.randrange(10 ** r.randrange(1, 25)), r.randrange(-345, 310))
        if k == 2: return '%s.%s' % (r.randrange(10 ** r.randrange(1, 30)), r.randrange(10 ** r.randrange(1, 30)))
        if k == 3: return repr((r.randrange(4000) + .5) / 2 ** r.randrange(12))
        # the point between two doubles, and a little beside it
        m, q = 2 * r.randrange(2 ** 52, 2 ** 53) + 1, r.randrange(0, 1000)
        return '%d' % ((m << q) + r.choice([0, 0, 1, -1])) if k == 4 and q < 900 else '%de-%d' % (m * 5 ** q * 100 + r.choice([0, 0, 1, -1]), q + 2)
    print('(function () { const out = []; function t(s, k, b) { const d = +s; out.push("" + d + " " + (d < 1e21 ? d.toFixed(k) : "") + " " + d.toPrecision(k + 1) + " " + d.toExponential(k) + " " + d.toString(b) + " " + parseInt(s, b) + " " + parseFloat(s + "x") + " " + JSON.stringify(-d)); }')
    for _ in range(count): print('t("%s", %d, %d);' % (number(), r.choice([0, 1, 2, 3, 6, r.randrange(100)]), r.randrange(2, 37)))
    print('return out.join("\\n"); })()')
elif kind == 'dates':
    pick = r.choice
    def part():
        return pick([str(r.randrange(100)), str(r.randrange(1, 32)), '%02d' % r.randrange(1, 32), str(r.randrange(1900, 2100)), pick(['Jan', 'feb', 'March', 'DEC', 'Sept', 'mayor']), pick(['Tue', 'x', 'Z', 'GMT', 'UTC', 'EST', 'pdt', 'T', 'AM', 'pm']),
            '%d:%02d' % (r.randrange(26), r.randrange(61)), '%02d:%02d:%02d' % (r.randrange(25), r.randrange(60), r.randrange(60)), '%d:%d:%d.%d' % (r.randrange(24), r.randrange(60), r.randrange(60), r.randrange(10 ** r.randrange(1, 8))),
            pick('+-') + str(r.randrange(10 ** r.randrange(1, 6))), pick('+-') + '%02d:%02d' % (r.randrange(24), r.randrange(60)), '(' + pick(['x', '1', 'a(b)c', '']) + pick([')', ')', ')', ''])])
    def text():
        if r.random() < .35: return ''.join(part() + pick([' ', ' ', '/', '-', ', ', '.', ':', '', 'T']) for _ in range(r.randrange(1, 7)))
        if r.random() < .5: return pick(['', '', '', '+00', '-00', '+20']) + '%04d-%02d-%02d' % (r.randrange(10000), r.randrange(14), r.randrange(33)) + pick(['', 'T', ' ', 't']) + pick(['', '%02d:%02d' % (r.randrange(25), r.randrange(60)), '%02d:%02d:%02d.%d' % (r.randrange(24), r.randrange(60), r.randrange(60), r.randrange(10000))]) + pick(['', 'Z', '+03:00', '-0830', ' GMT', '+3'])
        return ' '.join(part() for _ in range(r.randrange(2, 6)))
    print('(function () { const out = []; function s(x) { out.push(x + ": " + Date.parse(x)); } function t(n, k, v) { const d = new Date(n); const i = Date.parse(d.toISOString()), a = d["set" + k](v); out.push(n + " " + i + " " + a + " " + d + " " + d.toUTCString() + " " + d.toLocaleString() + " " + d.getDay()); }')
    for _ in range(count):
        if r.random() < .6:
            s = text()
            if not re.search(r'[+-]\d{6}', s[1:]): print('s(%s);' % json.dumps(s)) # V8's 32 bits overflow in a zone of a million hours
        else: print('t(%d, "%s", %d);' % (r.randrange(-10 ** 13, 10 ** 13) if r.random() < .5 else r.randrange(-8640000000000000, 8640000000000001), pick(['FullYear', 'Month', 'Date', 'Hours', 'Minutes', 'Seconds', 'Milliseconds', 'UTCMonth', 'UTCDate', 'Time']), pick([r.randrange(-5, 70), r.randrange(-10 ** 6, 10 ** 6)])))
    print('return out.join("\\n"); })()')
elif kind == 'strings':
    # Random calls of the methods of a text, with patterns and without.
    T = lambda: json.dumps(''.join(r.choice('aaabbbc1 ,AßΣσé😀') for _ in range(r.randrange(9))))
    N = lambda: r.choice(['0', '1', '2', '3', '-1', '-2', '9', 'undefined', 'NaN', '1.5', 'Infinity', '"2"', 'null'])
    def P(flags):
        while True:
            p = either(1)
            if p: return '/%s/%s' % (p, r.choice(flags))
    W = lambda: r.choice([json.dumps(r.choice(['$&', '[$1]', '$2$1', "$`-$'", '$$', '$0', '$11', 'x', '', '$<a>', '$'])), 'f'])
    def call():
        k = r.randrange(16)
        if k < 3: return 'replace(%s, %s)' % (r.choice([T(), P(['', 'g', 'gi', 'y', 'gu', 'm'])]), W())
        if k == 3: return 'replaceAll(%s, %s)' % (r.choice([T(), P(['g', 'gu', 'gy'])]), W())
        if k < 6: return 'split(%s%s)' % (r.choice([T(), P(['', 'g', 'i', 'u', 'y'])]), r.choice(['', '', ', ' + N()]))
        if k < 8: return 'match(%s)' % P(['', 'g', 'gi', 'gu', 'y', 'gy'])
        if k == 8: return 'search(%s)' % P(['', 'g', 'y', 'u'])
        if k == 9: return '%s()' % r.choice(['trim', 'trimStart', 'trimEnd', 'toUpperCase', 'toLowerCase', 'normalize', 'isWellFormed', 'toWellFormed'])
        if k < 12: return '%s(%s%s)' % (r.choice(['indexOf', 'lastIndexOf', 'includes', 'startsWith', 'endsWith']), T(), r.choice(['', ', ' + N()]))
        if k < 14: return '%s(%s, %s)' % (r.choice(['slice', 'substring', 'substr']), N(), N())
        if k == 14: return '%s(%s, %s)' % (r.choice(['padStart', 'padEnd']), N().replace('Infinity', '7'), T())
        return '%s(%s)' % (r.choice(['at', 'charAt', 'charCodeAt', 'codePointAt']), N())
    print('(function () { const out = []; function f(...a) { return "<" + a.join() + ">"; } function show(x) { return x === null ? "n" : x === undefined ? "u" : Array.isArray(x) ? "[" + x.map(show).join("|") + "]" + x.index : typeof x === "string" ? "S" + x : "" + x; }')
    for k in range(count): print('%sout.push(show(%s.%s));%s' % ('(function () { ' if k % 100 == 0 else '', T(), call(), ' })();' if k % 100 == 99 or k == count - 1 else ''))
    print('return out.join("\\n"); })()')
elif kind == 'bigints':
    # Sizes around the borders of a digit of 32 bits, digits that are all ones or all zeros, and some so long that multiplying takes them apart.
    pick = r.choice
    def size(): return max(1, 32 * pick([0, 1, 1, 1, 2, 2, 3, 4, 5]) + pick([-2, -1, 0, 1, 2, 9])) if r.random() < .97 else r.randrange(1400, 7000)
    def natural():
        k, bits = r.randrange(6), size()
        if k == 0: return max(0, (1 << bits) + r.randrange(-2, 3))
        if k == 1: return r.randrange(40)
        if k == 2:
            n = 0
            for _ in range(bits // 32 + 1): n = n << 32 | pick([0, 0, 1, 2 ** 31, 2 ** 31 - 1, 2 ** 32 - 1, 2 ** 32 - 1, 2 ** 32 - 2, r.getrandbits(32)])
            return n
        return r.getrandbits(bits)
    def written(n):
        k = r.randrange(6)
        return '0x%x' % n if k == 0 else '0o%o' % n if k == 1 else '0b' + bin(n)[2:] if k == 2 and n < 1 << 200 else '0X%X' % n if k == 3 else str(n)
    def big(): return (lambda s: '(-%sn)' % s if r.random() < .4 else s + 'n')(written(natural()))
    def near():
        # What a number and a big integer have to say about each other: exact, and one beside it.
        n = pick([natural(), r.getrandbits(53) << r.randrange(0, 80), (1 << r.randrange(50, 1030)) + r.randrange(-3, 4), (r.getrandbits(53) | 1 << 53) * 2 + 1 << r.randrange(0, 60)]); m = n + pick([0, 0, 0, 1, -1])
        a, b = pick(['', '-']), pick(['', '', '', '-'])
        return a + (str(n) if r.random() < .98 else 'Infinity') + pick(['', '', '', ' + 0.5']), '%s%sn' % (a if b == '' else b, max(0, m))
    def other(): return pick(['1', '0', '-1', '0.5', '1e21', 'NaN', 'Infinity', '-Infinity', '4294967296', '9007199254740993', "'7'", "''", "'x'", "' 12 '", "'0x1f'", 'true', 'false', 'null', 'undefined', '({})', '[5n]', "'%s%s'" % (pick(['', '', '-', '+']), written(natural()))])
    OPS = ['+', '-', '*', '/', '%', '&', '|', '^']
    def term(d=0):
        k = r.randrange(16)
        if d > 2 or k < 5: return big()
        if k < 11: return '(%s %s %s)' % (term(d + 1), pick(OPS), term(d + 1))
        if k == 11: return '(%s %s %s%dn)' % (term(d + 1), pick(['<<', '>>', '>>']), pick(['', '', '-']), pick([0, 1, 31, 32, 33, 63, 64, 65, 96, r.randrange(300)]))
        if k == 12: return '(%s ** %dn)' % (big() if r.random() < .7 else pick(['2n', '(-2n)', '4n', '(-1n)', '0n', '1n', '10n']), r.randrange(24))
        if k == 13: return '%s(%s)' % (pick(['-', '~', '- ~']), term(d + 1))
        return 'BigInt.as%sN(%s, %s)' % (pick(['Int', 'Uint']), pick([0, 1, 7, 8, 31, 32, 33, 63, 64, 65, 95, 96, 97, 128, r.randrange(400)]), term(d + 1))
    def one():
        k = r.randrange(24)
        if k < 9: return term()
        if k == 9: return '(%s).toString(%s)' % (term(), pick(['', *map(str, range(2, 37))]))
        if k == 10: return pick(['Number(%s)', 'BigInt(Number(%s))', '%s + ""', '`<${%s}>`', '[1, 2, 3][%s]', '!%s', 'Object(%s)', 'typeof %s', 'parseInt(%s)', 'JSON.stringify([%s])', '+%s', 'BigInt(String(%s))', 'Object.is(- %s, 0n)']) % term()
        if k < 14:
            a, b = near()
            if r.random() < .5: a, b = b, a
            return '[%s]' % ', '.join('%s %s %s' % (a if a[0] != '-' else '(%s)' % a, o, b) for o in ['<', '<=', '>', '>=', '==', '!=', '==='])
        if k < 16: return '[%s].map(o => { const a = %s, b = %s; return [a < b, a <= b, a > b, a >= b, a == b, a != b, a === b, a !== b]; })' % (0, term(1), term(1))
        if k == 16: return 'BigInt(%s)' % near()[0]
        if k == 17:
            s = written(natural())
            return 'BigInt("%s")' % pick([s, ' ' + s, '-' + s, '+' + s + '\\n', s + pick(['n', '.', '_', ' 1', '9', 'f', '', '']), '00' + s, s[:r.randrange(len(s) + 1)]])
        if k < 20: return '%s %s %s' % (*pick([(big(), pick(OPS + ['**', '<<', '>>', '>>>', '<', '==', '>', '>=']), other()), (other(), pick(OPS + ['<', '==', '<=', '>']), big())]),)
        if k == 20: return '(() => { let v = %s; return [v++, v, ++v, v--, --v, v += 5n, -v]; })()' % term()
        if k == 21: return '(() => { const o = { [%s]: 1 }, m = new Map([[%s, 2]]); return [Object.keys(o)[0], m.get(%s), [%s].includes(%s)]; })()' % ((lambda t: (t, t, t, t, t))(term()))
        if k == 22: return '[%s].sort((a, b) => a < b ? -1 : a > b ? 1 : 0)' % ', '.join(pick([big(), big(), near()[0]]) for _ in range(5))
        return '((a, b) => a / b * b + a %% b - a)(%s, %s)' % (term(), term())
    print('(function () { const out = []; function show(x) { return typeof x === "bigint" ? x + "n" : Array.isArray(x) ? "[" + x.map(show).join() + "]" : typeof x === "object" ? "{" + x + "}" : typeof x + ":" + x; }')
    print('function t(f) { let s; try { s = show(f()); } catch (e) { s = e.name + (e.message.endsWith("positive") || e.message.endsWith("negative") ? "" : ": " + e.message.slice(0, 60)); } out.push(out.length + " " + s); }')
    for k in range(count): print('%st(() => %s);%s' % ('(function () { ' if k % 100 == 0 else '', one(), ' })();' if k % 100 == 99 or k == count - 1 else ''))
    print('return out.join("\\n"); })()')
else:
    print('(function () { "use strict"; const out = []; let steps = 0; class K { constructor(v) { this.v = v; } m() { return this.v + 1; } }')
    print('function show(x) { return x === undefined ? "u" : x === null ? "n" : x === true || x === false ? "B" + x : x === "" + x ? "S" + x : "" + x; }')
    print('const tests = [];')
    for _ in range(count):
        body = ' '.join(statement() for _ in range(r.randrange(2, 9)))
        print('tests.push(function (a, b, ...rest) { let c = 3, n = 0, s = "s", t = 2.5; const l = [1, "2", 3], o = { x: 1, y: "z" }, h = []; function f(q, w) { c = q; return w; } let r = ""; function p(x) { if (r.length < 3000) r = r + show(x) + ","; } %s return r + show(a) + show(b) + show(c) + show(n) + show(s) + show(t) + l.join() + show(o.x) + show(o.w); });' % body)
    print('for (let i = 0; i < tests.length; i++) out.push(tests[i](1, "b", 3)); return out.join("\\n"); })()')
