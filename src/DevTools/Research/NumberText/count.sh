#!/bin/bash
# count.sh <build> <core|mono|aot> <5.2|5.5>: x86-64 instructions of one conversion from a number to a text, for each way
# of "numtext time", counted by callgrind over 10,000 conversions (.NET without tiered compilation); the empty loop
# is taken off.
set -euo pipefail
bin="${WORK:?}/$1/$2"; D="$WORK/counts/$1-$2-$3-$$"; mkdir -p "$D"
export MONO_GC_PARAMS=nursery-size=256m DOTNET_GCgen0size=0x10000000
export LD_LIBRARY_PATH="$bin" DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0
case "$2" in core) host=("$(command -v dotnet)" "$bin/numtext.dll");; aot) host=("$bin/numtext");; *) host=(mono "$bin/numtext.exe");; esac
valgrind --tool=callgrind --smc-check=all-non-file --callgrind-out-file="$D/o" "${host[@]}" count "$3" > "$D/log" 2>&1
empty=0
for f in $(ls "$D"/o.* | sort -V); do
  t=$(sed -n 's/^desc: Trigger: Client Request: //p' "$f")
  c=$(sed -n 's/^\(summary\|totals\): //p' "$f" | head -1)
  [ "${t%% *}" = row ] || continue
  if [ "$t" = "row empty" ]; then empty=$c; continue; fi
  echo "${t#row } $c $empty" | awk '{ printf "%-36s %7.0f\n", $1, ($2 - $3) / 10000 }'
done
