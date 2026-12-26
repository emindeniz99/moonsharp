"""reads-fuzz.py COUNT SEED: random functions around what the engine reads or passes on in one step: chains such as o.a.l[i].b, assignments of a variable to itself, patterns, callbacks,
arguments, f.call and f.apply. Each says at its end what all its variables have, so a value that was left out where somebody still wanted it shows. One file that gives a text."""
import random, sys
R = random.Random(int(sys.argv[2])); P = R.choice
def path(): return P('opq') + ''.join(P(['.a', '.b', '.l', '[i]', '[j]', '.l[i]', '.a.b']) for _ in range(R.randint(1, 4)))
def function():
    names, lines = ['o'], []
    for k in range(R.randint(2, 6)):
        v, e, f, known = 'v%d' % k, path(), path(), P(names)
        kind = R.randrange(11)
        if kind == 0: lines.append(f'let {v} = {e}, {{ a: w{k} }} = Object({v})'); names.append('w%d' % k)
        elif kind == 1: lines.append(f'let {v}; {v} = ({v} = {e}).b')
        elif kind == 2: lines.append(f'let {v} = {e}; {v} = {v}.a.b; {v} = [{v}, {known}]')
        elif kind == 3: lines.append(f'let {v} = [{e}, {e}.a, {f}]')
        elif kind == 4: lines.append(f'o = {P([e, "o"])}'); continue
        elif kind == 5: lines.append(f'i = {e} === undefined ? 0 : 1'); continue
        elif kind == 6: lines.append(f'let {v} = ({known}, {e})?.a?.b')
        elif kind == 7: lines.append(f'let {v} = [1, 2].map((x, k) => [x, k, {e}])')
        elif kind == 8: lines.append(f'let {v} = [3, 1].reduce(function (s, x) {{ return s.concat(x, arguments.length, arguments[2]); }}, [{e}.a])')
        elif kind == 9: lines.append(f'let {v} = (function (a) {{ a = arguments[a]; return [a, arguments[1].b]; }})({R.randint(0, 3)}, {e})')
        else: lines.append(f'let {v} = (function () {{ return [this.b, arguments[0], pass.apply(this, arguments), pass.call(...arguments)]; }}).call({e}, {known}, {f})')
        names.append(v)
    return 'function (o, p, q, i, j) { %stry { %s; return [%s, i]; } catch (e) { return e.name; } }' % (P(['', '"use strict"; ']), '; '.join(lines), ', '.join(names))
print('''(function () {
const pass = function (x, y) { return [typeof this, x === y, arguments.length]; };
// 30 things, each with five others in it: objects, arrays and here and there nothing.
const make = () => { const all = []; for (let k = 0; k < 30; k++) all.push(k %% 5 === 4 ? [0, 0, 0] : { id: k });
  all.forEach((x, k) => { x.a = all[(k * 7 + 1) %% 30]; x.b = all[(k * 11 + 2) %% 30]; x.l = all[(k * 13 + 4) %% 30]; x[0] = all[(k * 17 + 3) %% 30]; x[1] = k %% 9 ? all[(k * 3 + 5) %% 30] : undefined; x.id = k; }); return all; };
const show = (v, d = 0) => v === undefined ? "u" : v && typeof v === "object" ? v.id !== undefined ? "#" + v.id : Array.isArray(v) && d < 4 ? "[" + v.map(x => show(x, d + 1)) + "]" : "o" : String(v);
const out = [];
for (const f of [
%s]) for (let t = 0; t < 4; t++) { const [o, p, q] = make(); out.push(show(f(o, p, q, t & 1, t >> 1))); }
return out.join("\\n"); })()''' % ',\n'.join(function() for _ in range(int(sys.argv[1]))))
