#!/usr/bin/env python3
"""speed.py <base> <head> [--set NAME=VALUE] [--rounds N] [--layouts N] [--work FOLDER]: the time of two commits or branches.

Runs the loops and game programs of src/DevTools/Research/VmLoops and the calls of ClrCalls as NativeAOT programs and on
Mono (when there is a mono), and prints Markdown tables, under GitHub Actions also into the job summary. README.md beside
this file says how to read them. Needs the .NET SDK, git and what NativeAOT links with (clang, zlib).
"""
import argparse, collections, concurrent.futures, hashlib, html, os, pathlib, platform, random, re, shutil, statistics, subprocess, sys, tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
RESEARCH = ROOT / 'src/DevTools/Research'
SIDES = ('base', 'head', 'again')  # "again" is the base a second time: other layouts, or other processes on Mono
# program: project, assembly, its arguments after the script, the ways to bind members (one run each) by runtime
PROGRAMS = {
    'loops': (RESEARCH / 'VmLoops', 'ops', RESEARCH / 'VmLoops/ops.lua', {'NativeAOT': [None], 'Mono': [None]}),
    'calls': (RESEARCH / 'ClrCalls', 'calls', RESEARCH / 'ClrCalls/calls.lua',
              {'NativeAOT': ['Generated', 'Reflection'], 'Mono': ['LazyOptimized', 'Generated']}),
}
# The collector works on the thread that is timed.
ENV = dict(os.environ, DOTNET_gcConcurrent='0', DOTNET_NOLOGO='1')


def run(*command, env=ENV, **options):
    result = subprocess.run([str(c) for c in command], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                            env=env, timeout=1200, **options)
    if result.returncode != 0:
        sys.exit('%s\nfailed (%d):\n%s' % (' '.join(map(str, command)), result.returncode, result.stdout[-6000:]))
    return result.stdout


def commit(ref):
    # A branch of the remote before a local one of the same name, which can be old.
    for name in ('origin/' + ref, ref):
        found = subprocess.run(['git', '-C', str(ROOT), 'rev-parse', '--verify', '--quiet', '--end-of-options',
                                name + '^{commit}'], stdout=subprocess.PIPE, text=True)
        if found.returncode == 0:
            return found.stdout.strip()
    sys.exit('no commit or branch: ' + ref)


def build_libraries(work, side, sha):
    """The interpreter and the source generator of that commit. The programs are always those of this checkout."""
    source, out = work / side / 'source', work / side
    source.mkdir(parents=True)
    run('git', '-C', ROOT, 'archive', '-o', out / 'source.tar', sha, 'src')
    run('tar', '-xf', out / 'source.tar', '-C', source)
    options = ['-c', 'Release', '-p:MinVerSkip=true', '-p:ContinuousIntegrationBuild=true', '-nologo', '-v', 'q']
    run('dotnet', 'build', source / 'src/MoonSharp.Interpreter', '-f', 'netstandard2.0', '-o', out / 'dll', *options)
    run('dotnet', 'build', source / 'src/MoonSharp.SourceGenerator', '-o', out / 'generator', *options)
    return ['-c', 'Release', '-nologo', '-v', 'q', '-p:MoonSharpDll=%s' % (out / 'dll/MoonSharp.Interpreter.dll'),
            '-p:GeneratorDll=%s' % (out / 'generator/MoonSharp.SourceGenerator.dll')]


def build_native(project, assembly, libraries, out, *options):
    run('dotnet', 'publish', project, '-f', 'net10.0', '-p:NativeAot=true', '-o', out / 'bin',
        '-p:BaseIntermediateOutputPath=%s/' % (out / 'obj'), '-p:BaseOutputPath=%s/' % (out / 'out'), *options, *libraries)
    return out / 'bin' / assembly


def build(work, commits, layouts, runtimes):
    """{(runtime, program): {side: [command of each layout]}}"""
    built = {(runtime, program): {side: [] for side in SIDES} for runtime in runtimes for program in PROGRAMS}

    # The first dotnet of a machine sets up NuGet. On macOS two at once failed: "NuGet-Migrations ... EINVAL".
    run('dotnet', 'nuget', 'locals', 'temp', '--list')

    with concurrent.futures.ThreadPoolExecutor(3) as pool:
        libraries = dict(zip(commits, pool.map(lambda c: build_libraries(work, *c), commits.items())))

        def names_of(item):
            """The names of the functions of the program, from a build in the order of the compiler."""
            program, side = item
            project, assembly = PROGRAMS[program][:2]
            out = work / side / program
            build_native(project, assembly, libraries[side], out / 'names', '-p:IlcGenerateMapFile=true')
            names = re.findall(r'<MethodCode Name="([^"]*)"', next((out / 'names/obj').rglob('*.map.xml')).read_text())
            return [html.unescape(name) for name in names]

        def build_layout(item):
            program, side, layout = item
            project, assembly = PROGRAMS[program][:2]
            source = 'head' if side == 'head' else 'base'
            folder = work / source / program / ('%s%d' % (side, layout))
            folder.mkdir()
            key = '%s %d ' % (side, layout)
            order = sorted(names[program, source], key=lambda n: hashlib.md5((key + n).encode()).digest())
            (folder / 'order.txt').write_text('\n'.join(order) + '\n')
            return build_native(project, assembly, libraries[source], folder, '-p:MethodOrder=%s' % (folder / 'order.txt'))

        def build_mono(item):
            program, side = item
            project, assembly = PROGRAMS[program][:2]
            out = work / side / program / 'mono'
            run('dotnet', 'build', project, '-f', 'net472', '-o', out / 'bin',
                '-p:BaseIntermediateOutputPath=%s/' % (out / 'obj'), '-p:BaseOutputPath=%s/' % (out / 'out'), *libraries[side])
            return ['mono', out / 'bin' / (assembly + '.exe')]

        pairs = [(program, side) for program in PROGRAMS for side in commits]
        names = dict(zip(pairs, pool.map(names_of, pairs)))
        items = [(program, side, layout) for program in PROGRAMS for side in SIDES for layout in range(layouts)]
        for (program, side, _), native in zip(items, pool.map(build_layout, items)):
            built['NativeAOT', program][side].append([native])
        if 'Mono' in runtimes:
            for (program, side), command in zip(pairs, pool.map(build_mono, pairs)):
                for s in ('base', 'again') if side == 'base' else ('head',):
                    built['Mono', program][s] = [command]

    natives = [command[0].read_bytes() for (runtime, _), sides in built.items() if runtime == 'NativeAOT'
               for commands in sides.values() for command in commands]
    if len({hashlib.md5(native).digest() for native in natives}) != len(natives):
        sys.exit('two layouts gave the same program: the compiler ignored the order of the functions')
    print('built', flush=True)
    return built


def measure(built, rounds, setting):
    """{(program, runtime, mode): {case: {(side, layout): best nanoseconds}}}"""
    best = collections.defaultdict(lambda: collections.defaultdict(dict))
    runs = [(program, runtime, mode, side, layout, command)
            for (runtime, program), sides in built.items() for mode in PROGRAMS[program][3][runtime]
            for side, commands in sides.items() for layout, command in enumerate(commands)]
    for number in range(rounds):
        # Another order in each round, so that nothing slow on the machine falls on the same build again.
        for program, runtime, mode, side, layout, command in random.Random(number).sample(runs, len(runs)):
            environment = dict(ENV, **setting) if side == 'set' else ENV
            arguments = ['time', PROGRAMS[program][2]] + ([mode] if mode else []) + ['', 5, 0.5]
            for line in run(*command, *arguments, env=environment).splitlines():
                case, time = line.split('\t')[:2]
                times = best[program, runtime, mode][case]
                times[side, layout] = min(float(time), times.get((side, layout), float('inf')))
        print('round', number + 1, 'of', rounds, flush=True)
    return best


def group(program, case):
    if program == 'loops':
        return 'game programs' if case.startswith('game_') else 'small loops'
    if case in ('empty_loop', 'lua_call2'):
        return None
    return 'C# calls Lua' if case.startswith(('lua_', 'host_')) else 'Lua calls C#'


def report(best, setting):
    # The sides that are compared with the base, the second base last.
    others = [('head', 'head / base')] + ([('set', setting + ' / base')] if setting else []) + [('again', 'A/A')]
    lines = ['| | Cases |' + ''.join(' %s |' % title for _, title in others) + ' noise of a row |', '|---|' + '---:|' * (len(others) + 2)]
    details = []
    rows = {}
    for key, cases in best.items():
        for case, times in cases.items():
            sides = {side for side, _ in times}
            t = {s: statistics.geometric_mean(v for (side, _), v in times.items() if side == s) for s in sides}
            rows.setdefault(key, {})[case] = (t['base'], {s: (t[s], t[s] / t['base']) for s, _ in others})

    noise = {}
    for key, cases in sorted(rows.items(), key=lambda item: str(item[0])):
        program, runtime, mode = key
        deviations = sorted(max(r['again'][1], 1 / r['again'][1]) - 1 for _, r in cases.values())
        noise[key] = deviations[int(0.95 * (len(deviations) - 1))]
        for name in sorted({group(program, c) for c in cases} - {None}):
            members = [r for c, (_, r) in cases.items() if group(program, c) == name]
            lines.append('| %s, %s%s | %d |' % (name, runtime, ', ' + mode if mode else '', len(members))
                         + ''.join(' %.3f |' % statistics.geometric_mean(r[s][1] for r in members) for s, _ in others)
                         + ' %.1f%% |' % (100 * noise[key]))

    for program in PROGRAMS:
        keys = sorted((k for k in rows if k[0] == program), key=str, reverse=True)
        header = ''
        for key in keys:
            header += ' %s base |' % ' '.join(filter(None, key[1:]))
            for side, title in others:
                header += ' A/A |' if side == 'again' else ' %s | %s |' % (title.split(' / ')[0], title)
        details += ['', '### ' + program, '', '| ns per operation |' + header, '|---|' + '---:|' * (header.count('|'))]
        for case in rows[keys[0]]:
            line = '| `%s` |' % case
            for key in keys:
                base, r = rows[key][case]
                line += ' %.1f |' % base
                for side, _ in others[:-1]:
                    time, ratio = r[side]
                    mark = '**' if max(ratio, 1 / ratio) - 1 > noise[key] else ''
                    line += ' %.1f | %s%.3f%s |' % (time, mark, ratio, mark)
                line += ' %.3f |' % r['again'][1]
            details.append(line)
    return '\n'.join(lines + details) + '\n'


def machine():
    if platform.system() == 'Darwin':
        return run('sysctl', '-n', 'machdep.cpu.brand_string').strip()
    names = re.findall(r'^Model name: *(.*)$', run('lscpu'), re.M)
    return ', '.join(names) or 'unknown'


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('base')
    parser.add_argument('head')
    parser.add_argument('--set', default='', metavar='NAME=VALUE',
                        help='measure the head a second time with this environment variable, for example DOTNET_TieredPGO=0')
    parser.add_argument('--rounds', type=int, default=10, help='processes per build; the best time counts')
    parser.add_argument('--layouts', type=int, default=4, help='orders of the functions per build, NativeAOT only')
    parser.add_argument('--work', help='an empty folder for the builds; a temporary one without it')
    options = parser.parse_args()
    commits = {'base': commit(options.base), 'head': commit(options.head)}
    runtimes = ['NativeAOT'] + (['Mono'] if shutil.which('mono') else [])
    work = pathlib.Path(options.work or tempfile.mkdtemp(prefix='moonsharp-speed-')).resolve()

    setting = dict([options.set.split('=', 1)]) if options.set else {}
    built = build(work, commits, options.layouts, runtimes)
    if setting:
        # The programs of the head again, so its functions are in the same orders.
        for sides in built.values():
            sides['set'] = sides['head']
    best = measure(built, options.rounds, setting)
    text = '## %s %s, %s\n\nbase `%s` (%s), head `%s` (%s); %d rounds, %d layouts; %s\n\n' % (
        platform.system(), platform.machine(), machine(), options.base, commits['base'][:10], options.head, commits['head'][:10],
        options.rounds, options.layouts, run('mono', '--version').splitlines()[0] if 'Mono' in runtimes else 'no Mono')
    text += report(best, options.set)
    print('\n' + text)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a') as summary:
            summary.write(text)
    if not options.work:
        shutil.rmtree(work)


if __name__ == '__main__':
    main()
