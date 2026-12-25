#!/usr/bin/env python3
"""instruction-map.py arm64|x64 BUILD [LUA_FILE:CASE=OPERATIONS ...]: the machine instructions of each register instruction.

How often each register instruction runs, its most frequent path from one dispatch to the next (in the loop + in called
functions), the mean over all paths, its share of all machine instructions and its write barriers; then the functions that take
the most. Each case has the same weight. Without cases: the nine games of ops.lua.

BUILD is the folder "build" that UnityLocal/unity-il2cpp.sh made of VmLoops' Program.cs with INCREMENTAL=3 and ARCH.
Needs qemu-user, clang and llvm. arm64 also needs CROSS_ROOT, as unity-il2cpp.sh does. JOBS programs at once, default 3; each
needs up to 1 GB in OUT, default BUILD/map. No collections run while it counts.
"""
import array
import bisect
import collections
import concurrent.futures
import os
from pathlib import Path
import re
import struct
import subprocess
import sys

HERE = Path(__file__).resolve().parent
OPCODES = HERE.parents[2] / "MoonSharp.Interpreter/Execution/VM/RegisterProto.cs"
GAMES = dict(game_entities=120, game_vectors=1000, game_particles=60, game_path=3, game_events=150, game_inventory=12, game_results=500,
             game_behaviour=250, game_parse=25)
BARRIER = re.compile("GC_end_stubborn_change|ldset8_relax|WriteBarrier")
PAGE = 4096


class Program:
    """The disassembly of the program: instructions by address, functions, and the switch of the register loop."""

    def __init__(self, arch, path):
        self.arm = arch == "arm64"
        self.code, self.starts, self.names = {}, [], []
        text = subprocess.Popen(["llvm-objdump-18" if not which("llvm-objdump") else "llvm-objdump", "-d", "--no-show-raw-insn", str(path)],
                                stdout=subprocess.PIPE, text=True)
        for line in text.stdout:
            one = re.match(r"\s*([0-9a-f]+):\s+(.*?)\s*$", line)
            if one:
                self.code[int(one[1], 16)] = sys.intern(one[2].replace("\t", " "))
                continue
            head = re.match(r"([0-9a-f]+) <(.*)>:", line)
            if head:
                self.starts.append(int(head[1], 16))
                self.names.append(head[2])
        at = next(k for k, n in enumerate(self.names) if "Processor_RegisterLoop_m" in n)
        self.first, self.end = self.starts[at], self.starts[at + 1]
        self.order = sorted(self.code)
        self.next = dict(zip(self.order, self.order[1:]))
        loop = [a for a in self.order if self.first <= a < self.end]
        self.switch(path.read_bytes(), loop)
        self.ends = re.compile(r"(b|bl|blr|br|ret|b\.\w+|cbn?z|tbn?z|svc|brk)\b" if self.arm else r"(j\w+|callq?|retq?|syscall|int3|ud2|rep|repne|repz)\b")

    def switch(self, data, loop):
        """The jump of the switch and the target of each opcode. Tables are in the first segment, where address = offset."""
        source = OPCODES.read_text(encoding="utf-8-sig").replace("\r", "")
        body = source[source.index("{", source.index("enum ROp")) + 1:]
        opcodes = [w for line in body[:body.index("\n\t}")].split("\n") for w in re.findall(r"\w+", line.split("//")[0])]
        jump = re.compile(r"br x\d+" if self.arm else r"jmpq?\s+\*%")
        self.jump = next(a for a in loop if jump.match(self.code[a]))
        tables = []
        if self.arm:
            value, base = {}, 0
            for a in loop[loop.index(self.jump) - 15:loop.index(self.jump)]:
                i = self.code[a]
                m = re.match(r"adrp? (x\d+), (0x[0-9a-f]+)", i)
                if m:
                    value[m[1]] = int(m[2], 16)
                    base = value[m[1]] if i.startswith("adr ") else base
                m = re.match(r"add (x\d+), (x\d+), #(0x[0-9a-f]+)", i)
                if m and m[2] in value:
                    value[m[1]] = value[m[2]] + int(m[3], 16)
                m = re.match(r"ldrh w\d+, \[(x\d+), x\d+, lsl #1\]", i)
                if m:
                    tables.append([base + 4 * struct.unpack_from("<H", data, value[m[1]] + 2 * k)[0] for k in range(len(opcodes))])
        else:
            for a in loop:
                m = re.match(r"leaq .*\(%rip\), %\w+\s+# (0x[0-9a-f]+)", self.code[a])
                if m and int(m[1], 16) + 4 * len(opcodes) < len(data):
                    t = int(m[1], 16)
                    tables.append([t + struct.unpack_from("<i", data, t + 4 * k)[0] for k in range(len(opcodes))])
        inside = set(loop)
        targets = next(t for t in tables if all(a in inside for a in t))
        self.call = targets[opcodes.index("Call")]
        self.opcodes = collections.defaultdict(list)
        for name, a in zip(opcodes, targets):
            self.opcodes[a].append(name)

    def name(self, address):
        return self.names[bisect.bisect_right(self.starts, address) - 1] if address in self.code else "outside"

    def block(self, address):
        """What qemu runs from an address on: up to a jump or the end of the page. The addresses, and whether the switch jumps."""
        block, a = [], address
        while a in self.code:
            block.append(a)
            if self.ends.match(self.code[a]):
                return block, a == self.jump
            a = self.next.get(a, 0)
            if a // PAGE != address // PAGE:
                break
        return block, False


def which(tool):
    return any(os.access(os.path.join(d, tool), os.X_OK) for d in os.environ["PATH"].split(os.pathsep))


def prepare(arch, build, out):
    """The libcg.so that Program.cs calls around the part it counts: two functions that do nothing."""
    (out / "cg.c").write_text("void cg_zero(void) {} void cg_dump(const char *n) {}\n")
    cross = ["--target=aarch64-linux-gnu", "--sysroot=" + os.environ["CROSS_ROOT"], "--gcc-toolchain=%s/usr" % os.environ["CROSS_ROOT"],
             "-fuse-ld=lld"] if arch == "arm64" else []
    subprocess.run(["clang", "-shared", "-fPIC", *cross, "-o", str(out / "libcg.so"), str(out / "cg.c")], check=True)
    table = subprocess.run(["llvm-nm-18" if not which("llvm-nm") else "llvm-nm", "-D", str(out / "libcg.so")], check=True, capture_output=True, text=True)
    return [int(re.search(r"([0-9a-f]+) T " + n, table.stdout)[1], 16) for n in ("cg_zero", "cg_dump")]


def trace(arch, build, out, marks, program, script, case, operations):
    """The blocks that ran between the two marks, as addresses in the program."""
    total = int(re.search(r'^case\("%s", (\d+)' % case, script.read_text(), re.M)[1])
    environment = dict(os.environ, GC_DONT_GC="1", LUA_VERSION=os.environ.get("LUA_VERSION", "5.5"), REGISTER_VM="1")
    root = ["-L", os.environ["CROSS_ROOT"] + "/usr/aarch64-linux-gnu"] if arch == "arm64" else []
    qemu = subprocess.Popen(["qemu-aarch64" if arch == "arm64" else "qemu-x86_64", *root, "-E", "LD_LIBRARY_PATH=%s" % out, "-d", "exec,nochain",
                             "-D", "/dev/stderr", "./app", "count", str(script), "^%s$" % case, repr((operations + 0.01) / total)],
                            cwd=build, env=environment, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    ran = array.array("Q")
    for line in qemu.stderr:
        if line.startswith(b"Trace"):
            ran.append(int(line.split(b"/", 2)[1], 16))
    if qemu.wait():
        sys.exit("%s ended with %d" % (case, qemu.returncode))
    seen = collections.Counter(ran)
    # The library: both functions ran twice, once around nothing.
    zero = next(a for a, n in seen.items() if n == 2 and (a - marks[0]) % PAGE == 0 and seen.get(a - marks[0] + marks[1]) == 2)
    last = len(ran) - 1 - ran[::-1].index(zero - marks[0] + marks[1])
    first = len(ran) - 1 - ran[::-1].index(zero)
    # The program: where most addresses are the start of a function.
    starts = set(program.starts)
    bases = {a - program.first for a in seen if (a - program.first) % PAGE == 0}
    base = max(bases, key=lambda b: sum(a - b in starts for a in seen))
    return [a - base for a in ran[first:last]]


def count(program, ran):
    """For each opcode: how often it ran, its paths, the instructions of the functions it called, its barriers."""
    blocks, result = {}, {}
    now, path, called = None, [0, 0], collections.Counter()
    for k, address in enumerate(ran):
        if address not in blocks:
            block, jumps = program.block(address)
            blocks[address] = block, jumps, program.first <= address < program.end, program.name(address)
        block, jumps, inside, name = blocks[address]
        after = ran[k + 1] if k + 1 < len(ran) else None
        if after in block and after != address:        # qemu ended the block earlier
            block, jumps = block[:block.index(after)], False
        path[not inside] += len(block)
        if not inside:
            called[name] += len(block)
        if jumps and after is not None:
            if now is not None:
                key = "Call of a C# function" if now == program.call and any("Internal_ExecCall" in f for f in called) else "/".join(program.opcodes[now])
                one = result.setdefault(key, [0, collections.Counter(), collections.Counter()])
                one[0] += 1
                one[1][tuple(path)] += 1
                one[2].update(called)
            now, path, called = after, [0, 0], collections.Counter()
    return result


def one_case(arguments):
    arch, build, out, marks, script, case, operations = arguments
    return case, count(PROGRAM, trace(arch, build, out, marks, PROGRAM, script, case, operations))


def report(results):
    share, runs, paths, functions, barriers = (collections.Counter() for _ in range(5))
    calls = collections.defaultdict(collections.Counter)
    for result in results.values():
        instructions = sum(sum(p) * n for one in result.values() for p, n in one[1].items())
        ran = sum(one[0] for one in result.values())
        for key, (n, ways, called) in result.items():
            runs[key] += n / ran / len(results)
            share[key] += sum(sum(p) * m for p, m in ways.items()) / instructions / len(results)
            for p, m in ways.items():
                calls[key][p] += m / ran
            for f, m in called.items():
                functions[re.sub(r"_m[0-9A-F]{30,}.*", "", f)] += m / instructions / len(results)
                if BARRIER.search(f):
                    barriers[key] += m / instructions / len(results)
    print("| Instruction | Run, % | Share, % | Hit path | Mean | In barriers, % of all |\n|---|---:|---:|---:|---:|---:|")
    for key, part in share.most_common(40):
        ways = calls[key]
        inside, outside = ways.most_common(1)[0][0]
        mean = sum(sum(p) * m for p, m in ways.items()) / sum(ways.values())
        print("| `%s` | %.1f | %.1f | %d + %d | %.0f | %.1f |" % (key, 100 * runs[key], 100 * part, inside, outside, mean, 100 * barriers[key]))
    print("\nFunctions, % of all: " + ", ".join("%s %.1f" % (f[:60], 100 * m) for f, m in functions.most_common(30)))


def main():
    global PROGRAM
    if len(sys.argv) < 3 or sys.argv[1] not in ("arm64", "x64"):
        sys.exit(__doc__)
    arch, build = sys.argv[1], Path(sys.argv[2]).resolve()
    out = Path(os.environ.get("OUT", build / "map")).resolve()
    out.mkdir(parents=True, exist_ok=True)
    cases = [(HERE / "ops.lua", c, n) for c, n in GAMES.items()]
    if len(sys.argv) > 3:
        cases = [(Path(f).resolve(), c, int(n)) for f, c, n in (re.fullmatch(r"(.+):(\w+)=(\d+)", a).groups() for a in sys.argv[3:])]
    PROGRAM = Program(arch, build / "app")
    marks = prepare(arch, build, out)
    with concurrent.futures.ProcessPoolExecutor(int(os.environ.get("JOBS", "3"))) as pool:
        results = dict(pool.map(one_case, [(arch, build, out, marks, *c) for c in cases]))
    for case, result in results.items():
        print("%s: %d machine instructions, %d register instructions" % (case, sum(sum(p) * n for o in result.values() for p, n in o[1].items()),
                                                                         sum(o[0] for o in result.values())))
    print()
    report(results)


if __name__ == "__main__":
    main()
