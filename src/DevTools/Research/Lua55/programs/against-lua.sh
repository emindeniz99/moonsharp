#!/usr/bin/env bash
# Compares generated programs with Lua 5.5.1, which it compiles from the pinned source (needs a C compiler, curl,
# python3 and the .NET SDK). against-lua.sh [SEED] [COUNT] [KINDS]; fails on the first kind of difference.
#
# The default kinds are those in which the fork and Lua agree on every program. The others meet differences that
# docs/lua-differences.md lists: the sign of a NaN as text (expr, texts, strs, maths), -0.0 from a folded subtraction
# (expr), the border of a table with a hole (keys, tables), and the order in which a C compiler checks the two
# arguments of math.fmod (maths).
set -euo pipefail

seed=${1:-1}
count=${2:-3000}
kinds=${3:-mixed,cond,loops,steps,pack,utf,coros,close,names}

LUA_URL=https://www.lua.org/ftp/lua-5.5.1.tar.gz
LUA_SHA256=1c4b4068d67061f2a2231ad2b5422e77acea1487ea9890f6320af614f4373dce

cd "$(dirname "$0")"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

curl -fsSL -o "$work/lua.tar.gz" "$LUA_URL"
echo "$LUA_SHA256  $work/lua.tar.gz" | sha256sum -c - >/dev/null
tar -xzf "$work/lua.tar.gz" -C "$work"
# The sources and a compiler, not the makefile of the download.
rm "$work/lua-5.5.1/src/luac.c"
"${CC:-cc}" -O2 -std=gnu99 -DLUA_USE_LINUX -o "$work/lua" "$work"/lua-5.5.1/src/*.c -lm -ldl

dotnet build -c Release -f net8.0 run -o "$work/run" -clp:ErrorsOnly -nologo
python3 numbers.py "$seed" "$count" "$kinds" > "$work/programs.txt"
"$work/lua" harness.lua "$work/programs.txt" > "$work/lua.txt"
# The project is built for .NET 8, which Mono's net45 build shares; any newer runtime runs it.
DOTNET_ROLL_FORWARD=Major dotnet "$work/run/run.dll" harness.lua "$work/programs.txt" "$work/fork.txt"
python3 compare.py "$work/lua.txt" "$work/fork.txt" "$work/programs.txt" 3
