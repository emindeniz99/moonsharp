#!/usr/bin/env python3
"""shrink.py PROGRAM SEED K [SECONDS] [KIND]: makes the function K of `fuzz.py mixed 1000 SEED` smaller for as long as Node and the engine still differ, and prints it with both lines."""
import json, re, subprocess, sys, tempfile, threading, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
NODE = "process.on('unhandledRejection', () => 0); const v = require('vm').runInThisContext(require('fs').readFileSync(process.argv[1], 'utf8')); setTimeout(() => console.log(v()), 100);"
program, seed, k, most = sys.argv[1], sys.argv[2], int(sys.argv[3]), float(sys.argv[4]) if len(sys.argv) > 4 else 60
lines = subprocess.run([sys.executable, "-B", HERE / "fuzz.py", "mixed", "1000", seed], capture_output=True, text=True, check=True).stdout.split("\n")
at = [i for i, l in enumerate(lines) if l.startswith("add(")]
head, tail, text = lines[:at[0]], lines[at[-1] + 1:], json.loads(lines[at[k]][4:-2])
folder = tempfile.TemporaryDirectory(prefix="shrink-")


def cuts(t):
    """pieces that can go: balanced stretches between separators"""
    stack, pairs = [], {}
    i, quote = 0, None
    marks = []
    while i < len(t):
        c = t[i]
        if quote:
            if c == '\\': i += 1
            elif c == quote: quote = None
        elif c in '"\'`': quote = c
        elif c in '([{': stack.append(i)
        elif c in ')]}':
            if stack: pairs[stack.pop()] = i
        i += 1
    out = []
    for a, b in pairs.items():
        out.append((a + 1, b, ''))
        inner = t[a + 1:b]
        out.append((a, b + 1, inner))  # without the brackets
        if t[a] in '([': out.append((a, b + 1, '1')); out.append((a, b + 1, '[]'))
        # the parts of it
        depth, start, q = 0, a + 1, None
        for j in range(a + 1, b + 1):
            c = t[j]
            if q: q = None if c == q and t[j - 1] != '\\' else q; continue
            if c in '"\'`': q = c
            elif c in '([{': depth += 1
            elif c in ')]}' and j < b: depth -= 1
            if depth == 0 and (c in ';,}' or j == b):
                e = j + 1 if c in ';,}' and j < b else j
                if e > start: out.append((start, e, ''))
                start = e
    for m in re.finditer(r'\w[\w.]*(\([^()]*\))?|\s[-+*/%&|^<>=!?:]+\s', t): out.append((m.start(), m.end(), '')); out.append((m.start(), m.end(), '1'))
    return sorted({x for x in out if x[1] - x[0] > len(x[2]) and t[x[0]:x[1]].strip().rstrip(';') not in ('tick', 'tick()')}, key=lambda x: x[0] - x[1] + len(x[2]))


def both(t):
    """The line of Node and that of the engine; None for one that does not end soon."""
    file = Path(folder.name) / f"{threading.get_ident()}.js"
    file.write_text("\n".join(head + [f"add({json.dumps(t)});"] + tail))
    said = []
    for command in (["node", "--no-warnings", "-e", NODE, file], [program, "run", file]):
        try:
            all = subprocess.run(command, capture_output=True, timeout=3, text=True, errors="replace").stdout.split("\n")
            said.append(next((l for l in all if not l.startswith("unhandled: ")), None))
        except subprocess.TimeoutExpired:
            said.append(None)
    return said


def differ(t):
    node, ours = both(t)
    return node is not None and ours is not None and node != ours and "refused" not in node


start, seen, going = time.time(), set(), True
with ThreadPoolExecutor(4) as pool:
    if "refused" not in (both(text)[0] or "") and not differ(text):
        sys.exit("they say the same when it runs alone")
    while going and time.time() - start < most:
        going = False
        all = [t for t in dict.fromkeys(text[:a] + w + text[b:] for a, b, w in cuts(text)) if t not in seen]
        for i in range(0, len(all), 8):
            part = all[i:i + 8]
            seen.update(part)
            good = [t for t, d in zip(part, pool.map(differ, part)) if d]
            if good:
                text, going = min(good, key=len), True
            if good or time.time() - start > most:
                break
print(text, *(f"{who}: {line}"[:600] for who, line in zip(("Node", "ours"), both(text))), sep="\n")
