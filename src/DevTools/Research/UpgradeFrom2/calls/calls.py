#!/usr/bin/env python3
"""Calls of the C# API as old code writes them (calls.txt): does each compile, and does it give what it gave on 2.0.0?

A new overload can make an old call ambiguous, or take it. Each line is compiled and run on MoonSharp 2.0.0 from NuGet and on this
library, with the compiler of the .NET SDK and those of Unity 2021.3 and 6000.0 (as src/TestRunners/UnityCompiler.props has them).
A line that does not compile is taken out and the rest is tried again.

  src/DevTools/Research/UpgradeFrom2/calls/calls.py [folder for the builds]      a minute; needs dotnet and nuget.org
"""
import pathlib, re, shutil, subprocess, sys, tempfile

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[4]
WORK = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else tempfile.mkdtemp()).resolve()
CALLS = (HERE / "calls.txt").read_text().splitlines()
PROGRAM = (HERE / "Calls.cs.txt").read_text()
SUBCLASS = next(i for i, c in enumerate(CALLS) if "SubTable" in c)


def dotnet(*args):
    return subprocess.run(["dotnet", *args], capture_output=True, text=True)


def results(old, compiler):
    folder = WORK / f"{'old' if old else 'new'}{compiler}"
    folder.mkdir(parents=True, exist_ok=True)
    shutil.copy(HERE / "calls.csproj.txt", folder / "calls.csproj")
    found = {}
    while True:
        lines = [f"#line {1000 + i}\n  T({i}, (s, f, objs, dyns, d) => {c});" for i, c in enumerate(CALLS) if i not in found]
        source = PROGRAM.replace("//CALLS", "\n".join(lines) + "\n#line default")
        if SUBCLASS in found:
            source = re.sub(r"public class SubTable.*\n", "", source)
        (folder / "Program.cs").write_text(source)
        shutil.rmtree(folder / "obj", ignore_errors=True)
        args = ["-p:Old=true", "-p:DefineConstants=OLD"] if old else [f"-p:MoonSharpDll={WORK}/library/MoonSharp.Interpreter.dll"]
        out = dotnet("build", str(folder), "-c", "Release", "-o", str(folder / "out"), "-nologo", "-v", "q", "-clp:ErrorsOnly",
                     f"-p:UnityCompiler={compiler}", *args).stdout
        errors = re.findall(r"\((\d+),\d+\): error (CS\d+: [^\[\n]*)", out)
        if not errors:
            break
        before = len(found)
        for line, text in errors:
            index = int(line) - 1000 if int(line) >= 1000 else SUBCLASS if "sealed" in text else None
            if index is not None:
                found.setdefault(index, "does not compile, " + text.strip())
        if len(found) == before:
            sys.exit(out)
    run = dotnet(str(folder / "out" / "calls.dll"))
    if run.returncode:
        sys.exit(run.stderr)
    for line in run.stdout.splitlines():
        number, _, text = line.partition(" ")
        found[int(number)] = text
    return [found[i] for i in range(len(CALLS))]


built = dotnet("build", str(ROOT / "src/MoonSharp.Interpreter"), "-c", "Release", "-f", "netstandard2.0", "-o", str(WORK / "library"), "-nologo", "-v", "q", "-clp:ErrorsOnly")
if built.returncode:
    sys.exit(built.stdout)

for compiler in ("", "3.8.0", "4.3.0"):
    before, now = results(True, compiler), results(False, compiler)
    print(f"== {len(CALLS)} calls, compiler {compiler or 'of the SDK'}: {sum(a != b for a, b in zip(before, now))} differ")
    for call, a, b in zip(CALLS, before, now):
        if a != b:
            print(f"{call}\n    2.0.0: {a[:150]}\n    now:   {b[:150]}")
