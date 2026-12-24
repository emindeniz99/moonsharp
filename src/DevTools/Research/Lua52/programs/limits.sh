#!/bin/bash
# limits.sh [seed] [5.2 or 5.5]
# Random programs under a memory limit, stopped at random instructions, reports and moments: about a minute with four cores.
# Needs no Lua. Exit 1 when something is wrong (limits/Program.cs says what). The files stay in a temporary folder.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
export LUA_VERSION=${2:-5.5}; seed=${1:-1}; out=$(mktemp -d); export seed out
dotnet build -v q -nologo -clp:ErrorsOnly -c Release limits > "$out/build.log" || { cat "$out/build.log"; exit 2; }

one() {
	f=$out/$1-$2; n=$((seed * 100 + $2))
	python3 limits.py $n "$3" "$1" > "$f.txt"
	# A program that needs more memory than that fails instead of the machine.
	DOTNET_GCHeapHardLimit=0x60000000 timeout 1500 dotnet limits/bin/Release/net10.0/limits.dll "$f.txt" $n 3 > "$f.out" 2>&1; code=$?
	{ echo "== $1 $n"; cat "$f.out"; [ -e "$f.txt.at" ] && echo "ended at program $(cat "$f.txt.at"), exit code $code"; }
	[ $code = 0 ] || touch "$out/failed"
}
export -f one
printf '%s\n' "hold 1 30" "work 2 15" "hold 3 30" "work 4 15" "hold 5 30" "work 6 15" "hold 7 30" "work 8 15" "small 9 400" "small 10 400" "close 11 30" "close 12 30" "calls 13 100" "calls 14 100" |
	xargs -P"$(nproc)" -L1 bash -c 'one "$0" "$1" "$2"'
echo "files: $out"
[ ! -e "$out/failed" ]
