#!/bin/bash
# objects.sh LUA [seed] [5.5 or 5.2]
# C# objects, weak tables, structs as keys, and scripts that go on after "not enough memory": about half a minute
# with four cores. LUA is the real one of that version. Exit 1 when something is wrong.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
lua=$(command -v "${1:?usage: objects.sh LUA [seed] [5.5 or 5.2]}") || exit 2
seed=${2:-1}; export LUA_VERSION=${3:-5.5}; out=$(mktemp -d); code=0
for p in members weak structs after; do dotnet build -v q -nologo -clp:ErrorsOnly -c Release $p > "$out/build.log" || { cat "$out/build.log"; exit 2; }; done
python3 members.py "$seed" 100 "$LUA_VERSION" > "$out/members.txt"; "$lua" members.lua "$out/members.txt" > "$out/members.lua" || exit 2
python3 weak_steps.py "$seed" 300 > "$out/weak.txt"; "$lua" weak_steps.lua "$out/weak.txt" > "$out/weak.lua" || exit 2
python3 limits.py "$seed" 80 hold,calls,work > "$out/after.txt"
run() { dotnet $1/bin/Release/net10.0/$1.dll "${@:2}"; }

run members "$out/members.txt" "$out/members.out" "$seed" || code=1
python3 members_compare.py "$out/members.lua" "$out/members.out" "$out/members.txt" 3 || code=1
run weak "$out/weak.txt" "$out/weak.out" && diff "$out/weak.lua" "$out/weak.out" | head -5 || code=1
run structs "$seed" 300 || code=1
run after "$out/after.txt" "$seed" || code=1

echo "files: $out"
exit $code
