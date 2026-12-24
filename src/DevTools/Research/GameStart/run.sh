#!/bin/bash
# run.sh [rounds]: builds for .NET 8, NativeAOT and Mono, runs every step in a process of its own, and prints the median.
# WORK is a scratch folder. One process at a time: these are times. IL2CPP is the folder of an app that README.md says how
# to build: with it, that one is measured instead of the three, once for time and once for bytes.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; W="${WORK:?}"; N=${1:-7}
python3 "$here/inputs.py" "$W/in"
b() { dotnet "$1" "$here" -c Release -p:Types="$W/in/Types.cs" -nologo -v q -clp:ErrorsOnly "${@:2}" > "$W/build.log" 2>&1 || { cat "$W/build.log"; exit 1; }; }
if [ -z "${SKIP_BUILD:-}${IL2CPP:-}" ]; then
  b build -f net8.0 -o "$W/core"; b build -f net472 -o "$W/mono"; b publish -f net8.0 -r linux-x64 -p:Aot=true -o "$W/aot"
fi
[ -f "$W/in/game.luac" ] || dotnet "$W/core/gamestart.dll" "$W/in" dump
run() { case $1 in core) dotnet "$W/core/gamestart.dll" "${@:2}";; mono) mono "$W/mono/gamestart.exe" "${@:2}";; aot) "$W/aot/gamestart" "${@:2}";; il2cpp) (cd "$IL2CPP" && ./app "${@:2}");; il2cpp-bytes) (cd "$IL2CPP" && ./app "${@:2}" bytes);; esac; }
runtimes="aot core mono"; [ -z "${IL2CPP:-}" ] || runtimes="il2cpp il2cpp-bytes"
for r in $runtimes; do
  : > "$W/$r.txt"
  for k in $(seq "$N"); do
    for p in Preset_HardSandbox Preset_SoftSandbox Preset_Default Preset_Complete; do run $r "$W/in" script $p; done
    for m in Reflection LazyOptimized Preoptimized generated; do run $r "$W/in" types $m; done
    for v in source bytecode stripped; do run $r "$W/in" load $v; done
  done >> "$W/$r.txt"
  echo "== $r: step, first run us, allocated KB, kept KB, later runs us, allocated KB, heap grown by KB"
  python3 - "$W/$r.txt" <<'P'
import collections, statistics, sys
d = collections.OrderedDict()
for l in open(sys.argv[1]):
    f = l.rstrip('\n').split('\t'); d.setdefault(f[0], []).append([float(x) if x != '-' else -1 for x in f[1:]])
for k, v in d.items():
    print('%-32s' % k, ' '.join('%10.1f' % statistics.median(c) for c in zip(*v)))
P
done
