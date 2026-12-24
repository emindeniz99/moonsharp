#!/bin/bash
# run.sh <lua> <msrun.dll> [seed] [cases]: files.lua and dates.lua on real Lua 5.2 and on MoonSharp, and what differs.
# NOSYNC=true leaves out the seek between a read and a write, where C promises nothing.
here=$(cd "$(dirname "$0")" && pwd); lua=$1 ms=$2 out=$(mktemp -d); trap 'rm -rf "$out"' EXIT
for side in lua ms; do
  mkdir "$out/$side"
  { echo "NOSYNC=${NOSYNC:-nil} TESTSEED=${3:-1} TESTCOUNT=${4:-3000} TESTDIR='$out/$side'"; cat "$here/files.lua"; } > "$out/$side.lua"
done
"$lua" "$out/lua.lua" > "$out/lua.txt" 2>&1; LUA_LOCATIONS=1 dotnet "$ms" "$out/ms.lua" > "$out/ms.txt" 2>&1
python3 "$here/compare.py" "$out/lua.txt" "$out/ms.txt"
for zone in UTC Europe/Istanbul America/New_York Asia/Kolkata Australia/Lord_Howe; do
  TZ=$zone "$lua" "$here/dates.lua" > "$out/lua.txt"; TZ=$zone dotnet "$ms" "$here/dates.lua" > "$out/ms.txt" 2>&1
  echo "dates in $zone: $(diff "$out/lua.txt" "$out/ms.txt" | grep -c '^<') of $(wc -l < "$out/lua.txt") lines differ"
done
