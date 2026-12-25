#!/usr/bin/env python3
"""Do the tests of the source maps notice faults? Plants those of faults.txt, one at a time in a copy of the sources, and runs `sourcemaps-tests host` and debugger.py.

    faults.py [WORD...]         those with one of these words in the name, or all

Ends with 1 when a fault is not noticed, is no longer in the sources or does not compile.
"""
import importlib.util, queue, shutil, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check", HERE.parents[2] / "Tests/faults/check.py")
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)
check.HERE = HERE  # of faults.txt
MODULE, JOBS = "Modules/SourceMaps", 3


def results(tree):
    """What is wrong with the build, or the first step that fails, or None."""
    wrong = check.build(tree, MODULE + "/Tests", "maps")
    if wrong:
        return "broken", wrong
    dll = tree / "maps/sourcemaps-tests.dll"
    for name, command in (("host", ["dotnet", dll, "host"]), ("debugger", [sys.executable, tree / "JsEngine" / MODULE / "Tests/debugger.py", dll])):
        if check.run(command, 60)[1] != 0:
            return "noticed", name
    return None


def main():
    faults = [f for f in check.read_faults() if len(sys.argv) < 2 or any(w in f["name"] for w in sys.argv[1:])]
    started, trees = time.time(), queue.Queue()
    with tempfile.TemporaryDirectory(prefix="sourcemaps-faults-") as temporary:
        for k in range(JOBS):
            tree = Path(temporary) / f"tree{k}/src/DevTools/Research"
            for part in check.SOURCES[:3]:
                shutil.copytree(check.REPOSITORY / part, tree.parents[2] / part, ignore=shutil.ignore_patterns("bin", "obj", "out"))
            trees.put(tree)
        clean = results(trees.queue[0])
        if clean:
            sys.exit("the sources without a fault: " + ": ".join(clean))

        def judge(fault):
            tree = trees.get()
            path = tree / "JsEngine" / fault["file"]
            before = path.read_bytes()
            try:
                wrong = check.plant(tree, fault)
                return ("broken", wrong) if wrong else results(tree) or ("NOT NOTICED", fault["what"])
            finally:
                path.write_bytes(before)
                trees.put(tree)

        with ThreadPoolExecutor(JOBS) as pool:
            judged = list(zip(faults, pool.map(judge, faults)))
    for fault, (how, note) in judged:
        print(f"{how:12} {fault['name']}: {note}")
    bad = sum(how != "noticed" for _, (how, _) in judged)
    print(f"{len(faults)} faults, {len(faults) - bad} noticed; {time.time() - started:.0f} s")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
