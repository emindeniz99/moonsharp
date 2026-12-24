#!/bin/bash
# count.sh <build> <core|mono> <mode> [filter] [scale]: x86-64 instructions per operation, counted by callgrind,
# which a busy machine does not change. .NET runs without tiered compilation, so without PGO. Prints the name, the
# instructions and the dump of each case; ../VmLoops/profile.py reads a dump with the file "map" beside it.
# On .NET 8 the counts are too high: under valgrind the JIT gives up its optimized code for most methods. Use steps.sh.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bin="${WORK:?}/$1/$2"; D="$WORK/count/$1-$2-$3-$$"; mkdir -p "$D"
export LD_LIBRARY_PATH="$bin" DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0 DOTNET_PerfMapEnabled=1 DOTNET_PerfMapShowOptimizationTiers=0
if [ "$2" = core ]; then host=("$(command -v dotnet)" "$bin/calls.dll"); else host=(mono --jitmap "$bin/calls.exe"); fi
valgrind --tool=callgrind --smc-check=all-non-file --dump-instr=yes --callgrind-out-file="$D/o" \
  "${host[@]}" count "$here/calls.lua" "$3" "${4:-}" "${5:-0.05}" > "$D/log" 2>&1 || { tail -5 "$D/log"; exit 1; }
pid="$(sed -n 's/^==\([0-9]*\)==.*/\1/p' "$D/log" | head -1)"; mv "/tmp/perf-$pid.map" "$D/map"; rm -f "/tmp/perfinfo-$pid.map"
for f in $(ls "$D"/o.* | sort -t. -k2 -n); do
  t=$(sed -n 's/^desc: Trigger: Client Request: //p' "$f")
  c=$(sed -n 's/^\(summary\|totals\): //p' "$f" | head -1)
  if [ -n "$t" ] && [ "${t%% *}" != start ]; then echo "$t $c" | awk -v f="$f" '{ printf "%-14s %10.1f %s\n", $1, $3 / $2, f }'; fi
done
