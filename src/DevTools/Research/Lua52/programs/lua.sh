#!/bin/bash
# lua.sh <lua5.2> <programs.txt> <output.txt>
# Runs the programs on Lua 5.2, which some of them crash: it then goes on with the next program.
here=$(cd "$(dirname "$0")" && pwd)
lua=$(command -v "$1"); programs=$(realpath "$2"); output=$(realpath "$3")
cd "$here" # the name of the harness is in messages, and Lua shortens a long one
: > "$output"; first=1; count=$(grep -c '^--@@@$' "$programs")
# A program can double a string until the memory is gone.
ulimit -v 2000000 -c 0
while ! timeout 120 "$lua" harness.lua "$programs" source $first >> "$output" 2> /dev/null; do
	last=$(grep '^#[0-9]*$' "$output" | tail -1); last=${last#\#}
	echo "lua ended in program ${last:=0}"
	[ "$last" -ge "$first" ] && [ "$last" -le "$count" ] || break
	echo LUACRASH >> "$output"
	first=$((last + 1))
done
