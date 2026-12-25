#!/usr/bin/env python3
"""What a bound C# type costs in a program compiled ahead of time.

Writes a game of N classes with members of one kind, compiles it as NativeAOT code with and without generated
bindings, and gives the difference for each type or member: machine code and the rest (data, tables, texts), from the
object file of the compiler, which holds no runtime and no link order. Without bindings the program calls every member
itself, so that both programs contain the classes. Not IL2CPP: see README.md.

  size.py WORK [--root CHECKOUT] [--rid linux-x64|linux-arm64] [--size] [--sources] [case ...]
"""
import argparse, collections, os, re, shutil, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))

# kind: (declaration, use). # is the number of the member, @ the class.
KINDS = {
    'void()':        ('public void V#() { n += #; }', 'o.V#();'),
    'int(int,int)':  ('public int I#(int a, int b) { return a + b * n + #; }', 'o.n = o.I#(1, o.n);'),
    'float(float)':  ('public float F#(float a) { return a * #; }', 'o.n = (int)o.F#(o.n);'),
    'string(string)': ('public string S#(string a) { n = #; return a; }', 'o.s = o.S#(o.s);'),
    'void(object)':  ('public void O#(Other a) { other = a; n = #; }', 'o.O#(o.other);'),
    'Vec(Vec)':      ('public Vec W#(Vec a) { a.X += #; return a; }', 'o.v = o.W#(o.v);'),
    'optional':      ('public int D#(int a, int b = 3) { return a - b * #; }', 'o.n = o.D#(o.n);'),
    'overload of 2': ('public int H#(int a) { return a + #; } public int H#(string a) { n = #; return 1; }', 'o.n = o.H#(1) + o.H#(o.s);'),
    'static int(int)': ('public static int T#(int a) { return a * #; }', 'o.n = @.T#(o.n);'),
    'int property':  ('public int P# { get { return n + #; } set { n = value - #; } }', 'o.P# = o.P#;'),
    'float field':   ('public float f#;', 'o.f# = o.f# + #;'),
    'bool property': ('public bool B# { get { return n > #; } set { n = value ? # : 0; } }', 'o.B# = !o.B#;'),
    'string property': ('public string R# { get { return s; } set { s = value; n = #; } }', 'o.R# = o.R#;'),
    'Vec property':  ('public Vec Q# { get { return v; } set { v = value; n = #; } }', 'o.Q# = o.Q#;'),
    'read-only int': ('public int G# { get { return n * #; } }', 'o.n = o.G#;'),
}

# The 50 types with 1,000 members: what a component of a game looks like.
GAME = {'int property': 3, 'float field': 3, 'bool property': 1, 'string property': 1, 'Vec property': 1, 'read-only int': 1,
        'void()': 2, 'int(int,int)': 2, 'float(float)': 1, 'string(string)': 1, 'void(object)': 1, 'Vec(Vec)': 1, 'overload of 2': 1}


def write(folder, types, members, bound):
    out = ['using MoonSharp.Interpreter;',
           ('[assembly: MoonSharpUserDataTypes(%s)]' % ', '.join('typeof(Unit%d)' % t for t in range(types))) if bound and types else '',
           ('[MoonSharpUserData] ' if bound else '') + 'public partial struct Vec { public float X, Y; }',
           ('[MoonSharpUserData] ' if bound else '') + 'public class Other { public int A; }']
    number = 0
    uses = []

    for t in range(types):
        body, use = [], []
        for kind, count in members.items():
            for _ in range(count):
                number += 1
                declaration, call = KINDS[kind]
                body.append('\t' + declaration.replace('#', str(number)).replace('@', 'Unit%d' % t))
                use.append('\t\t' + call.replace('#', str(number)).replace('@', 'Unit%d' % t))
        out.append('public class Unit%d\n{\n\tpublic int n; public string s; public Vec v; public Other other;\n%s\n}' % (t, '\n'.join(body)))
        uses.append('\tstatic void Use%d(Unit%d o)\n\t{\n%s\n\t}' % (t, t, '\n'.join(use)))

    out.append('static class Program\n{\n%s\n\tstatic void Main(string[] args)\n\t{\n\t\tif (args.Length == 9) { %s }\n\t\t%s\n'
               '\t\tvar s = new Script(); s.Globals["o"] = args.Length == 7 ? new Vec() : (object)1;\n'
               '\t\tSystem.Console.WriteLine(s.DoString("return 1"));\n\t}\n}' % (
                   '\n'.join(uses), ' '.join('Use%d(new Unit%d());' % (t, t) for t in range(types)),
                   'MoonSharp.Generated.GeneratedUserData.RegisterAll();' if bound else 'UserData.RegisterType(new Plain());'))
    # So that the library around a descriptor is in both programs.
    out.append('sealed class Plain : MoonSharp.Interpreter.Interop.StandardUserDataDescriptor { public Plain() : base(typeof(Program2), InteropAccessMode.Reflection) { } } public class Program2 { }')
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(folder)
    open(os.path.join(folder, 'Game.cs'), 'w').write('\n'.join(out))


def run(command, **more):
    r = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, universal_newlines=True, **more)
    return r.returncode, r.stdout


def build(a, name, types, members, bound):
    folder = os.path.join(a.work, name)
    write(folder + '/game', types, members, bound)
    code, text = run(['dotnet', 'publish', HERE, '-c', 'Release', '-r', a.rid, '-nologo', '-v', 'q', '-p:Game=' + folder + '/game',
                      '-p:Library=' + a.work + '/lib/MoonSharp.Interpreter.dll', '-p:Generator=' + a.work + '/gen/MoonSharp.SourceGenerator.dll',
                      '-p:BaseIntermediateOutputPath=' + folder + '/obj/', '-p:OptimizationPreference=' + ('Size' if a.size else ''),
                      '-p:EmitCompilerGeneratedFiles=true', '-p:CompilerGeneratedFilesOutputPath=' + folder + '/generated', '-o', folder + '/out'])
    native = '%s/obj/Release/net8.0/%s/native/BindingSize.o' % (folder, a.rid)

    # Another processor: the compiler has written its object file when the link fails.
    if not os.path.exists(native) or (code and a.rid == 'linux-x64'):
        sys.exit(name + ' does not build:\n' + '\n'.join([l for l in text.split('\n') if 'error' in l][:5] or text.split('\n')[-8:]))

    sizes = collections.Counter()
    for line in run(['readelf', '-SW', native])[1].split('\n'):
        m = re.match(r'\s*\[\s*\d+\]\s+(\S+)\s+(\S+)\s+\S+\s+\S+\s+([0-9a-f]+)\s+\S+\s+(\S*)', line)
        if m and 'A' in m.group(4):
            sizes['code' if 'X' in m.group(4) else 'data'] += int(m.group(3), 16)
    dll = os.path.getsize('%s/obj/Release/net8.0/%s/BindingSize.dll' % (folder, a.rid))
    return sizes['code'], sizes['data'], dll


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('work'); p.add_argument('case', nargs='*')
    p.add_argument('--root', default=os.path.join(HERE, '../../../..')); p.add_argument('--rid', default='linux-x64')
    p.add_argument('--size', action='store_true', help='optimize for size, as Unity does on Android')
    p.add_argument('--sources', action='store_true', help='only write the programs, for UnityLocal/size.sh'); p.add_argument('--per', type=int, default=10)
    a = p.parse_args()
    a.work = os.path.abspath(a.work)

    if a.sources:
        for name, types, members in [('game', 50, GAME), ('none', 0, {}), ('empty', 50, {})] + [('k%d' % k, 50, {kind: a.per}) for k, kind in enumerate(KINDS) if kind in a.case]:
            for bound in (True, False):
                write('%s/%s-%s' % (a.work, name, 'bound' if bound else 'plain'), types, members, bound)
        return

    for project, folder, more in (('src/MoonSharp.Interpreter', 'lib', ['-f', 'netstandard2.0']), ('src/MoonSharp.SourceGenerator', 'gen', [])):
        code, text = run(['dotnet', 'build', os.path.join(a.root, project), '-c', 'Release', '-nologo', '-v', 'q', '-o', a.work + '/' + folder] + more)
        if code:
            sys.exit(text[-2000:])

    def difference(name, types, members):
        with_, without = build(a, name + '-bound', types, members, True), build(a, name + '-plain', types, members, False)
        return [x - y for x, y in zip(with_, without)]

    print('| %s%s | each | code | data | together | IL |\n|---|---:|---:|---:|---:|---:|' % (a.rid, ', for size' if a.size else ''))
    empty = difference('empty', 50, {})
    none = difference('none', 0, {})
    row = lambda name, n, d: print('| %s | %d | %.0f | %.0f | %.0f | %.0f |' % (name, n, d[0] / n, d[1] / n, (d[0] + d[1]) / n, d[2] / n), flush=True)

    if not a.case or 'game' in a.case:
        game = difference('game', 50, GAME)
        row('the game: 50 types, %d members, all of it' % (50 * (sum(GAME.values()) + 4)), 1, game)
    if not a.case or 'type' in a.case:
        row('a type with four fields', 50, [x - y for x, y in zip(empty, none)])
    for k, kind in enumerate(KINDS):
        if not a.case or kind in a.case:
            row(kind, 50 * a.per, [x - y for x, y in zip(difference('k%d' % k, 50, {kind: a.per}), empty)])


main()
