#!/bin/bash
# run.sh <lua5.2> <msrun.dll> <programs.txt> [differences to show]
# Runs the programs on Lua 5.2, on MoonSharp and on MoonSharp from bytecode, and compares the three outputs.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
lua=$(command -v "$1"); msrun=$(realpath "$2"); programs=$(realpath "$3"); show=${4:-5}
cd "$here" # both use the name of the harness in messages, and Lua shortens a long one
export LUA_LOCATIONS=1 DOTNET_GCHeapHardLimit=${DOTNET_GCHeapHardLimit:-0x80000000}

# A program can double a string until the memory is gone: both runs have a limit.
(ulimit -v 2000000; timeout 120 "$lua" harness.lua "$programs" > "$programs.lua.out") || echo "lua: exit $?"
timeout 300 dotnet "$msrun" harness.lua "$programs" > "$programs.ms.out" || echo "moonsharp: exit $?"
timeout 300 dotnet "$msrun" harness.lua "$programs" bc > "$programs.bc.out" || echo "moonsharp from bytecode: exit $?"

python3 compare.py "$programs.lua.out" "$programs.ms.out" "$programs" "$show"
echo "source and bytecode:"
STRICT=1 python3 compare.py "$programs.ms.out" "$programs.bc.out" "$programs" "$show"
