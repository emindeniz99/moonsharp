#!/bin/bash
# awaits.sh [seed]
# The programs of quick.sh with C# calls that wait, against the same programs without a wait: about a minute with four cores.
# Needs no Lua. Exit 1 when something is wrong (awaits/Program.cs says what). The files stay in a temporary folder.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
seed=${1:-1}; out=$(mktemp -d); export seed out
dotnet build -v q -nologo -clp:ErrorsOnly -c Release awaits > "$out/build.log" || { cat "$out/build.log"; exit 2; }

one() {
	f=$out/$1; python3 "${3:-deep.py}" "$seed" "$2" "$1" > "$f.txt"
	timeout 600 dotnet awaits/bin/Release/net10.0/awaits.dll harness.lua "$f.txt" "$seed" 3 > "$f.out" 2>&1; code=$?
	{ echo "== $1"; cat "$f.out"; }
	[ $code = 0 ] || touch "$out/failed"
}
export -f one
printf '%s\n' "yields 600" "varargs 600" "tails 400" "errors 600" "closures 600" "travel 600" "results 600" "library 600" "gotos 600" "fields 400" "assign 600" "logic 600" "numbers 600" "big 150" "hold 40 limits.py" |
	xargs -P"$(nproc)" -L1 bash -c 'one "$0" "$1" "${2:-}"'
echo "files: $out"
[ ! -e "$out/failed" ]
