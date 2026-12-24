#!/usr/bin/env python3
"""create-table.py FOLDER...: the medians of `app create` in the files of il2cpp-rounds.sh or net-rounds.sh, one line per column."""
import glob
import statistics as st
import sys

data = {}
for folder in sys.argv[1:]:
    for f in glob.glob(folder + "/*.*"):
        for line in open(f):
            p = line.split()
            if len(p) == 2 and p[0] in ("first_state_ms", "next_state_us", "state_bytes"):
                data.setdefault(f.rsplit("/", 1)[1].split(".")[0], {}).setdefault(p[0], []).append(float(p[1]))
for col in sorted(data):
    print(col, {k: (st.median(v), min(v), len(v)) for k, v in data[col].items()})
