#!/bin/bash
# count.sh <build> <core|mono>: x86-64 instructions of one pass of each loop, counted by callgrind (.NET without
# tiered compilation) as the difference between a run of n and one of 2n passes, so the start and the JIT are not in it.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bin="${WORK:?}/$1/$2"
export DOTNET_TieredCompilation=0 DOTNET_EnableWriteXorExecute=0 DOTNET_gcConcurrent=0 DOTNET_GCgen0size=0x20000000
if [ "$2" = core ]; then host=("$(command -v dotnet)" "$bin/loops.dll"); else host=(mono "$bin/loops.exe"); fi
count() { valgrind --tool=callgrind --smc-check=all-non-file --callgrind-out-file=/dev/null "${host[@]}" "$here/$1.lua" "$2" ${3:-} 2>&1 | awk '/Collected/ { print $4 }'; }
for s in pairs ipairs next short three luaiter intable calls; do
  mode=""; [ $s = intable ] && mode=luau
  n=1000; [ $s = short ] && n=10000
  a=$(count $s $n $mode); b=$(count $s $((2 * n)) $mode)
  echo "$s $(( (b - a) / n ))"
done
