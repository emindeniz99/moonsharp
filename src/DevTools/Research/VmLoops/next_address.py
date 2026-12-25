#!/usr/bin/env python3
"""Fails when a conditional select computes where the instruction loop of an engine goes on.

usage: next_address.py PROGRAM_OR_OBJECT_FOR_ARM64 [...]     needs llvm-objdump (OBJDUMP names another one)

`if (!(a < b)) pc = target;` can become a branch, which the processor predicts, or a csel. After a csel the next
instruction of the script waits for the comparison and for all that it needs. clang chooses, on ARM64 only. This
follows the result of each csel through registers and the stack to the jump of the switch.
Reads what il2cpp and clang, or NativeAOT, made: functions named RegisterLoop and ExecuteInstructions."""
import os
import re
import shutil
import subprocess
import sys

LOOPS = re.compile(r"Processor_+(RegisterLoop|ExecuteInstructions)(_m[0-9A-F]+|$)")
SELECT = re.compile(r"(csel|csinc|csinv|csneg|cset|csetm|cinc) ")
STEPS = 120         # from a csel to the jump, with the checks between two instructions


def functions(path):
    tool = os.environ.get("OBJDUMP") or shutil.which("llvm-objdump") or shutil.which("llvm-objdump-18")
    if not tool:
        sys.exit("needs llvm-objdump")
    text = subprocess.Popen([tool, "-d", "--no-show-raw-insn", path], stdout=subprocess.PIPE, text=True)
    name, code = None, {}
    for line in text.stdout:
        head = re.match(r"[0-9a-f]+ <(.*)>:", line)
        if head:
            if code:
                yield name, code
            found = LOOPS.search(head[1])
            name, code = found and found[1], {}
        elif name:
            one = re.match(r"\s*([0-9a-f]+):\s+(.*?)\s*(//.*)?$", line)
            if one:
                code[int(one[1], 16)] = re.sub(r"\s*<.*", "", one[2].replace("\t", " "))
    if code:
        yield name, code


def names(text):
    """The registers in an operand, x for both sizes."""
    return {"x" + r for r in re.findall(r"\b[wx](\d+)\b", text)}


def reaches_jump(code, start):
    """Whether the value that the instruction at `start` makes decides the target of the jump of the switch."""
    first = names(code[start].split(None, 1)[1].split(",")[0])
    work, seen = [(start + 4, frozenset(first), 0)], set()
    while work:
        at, held, steps = work.pop()
        while at in code and held and steps < STEPS and (at, held) not in seen:
            seen.add((at, held))
            steps += 1
            op, _, rest = code[at].partition(" ")
            parts = [p.strip() for p in re.split(r",(?![^\[]*\])", rest)]
            if op == "br":
                if names(rest) & held:
                    return True
                break
            if op in ("ret", "brk", "udf"):
                break
            target = re.search(r"0x([0-9a-f]+)$", rest)
            if op == "b":
                at = int(target[1], 16)
                continue
            if op.startswith("b.") or op in ("cbz", "cbnz", "tbz", "tbnz"):
                work.append((int(target[1], 16), held, steps))
                at += 4
                continue
            new = set(held)
            if op in ("bl", "blr"):
                new -= {"x%d" % r for r in range(19)}       # a call may change these
            elif op.startswith("st"):
                slots = re.search(r"\[(sp[^\]]*)\]", rest)
                if slots:
                    new.discard(slots[1])
                    if names(" ".join(parts[:-1])) & held:
                        new.add(slots[1])
            elif op not in ("cmp", "cmn", "tst", "fcmp", "ccmp", "nop"):
                made = 2 if op == "ldp" else 1
                slot = re.search(r"\[(sp[^\]]*)\]", rest)
                used = bool(names(" ".join(parts[made:])) & held) or (slot is not None and slot[1] in held)
                for part in parts[:made]:
                    new = new | names(part) if used else new - names(part)
            held = frozenset(new)
            at += 4
    return False


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    bad = loops = 0
    for path in sys.argv[1:]:
        for name, code in functions(path):
            jumps = sum(i.startswith("br ") for i in code.values())
            selects = [at for at, i in code.items() if SELECT.match(i)]
            wrong = [at for at in selects if reaches_jump(code, at)]
            loops += 1
            bad += len(wrong)
            print("%s: %s, %d instructions, %d indirect jumps, %d selects, %d of them compute the next address"
                  % (path, name, len(code), jumps, len(selects), len(wrong)))
            for at in wrong:
                print("    %x: %s" % (at, "; ".join(code[a] for a in range(at, at + 12, 4) if a in code)))
    if not loops:
        sys.exit("no instruction loop found")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
