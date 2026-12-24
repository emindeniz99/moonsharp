"""compare.py <lua.txt> <moonsharp.txt> [filter] [examples]: groups the differences of two outputs of calls.lua."""
import collections, re, sys

KEY = re.compile(r"(.*\) \w+) ")
POSITION = re.compile(r"^ERR (\S+:\d+: )?")


def read(path):
    lines = open(path, encoding="utf8", errors="replace").read().split("\n")
    return {m.group(1): line[m.end():] for line in lines for m in [KEY.match(line)] if m}


def text(s):  # Lua names a function as the script reached it: 'math.sin' or '?' where MoonSharp has 'sin'
    return re.sub(r"to '[^']*'", "to 'FN'", s.replace("-nan", "nan"))


def kind(x, y):
    a, b = POSITION.match(x), POSITION.match(y)
    if a and b and x[a.end():] == y[b.end():]:
        return "position " + ("extra" if b.group(1) and not a.group(1) else "missing" if a.group(1) and not b.group(1) else "other")
    return "only MoonSharp fails" if x == "ok" else "only Lua fails" if y == "ok" else "text"


lua, ms = read(sys.argv[1]), read(sys.argv[2])
wanted = sys.argv[3] if len(sys.argv) > 3 else ""
examples = int(sys.argv[4]) if len(sys.argv) > 4 else 1
groups = collections.defaultdict(list)
for key, x in lua.items():
    x, y = text(x), text(ms.get(key, "missing"))
    if x != y:
        function, way = key.split("(")[0], key.rsplit(" ", 1)[1]
        groups[kind(x, y), function, way].append((key, x, y))
print(f"{len(lua)} calls, {sum(map(len, groups.values()))} different")
totals = collections.Counter()
for (k, _, _), cases in groups.items():
    totals[k] += len(cases)
for k, n in totals.most_common():
    print(f"  {k}: {n}")
for name, cases in sorted(groups.items()):
    if wanted in " ".join(name):
        print("--", *name, len(cases))
        for key, x, y in cases[:examples]:
            print(f"    {key}\n        Lua       {x[:150]}\n        MoonSharp {y[:150]}")
