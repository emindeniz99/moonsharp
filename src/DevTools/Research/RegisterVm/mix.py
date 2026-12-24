#!/usr/bin/env python3
"""mix.py SEED < programs.txt > mixed.txt
Puts a constructor that has no register code (docs/register-code.md) into a random half of the functions of random programs, where
it never runs. Those functions stay stack code, so with ScriptOptions.RegisterVm both kinds call each other everywhere."""
import random, re, sys
r = random.Random(int(sys.argv[1]))
data = sys.stdin.buffer.read().decode("latin-1")
never = " if false then local _ = {(function() end)(), x = (function() end)()} end "
n = [0, 0]
def one(m):
    k = r.random() < .5
    n[k] += 1
    return m[0] + never if k else m[0]
data = re.sub(r"\bfunction\b[ \w.:]*\([^()]*\)", one, data)
sys.stdout.buffer.write(data.encode("latin-1"))
print("%d of %d functions" % (n[1], sum(n)), file=sys.stderr)
