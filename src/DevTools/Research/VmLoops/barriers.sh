#!/usr/bin/env bash
# The write barriers of Unity's incremental garbage collector per operation, as IL2CPP code, for the calls and the games of
# ops.lua. Fails when one has more than barriers.txt says.
#
# Usage: barriers.sh UNITY_DATA_DIR OUT [FILTER]
#   UNITY_DATA_DIR, OUT, JOBS: as for UnityLocal/unity-il2cpp.sh. Nothing in OUT may be published: it holds Unity's code
#   FILTER (optional): prints the counts of these loops ("" for all) and compares nothing; TOP=10 adds the places
# After a change that lowers the counts, or raises them for a reason: barriers.sh DATA OUT "call_,tailcall,game_" > barriers.txt
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; root="$(cd "$here/../../../.." && pwd)"
data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"
"$root/tools/upm/stage-local-package.sh" > "$out/stage.log" 2>&1 || { cat "$out/stage.log"; exit 1; }
COUNT_BARRIERS=1 ARCH=x64 "$here/../UnityLocal/unity-il2cpp.sh" "$data" "$out" "$here/Program.cs" time "$here/ops.lua" empty_for 1 1 >&2
gcc -O2 -shared -fPIC -o "$out/build/libcg.so" "$here/barriers.c"
cd "$out/build"
# Without collections, which run at another moment each time.
count() { GC_DONT_GC=1 LD_LIBRARY_PATH="$PWD" TOP="${TOP:-0}" ./app count "$here/ops.lua" "$1" 0.02 | grep -v "^start"; }
if [ $# -ge 3 ]; then count "$3"; exit; fi

TOP=0 count "call_,tailcall,game_" > "$out/barriers.txt"
awk 'NR == FNR { most[$1] = $2; next }
  !($1 in most) { printf "%-16s %10.1f  not in barriers.txt\n", $1, $2; bad = 1; next }
  { seen[$1] = 1; more = $2 > most[$1] * 1.02 + 0.5; if (more) bad = 1
    printf "%-16s %10.1f  at most %.1f%s\n", $1, $2, most[$1], more ? "  MORE" : "" }
  END { for (n in most) if (!(n in seen)) { print n, " was not counted"; bad = 1 }
    if (bad) { print "Copy a value into a slot with LuaValue.Set, not with an assignment (AGENTS.md, Design rules)"; exit 1 } }' \
  "$here/barriers.txt" "$out/barriers.txt"
