#!/bin/bash
# count.sh <build> <core|mono|aot> [filter] [scale]: x86-64 instructions per operation, counted by callgrind,
# which a busy machine does not change. .NET runs without tiered compilation, so without PGO. Prints the
# name, the instructions and the dump of each case; profile.py reads a dump of Mono.
# On .NET 8 the counts are too high: under valgrind the JIT gives up its optimized code for most methods (../ClrCalls/README.md).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bin="${WORK:?}/$1/$2"; D="$WORK/count/$1-$2-$$"; mkdir -p "$D"
export LD_LIBRARY_PATH="$bin" DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0
if [ "$2" = core ]; then host=("$(command -v dotnet)" "$bin/ops.dll"); elif [ "$2" = aot ]; then host=("$bin/ops"); else host=(mono --jitmap "$bin/ops.exe"); fi
valgrind --tool=callgrind --smc-check=all-non-file --dump-instr=yes --callgrind-out-file="$D/o" \
  "${host[@]}" count "${OPS:-$here/ops.lua}" "${3:-}" "${4:-0.04}" > "$D/log" 2>&1
if [ "$2" = mono ]; then mv "/tmp/perf-$(sed -n 's/^==\([0-9]*\)==.*/\1/p' "$D/log" | head -1).map" "$D/map"; fi
for f in $(ls "$D"/o.* | sort -t. -k2 -n); do
  t=$(sed -n 's/^desc: Trigger: Client Request: //p' "$f")
  c=$(sed -n 's/^\(summary\|totals\): //p' "$f" | head -1)
  if [ -n "$t" ] && [ "$t" != "start 1" ]; then echo "$t $c" | awk -v f="$f" '{ printf "%-16s %10.1f %s\n", $1, $3 / $2, f }'; fi
done
