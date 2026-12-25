#!/usr/bin/env python3
"""Plant known faults in a scratch copy of the repository and fail when a test does not notice one.

    python3 tools/controls/check.py                 every fault in tools/controls/faults
    python3 tools/controls/check.py 03 dump         those whose file name contains one of the words
    python3 tools/controls/check.py --keep          leave the scratch copy and print where it is

Each fault is a patch file with a few header lines before the diff (see README.md):

    Fault: what is broken, and what that lets happen
    Test: unit InterruptTests.Interrupt_StopsEndlessLoops
    Test: corpus limits.suite.json
    Test: unit ClosureTests.ClosuresShareAnUpvalue REGISTER_VM=0 MOONSHARP_TEST_LUA=5.2

A name can be followed by environment variables for that run: the engine (REGISTER_VM) and the Lua version of the tests
that name none (MOONSHARP_TEST_LUA).

The script copies the working tree, builds it, and checks that every named test passes there. Then it plants the
faults, one in a copy at a time, builds the project it is in, and runs the tests that the fault names: each has to
fail. A run that ends the process or takes longer than --timeout counts as noticed. The script fails (exit 1) when a
fault is not noticed, when a patch no longer applies, when a fault does not compile, or when a named test does not
exist or fails without a fault. It goes on with the other faults then, and lists all that went wrong at the end.
"""
import argparse
import os
import queue
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
FAULTS = Path(__file__).resolve().parent / "faults"
RUNNER = "src/TestRunners/DotNetCoreTestRunner"
HOST = "src/Hosting/MoonSharp.Hosting.Cli"


def run(command, cwd, timeout, env=()):
    """(exit code, output); the exit code is None after a timeout, when the whole process group is killed."""
    process = subprocess.Popen([str(c) for c in command], cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                               text=True, errors="replace", start_new_session=True, env={**os.environ, **dict(env)})
    try:
        output, _ = process.communicate(timeout=timeout)
        return process.returncode, output
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        output, _ = process.communicate()
        return None, output


class Test:
    def __init__(self, line):
        self.line = line
        self.kind, self.name, *variables = line.split()
        self.env = [v.split("=", 1) for v in variables]


class Fault:
    def __init__(self, path):
        self.path = path
        text = path.read_text(encoding="utf-8")
        header = text.split("\ndiff --git ", 1)[0]
        self.what = " ".join(re.findall(r"^Fault: (.+)$", header, re.M))
        self.tests = [Test(t) for t in re.findall(r"^Test: (.+)$", header, re.M)]
        self.files = re.findall(r"^\+\+\+ b/(\S+)", text, re.M)

        if not self.what or not self.tests or not self.files or any(t.kind not in ("unit", "corpus") for t in self.tests):
            sys.exit(f"{path}: needs 'Fault:', 'Test: unit Fixture.Name' or 'Test: corpus file', and a diff")


def project_of(tree, file):
    """The project file of the folder that a source file is in."""
    for folder in (tree / file).parents:
        found = list(folder.glob("*.csproj"))
        if found:
            return found[0]
    sys.exit(f"no project for {file}")


def build(project, timeout):
    # One target framework: the test runner and the host use the netstandard2.0 builds.
    framework = ["-f", "netstandard2.0"] if "netstandard2.0;" in project.read_text(encoding="utf-8-sig") else []
    return run(["dotnet", "build", "-c", "Release", "-v", "q", "--nologo", *framework, project], project.parent, timeout)


def deploy(tree, project, originals):
    """Puts the assembly of a project next to the programs that were built with it. originals gets what it replaces."""
    name = project.stem + ".dll"
    built = project.parent / "bin/Release/netstandard2.0" / name

    for program in (RUNNER, HOST):
        target = tree / program / "bin/Release/net10.0" / name
        if target.exists():
            originals.setdefault(target, target.read_bytes())
            shutil.copy2(built, target)


def run_test(tree, test, timeout):
    """'pass', 'fail', 'hang', 'crash' or 'missing'."""
    if test.kind == "corpus":
        folder = tree / HOST / "bin/Release/net10.0"
        code, output = run(["dotnet", "moonsharp-host.dll", "test", tree / "src/Hosting/fixtures" / test.name],
                           folder, timeout, test.env)
        if code is None:
            return "hang"
        if code == 0:
            return "pass"
        return "fail" if re.search(r"\d+ cases, ", output) else "crash"

    folder = tree / RUNNER / "bin/Release/net10.0"
    code, output = run(["dotnet", "DotNetCoreTestRunner.dll", "/unit", "/test:" + test.name], folder, timeout, test.env)
    if code is None:
        return "hang"
    done = re.search(r"^OK : (\d+)/\d+, Failed (\d+)/", output, re.M)
    if not done:
        return "crash"
    if int(done.group(2)) > 0:
        return "fail"
    return "pass" if code == 0 and int(done.group(1)) > 0 else "missing"


def places(tree, patch):
    """In how many places the lines of a patch are: git takes the nearest, which is the wrong one when the code moves."""
    file, count = None, []
    for part in re.split(r"^(?=\+\+\+ b/|@@)", patch, flags=re.M):
        if part.startswith("+++ b/"):
            file = tree / part[6:].split("\n", 1)[0].strip()
        elif part.startswith("@@") and file.exists():
            lines = [line[1:] for line in part.split("\n")[1:] if line[:1] in (" ", "-")]
            count.append(file.read_bytes().decode("utf-8", "replace").count("\n".join(lines) + "\n"))
    return max(count, default=1)


def plant(tree, fault, timeout):
    """(the line to print, what went wrong) for one fault in a copy that is built and sound, as it is again afterwards."""
    began = time.time()

    if places(tree, fault.path.read_bytes().decode("utf-8")) > 1:
        return f"AMBIGUOUS   {fault.path.name}", [f"{fault.path.name} fits in more than one place: give it more lines (git diff -U10)"]

    saved = {f: (tree / f).read_bytes() for f in fault.files if (tree / f).exists()}
    # git apply ignores a patch for files outside the repository it finds, so it must find none.
    code, output = run(["git", "-c", "core.autocrlf=false", "apply", "--whitespace=nowarn", fault.path.resolve()], tree, 60)

    if code != 0:
        return f"STALE       {fault.path.name}", [f"{fault.path.name} no longer applies:\n{output}"]

    verdicts, problems, originals = [], [], {}

    for project in {project_of(tree, f) for f in fault.files}:
        code, output = build(project, 600)
        if code != 0:
            verdicts = ["does not compile"]
            problems.append(f"{fault.path.name} does not compile:\n" + "\n".join(re.findall(r".*error.*", output)[:3]))
            break
        deploy(tree, project, originals)
    else:
        for test in fault.tests:
            result = run_test(tree, test, timeout)
            verdicts.append(result)
            if result == "pass":
                problems.append(f"{fault.path.name} is NOT noticed by {test.line}: {fault.what}")

    for f, data in saved.items():
        (tree / f).write_bytes(data)
        os.utime(tree / f)  # newer than the build of the fault

    # The next fault can be in another project.
    for target, data in originals.items():
        target.write_bytes(data)

    return (f"{'NOT NOTICED' if problems else 'noticed    '} {fault.path.name} ({', '.join(verdicts)}, "
            f"{time.time() - began:.0f} s)", problems)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("words", nargs="*", help="only the faults whose file name contains one of these")
    p.add_argument("--timeout", type=int, default=120, help="seconds for one test (default %(default)s)")
    p.add_argument("--jobs", type=int, default=max(1, min(3, (os.cpu_count() or 1) - 1)),
                   help="faults planted at the same time (default %(default)s)")
    p.add_argument("--keep", action="store_true", help="keep the scratch copy")
    a = p.parse_args()

    faults = [Fault(f) for f in sorted(FAULTS.glob("*.patch")) if not a.words or any(w in f.name for w in a.words)]
    if not faults:
        sys.exit("no fault to plant")

    start = time.time()
    folder = Path(tempfile.mkdtemp(prefix="moonsharp-controls-"))
    tree = folder / "copy0"
    problems = []

    try:
        # The files that git knows and new ones, as they are now: never bin/ and obj/, and no .git.
        files = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", "src", "LICENSE",
                                ".editorconfig"], cwd=REPO, stdout=subprocess.PIPE, check=True).stdout.decode().split("\0")
        for f in files:
            if f and (REPO / f).is_file():
                (tree / f).parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(REPO / f, tree / f)

        for program in (RUNNER, HOST):
            code, output = run(["dotnet", "build", "-c", "Release", "-v", "q", "--nologo", program], tree, 600)
            if code != 0:
                sys.exit(f"the copy does not build:\n{output[-3000:]}")

        broken = set()

        for line, test in sorted({t.line: t for f in faults for t in f.tests}.items()):
            result = run_test(tree, test, a.timeout)
            if result != "pass":
                broken.add(line)
                problems.append(f"without a fault, {line}: {result}")

        print(f"built, {time.time() - start:.0f} s", flush=True)

        # A race between threads shows by chance. The tests that look for one stop at the first failure, so more time
        # costs nothing when they notice; 1.5 seconds were too few once on a busy machine.
        os.environ.setdefault("MOONSHARP_THREAD_SECONDS", "15")

        sound = [f for f in faults if not any(t.line in broken for t in f.tests)]

        for fault in faults:
            if fault not in sound:
                print(f"NOT PLANTED {fault.path.name}: its test does not pass without it", flush=True)

        # One copy for each fault that is planted at the same time.
        copies = queue.Queue()
        copies.put(tree)

        for k in range(1, min(a.jobs, len(sound))):
            copies.put(shutil.copytree(tree, folder / f"copy{k}", symlinks=True))

        def next_fault(fault):
            copy = copies.get()
            try:
                return plant(copy, fault, a.timeout)
            finally:
                copies.put(copy)

        with ThreadPoolExecutor(a.jobs) as pool:
            for line, wrong in pool.map(next_fault, sound):
                print(line, flush=True)
                problems += wrong

        for problem in problems:
            print("ERROR:", problem, file=sys.stderr)

        if not problems:
            print(f"{len(faults)} faults planted, all noticed, {time.time() - start:.0f} s")
        return 1 if problems else 0
    finally:
        if a.keep:
            print("scratch copies:", folder)
        else:
            shutil.rmtree(folder, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
