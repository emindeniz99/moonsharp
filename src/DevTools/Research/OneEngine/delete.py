#!/usr/bin/env python3
"""delete.py: takes the stack engine out of the sources of this checkout. Only for the day on which the owner says so.

delete.txt has the lines: for each file its path and its git hash, and then "gone", or the commands of `diff -n`: "d10 3"
deletes three lines from line 10 on, "a10 1" adds the line that follows after line 10. The numbers are those of the file as it
was, so nothing happens when one of the files has another hash. Then check out the commit that wrote delete.txt last
(git log -1 delete.txt) in a worktree, run this there, commit, and merge: git shows what has changed on both sides.

The tests that go or change, and what a host sees, are in docs/research/2026-12-25-one-engine.md.
"""
import hashlib
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]


def read(lines):
    """delete.txt as (path, hash, commands); a command is (kind, line, count, new lines), and None stands for "gone"."""
    files, k = [], 0

    while k < len(lines):
        path, blob = lines[k].decode().split()
        commands, k = [], k + 1

        while k < len(lines) and (lines[k] == b"gone" or re.fullmatch(rb"[ad]\d+ \d+", lines[k])):
            if lines[k] == b"gone":
                commands, k = None, k + 1
                break

            kind, (line, count) = lines[k][:1], map(int, lines[k][1:].split())
            new = lines[k + 1:k + 1 + count] if kind == b"a" else []
            commands.append((kind, line, count, new))
            k += 1 + len(new)

        files.append((ROOT / path, blob, commands))

    return files


files = read((HERE / "delete.txt").read_bytes().split(b"\n")[:-1])
texts = {path: path.read_bytes() if path.exists() else b"" for path, _, _ in files}
other = [str(path.relative_to(ROOT)) for path, blob, _ in files
         if hashlib.sha1(b"blob %d\0" % len(texts[path]) + texts[path]).hexdigest() != blob]

if other:
    sys.exit("changed since delete.txt was written, see the top of delete.py:\n  " + "\n  ".join(other))

deleted = 0

for path, _, commands in files:
    text = texts[path].split(b"\n")

    if commands is None:
        deleted += len(text) - 1
        path.unlink()
        continue

    for kind, line, count, new in reversed(commands):
        if kind == b"d":
            del text[line - 1:line - 1 + count]
            deleted += count
        else:
            text[line:line] = new

    path.write_bytes(b"\n".join(text))

print("%d files, %d lines deleted" % (len(files), deleted))
