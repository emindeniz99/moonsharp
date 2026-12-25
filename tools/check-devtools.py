#!/usr/bin/env python3
"""Build every project under src/DevTools and run each program once with a small input.

    python3 tools/check-devtools.py            all
    python3 tools/check-devtools.py loops fuzz only the runs whose name contains one of the words

Nothing else builds most of these programs, so a change of the library broke four of them unseen on 2026-12-24. This says
that they still build, run and print what they should: not that the numbers they print are good. It fails when a project
does not build, when a run ends with another exit code than it should or without the text it should print, and when a new
project is neither built nor in SKIPPED. Needs the .NET SDK and Python; Mono is not used.
"""
import os
import re
import subprocess
import sys
import tempfile
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
DEV = REPO / "src/DevTools"
R = DEV / "Research"
P52 = R / "Lua52/programs"
DLL = REPO / "src/MoonSharp.Interpreter/bin/Release/netstandard2.0/MoonSharp.Interpreter.dll"
GENERATOR = REPO / "src/MoonSharp.SourceGenerator/bin/Release/netstandard2.0/MoonSharp.SourceGenerator.dll"
HOST = REPO / "src/Hosting/MoonSharp.Hosting.Cli"

# Projects that need what is not in the repository, and why.
SKIPPED = {
    "Research/PartSize/PartSize.csproj": "Unity's il2cpp",
    "Research/BindingSize/BindingSize.csproj": "the program that size.py writes; it needs clang",
    "Research/JsEngine/Interop/Tests/Refused/Refused.csproj": "what the generator refuses: Interop/Tests/check.sh builds it, below",
    "Research/JsEngine/Unity/Check/Check.csproj": "the staged package: Unity/check.sh builds it, below",
    "Research/JsEngine/Unity/Check/Components.csproj": "the same",
    "Research/JsEngine/Unity/Check/Engine.csproj": "the same",
    "Research/JsEngine/Unity/Check/Physics.csproj": "the same",
    "Research/JsEngine/Unity/Check/Physics2D.csproj": "the same",
    "Research/JsEngine/Unity/Check/Old.csproj": "the same",
    "Research/JsEngine/Unity/Check/OldModule.csproj": "the same",
    "Research/KnownNumbers/KnownNumbers.csproj": "a copy of the interpreter that count.sh makes",
    "Research/ListAccess/ListAccess.csproj": "a copy of the interpreter that count.sh makes",
    "Research/OtherEngines/wslib/wslib.csproj": "the sources of WattleScript",
    "Research/RegisterVm/b1/b1.csproj": "a build of the branch spike/register-vm",
    "Research/RegisterVm/bench/bench.csproj": "a build of the branch spike/register-vm and Lua-CSharp",
    "Research/RegisterVm/t1/t1.csproj": "a build of the branch spike/register-vm",
    "Research/Rivals/net/Rivals.csproj": "the other engines",
    "Research/UnityEnhancedPoc/UeProbe.csproj": "the sources of an old commit",
    "TrimTest/TrimTest.csproj": "the wasm-tools workload and a browser: hosting.yml runs it",
}

work = Path(tempfile.mkdtemp(prefix="devtools-"))
env = dict(os.environ, DOTNET_ROLL_FORWARD="Major", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def program(project):
    """The newest .NET build of a project, by its folder under src/DevTools."""
    folder = DEV / project
    xml = next(folder.glob("*.csproj"))
    name = re.search(r"<AssemblyName>(.*?)</AssemblyName>", xml.read_text(encoding="utf-8-sig"))
    found = [folder / "bin/Release" / f / ((name.group(1) if name else xml.stem) + ".dll") for f in ("net10.0", "net8.0")]
    return ["dotnet", next((f for f in found if f.exists()), found[0])]


def runs():
    """(name, command, exit code, a pattern that the output must have)"""
    programs = work / "programs.txt"
    programs.write_bytes(subprocess.check_output([sys.executable, P52 / "programs.py", "7", "60"]))
    started = work / "gamestart"
    (work / "debugger").mkdir(exist_ok=True)
    (work / "debugger/core").symlink_to(Path(program("Research/Debugger")[1]).parent)
    env["DBG_OUT"] = str(work / "debugger")
    return [
        ("benchmarks workloads", [*program("Benchmarks"), "workloads", "1"], 0, r"\| empty_loop "),
        ("benchmarks interop", [*program("Benchmarks"), "interop", "1"], 0, r"\| overload_call "),
        ("after a stop", [*program("Research/AfterStop"), "1", "200", "memory"], 0, ""),
        ("algorithms", [*program("Research/Algorithms"), R / "Algorithms/cases.lua", "concat", "1"], 0, "c_concat_chain"),
        ("locals after an exception", program("Research/AotExceptions"), 0, ""),
        # The 27 are known: README.md of the harness.
        ("awaits", [*program("Research/AwaitHarness"), R / "AwaitHarness/corpus.lua"], 1, "1974 async runs compared, 27 differ"),
        ("calls to C#", [*program("Research/ClrCalls"), "time", R / "ClrCalls/calls.lua", "Generated", "prop_", "1", "0.1"], 0, "prop_"),
        ("heap census", [*program("Research/CollectionLength"), R / "CollectionLength", "census"], 0, "objects"),
        ("garbage of a frame", [*program("Research/FrameGarbage"), R / "FrameGarbage", "normal", "bytes"], 0, r"normal\s+all"),
        ("start of a game", [*program("Research/GameStart"), started, "load", "source"], 0, "load"),
        ("conversions of numbers", [*program("Research/Interop"), "gen", "1", "3", "conversions"], 0, "conversions: [0-9]+ checked, 0 differ"),
        ("debugger fuzz", [sys.executable, R / "Debugger/fuzz.py", "1", "1", "5"], 0, "'bad': \\[\\]"),
        ("hostile scripts", [sys.executable, R / "Hostile/run.py", " ".join(map(str, program("Research/Hostile"))), "cases", "1536", "2000",
                             "1", "40", R / "Hostile/cases/recursion.txt"], 0, "'OK'"),
        ("JSON fuzz", [sys.executable, R / "HostFuzz/json_fuzz.py", HOST / "bin/Release/net10.0/moonsharp-host.dll", "1", "500"], 0, ""),
        ("patterns of JavaScript", [*program("Research/JavaScriptRegExp"), "limits"], 0, "(?m)^OK"),
        ("known numbers", ["env", "WORK=%s" % work, R / "KnownNumbers/count.sh", "0.002"], 0, "arithmetic: mean of the games"),
        ("reads and writes of lists", ["env", "WORK=%s" % work, R / "ListAccess/count.sh", "0.002"], 0, "append, room in the list +[1-9]"),
        ("memory limit", [*program("Research/MemoryLimit"), "sizes"], 0, "loaded chunks"),
        ("cost of a load", [*program("Research/Parser"), "bytes", REPO, R / "Parser/sources.txt"], 0, "Tree"),
        ("cost of a sandbox", [*program("Research/Sandbox"), "stop", "20", "4000000"], 0, r"\| empty loop \| stopped"),
        ("library calls against the limits", program("Research/LibraryLimits"), 0, "LIBRARY_LIMITS_PASS"),
        ("stack reserve", [*program("Research/StackReserve"), "case", "gsub", "256"], 0, ""),
        ("loops of the VM", [*program("Research/VmLoops"), "time", R / "VmLoops/ops.lua", "pairs20,empty_,game_", "1", "0.1"], 0, "game_"),
        ("library fuzz", [*program("Research/Lua52/fuzz"), "string.rep"], 0, ""),
        ("programs in many modes", [*program("Research/Lua52/programs/modes"), P52 / "harness.lua", programs, work / "modes.txt"], 0, ""),
        ("programs that wait", [*program("Research/Lua52/programs/awaits"), P52 / "harness.lua", programs], 0, ""),
        ("damaged programs", [*program("Research/Lua52/programs/damage"), programs, "1", "300"], 0, ""),
        ("two scripts", [*program("Research/Lua52/programs/scripts"), "1", "100"], 0, ""),
        ("tables", [*program("Research/Lua52/programs/tables"), "1", "300"], 0, ""),
        ("reloads", [*program("Research/Lua52/programs/reload"), "1", "30"], 0, ""),
        ("profile", [*program("Research/Profile/app"), "bench", "1", "function_call"], 0, "function_call"),
        ("Unity package of the JavaScript engine", ["bash", R / "JsEngine/Unity/check.sh"], 0, r"SAMPLES_PASS[\s\S]*\nPACKAGE_PASS"),
        ("public types of the JavaScript engine", program("Research/JsEngine/Tests/Api"), 0, r"API_PASS: \d+ good, 0 bad"),
        ("Temporal of the JavaScript engine", ["bash", R / "JsEngine/Modules/Temporal/Tests/check.sh"], 0, r"TEMPORAL_PASS"),
        ("Intl of the JavaScript engine", [*program("Research/JsEngine/Modules/Intl/Tests"), "run", R / "JsEngine/Modules/Intl/Tests/lists.js"], 0, r"^en conjunction long: ; ; A; A and B; A, B, and C"),
        ("JSX and packages of the JavaScript engine", [*program("Research/JsEngine/Modules/Packages/Tests/Screen"), "api"], 0, r"JSX and packages from C#: \d+ good, 0 bad"),
        ("packages of the JavaScript engine", ["bash", R / "JsEngine/Modules/Package/Tests/check.sh"], 0, r"PACKAGE_TESTS_PASS"),
        ("border between C# and JavaScript", ["bash", R / "JsEngine/Interop/Tests/check.sh"], 0, r"the generator refuses what it should"),
        ("JavaScript parser against Acornima", program("Research/JavaScriptParserCheck"), 0,
         r"different 0, both refuse \d+, only we refuse 0, only Acornima refuses 0"),
    ]


def build():
    known = {p.relative_to(DEV).as_posix() for p in DEV.rglob("*.csproj") if not {"bin", "obj"} & set(p.relative_to(DEV).parts)}
    gone = set(SKIPPED) - known
    if gone:
        sys.exit("SKIPPED names projects that are gone: " + ", ".join(sorted(gone)))
    for project in [REPO / "src/MoonSharp.SourceGenerator", HOST, REPO / "src/MoonSharp.Interpreter"]:
        subprocess.check_call(["dotnet", "build", "-c", "Release", "-nologo", "-v", "quiet", "-clp:ErrorsOnly;NoSummary", project], env=env)
    # One call of MSBuild for all, so that what they share is built once and the rest beside each other.
    # Random C# types for the harnesses that compare the ways to bind them, which take a minute or more themselves.
    subprocess.check_call([sys.executable, "gen.py", "1", "10", "50"], cwd=R / "Interop", stdout=subprocess.DEVNULL)
    subprocess.check_call([sys.executable, "gen.py", "1", "10"], cwd=R / "ClrInterop", stdout=subprocess.DEVNULL)
    subprocess.check_call([sys.executable, R / "GameStart/inputs.py", work / "gamestart"], stdout=subprocess.DEVNULL)
    items = "".join('<Dev Include="%s" />' % (DEV / p) for p in sorted(known - set(SKIPPED)))
    (work / "all.proj").write_text(
        "<Project><ItemGroup>%s</ItemGroup><PropertyGroup><P>Configuration=Release;MoonSharpDll=%s;GeneratorDll=%s;Types=%s/gamestart/Types.cs</P></PropertyGroup>"
        '<Target Name="All"><MSBuild Projects="@(Dev)" Targets="Restore" Properties="$(P);Restoring=1" BuildInParallel="true" ContinueOnError="ErrorAndContinue" />'
        '<MSBuild Projects="@(Dev)" Targets="Build" Properties="$(P)" BuildInParallel="true" ContinueOnError="ErrorAndContinue" /></Target></Project>'
        % (items, DLL, GENERATOR, work))
    code = subprocess.call(["dotnet", "msbuild", work / "all.proj", "-t:All", "-m", "-nologo", "-v:quiet", "-clp:ErrorsOnly;NoSummary"], env=env)
    print("built %d projects, %d skipped" % (len(known) - len(SKIPPED), len(SKIPPED)), flush=True)
    return code == 0


def run(name, command, expected, pattern):
    start = time.monotonic()
    try:
        done = subprocess.run([str(c) for c in command], cwd=work, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                              errors="replace", timeout=180)
        code, output = done.returncode, done.stdout
    except subprocess.TimeoutExpired as e:
        code, output = None, "no end in %d s" % e.timeout
    ok = code == expected and re.search(pattern, output) is not None
    print("%-6s %s, %.0f s" % ("ok" if ok else "FAILED", name, time.monotonic() - start), flush=True)
    if not ok:
        print("       exit code %s, not %d with /%s/:\n         %s" % (code, expected, pattern, "\n         ".join(output.splitlines()[-12:])), flush=True)
    return ok


ok = build()
chosen = [r for r in runs() if not sys.argv[1:] or any(w in r[0] for w in sys.argv[1:])]
with ThreadPoolExecutor(max_workers=os.cpu_count() or 4) as pool:
    results = list(pool.map(lambda r: run(*r), chosen))
print("%d of %d runs as they should be, %s" % (sum(results), len(results), "all projects built" if ok else "A PROJECT DID NOT BUILD"))
sys.exit(0 if ok and all(results) else 1)
