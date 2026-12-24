#!/usr/bin/env python3
"""Every case of StackReserve on every stack size, one process each: how much of the stack stayed untouched.

sweep.py [--sizes 256,512,1024,1536] [--mode Reflection] [--kind case|leaf] [--jobs N] NAME=COMMAND...
COMMAND starts the program, for example  net10="dotnet bin/Release/net10.0/StackReserve.dll"
"""
import argparse, concurrent.futures, shlex, subprocess, sys

parser = argparse.ArgumentParser()
parser.add_argument("--sizes", default="256,512,1024,1536")
parser.add_argument("--mode", default="LazyOptimized")
parser.add_argument("--kind", default="case")
parser.add_argument("--jobs", type=int, default=4)
parser.add_argument("--timeout", type=int, default=60)
parser.add_argument("sides", nargs="+")
a = parser.parse_args()
sizes = a.sizes.split(",")
sides = [s.split("=", 1) for s in a.sides]


def run(command, *args):
    try:
        p = subprocess.run(shlex.split(command) + list(args), capture_output=True, text=True, timeout=a.timeout)
    except subprocess.TimeoutExpired:
        return "TIME", ""
    if p.returncode != 0 or "\t" not in p.stdout:
        return "DIED", (p.stderr or p.stdout).strip().split("\n")[0]
    untouched, _, text = p.stdout.rstrip("\n").split("\t", 2)
    return untouched, text


names = [l.split("\t")[1] for l in subprocess.run(shlex.split(sides[0][1]), capture_output=True, text=True).stdout.splitlines()
         if l.startswith(a.kind + "\t")]
with concurrent.futures.ThreadPoolExecutor(a.jobs) as pool:
    jobs = {(n, side, size): pool.submit(run, command, a.kind, n, size, a.mode) for n in names for side, command in sides for size in sizes}
print("| KB of the stack never written | " + " | ".join(f"{side}, {size} KB" for side, _ in sides for size in sizes) + " |")
print("|---|" + "--:|" * (len(sides) * len(sizes)))
bad = 0
for n in names:
    row = [jobs[n, side, size].result() for side, _ in sides for size in sizes]
    bad += sum(r[0] in ("DIED", "TIME") for r in row)
    print(f"| {n} | " + " | ".join(r[0] for r in row) + " |")
    texts = {r[1] for r in row if not r[1].endswith("C stack overflow") and (a.kind == "case" or 'returned "ok"' not in r[1])}
    for t in sorted(texts):
        print(f"    {n}: {t[:110]}", file=sys.stderr)
print(f"{bad} processes ended or hung", file=sys.stderr)
sys.exit(bad != 0)
