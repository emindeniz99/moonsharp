#!/usr/bin/env python3
"""run.py [v8|webkit|firefox]... [--only TEXT] [--show N] [--write] -- PROGRAM...: the tests that V8, JavaScriptCore and SpiderMonkey keep for themselves, on our engine; README.md says how they are
judged. They are downloaded once into JS_ENGINES (~/.cache/js-engine-tests), by commit, and never committed."""
import collections, json, os, re, subprocess, sys, threading, time
from concurrent.futures import ThreadPoolExecutor
here = os.path.dirname(os.path.abspath(__file__)); cache = os.environ.get('JS_ENGINES', os.path.expanduser('~/.cache/js-engine-tests')); cut = sys.argv.index('--')
args, program = sys.argv[1:cut], sys.argv[cut + 1:]; option = lambda n, d=None: args[args.index(n) + 1] if n in args else d
SETS = {'v8': ('v8/v8', 'f9ea745002cca8c949b7c5ac41de6a05951158b3', 'test/mjsunit'), 'webkit': ('WebKit/WebKit', 'd8e21fca1191590f19ad135448892b63e175a221', 'JSTests/stress'),
        'firefox': ('mozilla-firefox/firefox', '76881a5ec75f46263b00a2feb9d2d513c922b342', 'js/src/jit-test')}
names = [a for a in args if a in SETS] or list(SETS); os.makedirs(cache, exist_ok=True)
read = lambda p: open(p, encoding='utf-8', errors='replace').read()

def fetch(name):
    address, commit, path = SETS[name]; folder = os.path.join(cache, name); git = lambda *a: subprocess.run(['git', '-C', folder, *a], check=True, env=dict(os.environ, GIT_LFS_SKIP_SMUDGE='1'))
    if not os.path.isdir(os.path.join(folder, path)):
        os.makedirs(folder, exist_ok=True); git('init', '-q'); git('remote', 'add', 'origin', 'https://github.com/' + address + '.git'); git('sparse-checkout', 'set', path)
        git('fetch', '-q', '--depth', '1', '--filter=blob:none', 'origin', commit); git('checkout', '-q', '--detach', commit)
    return os.path.join(folder, path)

# What a file needs that is no part of the language, or of another one than this engine has.
OTHER = [('WebAssembly', r'WebAssembly|wasm|asm\.js|["\']use asm["\']'), ('threads', r'\bWorker\b|SharedArrayBuffer|Atomics|\$262\.agent|evalInWorker|evalInCooperativeThread'), ('Intl or Temporal', r'\bIntl\b|\bTemporal\b|toLocale(?!String\b)\w+|localeCompare'),
         ('another realm', r'\bRealm\b|newGlobal|createGlobalObject|createRealm|ShadowRealm|evalcx|newContext'), ('modules', r'^\s*(import|export)\s*[{*\w"\']|// MODULE|parseModule|\bimport\s*\(|registerModule|checkModuleSyntax|loadModule')]
NEEDS = {
    'v8': r'\bd8\.|\bSandbox\b|externalizeString|createExternalizable|isOneByteString|\bversion\(|\bTurboshaft|\basync_hooks|setTimeout|testRunner|decorators|\bperformance\b|\bos\.|\bwrite\(|readbuffer|\bread\(|\bquit\(|prepareStackTrace|captureStackTrace|stackTraceLimit|getFileName|getLineNumber|topFrameIs|\bisMaglevved|\bisTurboFanned|\bisInterpreted|\bisBaseline',
    'webkit': r'\$vm\b|runString|loadString|readFile|\brun\(["\']|jscStack|\$\.agent|callerSourceOrigin|setTimeout|drainMicrotasks|asyncTestStart|\bquit\(|transferArrayBuffer|sleepSeconds|generateHeapSnapshot|samplingProfiler|disableRichSourceInfo|createBuiltin|mallocInALoop|\$262|dollarVM|\.stack\b|\.line\b|\.sourceURL\b|createMappedArguments|heapCapacity|MemoryFootprint|resetMemoryPeak|totalCompileTime|enableException|setUnhandledRejectionCallback|openFile|waitForReport|useDollarVM|useImportDefer|useShadowRealm|setGlobalConstRedeclarationShouldNotThrow',
    'firefox': r'\bDebugger\b|oomTest|oomAfter|oomAt|stackTest|interruptIf|interruptTest|setInterruptCallback|\bdis\(|disassemble|getSelfHostedValue|serialize\(|saveStack|\buneval\b|toSource|cacheEntry|evalReturningScope|evaluate\(.*,|offThread|decompile|enableShellAllocationMetadataBuilder|getAllocationMetadata|nukeCCW|wrapWithProto|ctypes|enqueueJob|drainJobQueue|setPromiseRejection|settlePromiseNow|makeFinalizeObserver|finalizeCount|weakmap|nondeterministicGetWeakMapKeys|grayRoot|addWatchtower|getWatchtower|addMarkObservers|dumpHeap|findPath|shortestPaths|FakeDOMObject|newString\(|newRope|ensureLinearString|representativeStringArray|isLatin1|isSameCompartment|isProxy|\bstackPointerInfo|\bgetBacktrace|caller\b|\.fileName|\.lineNumber|\.columnNumber|\.stack\b|parseBin|\bos\.|streamCacheEntry|createIsHTMLDDA|setTestFilenameValidationCallback|newObjectWithManyReservedSlots|getFuseState|popAllFusesInRealm|bufferStreams|snapshotRust|readGeckoProfilingStack|enableGeckoProfiling|readSPSProfilingStack|options\(|scriptedCallerGlobal|\bparse\(|syntaxParse|Reflect\.parse|ReadableStream|\bquit\(|setTimeout|objectGlobal|monitorType|createMappedArrayBuffer|createExternalArrayBuffer|detachArrayBuffer|createUserArrayBuffer'}
HINTS = 'PrepareFunctionForOptimization|OptimizeFunctionOnNextCall|OptimizeMaglevOnNextCall|NeverOptimizeFunction|OptimizeOsr|PrepareForOsr|DeoptimizeFunction|DeoptimizeNow|EnsureFeedbackVectorForFunction|CompileBaseline|ClearFunctionFeedback|HeapObjectVerify|FinalizeOptimization|DisableOptimizationFinalization|WaitForBackgroundOptimization|SetAllocationTimeout|SimulateNewspaceFull|NotifyContextDisposed|DebugPrint|BenchMaglev|BenchTurbofan|ActiveTierIsMaglev|FlattenString|ConstructConsString|ToFastProperties|OptimizeObjectForAddingMultipleProperties|UnblockConcurrentRecompilation|InternalizeString|ConstructInternalizedString|ConstructSlicedString|ConstructThinString|ForceFlush|AbortJS'
PRELUDE = '''var __g = globalThis, print = () => {}, gc = () => {}; Math.random = (() => { let s = 1; return () => { s = Math.imul(s ^ s >>> 15, 1 | s) + 0x6D2B79F5 | 0; return (s >>> 0) / 4294967296; }; })(); delete __g.__out;\n'''
SHIM = {
    'webkit': 'var testLoopCount = 200, wasmTestLoopCount = 200, noInline = f => f, noDFG = noInline, noFTL = noInline, neverInlineFunction = noInline, noOSRExitFuzzing = noInline, OSRExit = () => {}, isFinalTier = () => true, predictInt32 = () => {}, effectful42 = () => 42, fullGC = gc, edenGC = gc, numberOfDFGCompiles = () => 1000000, reoptimizationRetryCount = () => 0, isInt32 = x => (x | 0) === x && !Object.is(x, -0), fiatInt52 = x => x, describe = () => "", describeArray = describe, debug = print, jscOptions = () => ({}), preciseTime = () => 0, load = print, isPureNaN = x => x !== x, optimizeNextInvocation = print, forceGCSlowPaths = print, noopFunction = print, dumpClassInfo = print, abort = () => { throw Error("abort"); }, $ = undefined;',
    'firefox': '''var libdir = "", scriptdir = "", load = print, loadRelativeToScript = print, actual = "", expected = "", appendToActual = s => { actual += s + ","; }, assertEq = (a, b, m) => { if (!Object.is(a, b)) throw new Error("Assertion failed: got " + (typeof a === "symbol" ? "a symbol" : typeof a === "object" || typeof a === "function" ? typeof a : a) + ", expected " + (typeof b === "symbol" ? "a symbol" : typeof b === "object" || typeof b === "function" ? typeof b : b) + (m ? ": " + m : "")); },
gczeal = gc, unsetgczeal = gc, schedulegc = gc, minorgc = gc, gcslice = gc, startgc = gc, finishgc = gc, abortgc = gc, gcparam = () => 1, gcPreserveCode = gc, relazifyFunctions = gc, deterministicgc = gc, verifyprebarriers = gc, setJitCompilerOption = gc, getJitCompilerOptions = () => ({}), isJitRunning = () => false, isIonEnabled = () => false, inIon = () => true, inJit = () => true, inWarp = () => true, bailout = gc, bailAfter = gc, trialInline = gc, assertFloat32 = gc, assertRecoveredOnBailout = x => x, invalidate = gc, withSourceHook = (h, f) => f(), helperThreadCount = () => 0, getBuildConfiguration = k => k ? false : {}, isLcovEnabled = () => false, isAsmJSCompilationAvailable = () => false, version = () => 185, timeout = gc, evaluate = s => (0, eval)(s), hasFunction = {}, enableOsiPointRegisterChecks = gc, dumpStringRepresentation = gc, fullcompartmentchecks = gc, setSavedStacksRNGState = gc, intern = x => x, printErr = print, putstr = print, dateNow = Date.now, elapsed = () => 0, enableTrackAllocations = gc, disableTrackAllocations = gc, instantiateModuleStencil = undefined, gcstate = () => "NotActive", currentgc = () => ({}), isNurseryAllocated = undefined, stringRepresentation = undefined, numberToDouble = x => x, getRealmConfiguration = () => ({}), resetOOMFailure = gc, getenv = () => undefined, os = undefined;''',
    'v8': ''}

def library(name, root, text, file):
    """The files that a test loads, in front of it."""
    found = []
    if name == 'v8': found = [os.path.join(root, m) for m in re.findall(r'd8\.file\.execute\(["\']test/mjsunit/([^"\']+)["\']\)', text)]
    elif name == 'webkit': found = [os.path.join(os.path.dirname(file), m) for m in re.findall(r'^\s*load\(["\']([^"\']+)["\']', text, re.M)]
    else:
        for m in re.findall(r'load\(\s*libdir\s*\+\s*["\']([^"\']+)["\']', text): p = os.path.join(root, 'lib', m); found += library(name, root, read(p), p) + [p] if os.path.exists(p) else []
    return [p for p in found if os.path.exists(p)]

def cases(name):
    root = fetch(name); left = collections.Counter(); every = []; only = option('--only')
    folder = {'v8': root, 'webkit': root, 'firefox': os.path.join(root, 'tests')}[name]
    for at, folders, files in os.walk(folder):
        folders.sort()
        for f in sorted(files):
            file = os.path.join(at, f); short = os.path.relpath(file, folder)
            if not f.endswith('.js') or only and only not in short or '--again' in args and name + '/' + short not in again: continue
            if name == 'v8' and (f == 'mjsunit.js' or re.match(r'(bugs|wasm|d8|tools|third_party|sandbox|shared-memory|async-hooks|asm)/|.*(skip|helper|resources)', short)) or name == 'webkit' and '/resources/' in '/' + short: left['no test, or of a part that is not JavaScript'] += 1; continue
            text = read(file); code = re.sub(r'd8\.file\.execute\([^)]*\);?', '', text) if name == 'v8' else text
            if name == 'v8': code = re.sub(r'%(' + HINTS + r')\(', r'__hint(', code); code = code.replace('%ArrayBufferDetach(', '__detach(')
            reason = next((r for r, p in OTHER if re.search(p, code, re.M)), None)
            if not reason and (re.search(NEEDS[name], code) or name == 'v8' and re.search(r'%_?[A-Z][A-Za-z]+\(', code)): reason = 'functions of the shell or of the engine'
            head = text.split('\n', 1)[0] if name == 'firefox' and '|jit-test|' in text.split('\n', 1)[0] else ''
            if 'skip-if' in head and (' in this' in head or 'hasFunction' in head) or re.search(r'--(enable|setpref)|\bmodule\b|allow-(oom|overrecursed|unhandlable)|exitstatus|crash', head): reason = reason or 'functions of the shell or of the engine'
            if name == 'webkit' and re.search(r'^//@ (skip\b(?! if)|.*--use\w+=(1|true))', text, re.M): reason = reason or 'an option of the engine'
            if not reason and re.search(r'(?<!Function)\.(caller|arguments)\b(?!\s*=)', code): reason = 'f.caller or f.arguments'
            if not reason and any('WebAssembly' in read(p) for p in library(name, root, text, file)): reason = 'WebAssembly'
            if reason: left[reason] += 1; continue
            wanted = re.search(r'error:\s*([^;]+)', head) or name == 'webkit' and re.search(r'^//@ runDefault.*?exception|^//@ .*error', text, re.M); parts = [('lib%d.js' % k, read(p)) for k, p in enumerate(library(name, root, text, file))] + [('test.js', code)]
            every.append({'id': name + '/' + short, 'parts': parts, 'error': wanted and wanted.lastindex and wanted[1].strip()})
    return root, every, left

known = os.path.join(here, 'expected.txt'); again = {l.split(' | ')[0] for l in open(known, encoding='utf-8')} if os.path.exists(known) else set()
escape = lambda s: re.sub('[\\\\\n\r\t\u2028\u2029]', lambda m: {'\\': '\\\\', '\n': '\\n', '\r': '\\r', '\t': '\\t'}.get(m[0]) or '\\u%04x' % ord(m[0]), s).encode('utf-8', 'surrogatepass').decode('utf-8', 'replace')
unescape = lambda s: re.sub(r'\\(.)', lambda m: {'n': '\n', 'r': '\r'}.get(m[1], m[1]), s)

def judged(one, end, outs):
    """What an engine says of a case: ran, or how it ended."""
    kind, _, text = end.partition('\t'); unhandled = next((o for o in outs if o.startswith('unhandled')), None)
    if one['error']: return 'ran' if kind not in ('ran', 'crash', 'endless') and one['error'] in text else 'ended without ' + one['error'] if kind == 'ran' else end.replace('\t', ' ')
    return end.replace('\t', ' ') if kind != 'ran' else unhandled or 'ran'

def ours(all, prelude, slot):
    file = os.path.join(cache, 'cases.%d' % slot); results = {}; first = 0
    with open(file, 'w', encoding='utf-8') as f:
        f.write('prelude\t' + escape(prelude) + '\n')
        for one in all: f.write('case\t%s\n' % escape(one['id']) + ''.join('run\t%s\t0\t%s\n' % (n, escape(t)) for n, t in one['parts']) + 'go\n')
    while first < len(all):
        p = subprocess.Popen(program + ['cases', file, str(first)], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=dict(os.environ, DOTNET_TieredPGO='0', DOTNET_gcConcurrent='0')); outs = []; done = first
        for line in p.stdout:
            kind, _, text = line.decode('utf-8', 'replace').rstrip('\n').partition('\t')
            if kind == 'case': outs = []
            elif kind == 'out' and len(outs) < 200: outs.append(unescape(text))
            elif kind == 'end': one = all[done]; results[one['id']] = judged(one, unescape(text), outs); done += 1
        p.wait()
        if done < len(all): results[all[done]['id']] = 'crash: the process ended with %d' % p.returncode; done += 1
        first = done
    return results

def node(all, prelude, slot):
    file = os.path.join(cache, 'node.%d.json' % slot); json.dump({'prelude': prelude, 'cases': all}, open(file, 'w')); results = {}
    first = 0
    while first < len(all):
        p = subprocess.Popen(['node', '--no-warnings', '--stack-size=900', os.path.join(here, 'node.cjs'), file, str(first)], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        # A loop of promises has no end that Node could set.
        watch = threading.Timer(8, p.kill); watch.start()
        for line in p.stdout:
            watch.cancel(); l = json.loads(line); one = all[first]; results[l['id']] = judged(one, l['end'], l['outs']); first += 1; watch = threading.Timer(8, p.kill); watch.start()
        watch.cancel(); p.wait()
        if first < len(all): results[all[first]['id']] = 'crash'; first += 1
    return results

def split(f, all, prelude):
    merged = {}
    with ThreadPoolExecutor(4) as pool:
        for r in pool.map(lambda k: f(all[k::4], prelude, k), range(4)): merged.update(r)
    return merged

listed = again; failures = []; bad = 0
for name in names:
    start = time.time(); root, all, left = cases(name); prelude = PRELUDE + SHIM[name] + (read(os.path.join(root, 'mjsunit.js')) + '\nvar __hint = () => {}, __detach = b => { b.transfer(); };\nassertOptimized = assertUnoptimized = assertMaglevved = assertNotMaglevved = assertTurboFanned = () => {};' if name == 'v8' else '')
    said = split(ours, all, prelude); failed = [one for one in all if said[one['id']] != 'ran']; judge = split(node, failed, prelude) if failed else {}
    mine = [one['id'] for one in failed if judge[one['id']] == 'ran']; both = [one['id'] for one in failed if judge[one['id']] != 'ran']
    slow = [i for i in mine if said[i].startswith('endless')]; big = [i for i in mine if 'out of memory' in said[i]]; crash = [one['id'] for one in failed if said[one['id']].startswith('crash')]; wrong = [i for i in mine if i not in slow and i not in big]
    print('%s: %d files run in %.0f s; %d pass, %d fail in Node too, %d fail in ours alone, %d need more than a second and %d more than 256 MB; %d end in an exception of .NET' % (name, len(all), time.time() - start, len(all) - len(failed), len(both), len(wrong), len(slow), len(big), len(crash)))
    print('  left out: ' + ', '.join('%d %s' % (n, k) for k, n in left.most_common()))
    failures += ['%s | %s' % (i, re.sub(r'\s+', ' ', re.sub(r' (Stack|at) .*', '', said[i], flags=re.S))[:120].strip()) for i in sorted(set(wrong + crash))]
    if '--both' in args: print('\n'.join('  BOTH %s | %s | %s' % (i, said[i][:120].replace('\n', ' '), judge[i][:120].replace('\n', ' ')) for i in both))
    if '--out' in args: open(option('--out'), 'a', encoding='utf-8').write(''.join('%s | %s\n' % (i, re.sub(r'\s+', ' ', said[i])[:400]) for i in sorted(set(wrong + crash))))
    if '--slow' in args: print('\n'.join('  SLOW ' + i for i in slow + big))
if '--write' in args and not option('--only') and len(names) == len(SETS): open(known, 'w', encoding='utf-8').write('\n'.join(failures) + '\n'); listed = {l.split(' | ')[0] for l in failures}
new = [l for l in failures if l.split(' | ')[0] not in listed]; print('%d of them are not in expected.txt' % len(new)); print('\n'.join(new[:int(option('--show', '30'))])); sys.exit(bool(new))
