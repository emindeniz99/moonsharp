#!/usr/bin/env python3
"""noise.py FILE FILE: two runs of one build. Prints how far apart they are and ends with 1 above 5%."""
import statistics as st
import sys

a, b = ({p[0]: float(p[1]) for p in (l.rstrip("\n").split("\t") for l in open(f)) if len(p) >= 3} for f in sys.argv[1:3])
both = [k for k in a if k in b]
if not both or len(a) != len(b):
    sys.exit("no pair to compare")
r = st.geometric_mean([b[k] / a[k] for k in both])
print("A/A %.3f (worst loop %.2f)" % (r, max((b[k] / a[k] for k in both), key=lambda x: abs(x - 1))))
sys.exit(0 if 1 / 1.05 <= r <= 1.05 else 1)
