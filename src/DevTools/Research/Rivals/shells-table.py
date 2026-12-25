#!/usr/bin/env python3
"""shells-table.py FOLDER: the best time of each game per column of shells.sh, and its ratio to "ours"."""
import math, pathlib, sys
best = {}
for file in pathlib.Path(sys.argv[1]).iterdir():
    for line in file.read_text().splitlines():
        cells = line.split("\t")
        if cells[0].startswith("game_"):
            column = best.setdefault(file.stem, {})
            column[cells[0]] = min(float(cells[1]), column.get(cells[0], math.inf))
names = ["ours"] + sorted(set(best) - {"ours"})
print("| Game | " + " | ".join(names) + " |\n|---|" + "---:|" * len(names))
for game in best["ours"]:
    print("| `%s` | " % game + " | ".join("%.4g (%.2f)" % (best[n][game], best[n][game] / best["ours"][game]) for n in names) + " |")
print("| geometric mean | " + " | ".join("%.2f" % math.exp(sum(math.log(v / best["ours"][g]) for g, v in best[n].items()) / len(best[n])) for n in names) + " |")
