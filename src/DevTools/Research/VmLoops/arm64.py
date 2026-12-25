#!/usr/bin/env python3
"""What one method of an IL2CPP program for ARM64 does per iteration of a small loop, counted under qemu on any machine.

    arm64.py CROSS_ROOT APP METHOD LOOP...    (loops: the functions in arm64.lua)

CROSS_ROOT and APP: UnityLocal/README.md, "IL2CPP for ARM64", with this folder's Program.cs as the program; build it with and
without INCREMENTAL. REGISTER_VM and LUA_VERSION as in README.md. Prints for the method, such as Processor_RegisterLoop, without
what it calls: instructions, reads and writes of the stack, other memory accesses. SHOW=1 lists the code that ran.
Runs 3,000 and 1,000 iterations and takes the difference. A number that is not whole means a disturbed run: repeat it.
"""
import collections
import ctypes
import os
import re
import subprocess
import sys
import tempfile

root, app, method = sys.argv[1], os.path.abspath(sys.argv[2]), sys.argv[3]
qemu = [root + "/usr/bin/qemu-aarch64", "-L", root + "/usr/aarch64-linux-gnu"]
lua = os.path.join(os.path.dirname(os.path.abspath(__file__)), "arm64.lua")
ctypes.CDLL(None).personality(0x0040000)  # no random addresses, here and in the children


def out(*command):
    return subprocess.run(command, capture_output=True, text=True, check=True).stdout


def run(options, loop, n):
    with tempfile.NamedTemporaryFile("r") as log:
        subprocess.run(qemu + options + ["-D", log.name, app, "time", lua, loop, str(n), "1"], cwd=os.path.dirname(app),
                       stdout=subprocess.DEVNULL, check=True)
        yield from log


symbols = [l.split() for l in out("nm", "-n", app).split("\n") if len(l.split()) == 3]
start = next(int(s[0], 16) for s in symbols if re.fullmatch(method + "_m[0-9A-F]{40}", s[2]))
end = next(int(s[0], 16) for s in symbols if int(s[0], 16) > start)
code = {}
for line in out("llvm-objdump-18", "-d", "--no-show-raw-insn", "--start-address=%d" % start, "--stop-address=%d" % end, app).split("\n"):
    m = re.match(r"\s*([0-9a-f]+):\s+(\S+)\s*(.*)", line)
    if m:
        code[int(m[1], 16)] = (m[2], re.sub(r"_m[0-9A-F]{40}", "", m[3]))

segment = next(int(l.split()[2], 16) for l in out("readelf", "-lW", app).split("\n") if "LOAD" in l and "R E" in l)
base = next(int(l.split()[1], 16) for l in run(["-d", "page"], "empty", 1) if l.startswith("start_code")) - segment


def count(loop, n):
    window = "0x%x..0x%x" % (base + start, base + end - 1)
    found = (re.search(r"\[[0-9a-f]+/([0-9a-f]+)/", l) for l in run(["-one-insn-per-tb", "-d", "exec,nochain", "-dfilter", window], loop, n))
    return collections.Counter(int(m[1], 16) - base for m in found if m)


print("%-10s %12s %11s %12s %12s" % ("", "instructions", "stack reads", "stack writes", "other memory"))
for loop in sys.argv[4:]:
    few, many = count(loop, 1000), count(loop, 3000)
    each = {a: (many[a] - few[a]) / 2000 for a in sorted(many) if many[a] - few[a] > 200}
    stack = {a for a in each if "[sp" in code[a][1] or "[x29" in code[a][1]}
    kind = {a: code[a][0][:2] for a in each}
    print("%-10s %12.1f %11.1f %12.1f %12.1f" % (
        loop, sum(each.values()), sum(each[a] for a in stack if kind[a] == "ld"), sum(each[a] for a in stack if kind[a] == "st"),
        sum(each[a] for a in each if a not in stack and kind[a] in ("ld", "st"))))
    if os.environ.get("SHOW"):
        for a in each:
            print("  %5.1f %x %s %s" % (each[a], a, *code[a]))
