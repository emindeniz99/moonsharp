#!/bin/bash
# count.sh <build> <core|mono> [rounds]: x86-64 instructions of loading every source of sources.txt, counted
# by callgrind (.NET without tiered compilation). Prints instructions per KB, the dump and the map of the
# JIT's code, which phases.py reads.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; root="$here/../../../.."; bin="${WORK:?}/$1/$2"; D="$WORK/loads/$1-$2-$$"; mkdir -p "$D"
# A young generation that holds all the loads: no collection falls into the count, which otherwise moves by 20%
# between two runs of one build on Mono. What the garbage costs is the bytes mode's number.
export MONO_GC_PARAMS=nursery-size=512m DOTNET_GCgen0size=0x20000000
export LD_LIBRARY_PATH="$bin" DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0 DOTNET_PerfMapEnabled=1
if [ "$2" = core ]; then host=("$(command -v dotnet)" "$bin/loads.dll"); else host=(mono --jitmap "$bin/loads.exe"); fi
valgrind --tool=callgrind --smc-check=all-non-file --dump-instr=yes --compress-pos=no --compress-strings=no \
  --callgrind-out-file="$D/o" "${host[@]}" count "$root" "$here/sources.txt" "${3:-2}" > "$D/log" 2>&1
mv "/tmp/perf-$(sed -n 's/^==\([0-9]*\)==.*/\1/p' "$D/log" | head -1).map" "$D/map"
for f in $(ls "$D"/o.* | sort -t. -k2 -n); do
  t=$(sed -n 's/^desc: Trigger: Client Request: //p' "$f")
  c=$(sed -n 's/^\(summary\|totals\): //p' "$f" | head -1)
  if [ "${t%% *}" = load ]; then echo "$t $c" | awk -v f="$f" -v m="$D/map" '{ printf "%.0f instructions per KB\n%s %s\n", $3 / ($2 / 1024), f, m }'; fi
done
