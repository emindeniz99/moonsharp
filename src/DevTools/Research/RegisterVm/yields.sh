#!/bin/bash
# yields.sh [seed]
# Random programs on register code, in coroutines that yield after every 1 to 13 instructions, against the stack engine: about half
# a minute. Exit 1 when one prints something else.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
seed=${1:-1}; out=$(mktemp -d); p52=../Lua52/programs; p55=../Lua55/programs; export out
dotnet build -v q -nologo -clp:ErrorsOnly -c Release yields > "$out/build.log" || { cat "$out/build.log"; exit 2; }
python3 open.py "$seed" 700 5.2 > "$out/open52.txt"; python3 open.py "$((seed + 1))" 700 5.5 > "$out/open55.txt"
python3 $p52/programs.py "$seed" 250 > "$out/programs52.txt"; python3 $p52/kinds.py "$seed" 400 > "$out/kinds52.txt"
python3 $p55/numbers.py "$seed" 400 > "$out/numbers55.txt"
one() {
	dotnet yields/bin/Release/net10.0/yields.dll "$1" "$2" "$out/$3.txt" ${4:-} > "$out/$3.out" 2>&1 || touch "$out/failed"
	echo "== $3"; cat "$out/$3.out"
}
export -f one
printf '%s\n' "5.2 $p52/harness.lua open52 held" "5.5 $p55/harness.lua open55 held" "5.2 $p52/harness.lua programs52" "5.2 $p52/harness.lua kinds52" "5.5 $p55/harness.lua numbers55" |
	xargs -P"$(nproc)" -L1 bash -c 'one "$0" "$@"'
echo "files: $out"
[ ! -e "$out/failed" ]
