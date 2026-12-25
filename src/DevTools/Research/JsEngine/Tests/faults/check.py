#!/usr/bin/env python3
"""Do the tests of the engine notice faults? Plants those of faults.txt, one at a time in a copy of the sources, and runs the tests until one notices.

    check.py                    all faults, four at a time
    check.py limit parser       those with one of these words in the name
    check.py --jobs 2 --all     do not stop at the first test that notices: name them all

The unbroken program is judged first by nothing: run check.sh and limits.sh before. A fault is noticed when a test that check.sh, chains.sh or limits.sh
runs gives something else than the unbroken program, ends otherwise or takes too long. Ends with 1 when a fault is not noticed, is no longer in the sources or
does not compile. test262 (own.sh of the branch research/javascript-conformance) is not asked.
"""
import argparse, os, queue, re, shutil, signal, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

HERE = Path(__file__).resolve().parent
TESTS, ROOT = HERE.parent, HERE.parents[2]
SOURCES = ["JsEngine", "JavaScriptOnRegisters/Parsing", "JavaScriptRegExp/Engine"]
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
            one = {"name": name, "what": what, "file": None, "old": [], "new": []}
            faults.append(one)
        elif line.startswith("file "):
            one["file"] = line[5:]
        elif line[:1] in ("-", "+"):
            one["old" if line[0] == "-" else "new"].append(line[1:].strip())
        elif line and not line.startswith("#"):
            sys.exit(f"faults.txt:{number}: neither a name, a file nor a line")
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


def build(tree):
    p = subprocess.run(["dotnet", "build", "Host", "-c", "Release", "-o", "out", "-v", "q", "-nologo", "-clp:ErrorsOnly"], cwd=tree / "JsEngine", capture_output=True, text=True)
    return None if p.returncode == 0 else "does not compile: " + "".join(re.findall(r"error [^\[]*", p.stdout)[:1])


def make_tests(folder):
    """What check.sh runs, the quickest first: (name, arguments of the program, timeout, how to look at the text)."""
    tests, games = [], ROOT / "VmLoops/games.js"
    tests += [("games.js", ["check", games], 30, None), ("more.js", ["check", TESTS / "more.js"], 30, None)]
    for f in sorted(TESTS.glob("*.js")):
        if f.name not in ("more.js", "big.js"):
            tests.append((f.name, ["run", f], 30, None))
    for f in sorted((TESTS / "library").glob("*.js")):
        whole = folder / ("library-" + f.name)
        whole.write_text("(function () {\n" + (TESTS / "library/head.txt").read_text(encoding="utf-8") + f.read_text(encoding="utf-8") + '\nreturn out.join("\\n"); })()\n', encoding="utf-8")
        tests.append(("library/" + f.name, ["run", whole, 20000, 2000000000], 40, None))
    tests += [("failing/" + f.name, ["error", f], 30, None) for f in sorted((TESTS / "failing").glob("*.*s"))]
    tests += [("types.ts", ["run", TESTS / "types.ts"], 30, None), ("modules", ["run", TESTS / "modules/main.mjs"], 30, None)]
    scripts = [("fuzz.py", [kind, 2000], kind) for kind in ("programs", "regexp", "numbers", "dates", "strings", "bigints")] + [("arrays-fuzz.py", [1000], "arrays")]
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
        trees = queue.Queue()
        for k in range(options.jobs):
            tree = folder / f"tree{k}"
            for part in SOURCES:
                shutil.copytree(ROOT / part, tree / part, ignore=shutil.ignore_patterns("bin", "obj", "out"))
            trees.put(tree)
        with ThreadPoolExecutor(options.jobs) as pool:
            wrong = [w for w in pool.map(build, list(trees.queue)) if w]
        if wrong:
            sys.exit("the sources without a fault: " + wrong[0])

        tests, clean = make_tests(folder), folder / "clean"
        shutil.copytree(folder / "tree0/JsEngine/out", clean)
        program = lambda out, arguments: ["dotnet", out / "app.dll", *arguments]
        with ThreadPoolExecutor(options.jobs) as pool:
            expected = list(pool.map(lambda t: run(program(clean, t[1]), t[2]), tests))

        def judge(fault):
            tree = trees.get()
            path, begun = tree / "JsEngine" / fault["file"], time.time()
            before = path.read_bytes()
            try:
                wrong = plant(tree, fault) or build(tree)
                if wrong:
                    return fault, None, wrong
                out, seen = tree / "JsEngine/out", []
                steps = [*zip(tests, expected), "chains.sh", "limits.sh"]
                if fault["name"].startswith("limit"):
                    steps.reverse()  # otherwise a loop without an end takes the whole time of each test
                for step in steps:
                    if isinstance(step, str):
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
