#!/usr/bin/env python3
"""The numbers of docs/choosing.md, frame-garbage.md, game-start.md, unity-setup.md and README.md, all of them in one go.

    python3 src/DevTools/Research/PageNumbers/measure.py --unity U --xlua X --work W [--rounds 6] [--quick] [step...]

U is Editor/Data of the 6000.0.85f1 image (../UnityLocal/README.md), X a clean checkout of xLua-NG, W a scratch folder with 6 GB,
outside the repository: what is built there contains Unity's libil2cpp and must stay on the machine.

Steps, all by default, in this order: build, which, engines, dotnet, start, frames, table. Without --xlua its columns are left out.
A process whose output is in W/raw is not run again, so a run that stopped goes on; a build belongs to one commit, so take a new W for
another one. The tables are printed and written to W/results.md. README.md says how it measures and which cell of a page is which row.
"""
import argparse
import hashlib
import os
from pathlib import Path
import random
import re
import shutil
import statistics
import subprocess
import sys
import time
import urllib.request
import zipfile

HERE = Path(__file__).resolve().parent
RESEARCH = HERE.parent
REPO = HERE.parents[3]
OPS = RESEARCH / "VmLoops/ops.lua"
STEPS = ["build", "which", "engines", "dotnet", "start", "frames", "table"]
LOCK = "/tmp/moonsharp-bench.lock"
# Lua-CSharp and what its netstandard2.1 DLL needs, from NuGet.
PACKAGES = {
    "luacsharp/0.5.8": "051cc0cc270e722fbe961be3850138972561dbbc2c91d5f60c715b3cfb0d7b9c",
    "luacsharp.annotations/0.5.8": "1ec5ff979f80f2a371c50b20f0f2065792711a69b6f16ec21c7eebdab16097c2",
    "luacsharp.sourcegenerator/0.5.8": "d1ba0c373e362d8c0a0b76afd0d63fa4ba975b6e4be4df0210cb4a34d24248b1",
    "microsoft.bcl.asyncinterfaces/6.0.0": "e3df87fe2170a7e01f0880af59caa8f6eb380b3c40a4f282dfb43912aaf0f895",
    "microsoft.bcl.timeprovider/8.0.0": "7c1bc34970d22183334daf3e03ef7c2aa8445d83fa135ef02e8f943709727f85",
    "system.runtime.compilerservices.unsafe/6.0.0": "6c41b53e70e9eee298cff3a02ce5acdd15b04125589be0273f0566026720a762",
}

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("steps", nargs="*", metavar="step", help=" ".join(STEPS))
p.add_argument("--unity", type=Path, required=True)
p.add_argument("--xlua", type=Path)
p.add_argument("--work", type=Path, required=True)
p.add_argument("--rounds", type=int, default=10)
p.add_argument("--jobs", type=int, default=4, help="compilers at once")
p.add_argument("--core", default="3", help="the core that the programs run on; .NET gets the one before it too")
p.add_argument("--quick", action="store_true", help="one round and one link order: shows that everything runs, not how fast")
a = p.parse_args()
if set(a.steps) - set(STEPS):
    p.error("a step is one of " + " ".join(STEPS))
steps = a.steps or STEPS
unity, work, xlua = a.unity.resolve(), a.work.resolve(), a.xlua and a.xlua.resolve()
rounds, orders = (1, [0]) if a.quick else (a.rounds, [0, 1, 2, 3])
if REPO == work or REPO in work.parents:
    p.error("--work is inside the repository")
raw, out, inputs = work / "raw", work / "out", work / "in"


def sh(cmd, log=None, env=None, cwd=REPO):
    """Runs a command of the build and stops everything when it fails."""
    log = log or work / "log/last.log"
    log.parent.mkdir(parents=True, exist_ok=True)
    with open(log, "w") as f:
        status = subprocess.run([str(c) for c in cmd], cwd=cwd, env=dict(os.environ, **(env or {})), stdout=f, stderr=subprocess.STDOUT).returncode
    if status:
        text = log.read_text(errors="replace")
        sys.exit("%s ended with %d, see %s\n%s" % (cmd[0], status, log, "\n".join([x for x in text.splitlines() if "error" in x.lower()][:8]) or text[-1500:]))


def say(text):
    print(time.strftime("%H:%M:%S ") + text, flush=True)


def commit(folder):
    def git(*args):
        return subprocess.run(["git", "-C", str(folder)] + list(args), stdout=subprocess.PIPE, text=True).stdout.strip()
    # Only files that git knows: a build leaves others.
    return git("rev-parse", "--short=8", "HEAD") + (" with changes" if git("status", "--porcelain", "-uno") else "")


# ---- build ------------------------------------------------------------------------------------------------------------------

def cpp_modes(name, cpp, data, modes=("whole", "inc")):
    """Compiles the C++ of a program: without Unity's incremental collector (whole) and with it (inc), in each link order."""
    for mode in modes:
        to = out / name / mode
        env = {"JOBS": str(a.jobs)}
        if mode == "inc":
            env["INCREMENTAL"] = "3"
        for order in orders:
            sh([sys.executable, RESEARCH / "UnityLocal/il2cpp/build.py", unity / "il2cpp", cpp, to, "x64"], work / ("log/%s-%s.log" % (name, mode)),
               dict(env, ORDER=str(order)))
            shutil.copy2(to / "app", to / ("app-%d" % order))
        shutil.rmtree(to / "Data", ignore_errors=True)
        shutil.copytree(data, to / "Data")
        shutil.rmtree(to / "obj")
        (to / "done").touch()
        say("built %s, %s" % (name, mode))


def is_built(name, modes=("whole", "inc")):
    return all((out / name / m / "done").is_file() for m in modes)


def moonsharp(name, sources, modes=("whole", "inc")):
    if is_built(name, modes):
        return
    folder = out / name / "il2cpp"
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "files.rsp").write_text("".join('"%s"\n' % s for s in sources))
    # RUN=true: the program itself is not started.
    sh([RESEARCH / "UnityLocal/unity-il2cpp.sh", unity, folder, "@%s" % (folder / "files.rsp")], work / ("log/%s.log" % name),
       {"ARCH": "x64", "JOBS": str(a.jobs), "DEFINES": "UNITY_6000_0_OR_NEWER", "RUN": "true", "INCREMENTAL": ""})
    cpp_modes(name, folder / "cpp", folder / "build/Data", modes)
    shutil.rmtree(folder)


def packages():
    for name, digest in PACKAGES.items():
        package, version = name.split("/")
        folder = work / "nuget" / package
        if folder.is_dir():
            continue
        data = urllib.request.urlopen("https://api.nuget.org/v3-flatcontainer/%s/%s/%s.%s.nupkg" % (package, version, package, version), timeout=120).read()
        if hashlib.sha256(data).hexdigest() != digest:
            sys.exit("%s has another hash: %s" % (name, hashlib.sha256(data).hexdigest()))
        folder.parent.mkdir(parents=True, exist_ok=True)
        (work / "nuget/last.zip").write_bytes(data)
        zipfile.ZipFile(work / "nuget/last.zip").extractall(folder)


def lua_csharp():
    """As unity-il2cpp.sh, for DLLs in place of a package."""
    if is_built("luacs"):
        return
    folder = out / "luacs/il2cpp"
    shutil.rmtree(folder, ignore_errors=True)
    (folder / "in").mkdir(parents=True)
    dlls = []
    for package in PACKAGES:
        found = sorted((work / "nuget" / package.split("/")[0] / "lib").glob("netstandard2.*/*.dll"))
        # netstandard2.1 is the last one, where a package has it
        dlls += [f for f in found if f.parent == found[-1].parent]
    for f in dlls:
        shutil.copy2(f, folder / "in")
    aot = unity / "MonoBleedingEdge/lib/mono/unityaot-linux"
    names = [f.name for f in dlls]
    for f in list(aot.glob("*.dll")) + list((aot / "Facades").glob("*.dll")):
        if f.name not in names:
            shutil.copy2(f, folder / "in")
    standard = [unity / "NetStandard/ref/2.1.0/netstandard.dll"] + sorted((unity / "NetStandard/compat/2.1.0/shims").rglob("*.dll"))
    sh(["dotnet", unity / "DotNetSdkRoslyn/csc.dll", "-nologo", "-noconfig", "-nostdlib", "-langversion:9.0", "-optimize+", "-warn:0",
        "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_IL2CPP;NETSTANDARD;NETSTANDARD2_1"]
       + ["-r:%s" % f for f in standard] + ["-r:%s" % (folder / "in" / n) for n in names]
       + ["-analyzer:%s" % f for f in (work / "nuget/luacsharp.sourcegenerator").rglob("*.dll")]
       + ["-target:exe", "-out:%s" % (folder / "in/app.exe"), RESEARCH / "Rivals/src/Main.cs", RESEARCH / "Rivals/src/Host.LuaCSharp.cs"], work / "log/luacs-csc.log")
    (folder / "app.xml").write_text('<linker><assembly fullname="app" preserve="all"/></linker>')
    linker = unity / "il2cpp/build/deploy/UnityLinker"
    sh([linker, "--out=%s" % (folder / "linked"), "--search-directory=%s" % (folder / "in"), "--include-directory=%s" % (folder / "in"),
        "--dotnetruntime=il2cpp", "--dotnetprofile=unityaot-linux", "--use-editor-options", "--rule-set=Minimal", "--platform=Linux", "--architecture=x64",
        "--include-link-xml=%s" % (folder / "app.xml")] + ["--include-unity-root-assembly=%s" % (folder / "in" / n) for n in ["app.exe"] + names]
       + ["--allowed-assembly=%s" % f for f in sorted((folder / "in").iterdir())], work / "log/luacs-link.log")
    sh([unity / "il2cpp/build/deploy/il2cpp", "--convert-to-cpp", "--directory=%s" % (folder / "linked"), "--generatedcppdir=%s" % (folder / "cpp"),
        "--data-folder=%s" % (folder / "Data"), "--dotnetprofile=unityaot-linux", "--platform=Linux", "--architecture=x64", "--emit-null-checks",
        "--enable-array-bounds-check"], work / "log/luacs-il2cpp.log")
    cpp_modes("luacs", folder / "cpp", folder / "Data")
    shutil.rmtree(folder)


def dotnet_programs():
    sh(["dotnet", "build", "-c", "Release", "-v", "q", REPO / "src/MoonSharp.Interpreter", "-f", "netstandard2.0"])
    sh(["dotnet", "build", "-c", "Release", "-v", "q", REPO / "src/MoonSharp.SourceGenerator"])
    lib = work / "lib"
    for name, dlls in {"ms": [REPO / "src/MoonSharp.Interpreter/bin/Release/netstandard2.0/MoonSharp.Interpreter.dll"],
                       "luacs": [work / "nuget/luacsharp/lib/net10.0/Lua.dll"] + sorted((work / "nuget/luacsharp.annotations/lib/net10.0").glob("*.dll"))}.items():
        (lib / name).mkdir(parents=True, exist_ok=True)
        for f in dlls:
            shutil.copy2(f, lib / name)
    generators = {"ms": REPO / "src/MoonSharp.SourceGenerator/bin/Release/netstandard2.0/MoonSharp.SourceGenerator.dll",
                  "luacs": next((work / "nuget/luacsharp.sourcegenerator").rglob("*.dll"))}
    for name, engine in {"ms": "MoonSharp", "luacs": "LuaCSharp"}.items():
        shutil.rmtree(RESEARCH / "Rivals/net/obj", ignore_errors=True)
        sh(["dotnet", "build", "-c", "Release", "-v", "q", RESEARCH / "Rivals/net/Rivals.csproj", "-p:Engine=" + engine, "-p:Lib=%s" % (lib / name),
            "-p:Generator=%s" % generators[name], "-o", out / "net" / name], work / ("log/net-%s.log" % name))
    shutil.rmtree(RESEARCH / "Rivals/net/obj", ignore_errors=True)
    say("built the .NET programs")


def xlua_program(name, main, env, modes):
    if is_built(name, modes):
        return
    folder = out / name / "il2cpp"
    unit = xlua / "Test/UnityMatrix"
    sh([sys.executable, unit / "il2cpp_linux.py", "--unity-data", unity, "--unity-version", "6000.0.85f1", "--output", folder, "--ninja",
        "--plugin", xlua / "build/plugin_lua55/Plugins/x86_64/libxlua.so", "--main", main, "--jobs", a.jobs], work / ("log/%s.log" % name), env, xlua)
    sys.path.insert(0, str(unit))
    import il2cpp_compile
    for mode in modes:
        to = out / name / mode
        shutil.rmtree(to, ignore_errors=True)
        to.mkdir()
        if mode == "inc" and il2cpp_compile.compile_program(unity / "il2cpp", folder / "cpp", to, a.jobs, work / ("log/%s-inc.log" % name), 3):
            sys.exit("the C++ of %s did not compile, see %s" % (name, work / ("log/%s-inc.log" % name)))
        shutil.rmtree(to / "obj", ignore_errors=True)
        for f in (["app"] if mode == "whole" else []) + ["libxlua.so", "libxlua_host.so"]:
            shutil.copy2(folder / "build" / f, to)
        shutil.copytree(folder / "build/Data", to / "Data")
        (to / "done").touch()
        say("built %s, %s" % (name, mode))
    shutil.rmtree(folder)


def build():
    done, building = work / "built", work / "building"
    now = "%s, %s" % (commit(REPO), commit(xlua) if xlua else "no xLua-NG")
    if done.is_file() and done.read_text() == now:
        return say("already built: " + now)
    if raw.is_dir() or building.is_file() and building.read_text() != now:
        sys.exit("%s belongs to another commit: take a new --work" % work)
    if not a.quick and "changes" in now:
        sys.exit("a checkout has changes that are in no commit (%s): only --quick measures that" % now)
    for folder in (out, inputs, work / "log"):
        folder.mkdir(parents=True, exist_ok=True)
    building.write_text(now)
    say("building " + now)
    packages()
    sh(["tools/upm/stage-local-package.sh"], work / "log/stage.log")
    sh([sys.executable, RESEARCH / "GameStart/inputs.py", inputs])
    # What a game has loaded besides, for the pauses of its collections: 1,500 small functions, 260 KB.
    (inputs / "ballast.lua").write_text("local f = {}\n" + "".join(
        "f[%d] = function(unit, amount)\n\tlocal left = unit.health - amount * %d\n\tif left < 0 then left = 0 end\n"
        "\tunit.health, unit.name = left, 'unit number %d'\n\treturn left, amount\nend\n" % (i, i % 7 + 1, i) for i in range(1500)) + "return f\n")
    moonsharp("which", [RESEARCH / "WhichOne/Bench.cs"])
    moonsharp("engines", [RESEARCH / "Rivals/src/Main.cs", RESEARCH / "Rivals/src/Host.MoonSharp.cs"])
    (work / "start.cs").write_text((RESEARCH / "GameStart/Program.cs").read_text() + (inputs / "Types.cs").read_text())
    moonsharp("start", [work / "start.cs"])
    moonsharp("frames", [RESEARCH / "FrameGarbage/Program.cs"])
    lua_csharp()
    dotnet_programs()
    subprocess.run(["./app-0", str(inputs), "dump"], cwd=out / "start/whole", check=True, stdout=subprocess.DEVNULL)
    if xlua:
        for script in ("make_linux_lua55.sh", "make_linux64_luajit.sh"):
            sh(["bash", script], work / ("log/%s.log" % script), cwd=xlua / "build")
        for name, main in (("which", RESEARCH / "WhichOne/Bench.cs"), ("start", work / "start-xlua.cs")):
            if name == "start":
                folder = work / "in-xlua"
                sh([sys.executable, xlua / "Test/GameStart/inputs.py", folder])
                (folder / "data").mkdir(exist_ok=True)
                main.write_text((xlua / "Test/GameStart/Program.cs").read_text() + (folder / "Types.cs").read_text())
            # The build runs the program once; for the start that writes the bytecode.
            xlua_program("xlua-" + name, main, {"BENCH_OPS": str(OPS), "GAMESTART_DIR": str(work / "in-xlua"), "GAMESTART_STEP": "dump"}, ["whole", "inc"])
        jit = out / "luajit"
        jit.mkdir(exist_ok=True)
        shutil.copy2(xlua / "build/plugin_luajit/Plugins/x86_64/libxlua.so", jit)
        shutil.copy2(out / "xlua-which/whole/libxlua_host.so", jit)
    done.write_text(now)
    say("built everything")


# ---- run --------------------------------------------------------------------------------------------------------------------

def turns(name, columns, count=None, core=None, links=None):
    """Runs the programs in turn, in another order each time. A column is (folder, program, arguments, environment); "%d" in the program is
    the link order. The first column runs twice, as "again": how far the two are apart is the noise. Output: raw/NAME/COLUMN.ROUND-ORDER"""
    (raw / name).mkdir(parents=True, exist_ok=True)
    first = next(iter(columns))
    columns = dict(columns, again=columns[first])
    for k in range(count or rounds):
        for order in links or orders:
            for column in random.sample(sorted(columns), len(columns)):
                target = raw / name / ("%s.%d-%d" % (column, k, order))
                if target.is_file():
                    continue
                folder, program, args, env = columns[column]
                program = program % order if "%d" in program else program
                cmd = ["flock", LOCK, "timeout", "600", "taskset", "-c", core or a.core, program] + [str(x) for x in args]
                done = subprocess.run(cmd, cwd=folder, env=dict(os.environ, **{n: str(v) for n, v in env.items()}), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
                if done.returncode:
                    sys.exit("%s of %s ended with %d:\n%s" % (column, name, done.returncode, done.stdout[-1500:]))
                target.write_text(done.stdout)
        say("%s: round %d of %d, load %s" % (name, k + 1, count or rounds, " ".join("%.1f" % x for x in os.getloadavg())))


def xlua_args(work_folder):
    return [xlua / "Test/UnitTest/StreamingAssets", work_folder]


def which():
    env = {"BENCH_OPS": OPS}
    columns = {}
    for mode in ("whole", "inc"):
        columns["ms-" + mode] = (out / "which" / mode, "./app-%d", [], env)
        if xlua:
            folder = out / "xlua-which" / mode
            columns["xlua-" + mode] = (folder, "./app", xlua_args(work / "in-xlua/data"), dict(env, LD_LIBRARY_PATH=folder))
    if xlua:
        folder = out / "xlua-which/whole"
        for column, code in (("luajit", ""), ("luajit-off", "jit.off()")):
            columns[column] = (folder, "./app", xlua_args(work / "in-xlua/data"), dict(env, LD_LIBRARY_PATH=out / "luajit", BENCH_LUA=code))
    turns("which", columns)


def engines():
    columns = {}
    for mode in ("inc", "whole"):
        for column, vm in (("register", 1), ("stack", 0)):
            columns["%s-%s" % (column, mode)] = (out / "engines" / mode, "./app-%d", ["games", OPS, "game_,tostring_flt", 15, 1], {"REGISTER_VM": vm})
        columns["luacs-" + mode] = (out / "luacs" / mode, "./app-%d", ["games", OPS, "game_,tostring_flt", 15, 1], {})
    turns("engines", columns)
    more = {k: (f, prog, ["games", RESEARCH / "Rivals/more.lua", "load_5kb_new", 7, 0.5], e) for k, (f, prog, args, e) in columns.items() if k.endswith("inc") and "stack" not in k}
    turns("load", more)


def dotnet():
    # On two cores, with a warm-up: .NET's background compiler needs both (../Rivals/README.md).
    env = {"WARM": 1, "DOTNET_gcConcurrent": 0}
    args = ["app.dll", "games", OPS, "game_", 5, 0.3]
    columns = {"register": (out / "net/ms", "dotnet", args, dict(env, REGISTER_VM=1)), "stack": (out / "net/ms", "dotnet", args, dict(env, REGISTER_VM=0)),
               "luacs": (out / "net/luacs", "dotnet", args, env)}
    turns("dotnet", columns, count=1 if a.quick else (rounds + 1) // 2, core="%d,%s" % (int(a.core) - 1, a.core), links=[0])


# Each step in a process of its own: a first call is only once a first call.
START = ["script Preset_Default", "types generated", "types Reflection", "load source", "load bytecode"]
START_XLUA = ["env", "types Marked", "load source", "load bytecode"]


def start():
    for mode in ("inc", "whole"):
        for step in START:
            turns("start/ms-%s %s" % (mode, step), {"ms": (out / "start" / mode, "./app-%d", [inputs] + step.split(), {})})
        if xlua:
            folder = out / "xlua-start" / mode
            for step in START_XLUA:
                turns("start/xlua-%s %s" % (mode, step), {"xlua": (folder, "./app", xlua_args(work / "in-xlua/data"),
                      {"LD_LIBRARY_PATH": folder, "GAMESTART_DIR": work / "in-xlua", "GAMESTART_STEP": step, "GAMESTART_BYTES": 0})})


def frames():
    scripts = RESEARCH / "FrameGarbage"
    for script in ("normal", "careful"):
        turns("frames/bytes " + script, {"ms": (out / "frames/whole", "./app-%d", [scripts, script, "bytes"], {})}, count=1, links=[0])
        turns("frames/times " + script, {mode: (out / "frames" / mode, "./app-%d", [scripts, script, "times", 10000, inputs / "ballast.lua"], {}) for mode in ("whole", "inc")})


# ---- tables -----------------------------------------------------------------------------------------------------------------

lines = []


def put(text=""):
    lines.append(text)


def runs(name, column):
    """The output of every process of a column, by link order."""
    by = {}
    for f in sorted((raw / name).glob(column + ".*")):
        by.setdefault(f.name.rsplit("-", 1)[1], []).append([x.removeprefix("LUA: ").split("\t") for x in f.read_text().splitlines() if "\t" in x])
    return by


def best(name, column, field=1):
    """Of each row the best time of each link order, then the geometric mean of the orders."""
    result = {}
    for processes in runs(name, column).values():
        rows = {}
        for process in processes:
            for f in process:
                if len(f) > field and re.fullmatch(r"-?[\d.]+", f[field]):
                    rows.setdefault(f[0], []).append(float(f[field]))
        for row, values in rows.items():
            result.setdefault(row, []).append(min(values))
    return {row: statistics.geometric_mean(v) if min(v) > 0 else statistics.mean(v) for row, v in result.items()}


def number(x):
    return "-" if x is None else "%.0f" % x if x >= 1000 else "%.1f" % x if x >= 10 else "%.2f" % x


def turn_times(name, column, field=1):
    """{(round, order): {row: value}}"""
    found = {}
    for f in (raw / name).glob(column + ".*"):
        lines_ = [x.removeprefix("LUA: ").split("\t") for x in f.read_text().splitlines() if "\t" in x]
        found[f.name.rsplit(".", 1)[1]] = {x[0]: float(x[field]) for x in lines_ if len(x) > field and re.fullmatch(r"[\d.]+", x[field])}
    return found


def ratio(name, over, under, rows):
    """The ratio of two columns within each turn, where the machine has one speed, over rows; then the median of the turns."""
    x, y = turn_times(name, over), turn_times(name, under)
    return statistics.median(statistics.geometric_mean([x[t][r] / y[t][r] for r in rows]) for t in x)


def noise(name, first, rows=None):
    rows = rows or list(best(name, first))
    r = ratio(name, "again", first, rows)
    worst = max((ratio(name, "again", first, [x]) for x in rows), key=lambda v: abs(v - 1))
    put("`%s` a second time: %.3f of the first, worst row %.2f.%s" % (first, r, worst, "" if 0.97 < r < 1.03 else " **Over 3%: measure again.**"))
    put()


def grid(columns, rows, cell):
    put("| | " + " | ".join(columns) + " |")
    put("|---|" + "---:|" * len(columns))
    for row in rows:
        put("| `%s` | " % row + " | ".join(cell(c, row) for c in columns) + " |")


def table_which():
    columns = [c for c in ("ms-whole", "xlua-whole", "luajit", "luajit-off", "ms-inc", "xlua-inc") if runs("which", c)]
    times = {c: best("which", c) for c in columns}
    games = [r for r in times["ms-whole"] if r.startswith("game_")]
    calls = [r for r in times["ms-whole"] if not r.startswith("game_")]
    put("## MoonSharp and xLua-NG (choosing.md, ../WhichOne/README.md)")
    put()
    put("Nanoseconds. `whole`: without the incremental collector, `inc`: with it, as Unity's projects have it.")
    put()
    grid(columns, games + calls, lambda c, r: number(times[c].get(r)))
    put()
    if xlua:
        for mode in ("whole", "inc"):
            each = [ratio("which", "ms-" + mode, "xlua-" + mode, [r]) for r in games]
            put("- Nine games, `ms-%s` over `xlua-%s`: %.1f to %.1f, together %.2f" % (mode, mode, min(each), max(each), ratio("which", "ms-" + mode, "xlua-" + mode, games)))
        for c in ("luajit", "luajit-off"):
            each = sorted(ratio("which", "xlua-whole", c, [r]) for r in games if r != "game_vectors")
            put("- `xlua-whole` over `%s`, without `game_vectors`: %.1f to %.1f" % (c, each[0], each[-1]))
        put("- The nine games of xLua-NG, `inc` over `whole`: %.2f" % ratio("which", "xlua-inc", "xlua-whole", games))
    put("- The nine games of MoonSharp, `inc` over `whole`: %.2f" % ratio("which", "ms-inc", "ms-whole", games))
    put()
    put("Bytes per call:")
    put()
    grid([c for c in columns if c.endswith("whole")], calls, lambda c, r: "%.0f" % statistics.median(float(f[2]) for ps in runs("which", c).values() for q in ps for f in q if f[0] == r))
    put()
    noise("which", "ms-whole")


def table_engines():
    columns = ["register-inc", "stack-inc", "luacs-inc", "register-whole", "stack-whole", "luacs-whole"]
    times = {c: best("engines", c) for c in columns}
    games = [r for r in times["register-inc"] if r.startswith("game_")]
    put("## Engines in C# (choosing.md, README.md, unity-setup.md)")
    put()
    grid(columns, times["register-inc"], lambda c, r: number(times[c].get(r)))
    put()
    for mode in ("inc", "whole"):
        put("- Nine games, `%s`: register over stack %.2f, Lua-CSharp 0.5.8 over register %.2f" % (
            mode, ratio("engines", "register-" + mode, "stack-" + mode, games), ratio("engines", "luacs-" + mode, "register-" + mode, games)))
    put("- **Collector on over off** (unity-setup.md, first row): register %.2f, stack %.2f" % (
        ratio("engines", "register-inc", "register-whole", games), ratio("engines", "stack-inc", "stack-whole", games)))
    put("- `tostring_flt`, Lua-CSharp over MoonSharp: %.2f" % ratio("engines", "luacs-inc", "register-inc", ["tostring_flt"]))
    if runs("load", "luacs-inc"):
        put("- A script of 5 KB loaded, Lua-CSharp over MoonSharp: %.2f" % ratio("load", "luacs-inc", "register-inc", ["load_5kb_new"]))
    put()
    noise("engines", "register-inc", games)


def table_dotnet():
    times = {c: best("dotnet", c) for c in ("register", "stack", "luacs")}
    put("## .NET 10, default settings (choosing.md)")
    put()
    grid(list(times), times["register"], lambda c, r: number(times[c].get(r)))
    put()
    put("- Register over stack %.2f, Lua-CSharp over register %.2f" % (ratio("dotnet", "register", "stack", times["register"]), ratio("dotnet", "luacs", "register", times["register"])))
    put()
    noise("dotnet", "register")


def medians(name, column):
    """Of each row the median of each number over all processes."""
    rows = {}
    for processes in runs(name, column).values():
        for process in processes:
            for f in process:
                f = f[1:] if f[0] == "STEP" else f
                rows.setdefault(f[0], []).append([float(x) if re.fullmatch(r"-?[\d.]+", x) else None for x in f[1:]])
    return {r: [None if None in c else statistics.median(c) for c in zip(*v)] for r, v in rows.items()}


def table_start():
    put("## Before the first frame of Lua (game-start.md, and the start of a game in choosing.md)")
    put()
    put("Medians of the first run in a process. *Kept* is the managed heap, *taken* what the process takes.")
    put()
    for mode in ("inc", "whole"):
        table_start_mode(mode)


def table_start_mode(mode):
    put("| MoonSharp, `%s` | ms | the same again, ms | kept, KB | taken, KB |" % mode)
    put("|---|---:|---:|---:|---:|")
    first = {}
    for step in START:
        name = "start/ms-%s %s" % (mode, step)
        again = medians(name, "again")
        for row, v in medians(name, "ms").items():
            first[row] = v[0] / 1000
            put("| `%s` | %.2f | %.2f | %.0f | %.0f |" % (row, v[0] / 1000, again[row][0] / 1000, v[2], v[5]))
    put()
    total = {}
    for v in ("source", "bytecode"):
        total[v] = sum(first[r] for r in ("script Preset_Default", "register generated", "statics generated", "first use generated", "load " + v, "run after load " + v))
    put("**A start, MoonSharp, `%s`:** %.1f ms with source, %.1f ms with bytecode: `new Script`, 50 types registered and used, 204 KB loaded and run."
        % (mode, total["source"], total["bytecode"]))
    put()
    if not (raw / ("start/xlua-%s env" % mode)).is_dir():
        return
    put("| xLua-NG, `%s` | ms | the same again, ms |" % mode)
    put("|---|---:|---:|")
    first = {}
    for step in START_XLUA:
        name = "start/xlua-%s %s" % (mode, step)
        again = medians(name, "again")
        for row, v in medians(name, "xlua").items():
            first[step, row] = v[0] / 1000
            put("| `%s`: %s | %.2f | %.2f |" % (step, row, v[0] / 1000, again[row][0] / 1000))
    register = [statistics.median(v) for v in initialize(mode).values()]
    put("| the bindings register themselves | %.2f | |" % (sum(register) / 1000))
    put()
    for v in ("source", "bytecode"):
        total[v] = sum(register) / 1000 + sum(ms for (step, row), ms in first.items() if (step in ("env", "types Marked", "load " + v)) and START_ROWS.search(row))
    put("**A start, xLua-NG, `%s`:** %.1f ms with source, %.1f ms with bytecode." % (mode, total["source"], total["bytecode"]))
    put()


# The rows of xLua-NG that a game pays once: not the second LuaEnv.
START_ROWS = re.compile(r"^(?!.*(second|again))")


def initialize(mode):
    found = {}
    for f in (raw / ("start/xlua-%s env" % mode)).glob("xlua.*"):
        for unit, us in re.findall(r"^XLUA_HOST_INITIALIZE \S*Generated\.(\w+?)_\w{8}\.\S+ (\d+) us", f.read_text(), re.M):
            found.setdefault(unit, []).append(float(us))
    return found


def table_frames():
    put("## Frames (frame-garbage.md)")
    put()
    put("| | " + " | ".join(["collector", "usual frame, ms", "1 in 1,000, ms", "longest, ms", "over 1 ms longer", "collections", "heap, MB"]) + " |")
    put("|---|---|---:|---:|---:|---:|---:|---:|")
    for script in ("normal", "careful"):
        for mode in ("whole", "inc"):
            rows = [f for ps in runs("frames/times " + script, mode).values() for q in ps for f in q if f[0] == script]
            # script, collector, heap, usual, 1 in 1,000, longest (us), slow frames, collections, KB
            cells = []
            for i, scale in ((3, 1000), (4, 1000), (5, 1000), (6, 1), (7, 1), (8, 1024)):
                v = sorted(float(f[i]) / scale for f in rows)
                cells.append(("%.2f (%.2f to %.2f)" if scale == 1000 else "%.0f (%.0f to %.0f)") % (statistics.median(v), v[0], v[-1]))
            put("| `%s` | %s | %s |" % (script, mode, " | ".join(cells)))
    put()
    put("The median and the range of all processes, 10,000 frames each. Bytes in a frame, by part:")
    put()
    put("```")
    for script in ("normal", "careful"):
        put(script)
        for f in (raw / ("frames/bytes " + script)).glob("ms.*"):
            put(f.read_text().rstrip())
    put("```")
    put()


def table():
    cpu = re.search(r"model name\s*: (.*)", Path("/proc/cpuinfo").read_text()).group(1)
    put("# Results")
    put()
    put("MoonSharp and xLua-NG: %s. %s, %s, %d cores, Linux x64, not a phone. Unity 6000.0.85f1's linker, il2cpp and libil2cpp, stripping Minimal."
        % ((work / "built").read_text(), time.strftime("%Y-%m-%d", time.gmtime()), cpu, os.cpu_count()))
    if a.quick:
        put()
        put("**A quick run: one round, one link order. Not for a page.**")
    put()
    for name, make in (("which", table_which), ("engines", table_engines), ("dotnet", table_dotnet), ("start", table_start), ("frames", table_frames)):
        if (raw / name).is_dir():
            make()
    (work / "results.md").write_text("\n".join(lines))
    print("\n".join(lines))


for step in STEPS:
    if step in steps:
        began = time.time()
        globals()[step]()
        say("%s took %.0f minutes" % (step, (time.time() - began) / 60))
