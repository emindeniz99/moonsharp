#!/usr/bin/env python3
"""kinds.py <label> <file ..>: how often an operation met one integer and one float, or what else leaves the register loop.
The files have the lines of KnownNumbers.KindsText."""
import sys, collections

GROUPS = [("< and <=", "LtIJ LeIJ"), ("== and ~=", "EqIJ"), ("+ - *", "AddI SubI MulI"), ("/", "DivI"), ("%", "ModI"), ("//", "FloorDivI"), ("^", "PowI"),
          ("bits", "Bits BitNot"), ("unary minus", "Unm"), ("t[k]", "GetTableI"), ("t[k] = v", "SetTableI"), ("numeric for", "ForLoopI")]  # and the starts of loops, below
ops = collections.defaultdict(lambda: [0] * 4)
for f in sys.argv[2:]:
    for l in open(f):
        _, op, *v = l.split()
        ops[op] = [a + int(b) for a, b in zip(ops[op], v)]
total = sum(sum(v) for v in ops.values())
print("%-14s %12s instructions | %8s %8s %8s %8s | of all" % (sys.argv[1], format(total, ","), "ints", "floats", "mixed", "other"))
for name, starts in GROUPS:
    v = [sum(x) for x in zip(*[c for op, c in ops.items() if op.startswith(tuple(starts.split()))])] or [0] * 4
    n = sum(v)
    if n:
        print("%-14s %12s %12s | %7.1f%% %7.1f%% %7.1f%% %7.1f%% | %5.2f%%, mixed %.3f%%" % (
            name, format(n, ","), "", *(100 * x / n for x in v), 100 * n / total, 100 * v[2] / total))
loops = ops["ForPrepI"]
print("%-14s %12s starts of numeric loops: %d integers by 1, %d integers by another step, %d with a float limit, %d of floats" % ("", format(sum(loops), ","), *loops))
