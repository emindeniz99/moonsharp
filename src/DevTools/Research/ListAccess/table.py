#!/usr/bin/env python3
"""table.py <label> <file ..>: the counts of ListAccess, the share of all instructions and of the reads or writes. The mean gives each program
the same weight."""
import sys, collections
rows = collections.defaultdict(collections.Counter)
for f in sys.argv[2:]:
    for l in open(f):
        name, what, n = l.rstrip("\n").split("\t")
        rows[name][what] += int(n)
total = sum(rows.values(), collections.Counter())
names = [w for w in dict.fromkeys(w for r in rows.values() for w in r) if w != "instructions"]
print("%-36s %12s %8s %8s %9s" % (sys.argv[1], "count", "of all", "mean", "of kind"))
for w in names:
    kind = w.split(":")[0]
    of = sum(n for k, n in total.items() if k.startswith(kind + ":") and "any kind" not in k) if ":" in w else 0
    mean = sum(100.0 * r[w] / r["instructions"] for r in rows.values() if r["instructions"]) / len(rows)
    if total[w]:
        print("%-36s %12d %7.2f%% %7.2f%% %8s" % (w, total[w], 100.0 * total[w] / total["instructions"], mean, "%.1f%%" % (100.0 * total[w] / of) if of else ""))
