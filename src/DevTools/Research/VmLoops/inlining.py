#!/usr/bin/env python3
"""inlining.py <moonsharp-host.dll> [update]: which methods the instruction loop of register code calls, as .NET compiled it.

.NET stops inlining in a method that has inlined enough, and it decides anew after each change: more code in one instruction can
turn a one-line method into a call somewhere else. RegisterCodeOf went that way twice on 2026-12-24. In one of the two pcall took 9% longer,
in the other nothing did: time the calls when this fails. No test and no NativeAOT count shows it. This fails when RegisterLoop calls a method that inlining.txt does not have, or calls one
more often. Look at what is new: a slow path belongs there, then write the list anew with "update"; a small method that runs in
common instructions does not. The way back is less code in the loop (a method of its own, NoInlining, for what is rare), or
AggressiveInlining on the small one.

The list is of the .NET version in mise.toml on x64. The host is src/Hosting/MoonSharp.Hosting.Cli, built for Release.
"""
import collections, os, platform, re, subprocess, sys, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
LIST = os.path.join(HERE, "inlining.txt")
SUITE = os.path.join(HERE, "../../../Hosting/fixtures/logic.suite.json")

if platform.machine() not in ("x86_64", "AMD64"):
    print("not checked: inlining.txt is of x64")
    sys.exit()

with tempfile.TemporaryDirectory() as folder:
    out = os.path.join(folder, "loop.txt")
    env = dict(os.environ, DOTNET_JitDisasm="RegisterLoop", DOTNET_JitStdOutFile=out, DOTNET_TieredCompilation="0", REGISTER_VM="1")
    subprocess.run(["dotnet", sys.argv[1], "test", SUITE], env=env, check=True, stdout=subprocess.DEVNULL)
    code = open(out).read()

calls = collections.Counter(re.findall(r"\bcall\s.*?\[MoonSharp\.Interpreter\.(?:\w+\.)*(\w+:[\w.]+)", code))

if not calls:
    sys.exit("no calls found: is RegisterLoop still the name, and the build Release?")

if sys.argv[2:] == ["update"]:
    with open(LIST, "w") as f:
        f.writelines("%s %d\n" % x for x in sorted(calls.items()))
    sys.exit()

allowed = {name: int(n) for name, n in (l.split() for l in open(LIST))}
more = [(name, n, allowed.get(name, 0)) for name, n in sorted(calls.items()) if n > allowed.get(name, 0)]

for name, n, before in more:
    print("RegisterLoop calls %s %d times, %d before" % (name, n, before))

if more:
    sys.exit("FAIL: inlined before, or new: src/DevTools/Research/VmLoops/inlining.py says what to do")

print("ok: %d calls of %d methods, none new" % (sum(calls.values()), len(calls)))
