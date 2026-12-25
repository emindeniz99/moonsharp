#!/usr/bin/env python3
"""table.py <counts.tsv>: the output of known.dll as tables, the nine games one by one."""
import sys, collections

NUMERIC = "empty_loop int_math float_math function_call fib_recursive numeric_loop nbody".split()
rows = [l.rstrip("\n").split("\t") for l in open(sys.argv[1])]
data = collections.OrderedDict()
for name, kind, *numbers in rows:
    data.setdefault(name, {})[kind] = [int(x) for x in numbers]  # all, runs, both, constant, one, ints, floats, mixed, other

games = [n for n in data if n.startswith("game_")]
rest = [n for n in data if n not in games and n not in NUMERIC]
KINDS = ["arithmetic", "< and <=", "==", "store", "Move", "key read"]


def line(label, names, kind):
    """Shares are the mean of the programs, each with the same weight, and in the last row of a group the sum of their counts."""
    have = [data[n][kind] for n in names if kind in data[n]]
    every = sum(max(v[0] for v in data[n].values()) for n in names if data[n])
    total = [sum(v[k] for v in have) for k in range(9)] if have else [0] * 9
    runs = total[1] or 1
    print("%-18s %-10s %9d %6.1f%% | %5.1f%% %5.1f%% %5.1f%% | %5.1f%% %5.1f%% %5.1f%% %5.1f%%" % (
        label, kind, total[1], 100.0 * total[1] / (every or 1), *(100.0 * x / runs for x in total[2:])))


print("%-18s %-10s %9s %7s | %6s %6s %6s | %6s %6s %6s %6s" % ("", "", "runs", "of all", "both", "const", "one", "int", "float", "mixed", "other"))
for n in games + [x for x in NUMERIC if x in data]:
    for k in KINDS[:2]:
        if k in data[n]:
            line(n, [n], k)
print()
for label, names in (("nine games", games), ("numeric loops", NUMERIC), ("other loops", rest)):
    for k in KINDS:
        line(label, [n for n in names if n in data], k)
for k in KINDS[:2]:
    shares = [100.0 * data[n][k][2] / data[n][k][1] for n in games if k in data[n]]
    print("%s: mean of the games, each with the same weight: both certain %.1f%%" % (k, sum(shares) / len(shares)))
