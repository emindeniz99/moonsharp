#!/usr/bin/env python3
"""ceiling.py <strict-5.5.tsv> <count.sh output> <scale>: the most that known numbers can take off each game, in machine instructions.
tests: 8 for each instruction with both operands certain. any: 8 also with only one of them certain, a constant included, and for a certain
key of a table read. free: as if each arithmetic instruction with certain operands (60 machine instructions) were not there at all."""
import sys, re, os
runs = {}
for l in open(sys.argv[1]):
    name, kind, *v = l.rstrip("\n").split("\t")
    runs.setdefault(name, {})[kind] = [int(x) for x in v]
ops = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../VmLoops/ops.lua")).read()
times = {n: max(1, int(int(k) * float(sys.argv[3]))) for n, k in re.findall(r'case\("(game_\w+)", (\d+)', ops)}
sums = [0.0] * 3
games = 0
print("%-16s %12s %8s %8s %8s" % ("", "instructions", "tests", "any", "free"))
for l in open(sys.argv[2]):
    name, per = l.split()[:2]
    if name not in times:
        continue
    total, r = float(per) * times[name], runs[name]
    both = sum(r[k][2] for k in ("arithmetic", "< and <=") if k in r)
    some = sum(sum(r[k][2:5]) for k in ("arithmetic", "< and <=", "key read") if k in r)
    share = [100 * 8 * both / total, 100 * 8 * some / total, 100 * 60 * both / total]
    sums = [a + b for a, b in zip(sums, share)]
    games += 1
    print("%-16s %12d %7.2f%% %7.2f%% %7.2f%%" % (name, total, *share))
print("%-16s %12s %7.2f%% %7.2f%% %7.2f%%" % ("mean of %d" % games, "", *(s / games for s in sums)))
