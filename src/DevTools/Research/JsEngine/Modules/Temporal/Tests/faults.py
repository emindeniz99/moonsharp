#!/usr/bin/env python3
"""Do the tests of a module notice faults? Plants those of its Tests/faults.txt, one at a time in a copy of the sources, and runs them.

    faults.py [WORD...]         those of Temporal with one of these words in the name, or all
    faults.py Package [WORD...] those of the module Package, for which there are package-tests host and parts

A fault is noticed when `temporal-tests host` ends otherwise, or when random calls (random.js, hostile.js, calendars.js) or the zones (zones.js) give something else than without it.
Run check.sh with a Node before: it judges the unbroken program. Ends with 1 when a fault is not noticed, is no longer in the sources or does not compile.
"""
import importlib.util, queue, shutil, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check", HERE.parents[2] / "Tests/faults/check.py")
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)
IS_PACKAGE = sys.argv[1:2] == ["Package"]
WORDS = sys.argv[2:] if IS_PACKAGE else sys.argv[1:]
MODULE, PROGRAM, JOBS = "Modules/Package" if IS_PACKAGE else "Modules/Temporal", "package-tests.dll" if IS_PACKAGE else "temporal-tests.dll", 4
ZONES = subprocess.run([HERE.parents[1] / "Zones/Tool/zones.sh"], capture_output=True, text=True, check=True).stdout.strip()
check.HERE = HERE.parents[2] / MODULE / "Tests"  # of faults.txt


def main():
    faults = [f for f in check.read_faults() if not WORDS or any(w in f["name"] for w in WORDS)]
    started, trees = time.time(), queue.Queue()

    with tempfile.TemporaryDirectory(prefix="temporal-faults-") as temporary:
        folder = Path(temporary)
        zones = '["Europe/Paris", "America/St_Johns", "Africa/Casablanca", "Antarctica/Casey", "America/Boa_Vista", "Australia/Lord_Howe"]'
        scripts = []
        for name, head in [("random", "SEED = 1, COUNT = 20000, ZONES = " + zones), ("random", "SEED = 2, COUNT = 20000, ZONES = " + zones), ("hostile", "SEED = 1, COUNT = 20000"), ("calendars", "SEED = 1, COUNT = 20000"),
                           ("zones", f"NAMES = {zones}.map((n, k) => [n, k + 1]), FROM = '1800', TO = 2100, COUNT = 0")]:
            scripts.append(folder / f"{len(scripts)}-{name}.js")
            scripts[-1].write_text(f"const {head};\n" + (HERE / (name + ".js")).read_text(encoding="utf-8"), encoding="utf-8")
        steps = [("host", ["host"])] + ([("late host", ["late", "host"]), ("parts", ["parts", "300"])] if IS_PACKAGE else []) + [(s.stem + where, ["run", s, *more]) for s in scripts if not IS_PACKAGE for where, more in ((" with zones.txt", [ZONES]), ("", []))]
        ignore = shutil.ignore_patterns("bin", "obj", "out")
        for k in range(JOBS):
            tree = folder / f"tree{k}/src/DevTools/Research"
            for part in check.SOURCES[:3]:
                shutil.copytree(check.REPOSITORY / part, tree.parents[2] / part, ignore=ignore)
            trees.put(tree)

        def results(tree):
            """What is wrong with the build, or None, and what each step gives, as far as it is asked for."""
            wrong = check.build(tree, MODULE + "/Tests", "temporal")
            look = lambda name, got: got[1] if name in ("host", "late host", "parts") else got
            return wrong, None if wrong else ((name, look(name, check.run(["dotnet", tree / "temporal" / PROGRAM, *arguments], 60))) for name, arguments in steps)

        with ThreadPoolExecutor(JOBS) as pool:
            clean = list(pool.map(results, list(trees.queue)))
        if clean[0][0]:
            sys.exit("the sources without a fault: " + clean[0][0])
        expected = dict(clean[0][1])
        assert len(expected) == len(steps)
        if any(got != expected[name] for name, got in results(trees.queue[0])[1]):
            sys.exit("without a fault two runs differ")
        if expected["host"] != 0 or expected.get("late host", 0) != 0 or expected.get("parts", 0) != 0:
            sys.exit("without a fault the program fails with host")

        def judge(fault):
            tree = trees.get()
            fault = {**fault, "file": f"{MODULE}/{fault['file']}"}
            path = tree / "JsEngine" / fault["file"]
            before = path.read_bytes()
            try:
                wrong = check.plant(tree, fault)
                wrong, steps = (wrong, None) if wrong else results(tree)
                return ("broken", wrong) if wrong else next((("noticed", name) for name, got in steps if got != expected[name]), ("NOT NOTICED", fault["what"]))
            finally:
                path.write_bytes(before)
                trees.put(tree)

        with ThreadPoolExecutor(JOBS) as pool:
            all_of_them = list(zip(faults, pool.map(judge, faults)))
    for fault, (how, note) in all_of_them:
        print(f"{how:12} {fault['name']}: {note}")
    bad = sum(how != "noticed" for _, (how, _) in all_of_them)
    print(f"{len(faults)} faults, {len(faults) - bad} noticed; {time.time() - started:.0f} s")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
