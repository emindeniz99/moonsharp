#!/usr/bin/env python3
"""ARM64 instructions per operation of the nine games of ops.lua, in the register loop and the small methods it calls.

    arm64_games.py CROSS_ROOT APP...    (as for arm64.py; the first program is what the others are compared with)

Counts METHODS below, also the copies that il2cpp makes of a method with AggressiveInlining (NAME_inline): that attribute is only a
hint to clang, which calls the copy when it is large. What the methods call otherwise, such as string functions, is not counted.
About 2.5 minutes for each program on 4 cores.
"""
import bisect
import collections
import ctypes
import math
import os
import re
import subprocess
import sys
import tempfile
from multiprocessing import Pool

METHODS = re.compile(r"(Processor_(RegisterLoop|SavePc)|FieldCache_(TryGet|Find|CompareText|Follow|TrySetCached)|Upvalue_get_Slot"
                     r"|Table_(TryGetArrayValue|TrySetArrayValue|TryGetEntry|TrySetEntry|ReadEntry|WriteEntry|get_Length)|CallStack_(Push|RemoveRegisterCall)"
                     r"|ValueStack_Push(Copy|Copies)|LuaValue_Replace)_m[0-9A-F]{40}|Il2CppCodeGenWriteBarrierPPv")
GAMES = {"entities": 6, "vectors": 100, "particles": 6, "path": 2, "events": 100, "inventory": 10, "results": 100, "behaviour": 100, "parse": 16}
root = sys.argv[1]
qemu = [root + "/usr/bin/qemu-aarch64", "-L", root + "/usr/aarch64-linux-gnu"]
ctypes.CDLL(None).personality(0x0040000)  # no random addresses, here and in the children
environment = dict(os.environ, LUA_VERSION="5.5", REGISTER_VM="1")


def out(*command):
    return subprocess.run(command, capture_output=True, text=True, check=True).stdout


def layout(app, lua):
    """The functions of a program, sorted, and where qemu loads it."""
    symbols = sorted((int(l.split()[0], 16), l.split()[2]) for l in out("nm", app).split("\n") if len(l.split()) == 3 and l.split()[1] in "tTwW")
    segment = next(int(l.split()[2], 16) for l in out("readelf", "-lW", app).split("\n") if "LOAD" in l and "R E" in l)
    with tempfile.NamedTemporaryFile("r") as log:
        subprocess.run(qemu + ["-d", "page", "-D", log.name, app, "time", lua, "none", "1", "1"], cwd=os.path.dirname(app), env=environment,
                       stdout=subprocess.DEVNULL, check=True)
        return symbols, next(int(l.split()[1], 16) for l in log if l.startswith("start_code")) - segment


def run(app, lua, symbols, base, game, n):
    windows = ",".join("0x%x+0x%x" % (base + a, symbols[i + 1][0] - a) for i, (a, name) in enumerate(symbols) if METHODS.search(name))
    starts, ran = [a for a, _ in symbols], collections.Counter()
    while not ran:  # nothing when qemu had to load the program elsewhere
        reader, writer = os.pipe()
        child = subprocess.Popen(qemu + ["-one-insn-per-tb", "-d", "exec,nochain", "-dfilter", windows, "-D", "/dev/fd/%d" % writer, app, "time", lua,
                                         "game_" + game, str(n), "1"], cwd=os.path.dirname(app), env=environment, stdout=subprocess.DEVNULL, pass_fds=(writer,))
        os.close(writer)
        with os.fdopen(reader, errors="replace") as log:
            for line in log:
                if line.startswith("Trace"):
                    ran[line.split("/", 2)[1]] += 1
        if child.wait():
            sys.exit("%s: game_%s ended with %d" % (app, game, child.returncode))
    loop = total = 0
    for address, times in ran.items():
        total += times
        loop += times if "Processor_RegisterLoop_m" in symbols[bisect.bisect_right(starts, int(address, 16) - base) - 1][1] else 0
    return total, loop


def game(work):
    *program, name = work
    few, many = (run(*program, name, n) for n in (GAMES[name], 3 * GAMES[name]))
    return [(b - a) / 2 / (2 * GAMES[name]) for a, b in zip(few, many)]  # the script runs each game twice


if __name__ == "__main__":
    source = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "ops.lua")).read()
    with tempfile.NamedTemporaryFile("w", suffix=".lua") as script, Pool() as pool:
        script.write(source[:source.index("for _,c in ipairs(cases) do")]
                     + "for _,c in ipairs(cases) do if c[1]==arg[1] then for _=1,2 do c[3](math.floor(arg[2])) end end end\n")
        script.flush()
        first = None
        for app in map(os.path.abspath, sys.argv[2:]):
            symbols, base = layout(app, script.name)
            counts = pool.map(game, [(app, script.name, symbols, base, name) for name in GAMES], 1)
            first = first or counts
            print("%s\n%-10s %14s %6s %14s %6s" % (app, "", "with callees", "", "loop alone", ""))
            for name, (total, loop), (total1, loop1) in zip(GAMES, counts, first):
                print("%-10s %14.0f %6.3f %14.0f %6.3f" % (name, total, total / total1, loop, loop / loop1))
            print("geomean %21.4f" % math.exp(sum(math.log(c[0] / f[0]) for c, f in zip(counts, first)) / len(GAMES)))
