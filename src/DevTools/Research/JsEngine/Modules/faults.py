#!/usr/bin/env python3
"""Do the tests of a module notice faults? Plants those of Modules/MODULE/Tests/faults.txt, one at a time in a copy of the sources, and runs its tests.

    faults.py Jsx [WORD...]         those with one of these words in the name, or all
    faults.py Packages [WORD...]

A fault is noticed when a test of the module (SUITES) ends otherwise than with 0. They need what those tests need: Node.js 24, and TypeScript in TS_DIR (Jsx/Tests/jsx.sh). Ends
with 1 when a fault is not noticed, is no longer in the sources or does not compile. Temporal has its own, with tests of its own kind.
"""
import importlib.util, os, queue, shutil, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check", HERE.parent / "Tests/faults/check.py")
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)
SUITES = {
    "Jsx": [["bash", "Modules/Jsx/Tests/jsx.sh"]],
    "Packages": [["node", "Modules/Packages/Tests/packages.cjs"], ["node", "Modules/Packages/Tests/resolve.cjs", "1", "60", "--"], ["bash", "Modules/Packages/Tests/Screen/screen.sh"]],
}
ENV = {**check.UTF8, "SEEDS": "200"}


def main():
    if len(sys.argv) < 2 or sys.argv[1] not in SUITES:
        sys.exit(__doc__)
    check.HERE = HERE / sys.argv[1] / "Tests"  # of faults.txt
    faults = [f for f in check.read_faults() if len(sys.argv) < 3 or any(w in f["name"] for w in sys.argv[2:])]
    started, trees, bad = time.time(), queue.Queue(), 0

    with tempfile.TemporaryDirectory(prefix="module-faults-") as temporary:
        for k in range(4):
            tree = Path(temporary) / f"tree{k}/src/DevTools/Research"
            for part in check.SOURCES:
                (tree.parents[2] / part).parent.mkdir(parents=True, exist_ok=True)
                copy = shutil.copyfile if part.endswith(".cs") else lambda a, b: shutil.copytree(a, b, ignore=shutil.ignore_patterns("bin", "obj", "out"))
                copy(check.REPOSITORY / part, tree.parents[2] / part)
            trees.put(tree)

        def judge(fault):
            tree = trees.get()
            path = tree / "JsEngine" / fault["file"] if fault else None
            before = path.read_bytes() if fault else None
            try:
                wrong = (check.plant(tree, fault) if fault else None) or check.build(tree)
                if wrong:
                    return fault, None, wrong
                for suite in SUITES[sys.argv[1]]:
                    program = [] if suite[1].endswith("screen.sh") else ["dotnet", tree / "out/app.dll"] # which builds its own
                    text, end = check.run([*suite, *program], 200, cwd=tree / "JsEngine", env=ENV)
                    if end != 0:
                        return fault, True, Path(suite[1]).name
                return fault, False, fault["what"] if fault else ""
            finally:
                if fault:
                    path.write_bytes(before)
                trees.put(tree)

        _, noticed, why = judge(None)
        if noticed is not False:
            sys.exit("without a fault the tests are not as they should be: " + why)
        with ThreadPoolExecutor(4) as pool:
            for fault, noticed, note in pool.map(judge, faults):
                print(("noticed      " if noticed else "BROKEN       " if noticed is None else "NOT NOTICED  ") + fault["name"] + ": " + note, flush=True)
                bad += not noticed

    print(f"{len(faults)} faults: {len(faults) - bad} noticed; {time.time() - started:.0f} s")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
