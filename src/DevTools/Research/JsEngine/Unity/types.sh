#!/usr/bin/env bash
# types.sh DLLS OUT.d.ts: writes the types for TypeScript of Components, Physics and Physics2D into a file, from the assemblies for the editor that unity-csc.sh made in DLLS.
# check.sh compares them with ../Interop/Tests/types/unity.d.ts, which tsc checks; copy it there after a change.
set -euo pipefail
python3 -I - "$1/editor" "$2" <<'P'
import re, sys, pathlib
text = '// Written by JsEngine.Generator for Unity/Components, Physics and Physics2D; Unity/types.sh makes it anew.\n'
for name in ('JsEngine.Unity', 'JsEngine.Unity.Physics', 'JsEngine.Unity.Physics2D'):
    data = (pathlib.Path(sys.argv[1]) / (name + '.dll')).read_bytes()
    # A constant text of an assembly is UTF-16 in its table of constants. It begins with the first declaration and ends with the last one.
    found = max(re.findall(rb'(?:(?:[\x09\x0a\x20-\x7e]\x00){200,})', data), key=len).decode('utf-16-le')
    text += found[re.search(r'(?:interface|declare) ', found).start():found.rindex('}\n') + 2] + '\n'
pathlib.Path(sys.argv[2]).write_text(text)
P
