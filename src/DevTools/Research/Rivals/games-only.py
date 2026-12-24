#!/usr/bin/env python3
"""games-only.py ops.lua > games.lua: the nine game programs of ops.lua without its other 96 loops, as a script of their own.
For engines whose speed depends on the size of the script (Lunil's collector visits the string constants of the whole script for
each closure that it marks)."""
import re
import sys

text = open(sys.argv[1]).read()
start = text.index("do\n-- Entities with a state machine")
end = text.index("\nfor _,c in ipairs(cases) do")
body = text[start:end]
body = body[:body.index("-- A text of 5 KB and a tiny one.")] + body[body.index('-- Parse "key=value;" lines'):]
assert len(re.findall(r'case\("game_', body)) == 9 == len(re.findall(r'case\("', body))
print("local cases = {}\nlocal function case(name, n, f) cases[#cases+1] = {name, n, f} end\n" + body)
print("for _, c in ipairs(cases) do CASE(c[1], c[3], c[2]) end")
