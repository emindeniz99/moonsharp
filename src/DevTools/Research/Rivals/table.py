#!/usr/bin/env python3
"""table.py FOLDER "NAME NAME ..." [median] [bytes]: a Markdown table of the files that net-rounds.sh or il2cpp-rounds.sh wrote.

One column per build, in the order given to the script; "again" is the first build a second time. A cell is the best time of all
runs (with `median`, the median of the runs' medians). For IL2CPP the best is taken per link order, then the geometric mean of the
four orders. The last rows are geometric means of the ratio to the first build. With `bytes`, the third number of a line.
"""
import glob
import statistics as st
import sys

folder, names = sys.argv[1], sys.argv[2].split()
median, want_bytes = "median" in sys.argv, "bytes" in sys.argv
cols = [str(i) for i in range(len(names))] + ["again"]
data = {}  # loop -> column -> order -> values
order_of_loops = []
for f in sorted(glob.glob(folder + "/*.*")):
    col, run = f.rsplit("/", 1)[1].rsplit(".", 1)
    order = run[-1] if len(run) > 1 else "0"
    for line in open(f, errors="replace"):
        p = line.rstrip("\n").split("\t")
        if len(p) < 3 or line.startswith("#"):
            if line.strip() and not line.startswith("#"):
                print("odd line in", f, ":", line[:120].rstrip(), file=sys.stderr)
            continue
        try:
            v = float(p[3] if want_bytes else p[2] if median else p[1])
        except (ValueError, IndexError):
            continue
        if p[0] not in order_of_loops:
            order_of_loops.append(p[0])
        data.setdefault(p[0], {}).setdefault(col, {}).setdefault(order, []).append(v)


def value(loop, col):
    d = data[loop].get(col)
    if not d:
        return None
    if want_bytes:
        return st.median([x for v in d.values() for x in v])
    per_order = [st.median(v) if median else min(v) for v in d.values()]
    return st.geometric_mean(per_order)


def show(v):
    return "-" if v is None else "%.0f" % v if v >= 1000 else "%.1f" % v if v >= 100 else "%.2f" % v if not want_bytes else "%.0f" % v


head = names + ["the first again"]
print("| Program | " + " | ".join(head) + " |\n|---|" + "---:|" * len(head))
for loop in order_of_loops:
    print("| `%s` | " % loop + " | ".join(show(value(loop, c)) for c in cols) + " |")
if not want_bytes:
    for title, pick in (("game programs", lambda n: n.startswith("game_")), ("the others", lambda n: not n.startswith("game_"))):
        loops = [n for n in order_of_loops if pick(n)]
        if not loops:
            continue
        cells = []
        for c in cols:
            r = [value(n, c) / value(n, "0") for n in loops if value(n, c) and value(n, "0")]
            cells.append("%.2f%s" % (st.geometric_mean(r), "" if len(r) == len(loops) else " (%d)" % len(r)) if r else "-")
        print("| **%s, geometric mean of the ratio to the first** | " % title + " | ".join(cells) + " |")
print("\n%d files" % len(glob.glob(folder + "/*.*")), file=sys.stderr)
