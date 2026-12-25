#!/bin/bash
# quick.sh <lua5.2> [seed]
# A few random programs of every kind, in every way to run them, against Lua 5.2: about a minute with four cores.
# Exit 1 when something differs. The files stay in a temporary folder, which is printed.
set -uo pipefail
cd "$(dirname "$0")" || exit 2
lua=$(command -v "${1:?usage: quick.sh <lua5.2> [seed]}") || exit 2
seed=${2:-1}; out=$(mktemp -d); export lua seed out NOSYN=1
dotnet build -v q -nologo -clp:ErrorsOnly -c Release -p:TargetFrameworks=net8.0 modes > "$out/build.log" && dotnet build -v q -nologo -clp:ErrorsOnly -c Release damage >> "$out/build.log" ||
	{ cat "$out/build.log"; exit 2; }

one() {
	f=$out/$1$3
	BROKEN=$([ "$3" = broken ] && echo 1) python3 deep.py "$seed" "$2" "$1" > "$f.txt"
	./lua.sh "$lua" "$f.txt" "$f.lua"
	unset LUAU

	# The same programs in Luau's syntax have to print what Lua 5.2 printed.
	if [ "$3" = luau ]; then
		python3 luau.py "$seed" < "$f.txt" > "$f.luau"; mv "$f.luau" "$f.txt"
		export LUAU=1
	fi

	timeout 120 dotnet modes/bin/Release/net8.0/modes.dll harness.lua "$f.txt" "$f.ms" 3 "$seed" > "$f.modes"; code=$?
	# Names in messages about the result of a metamethod come from a register that Lua used again.
	NONAMES=$([ "$1" = yields ] || [ "$3" = luau ] && echo 1) python3 compare.py "$f.lua" "$f.ms" "$f.txt" 3 > "$f.cmp"
	{ echo "== $1 $3"; cat "$f.modes" "$f.cmp"; } 
	[ $code = 0 ] && head -1 "$f.cmp" | grep -q ' 0 differ ' || touch "$out/failed"
}
export -f one
printf '%s\n' "fields 60" "library 60" "results 60" "yields 60" "gotos 60" "closures 60" "assign 60" "travel 60" "tails 30" "numbers 60" "errors 60" "logic 60" "big 20" "varargs 60" "lists 60" "wide 20" \
	"errors 120 broken" "assign 120 broken" "results 60 broken" "yields 60 broken" \
	"gotos 40 luau" "results 40 luau" "yields 40 luau" "logic 40 luau" "assign 40 luau" "numbers 40 luau" "lists 40 luau" |
	xargs -P"$(nproc)" -L1 bash -c 'one "$0" "$1" "${2:-}"'
python3 luau_pairs.py "$seed" 60 > "$out/pairs.txt"
LUAU=1 dotnet modes/bin/Release/net8.0/modes.dll harness.lua "$out/pairs.txt" "$out/pairs.ms" 3 "$seed" || touch "$out/failed"
grep -m3 -E 'DIFFERENT|^SYNTAX' "$out/pairs.ms" && touch "$out/failed"
for version in 5.2 5.5; do
	export LUA_VERSION=$version; python3 border.py "$seed" 60 > "$out/border.txt"
	dotnet modes/bin/Release/net8.0/modes.dll harness.lua "$out/border.txt" "$out/border.ms" 3 "$seed" || touch "$out/failed"
	# Each function a chunk of its own
	python3 deep.py "$seed" 10 | python3 split.py > "$out/split.txt"
	SPLIT=1 dotnet modes/bin/Release/net8.0/modes.dll harness.lua "$out/split.txt" "$out/split.ms" 3 "$seed" || touch "$out/failed"
done
unset LUA_VERSION
cat "$out"/{gotos,errors,results}.txt > "$out/damage.txt"
dotnet build -v q -nologo -clp:ErrorsOnly -c Release scripts >> "$out/build.log"
dotnet scripts/bin/Release/net8.0/scripts.dll "$seed" 100 || touch "$out/failed"
dotnet build -v q -nologo -clp:ErrorsOnly -c Release -p:TargetFrameworks=net8.0 tables >> "$out/build.log"
dotnet tables/bin/Release/net8.0/tables.dll "$seed" 300 || touch "$out/failed"
dotnet damage/bin/Release/net8.0/damage.dll "$out/damage.txt" "$seed" 10 || touch "$out/failed"
echo "files: $out"
[ ! -e "$out/failed" ]
