#!/bin/bash
# sim.sh <build> <core|mono> [filter] [scale]: count.sh with callgrind's cache and branch simulation, for a
# machine whose timings are too noisy. Prints the name, an estimate of cycles per operation (instructions
# + 10 for each first-level cache miss and mispredicted branch + 100 for each last-level miss) and the
# instructions. Code placement alone moves a row by a few percent: compare with a build that differs trivially.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bin="${WORK:?}/$1/$2"; D="$WORK/sim/$1-$2-$$"; mkdir -p "$D"
export LD_LIBRARY_PATH="$bin" DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0
if [ "$2" = core ]; then host=("$(command -v dotnet)" "$bin/ops.dll"); else host=(mono "$bin/ops.exe"); fi
valgrind --tool=callgrind --smc-check=all-non-file --cache-sim=yes --branch-sim=yes --callgrind-out-file="$D/o" \
  "${host[@]}" count "$here/ops.lua" "${3:-}" "${4:-0.04}" > "$D/log" 2>&1
for f in $(ls "$D"/o.* | sort -t. -k2 -n); do
  t=$(sed -n 's/^desc: Trigger: Client Request: //p' "$f")
  c=$(sed -n 's/^\(summary\|totals\): //p' "$f" | head -1)
  # events: Ir Dr Dw I1mr D1mr D1mw ILmr DLmr DLmw Bc Bcm Bi Bim
  if [ -n "$t" ] && [ "$t" != "start 1" ]; then echo "$t $c" | awk '{ n=$2; ir=$3; l1=$6+$7+$8; ll=$9+$10+$11; bm=$13+$15; printf "%-16s %10.1f %10.1f\n", $1, (ir+10*(l1+bm)+100*ll)/n, ir/n }'; fi
done
rm -rf "$D"
