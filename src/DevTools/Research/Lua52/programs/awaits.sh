#!/bin/bash
# awaits.sh [seed] [5.2 or 5.5]
# The programs of quick.sh with C# calls that wait, against the same programs without a wait: about a minute with four cores.
# Needs no Lua. Exit 1 when something is wrong (awaits/Program.cs says what). The files stay in a temporary folder.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
seed=${1:-1}; out=$(mktemp -d); export seed out LUA_VERSION=${2:-5.2}
dotnet build -v q -nologo -clp:ErrorsOnly -c Release awaits > "$out/build.log" || { cat "$out/build.log"; exit 2; }

one() {
	f=$out/$1; python3 "${3:-deep.py}" "$seed" "$2" "$1" > "$f.txt"
	timeout 600 dotnet awaits/bin/Release/net10.0/awaits.dll harness.lua "$f.txt" "$seed" 3 > "$f.out" 2>&1; code=$?
	{ echo "== $1"; cat "$f.out"; }
	[ $code = 0 ] || touch "$out/failed"
}
export -f one
more=()
# Programs that need integers or <close>.
[ "$LUA_VERSION" = 5.5 ] && for k in close coros loops steps tables strs expr; do more+=("$k 400 ../../Lua55/programs/numbers.py"); done
printf '%s\n' "${more[@]}" "yields 600" "varargs 600" "tails 400" "errors 600" "closures 600" "travel 600" "results 600" "library 600" "gotos 600" "fields 400" "assign 600" "logic 600" "numbers 600" "lists 500" "big 150" "hold 40 limits.py" |
	grep . | xargs -P"$(nproc)" -L1 bash -c 'one "$0" "$1" "${2:-}"'
echo "files: $out"
[ ! -e "$out/failed" ]
