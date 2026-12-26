#!/usr/bin/env python3
"""debugger-forms.py OUT PROGRAM...: stops in debugger-forms.js, whose lines use the instructions that do much at once ([a, b] = .., push, Math.max ..), in every way: steps, breakpoints,
conditions and errors. OUT gets a line for each stop: the reason, the place of each function on the stack, and the variables that are others than at the last stop. Two engines must write the same; `debugger-forms.txt` is of the
one that had none of these instructions."""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT, sys.argv[1:] = sys.argv[1], sys.argv[2:]
source = open(os.path.join(HERE, "debugger.py")).read()
exec(source[:source.index("# ----------------------------------------------------------------")])  # its Client and Script
TEXT = open(os.path.join(HERE, "debugger-forms.js")).read()
LINES = TEXT.split("\n")
out = open(OUT, "w")
MOST = 6000
last = {}


def stop(c, m, looks=()):
    frames = c.frames()
    text = m["body"]["reason"] + (" " + m["body"].get("text", "").split("\n")[0] if m["body"]["reason"] == "exception" else "") + " " + " < ".join(f"{f['name']}:{f['line']}:{f['column']}" for f in frames)
    if frames[0]["name"] != "(main.js)":
        now = {k: v for k, v in c.values().items() if k != "this"}
        text += " | " + ", ".join(f"{k}={v}" for k, v in now.items() if last.get(k) != v) + "".join(f", no {k}" for k in last if k not in now)
        last.clear()
        last.update(now)
    return text + "".join(f" | {e} -> {c.evaluate(e)}" for e in looks)


def trace(what, commands, lines=(), filters=(), looks=(), first=None):
    """commands: one after the other, again and again."""
    s = Script(TEXT, lines, filters=filters)
    n = 0
    last.clear()
    print("==== " + what, file=out)
    with s as c:
        while n < MOST:
            m = c.events.get(timeout=30)
            if m["event"] == "closed":
                break
            if m["event"] != "stopped":
                continue
            print(stop(c, m, looks), file=out)
            c.get(commands[n % len(commands)], threadId=1)
            n += 1
        else:
            sys.exit(what + ": no end")
        print("---- " + s.end(), file=out)
    return n


stops = trace("every step", ["stepIn"], [2])
stops += trace("over", ["next"], [next(k for k, l in enumerate(LINES) if l.startswith("let out")) + 1])
stops += trace("in and out", ["stepIn", "stepIn", "stepOut", "next"], [2])
stops += trace("all errors", ["continue"], filters=("all",))
stops += trace("a breakpoint at each line", ["continue"], range(1, len(LINES) + 1))
# Conditions that use these instructions themselves, and see the variables of the line.
CONDITIONS = {"list.push(": "Math.max(k, 0) === 1 && [1].push(2) === 2", "sum += ": "sum.length % 2 === 0 || (() => { const [a, b] = [1, 2]; return a > b; })()", "Math.": "'ab'.charCodeAt(1) === 98 && Math.floor(a) === 4",
              "const [": "k & 1", "x = ": "(a & 1) === 1 && [...new Map([[1, 2]])].every(([p, q]) => p < q)", "catch (e)": "e.name.length > 5"}
marked = [{"line": k + 1, "condition": c} for text, c in CONDITIONS.items() for k, l in enumerate(LINES) if text in l]
stops += trace("conditions", ["continue"], sorted(marked, key=lambda b: b["line"]))
LOOKS = ("Math.max(1, 'a'.charCodeAt(0))", "(() => { let s = 0; for (const [i, x] of [4, 5].entries()) s += i * x; return s; })()", "[1, 2].push(3) & 7", "(([a, b]) => a - b)([5, 3])")
stops += trace("looks at each line of the functions", ["continue"], [k + 1 for k, l in enumerate(LINES) if l.startswith("  ") and k % 3 == 0], looks=LOOKS)
out.close()
same = open(OUT).read() == open(os.path.join(HERE, "debugger-forms.txt")).read()
print(f"{stops} stops, " + ("each as expected" if same else "not as debugger-forms.txt has them: diff it with " + OUT))
sys.exit(not same)
