#!/usr/bin/env python3
"""Do the tests of Intl notice faults? Plants those of faults.txt, one at a time in a copy of the sources, and runs them.

    faults.py [WORD...]         those with one of these words in the name, or all

A fault in a file of Script runs with the kind in TypeScript, which has to give the same lines as the one in C#.
A fault is noticed when one of the files here gives other lines than without it, or when the limits fail; the file that the fault names comes first. Node is not
needed: run check.sh before, which judges the unbroken program. Ends with 1 when a fault is not noticed, is no longer in the sources or does not compile.
"""
import importlib.util, queue, shutil, subprocess, sys, tempfile, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check", HERE.parents[2] / "Tests/faults/check.py")
check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(check)
check.HERE = HERE  # of faults.txt
MODULE, JOBS = "Modules/Intl", 4
check.UTF8["ZONES"] = subprocess.run([HERE.parents[1] / "Zones/Tool/zones.sh"], capture_output=True, text=True, check=True).stdout.strip()


def main():
    faults = [f for f in check.read_faults() if len(sys.argv) < 2 or any(w in f["name"] for w in sys.argv[1:])]
    started, trees = time.time(), queue.Queue()
    steps = {f.stem: (["run", f], 30) for f in sorted(HERE.glob("*.js"))}
    steps["limits"] = (["limits"], 60)

    with tempfile.TemporaryDirectory(prefix="intl-faults-") as temporary:
        for k in range(JOBS):
            tree = Path(temporary) / f"tree{k}/src/DevTools/Research"
            for part in check.SOURCES[:3]:
                shutil.copytree(check.REPOSITORY / part, tree.parents[2] / part, ignore=shutil.ignore_patterns("bin", "obj", "out"))
            trees.put(tree)

        def result(tree, name, has_scripts=False):
            arguments, timeout = steps[name]
            text, code = check.run(["dotnet", tree / "intl/intl-tests.dll", *arguments, *(["--text", tree / "intl.js"] if has_scripts else [])], timeout)
            return code if name == "limits" else (text, code)  # the limits print times when one is wrong

        build = lambda tree: check.build(tree, MODULE + "/Tests", "intl")

        def script(tree):  # one text of the kind in TypeScript
            module = tree / "JsEngine" / MODULE
            text, code = check.run(["node", "--no-warnings", module / "Script/build.mjs", *sorted((module / "Languages").glob("*.txt")), check.UTF8["ZONES"]], 30)
            (tree / "intl.js").write_bytes(text)
            return "build.mjs does not come to its end" if code else None

        with ThreadPoolExecutor(JOBS) as pool:
            wrong = [w for w in pool.map(build, list(trees.queue)) if w]
            if wrong:
                sys.exit("the sources without a fault: " + wrong[0])
            clean = trees.queue[0]
            expected = dict(zip(steps, pool.map(lambda name: result(clean, name), steps)))
        bad = [name for name, got in expected.items() if (got if name == "limits" else got[1]) != 0]
        if bad:
            sys.exit("without a fault these fail: " + ", ".join(bad))

        def judge(fault):
            tree = trees.get()
            fault = {**fault, "file": f"{MODULE}/{fault['file']}"}
            path = tree / "JsEngine" / fault["file"]
            before, is_script = path.read_bytes(), path.suffix == ".ts"
            try:
                wrong = check.plant(tree, fault) or (script if is_script else build)(tree)
                if wrong:
                    return "broken", wrong
                order = sorted(steps, key=lambda name: (name != fault["test"], name == "limits"))
                return next((("noticed", name) for name in order if result(tree, name, is_script) != expected[name]), ("NOT NOTICED", fault["what"]))
            finally:
                path.write_bytes(before)
                trees.put(tree)

        with ThreadPoolExecutor(JOBS) as pool:
            all_of_them = list(zip(faults, pool.map(judge, faults)))
    for fault, (how, note) in all_of_them:
        print(f"{how:12} {fault['name']}: {note}" + ("" if how != "noticed" or note == fault["test"] else f", and not {fault['test']}"))
    bad = sum(how != "noticed" for _, (how, _) in all_of_them)
    print(f"{len(faults)} faults, {len(faults) - bad} noticed; {time.time() - started:.0f} s")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
