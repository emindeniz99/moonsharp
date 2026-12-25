#!/bin/bash
# prove.sh <build> <count> <seed> [build of the base]: writes <count> doubles of the generator and compares their texts in a
# Lua 5.2 and a Lua 5.5 script on .NET 8 and Mono with lua5.2 and with Lua 5.5 themselves (LUA55, default lua5.5), and the
# shortest text on both with .NET's on the base build (default: the build itself, so only Mono is compared).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; cd "${WORK:?}"; b=$1; base=${4:-$1}; L55=${LUA55:-lua5.5}
dotnet $b/core/numtext.dll gen d.bin $2 $3
lua5.2 "$here/real.lua" d.bin | md5sum > h-r52 & $L55 "$here/real.lua" d.bin | md5sum > h-r55 & wait
dotnet $b/core/numtext.dll texts 5.2 d.bin | md5sum > h-c52 & dotnet $b/core/numtext.dll texts 5.5 d.bin | md5sum > h-c55 & wait
mono $b/mono/numtext.exe texts 5.2 d.bin | md5sum > h-m52 & mono $b/mono/numtext.exe texts 5.5 d.bin | md5sum > h-m55 & wait
dotnet $base/core/numtext.dll shortest d.bin | md5sum > h-sref & dotnet $b/core/numtext.dll shortest d.bin | md5sum > h-sc &
mono $b/mono/numtext.exe shortest d.bin | md5sum > h-sm & wait
bad=0
for v in 52 55; do for rt in c m; do cmp -s h-r$v h-$rt$v && echo "seed $3 Lua $v $rt: same" || { echo "seed $3 Lua $v $rt: DIFFERENT"; bad=1; }; done; done
for rt in c m; do cmp -s h-sref h-s$rt && echo "seed $3 shortest $rt: same" || { echo "seed $3 shortest $rt: DIFFERENT"; bad=1; }; done
exit $bad
