# compare.py FOLDER NODE OURS [LINES]: the places and names in the stacks that Node and the engine printed for the programs of random.cjs in FOLDER. The messages can differ: only V8 has some of them.
import re, sys, os
folder, lines = os.path.abspath(sys.argv[1]), int(sys.argv[4]) if len(sys.argv) > 4 else 12
def read(path, node):
    programs, name = {}, None
    for line in open(path, encoding="utf-8", errors="replace").read().split("\n"):
        if line.startswith("== "): name = line[3:]; programs[name] = []; continue
        if name is None: continue
        if not re.match(r"    at ", line):
            if line == "fine" or line.startswith(("UNCAUGHT", "Uncaught")): programs[name].append(line)
            elif re.match(r"\w*Error", line): programs[name].append("error")
            continue
        if "node:internal" in line: continue
        line = line.strip().replace("file://", "")
        if node: line = line.replace(folder + "/" + name.split("/")[0] + "/", "")
        else: line = re.sub(r"(^at |\()(\.\./)*(src/|(?=[\w.]+\.m?js:))", lambda m: m[1] + (m[3] or name.split("/")[1] + "/"), line)
        line = re.sub(r"^at (?:<anonymous> )?\(?([^()]*:\d+:\d+)\)?$", r"at \1", line)
        line = re.sub(r"^at \S+\.(?=\S+ \()", "at ", line) # the class: Node says Function for a static method, and the short name where the engine knows the long one
        programs[name].append(line)
    return programs
def declared(program, frame):
    m = re.match(r"at (?:new )?(\S+) \((src/.*):(\d+):\d+\)$", frame)
    if not m: return False
    lines = open(os.path.join(folder, program, m[2]), encoding="utf-8").read().split("\n")[:int(m[3])]
    return any(m[1] == n and text in "\n".join(lines[-6:]) for n, text in (("inner", "const inner = "), ("local", "function local("))) or m[1] == next((d[1] for line in reversed(lines) if (d := re.match(r"(?:export )?(?:function|const|class) ([^\s(]+)", line))), None)
a, b = read(sys.argv[2], True), read(sys.argv[3], False)
frames = other = better = 0
for name in a:
    one, two = a[name], b.get(name, [])
    frames += len(one)
    # Only names differ, and ours is that of the declaration in the source around the place: Node often has that of a parameter for a function without a name of its own, and in the last of
    # 10 calls it does not look at the map at all. Or we have none where Node has that of a parameter.
    if len(one) == len(two):
        fits = lambda x, y: x != y and x.split(" (")[-1] == y.split(" (")[-1] and declared(name.split("/")[0], y) or re.sub(r"^at (part|value|each) \((.*)\)$", r"at \2", x) == y
        better += sum(x != y and fits(x, y) for x, y in zip(one, two))
        one = [y if fits(x, y) else x for x, y in zip(one, two)]
    if one != two:
        other += 1
        if other <= lines:
            k = next((k for k in range(min(len(one), len(two))) if one[k] != two[k]), min(len(one), len(two)))
            print(name, "line", k, "\n  Node ", *one[max(0, k - 1):k + 2], sep="\n    "); print("  ours ", *two[max(0, k - 1):k + 2], sep="\n    ")
print(f"{len(a)} scripts, {frames} lines, {better} names are better than those of Node, {other} scripts differ")
sys.exit(1 if other or not frames else 0)
