#!/bin/bash
# pair.sh <old msrun.dll> <new msrun.dll> <first seed> <last seed> [programs per seed]
# Random programs on two builds of MoonSharp, from source and from bytecode, error positions included.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); old=$(realpath "$1"); new=$(realpath "$2"); n=${5:-1000}
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
cd "$here"; export LUA_LOCATIONS=1 DOTNET_GCHeapHardLimit=${DOTNET_GCHeapHardLimit:-0x80000000}
status=0
for seed in $(seq "$3" "$4"); do for generator in programs.py kinds.py; do
  python3 $generator "$seed" "$n" > "$work/p"
  for mode in "" bc; do
    timeout 300 dotnet "$old" harness.lua "$work/p" $mode > "$work/old" || echo "old: exit $?"
    timeout 300 dotnet "$new" harness.lua "$work/p" $mode > "$work/new" || echo "new: exit $?"
    if cmp -s "$work/old" "$work/new"; then echo "$generator $seed ${mode:-source}: same ($(grep -c '^#' "$work/old") programs)"
    else status=1; echo "$generator $seed ${mode:-source}: DIFFER"; STRICT=1 python3 compare.py "$work/old" "$work/new" "$work/p" 3; fi
  done
done; done
exit $status
