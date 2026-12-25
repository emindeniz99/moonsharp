#!/usr/bin/env python3
"""originals-table.py FOLDER [COLUMN=TITLE...]: the Markdown tables of what `originals.sh run` or `javascript.sh run` wrote.

A cell is the best time of all rounds per link order, then the geometric mean of the four orders, in ns per step; in brackets the
ratio to the first column. "-": this engine did not run it.
"""
import glob
import statistics as st
import sys

COLUMNS = [("ours55", "ours, Lua 5.5"), ("ours52", "ours, Lua 5.2"), ("ms200", "MoonSharp 2.0.0"), ("ms200refl", "2.0.0, `Reflection`"),
           ("msmaster", "MoonSharp master"),
           ("luacs", "Lua-CSharp 0.5.8"), ("again", "ours, Lua 5.5, again")]
if len(sys.argv) > 2:
    COLUMNS = [tuple(a.split("=", 1)) for a in sys.argv[2:]]
data, loops = {}, []
for column, _ in COLUMNS:
    for f in glob.glob("%s/%s.*[0-9]" % (sys.argv[1], column)):
        for line in open(f, errors="replace"):
            p = line.rstrip("\n").split("\t")
            if len(p) == 3:
                if p[0] not in loops:
                    loops.append(p[0])
                data.setdefault((p[0], column), {}).setdefault(f[-1], []).append(float(p[1]))
value = {k: st.geometric_mean([min(v) for v in d.values()]) for k, d in data.items()}


def show(loop, column):
    v = value.get((loop, column))
    if v is None:
        return "-"
    return ("%.0f" if v >= 100 else "%.1f") % v + ("" if column == COLUMNS[0][0] or (loop, COLUMNS[0][0]) not in value else " (%.2f)" % (v / value[loop, COLUMNS[0][0]]))


def table(title, names):
    if not names:
        return
    shown = [c for c in COLUMNS if any((n, c[0]) in value for n in names)]
    print("| %s | " % title + " | ".join(t for _, t in shown) + " |\n|---|" + "---:|" * len(shown))
    for loop in names:
        print("| `%s` | " % loop + " | ".join(show(loop, c) for c, _ in shown) + " |")
    if len(names) > 1:
        cells = []
        for c, _ in shown:
            r = [value[n, c] / value[n, COLUMNS[0][0]] for n in names if (n, c) in value and (n, COLUMNS[0][0]) in value]
            cells.append("%.2f%s" % (st.geometric_mean(r), "" if len(r) == sum((n, COLUMNS[0][0]) in value for n in names) else " (of %d)" % len(r)) if r else "-")
        print("| **geometric mean of the ratios** | " + " | ".join("**%s**" % c for c in cells) + " |")
    print()


table("Game", [n for n in loops if n.startswith("game_")])
table("Load", [n for n in loops if n.startswith("load_")])
table("Call", [n for n in loops if not n.startswith(("game_", "load_"))])
