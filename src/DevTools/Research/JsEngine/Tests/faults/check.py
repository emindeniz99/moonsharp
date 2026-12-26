#!/usr/bin/env python3
"""Do the tests of the engine notice faults? Plants those of faults.txt, one at a time in a copy of the sources, and runs the tests until one notices.

    check.py                    all faults, four at a time
    check.py limit parser       those with one of these words in the name
    check.py --jobs 2 --all     do not stop at the first test that notices: name them all

Run check.sh and limits.sh before: they judge the unbroken program. A fault is noticed when a test that check.sh, chains.sh or limits.sh runs gives something
else than the unbroken program, ends otherwise or takes too long. The test that the fault names comes first, and the others only when that one does not notice. It
can be a suite of its own, for code that no script reaches: api (Tests/Api), border (Interop/Tests), bytecode (bytecode.sh), debugger (debugger.py) or unity (the package on stubs of
Unity); then the other suites follow and not the scripts. Ends with 1 when a fault is not noticed, is no longer in the sources or
does not compile. test262 (own.sh of the branch research/javascript-conformance) is not asked.
"""
import argparse, os, queue, re, shutil, signal, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

HERE = Path(__file__).resolve().parent
TESTS, ROOT = HERE.parent, HERE.parents[2]
REPOSITORY = ROOT.parents[2]
SOURCES = [f"src/DevTools/Research/{part}" for part in ("JsEngine", "JavaScriptOnRegisters/Parsing", "JavaScriptRegExp/Engine")] + ["src/TestRunners/ApiCheck/Surface.cs", "src/MoonSharp.Interpreter/Interop/EngineMemberNames.cs"]
SUITES = ("api", "border", "bytecode", "debugger", "unity", "ways")
UTF8 = {**os.environ, "DOTNET_TieredPGO": "0", "DOTNET_gcConcurrent": "0", "DOTNET_GCHeapHardLimit": "0x80000000", "TZ": "UTC", "JS_ZONE": "0 Coordinated Universal Time"}
REPEATS = 5  # as check.sh: seeds of each kind


def run(command, timeout, cwd=None, env=None):
    """(exit code, text of stdout); the code is None after a timeout, when the whole process group is killed."""
    p = subprocess.Popen([str(c) for c in command], cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, start_new_session=True, env=env or UTF8)
    try:
        return p.communicate(timeout=timeout)[0], p.returncode
    except subprocess.TimeoutExpired:
        os.killpg(p.pid, signal.SIGKILL)
        p.communicate()
        return b"", None


def read_faults():
    faults, one = [], None
    for number, line in enumerate((HERE / "faults.txt").read_text(encoding="utf-8").splitlines(), 1):
        if line.startswith("== "):
            name, what = line[3:].split(": ", 1)
            one = {"name": name, "what": what, "file": None, "test": None, "old": [], "new": []}
            faults.append(one)
        elif line.startswith("file "):
            one["file"] = line[5:]
        elif line.startswith("test "):
            one["test"] = line[5:]
        elif line[:1] in ("-", "+"):
            one["old" if line[0] == "-" else "new"].append(line[1:].strip())
        elif line and not line.startswith("#"):
            sys.exit(f"faults.txt:{number}: neither a name, a file, a test nor a line")
    return faults


def plant(tree, fault):
    """None, or what is wrong with it."""
    path = tree / "JsEngine" / fault["file"]
    lines = path.read_text(encoding="utf-8").split("\n")
    bare, old = [l.strip() for l in lines], fault["old"]
    places = [k for k in range(len(lines)) if bare[k:k + len(old)] == old]
    if len(places) != 1:
        return f"its lines are in {fault['file']} {len(places)} times"
    lines[places[0]:places[0] + len(old)] = fault["new"]
    path.write_text("\n".join(lines), encoding="utf-8")
    return None


def build(tree, project="Host", out="out", *more):
    """None, or the first error."""
    p = subprocess.run(["dotnet", "build", project, "-c", "Release", "-o", str(tree / out), "-v", "q", "-nologo", "-clp:ErrorsOnly", *more], cwd=tree / "JsEngine", capture_output=True, text=True)
    return None if p.returncode == 0 else "does not compile: " + "".join(re.findall(r"error [^\[]*", p.stdout)[:1])


def run_suite(tree, name, fault=None):
    """(what is wrong with the build or None, whether all is as it should be)"""
    engine, package = tree / "JsEngine", tree / "package"
    if name == "debugger":
        return None, run([sys.executable, engine / "Tests/debugger.py", "dotnet", tree / "out/app.dll"], 90)[1] == 0
    if name == "bytecode":
        text, end = run([engine / "Tests/bytecode.sh", "dotnet", tree / "out/app.dll"], 240, env={**UTF8, "SEEDS": "1", "JOBS": "2", "FIRST": "1"})
        if end != 0 and not fault:
            print(text.decode(errors="replace")[-2000:], "ended with", end)
        return None, end == 0
    if name == "unity":
        # The package has its own copy of the sources.
        copies = {"Unity/Components/": "Components/", "Engine/": "Runtime/Engine/", "Interop/Runtime/": "Runtime/Interop/", "Debugger/": "Runtime/Debugger/"}
        at = next((k for k in copies if fault and fault["file"].startswith(k)), None)
        copy = package / (copies[at] + fault["file"][len(at):]) if at else None
        before = copy.read_bytes() if at else None
        try:
            if at:
                shutil.copyfile(engine / fault["file"], copy)
            wrong = build(tree, "Unity/Check/Check.csproj", "play", f"-p:Package={package}", f"-p:Work={tree}/work", "-p:Player=true", "-p:Symbols=" + "%3B".join(f"JSENGINE_{m.parent.name.upper()}" for m in sorted(package.glob("Modules/*/*.asmdef"))))
            shutil.rmtree(tree / "project", ignore_errors=True)
            (tree / "project").mkdir()
            return wrong, not wrong and run(["dotnet", tree / "play/JsEngine.Editor.dll", package, tree / "project"], 60)[1] == 0
        finally:
            if at:
                copy.write_bytes(before)
    if name == "ways":
        wrong, folder = build(tree, "Tests/Ways", name), tree / "ways-texts"
        folder.mkdir(exist_ok=True)
        for file, words in {"mixed": ["fuzz.py", "mixed", 48, 1], "parts": ["fuzz.py", "parts", 48, 1], "modules": ["fuzz_modules.py", 60, 1]}.items():
            (folder / file).write_bytes(run([sys.executable, "-B", TESTS / words[0], *words[1:]], 60)[0])
        both = [folder / "mixed", folder / "parts"]
        return wrong, not wrong and all(run(["dotnet", tree / name / "app.dll", *how], 200, cwd=engine)[1] == 0 for how in (["late", "modules", 1, folder / "modules"], ["late", "same", 1, *both], ["cut", 1, *both]))
    project, dll = {"api": ("Tests/Api", "ApiTests.dll"), "border": ("Interop/Tests/Tests.csproj", "interop-tests.dll")}[name]
    wrong = build(tree, project, name)
    return wrong, not wrong and run(["dotnet", tree / name / dll], 60, cwd=engine)[1] == 0


def make_tests(folder):
    """What check.sh runs, the quickest first: (name, arguments of the program, timeout, how to look at the text)."""
    tests, games = [], ROOT / "VmLoops/games.js"
    tests += [("games.js", ["check", games], 30, None), ("more.js", ["check", TESTS / "more.js"], 30, None)]
    for f in sorted(TESTS.glob("*.js")):
        if f.name not in ("more.js", "big.js", "bits-time.js"):
            tests.append((f.name, ["run", f], 30, None))
            tests.append(("late " + f.name, ["late", "run", f], 30, None))
    for f in sorted((TESTS / "library").glob("*.js")):
        whole = folder / ("library-" + f.name)
        whole.write_text("(function () {\n" + (TESTS / "library/head.txt").read_text(encoding="utf-8") + f.read_text(encoding="utf-8") + '\nreturn out.join("\\n"); })()\n', encoding="utf-8")
        tests.append(("library/" + f.name, ["run", whole, 20000, 2000000000], 40, None))
    tests += [("failing/" + f.name, ["error", f], 30, None) for f in sorted((TESTS / "failing").glob("*.*s"))]
    tests += [("types.ts", ["run", TESTS / "types.ts"], 30, None), ("late types.ts", ["late", "run", TESTS / "types.ts"], 30, None), ("modules", ["run", TESTS / "modules/main.mjs"], 30, None)]
    scripts = [("fuzz.py", [kind, 2000], kind) for kind in ("programs", "regexp", "numbers", "dates", "strings", "bigints", "mixed")] + [("arrays-fuzz.py", [1000], "arrays"), ("reads-fuzz.py", [1000], "reads")]
    for seed in range(1, REPEATS + 1):
        for script, words, kind in scripts:
            f = folder / f"{kind}{seed}.js"
            f.write_bytes(subprocess.run([sys.executable, TESTS / script, *map(str, words), str(seed)], capture_output=True, check=True).stdout)
            tests.append((f"random {kind} {seed}", ["run", f], 60, None))
        f = folder / f"hostile{seed}.js"
        f.write_bytes(subprocess.run([sys.executable, TESTS / "hostile.py", str(seed), "20000"], capture_output=True, check=True).stdout)
        tests.append((f"hostile {seed}", ["run", f, 20000, 500000000], 60, lambda text: text.split(b"\n")[-2:]))
    return tests


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("words", nargs="*")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--all", action="store_true")
    options = parser.parse_args()
    faults = [f for f in read_faults() if not options.words or any(w in f["name"] for w in options.words)]
    started = time.time()

    with tempfile.TemporaryDirectory(prefix="js-faults-") as temporary:
        folder = Path(temporary)
        UTF8["TMPDIR"] = temporary  # what a program that is killed leaves goes too
        trees, package = queue.Queue(), folder / "package"
        if any(f["test"] in SUITES for f in faults):
            subprocess.run([TESTS.parent / "Unity/stage.sh", package], check=True, stdout=subprocess.DEVNULL)
        for k in range(options.jobs):
            tree = folder / f"tree{k}/src/DevTools/Research"
            for part in SOURCES:
                (tree.parents[2] / part).parent.mkdir(parents=True, exist_ok=True)
                copy = shutil.copyfile if part.endswith(".cs") else lambda a, b: shutil.copytree(a, b, ignore=shutil.ignore_patterns("bin", "obj", "out"))
                copy(REPOSITORY / part, tree.parents[2] / part)
            if any(f["test"] in SUITES for f in faults):
                shutil.copytree(package, tree / "package")
            trees.put(tree)
        with ThreadPoolExecutor(options.jobs) as pool:
            wrong = [w for w in pool.map(build, list(trees.queue)) if w]
        if wrong:
            sys.exit("the sources without a fault: " + wrong[0])

        tests, clean = make_tests(folder), folder / "clean"
        shutil.copytree(trees.queue[0] / "out", clean)
        used = [s for s in SUITES if any(f["test"] in SUITES for f in faults)]
        with ThreadPoolExecutor(options.jobs) as pool:
            for name, (wrong, good) in zip(used, pool.map(run_suite, list(trees.queue) * len(used), used)):
                if not good:
                    sys.exit(f"without a fault the suite {name} is not as it should be. {wrong or ''}")
        program = lambda out, arguments: ["dotnet", out / "app.dll", *arguments]
        with ThreadPoolExecutor(options.jobs) as pool:
            expected = list(pool.map(lambda t: run(program(clean, t[1]), t[2]), tests))

        def judge(fault):
            tree = trees.get()
            path, begun = tree / "JsEngine" / fault["file"], time.time()
            before = path.read_bytes()
            try:
                own = fault["test"] in SUITES
                wrong = plant(tree, fault) or (None if own and fault["test"] not in ("debugger", "bytecode") else build(tree))
                if wrong:
                    return fault, None, wrong
                out, seen = tree / "out", []
                if own:
                    steps = sorted(SUITES, key=lambda s: s != fault["test"])
                else:
                    steps = [*zip(tests, expected), "chains.sh", "limits.sh"]
                    if fault["name"].startswith("limit"):
                        steps.reverse()  # otherwise a loop without an end takes the whole time of each test
                    steps.sort(key=lambda s: (s if isinstance(s, str) else s[0][0]) != fault["test"])
                for step in steps:
                    if step in SUITES:
                        if step in ("debugger", "bytecode") and fault["test"] not in ("debugger", "bytecode"):
                            wrong = build(tree)
                        wrong, same = (wrong, False) if wrong else run_suite(tree, step, fault)
                        if wrong:
                            return fault, None, f"{step}: {wrong}"
                        name = step
                    elif isinstance(step, str):
                        text, end = run([TESTS / step, "dotnet", out / "app.dll"], 900, env={**UTF8, "FIRST": "" if options.all else "1"})
                        first = re.search(rb"WRONG[^\n]*", text)
                        same, name = end == 0, step + (": " + first.group().decode(errors="replace")[:90] if first else "")
                    else:
                        ((name, arguments, timeout, look), (text, code)) = step
                        got, end = run(program(out, arguments), timeout)
                        same = end == code and (look or bytes)(got) == (look or bytes)(text)
                    if not same:
                        seen.append(name)
                        if not options.all:
                            break
                return fault, seen, f"{time.time() - begun:.0f} s"
            finally:
                path.write_bytes(before)
                trees.put(tree)

        missed, broken = [], []
        with ThreadPoolExecutor(options.jobs) as pool:
            for done in as_completed([pool.submit(judge, f) for f in faults]):
                fault, seen, note = done.result()
                if seen is None:
                    broken.append(fault["name"])
                    print(f"BROKEN       {fault['name']}: {note}", flush=True)
                elif seen:
                    print(f"noticed      {fault['name']}: {', '.join(seen)} ({note})", flush=True)
                else:
                    missed.append(fault["name"])
                    print(f"NOT NOTICED  {fault['name']}: {fault['what']} ({note})", flush=True)

    print(f"{len(faults)} faults: {len(faults) - len(missed) - len(broken)} noticed, {len(missed)} not, {len(broken)} that do not fit; {time.time() - started:.0f} s")
    sys.exit(1 if missed or broken else 0)


if __name__ == "__main__":
    main()
