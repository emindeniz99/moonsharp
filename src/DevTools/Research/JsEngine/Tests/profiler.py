#!/usr/bin/env python3
"""profiler.py PROGRAM...: what the profiler says against what the script itself measures, and that a script does the same with it. PROGRAM: the host, best as NativeAOT code: the first run
of code that .NET has not compiled yet takes long."""
import collections, json, os, re, subprocess, sys, tempfile

APP, bad, count = sys.argv[1:], 0, 0
folder = tempfile.mkdtemp()
JS, OUT = os.path.join(folder, "main.ts"), os.path.join(folder, "p.cpuprofile")


def check(what, ok, got=""):
    global bad, count
    count += 1
    if not ok:
        bad = 1
        print(f"{what}: {got}")


def run(text, *limits, **env):
    open(JS, "w").write(text)
    p = subprocess.run(APP + ["run", JS, *limits], capture_output=True, text=True, env={**os.environ, "JS_PROFILE": OUT, **env}, timeout=120)
    check("it ends", p.returncode in (0, 1), p.stderr[-600:])
    table = {}
    for line in p.stderr.split("\n"):
        m = re.match(r"\s*([\d.]+)%\s+([\d.]+)\s+([\d.]+)\s+(\d+)  (.*?)(?: \(([^()]*)\))?$", line)
        if m:
            table[m[5]] = {"self": float(m[2]), "total": float(m[3]), "kb": int(m[4]), "place": m[6]}
        m = re.match(r"\s*([\d.]+)%\s+([\d.]+)\s+line (\d+)$", line)
        if m:
            table[list(table)[-1]].setdefault("lines", {})[int(m[3])] = float(m[2])
    return p.stdout.strip(), table, json.load(open(OUT)), p.stderr


def near(what, got, expected, part=0.25, ms=20): # ms: a function of 30 ms has 30 samples
    check(what, abs(got - expected) <= max(part * expected, ms), f"{got} and not {expected}")


SPEED = """const times = {};
function timed(name, f) { const t = performanceNow(); f(); times[name] = (times[name] || 0) + performanceNow() - t; }
function leaf(a, b) { return a * b + 1; }
function heavy(n) { let s = 0; for (let i = 0; i < n; i++) { s += i * 2; s = s % 1000; s ^= 5; s += s * 3 - 1; } return s; }
function callsLeaf(n) { let s = 0; for (let i = 0; i < n; i++) s += leaf(i, 2); return s; }
function garbage(n) { let last; for (let i = 0; i < n; i++) last = { a: i, b: [i, i] }; return last; }
function sums(n) { let s = 0; for (let i = 0; i < n; i++) s += Math.clz32(i); return s; }
function joins(n) { let s = ''; for (let i = 0; i < n; i++) s = 'a' + i + s.length; return s; }
function sorts(n) { let r; for (let i = 0; i < n; i++) r = [5, 3, 1, 4, 2, 9, 7].sort((a, b) => a - b); return r; }
function fib(n) { return n < 2 ? n : fib(n - 1) + fib(n - 2); }
class Enemy { hurt(n) { spin(n); } }
const enemy = new Enemy();
for (let k = 0; k < 150; k++) {
  timed('heavy', () => heavy(20000)); timed('callsLeaf', () => callsLeaf(20000)); timed('garbage', () => garbage(5000)); timed('sums', () => sums(20000));
  timed('joins', () => joins(5000)); timed('sorts', () => sorts(500)); timed('fib', () => fib(16)); timed('hurt', () => enemy.hurt(1));
}
JSON.stringify(times);"""
printed, table, profile, text = run(SPEED)
times = json.loads(printed)
for name, ms in times.items():
    # On IL2CPP sums loses up to a quarter to garbage, which runs before it: ../Profiler.md.
    near("total of " + name, table[name]["total"], ms, 0.35 if name == "sums" else 0.25)
near("C# has a line of its own", table["spin"]["self"], times["hurt"])
check("and is C#", table["spin"]["place"] == "C#" and table["Math.clz32"]["place"] == "C#", table)
check("a function without a loop is there", table["leaf"]["self"] > 0.1 * times["callsLeaf"], table["leaf"])
check("the place", table["heavy"]["place"] == "main.ts:4", table["heavy"])
check("a method that only calls", table["hurt"]["self"] < 0.1 * times["hurt"], table["hurt"])
all_kb = sum(f["kb"] for f in table.values())
check("the garbage", table["garbage"]["kb"] > 0.75 * all_kb and table["heavy"]["kb"] == 0, {k: v["kb"] for k, v in table.items()})

# ---- the file for Chrome and VS Code ----

nodes = {n["id"]: n for n in profile["nodes"]}
check("a delta for each sample", len(profile["samples"]) == len(profile["timeDeltas"]) > 100, len(profile["samples"]))
check("a start that Chrome takes", profile["startTime"] > 0)
check("no time goes back", min(profile["timeDeltas"]) >= 0, min(profile["timeDeltas"]))
check("samples and children are nodes", set(profile["samples"]) <= set(nodes) and all(c in nodes for n in nodes.values() for c in n.get("children", [])))
check("one tree", collections.Counter(c for n in nodes.values() for c in n.get("children", [])).most_common(1)[0][1] == 1 and sum(len(n.get("children", [])) for n in nodes.values()) == len(nodes) - 1)
at, took = 0, collections.Counter()
starts, t = [], 0
for d in profile["timeDeltas"]:
    t += d
    starts.append(t)
for k, i in enumerate(profile["samples"]):
    took[nodes[i]["callFrame"]["functionName"]] += ((starts + [profile["endTime"] - profile["startTime"]])[k + 1] - starts[k]) / 1000
near("the same time as in the table", took["heavy"], table["heavy"]["self"], 0.02, 1)
heavy = next(n for n in nodes.values() if n["callFrame"]["functionName"] == "heavy")
check("its place", (heavy["callFrame"]["lineNumber"], heavy["callFrame"]["url"]) == (3, "file://" + JS), heavy["callFrame"])
check("ticks of lines", sum(x["ticks"] for x in heavy["positionTicks"]) >= 0.9 * heavy["hitCount"], heavy)

# ---- lines ----

printed, table, profile, text = run("""function f(n: number) {
  let s = 0;
  for (let i = 0; i < n; i++) {
    s += i;
    s += i * 1 + i * 2 + i * 3 + i * 4 + i * 5 + i * 6 + i * 7 + i * 8;
    s += i;
  }
  return s;
}
f(5000000)""")
lines = table["f"].get("lines", {})
check("the line with most of the work", max(lines, key=lines.get) == 5 and lines[5] > 0.5 * table["f"]["self"], lines)

# ---- a recursion counts once, the engine's own limits stand, and errors go through ----

printed, table, profile, text = run("function a(n) { let s = 0; for (let i = 0; i < 100; i++) s += i; return n > 0 ? a(n - 1) : s; } for (let k = 0; k < 300; k++) a(1000); 1")
whole = float(re.search(r"([\d.]+) ms in scripts", text)[1])
check("a recursion", 0.8 * whole < table["a"]["total"] <= 1.01 * whole, (table["a"], whole))
printed, *_ = run("while (true) { }", "300")
check("the time limit", "time limit" in printed, printed)
printed, table, profile, text = run("const all = []; while (true) all.push({ a: 1 });", "20000", "30000000")
check("the memory limit", "out of memory" in printed, printed)
printed, table, profile, text = run("let o, n = 0; for (let i = 0; i < 1000000; i++) { o = { x: i }; n++; } n", "20000", "10000000")
check("garbage is not memory", printed == "1000000", printed)
printed, *_ = run("function f() { return f() + 1; } let n = 0; for (let k = 0; k < 20; k++) try { f(); } catch (e) { n++; } n")
check("errors", printed == "20", printed)
printed, table, profile, text = run("async function w(k) { let s = 0; for (let i = 0; i < 1e5; i++) s += i; await null; for (let i = 0; i < 1e5; i++) s += i; return s; } for (let k = 0; k < 50; k++) w(k); function* g() { for (let i = 0; i < 1e6; i++) yield i; } let n = 0; for (const x of g()) n++; n")
check("async functions and generators", printed == "1000000" and table["w"]["self"] > 5 and "g" in table, table)
printed, table, profile, text = run(SPEED, JS_PROFILE_COUNT="1")
check("without a thread", table["heavy"]["self"] > 0 and table["leaf"]["self"] > 0, table)

# Functions with samples and no time: the clock of IL2CPP has steps of 100 ns, and each of these arrays is a sample of garbage.
run("".join(f"function big{k}() {{ return new Array(40000).fill(0); }} big{k}();" for k in range(300)))

print(f"profiler: {count} checks, " + ("some failed" if bad else "all as expected"))
sys.exit(bad)
