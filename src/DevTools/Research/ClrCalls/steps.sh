#!/bin/bash
# steps.sh <build> <core|mono|il2cpp> <mode> [filter] [scale]: x86-64 instructions per operation of the machine code that
# really runs, counted by stepping through it (../VmLoops/cg.c). Prints name and instructions of each case and the folder
# with the traces; steps.py shows where the instructions go. Takes about 30 us per instruction, so the scale is small.
# il2cpp runs $WORK/<build>/il2cpp/app, a program of ../UnityLocal/unity-il2cpp.sh (README.md).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bin="${WORK:?}/$1/$2"; export STEPS="$WORK/steps/$1-$2-$$"; mkdir -p "$STEPS"
export LD_LIBRARY_PATH="$WORK/$1/core" DOTNET_TieredCompilation="${TIERED:-1}" DOTNET_PerfMapEnabled=1
case "$2" in core) host=("$(command -v dotnet)" "$bin/calls.dll") ;; mono) host=(mono --jitmap "$bin/calls.exe") ;; *) host=("$bin/app"); cd "$bin" ;; esac
"${host[@]}" count "$here/calls.lua" "$3" "${4:-}" "${5:-0.005}" & pid=$!
wait $pid
if [ -f "/tmp/perf-$pid.map" ]; then mv "/tmp/perf-$pid.map" "$STEPS/map"; rm -f "/tmp/perfinfo-$pid.map"; fi
while read -r i name n _; do
  if [ -f "$STEPS/$i" ]; then echo "$name $(($(stat -c %s "$STEPS/$i") / 16 / n))"; fi
done < "$STEPS/labels" | awk '{ printf "%-18s %7d\n", $1, $2 }'
echo "$STEPS"
