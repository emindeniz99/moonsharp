#!/usr/bin/env python3
"""debugger.py [DLL]: an editor that has the files of bundle/src stops and steps in them, while bundle/game.js runs, which esbuild made of them."""
import json, os, subprocess, sys, tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "../../../Tests"))
sys.dont_write_bytecode = True
from debug_client import Client

bad = count = 0


def check(what, got, expected):
    global bad, count
    count += 1
    if got != expected:
        bad = 1
        print(f"{what}: {got!r} and not {expected!r}")


def start(folder, breakpoints, file="bundle/game.js"):
    process = subprocess.Popen(["dotnet", sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "bin/Release/net10.0/sourcemaps-tests.dll"), "debug", os.path.join(HERE, file)], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    c = Client(int(process.stderr.readline()))
    c.get("initialize", adapterID="js", linesStartAt1=True, columnsStartAt1=True)
    c.get("attach", **({"path": folder} if folder else {}))
    c.event("initialized")
    for path, lines in breakpoints.items():
        check("before the script is there", [b["verified"] for b in c.get("setBreakpoints", source={"path": path}, breakpoints=lines)["breakpoints"]], [False] * len(lines))
    c.get("setExceptionBreakpoints", filters=["uncaught"])
    c.get("configurationDone")
    return process, c


def place(c, frame=0):
    f = c.frames()[frame]
    return f["name"], f["source"].get("path"), f["line"], f["column"]


folder = os.path.join(HERE, "bundle")
enemy, main = os.path.join(folder, "src/enemy.ts"), os.path.join(folder, "src/main.ts")
process, c = start(folder, {enemy: [{"line": 13, "condition": "this.life < 9"}, {"line": 22}], main: [{"line": 11}]})
check("the first breakpoint", c.event("stopped")["reason"], "breakpoint")
check("its place", place(c), ("attack", main, 11, 3))
check("the caller", place(c, 1), ("run", main, 22, 27))
check("the top", place(c, 2), ("(src/main.ts)", main, 25, 1))
check("the breakpoints are placed", sorted((b["verified"], b["line"]) for b in c.placed)[-3:], [(True, 11), (True, 13), (True, 22)])
check("a step into a function of another file", (c.go("stepIn"), place(c)[:3]), ("step", ("distance", enemy, 21)))
check("a step over", (c.go("next"), place(c)[:3]), ("breakpoint", ("distance", enemy, 22)))
check("a step out", (c.go("stepOut"), place(c)[:3]), ("step", ("attack", main, 12)))
check("a breakpoint that is new", [(b["verified"], b["line"]) for b in c.get("setBreakpoints", source={"path": main}, breakpoints=[{"line": 14}])["breakpoints"]], [(True, 15)])
c.get("setBreakpoints", source={"path": main}, breakpoints=[])
c.get("setBreakpoints", source={"path": enemy}, breakpoints=[{"line": 13, "condition": "this.life < 9"}])
check("a condition", (c.go(), place(c)[:3], c.evaluate("this.life")), ("breakpoint", ("hit", enemy, 13), "8"))
c.get("setBreakpoints", source={"path": enemy}, breakpoints=[])
check("an error", (c.go(), place(c)[:3]), ("exception", ("hit", enemy, 14)))
c.get("continue", threadId=1)
out = process.communicate(timeout=20)[0]
check("what it prints", out.split("\n")[1:5], ["rat 24", "UNCAUGHT RangeError: wolf had 0", "    at Enemy.hit (src/enemy.ts:14:10)", "    at attack (src/main.ts:12:18)"])

# An editor without the files gets their texts from the map.
process, c = start(None, {"/elsewhere/src/enemy.ts": [{"line": 9}]})
c.event("stopped")
source = c.frames()[1]["source"]
check("a file that the editor does not have", source["path"], "src/main.ts")
check("its text", c.get("source", sourceReference=source["sourceReference"], source=source)["content"], open(main).read())
check("the path that the editor has", place(c)[1], "/elsewhere/src/enemy.ts")
c.get("disconnect")
process.wait(20)

# The second line is one that a bundler added: a step goes over it.
with tempfile.TemporaryDirectory() as added:
    map = {"version": 3, "sources": ["a.ts"], "names": [], "mappings": "AAAA;A;AAEA"}
    with open(os.path.join(added, "b.js"), "w") as f:
        f.write("globalThis.a = 1;\nglobalThis.b = 2;\nglobalThis.c = 3;\n//# sourceMappingURL=data:application/json," + json.dumps(map, separators=(",", ":")).replace('"', "%22"))
    process, c = start(None, {"/x/a.ts": [{"line": 1}]}, os.path.join(added, "b.js"))
    c.event("stopped")
    check("code that a bundler added", (place(c)[1:3], c.go("next"), place(c)[1:3]), (("/x/a.ts", 1), "step", ("/x/a.ts", 3)))
    c.get("disconnect")
    process.wait(20)

print(f"debugger: {count} checks, " + ("some failed" if bad else "all as expected"))
sys.exit(bad)
