#!/usr/bin/env bash
# The register VM against the stack VM as IL2CPP code, for speed and size, without an engine or a licence.
#
# Usage: il2cpp.sh UNITY_DATA_DIR OUT [BASE_REF [ROUNDS]]
#   UNITY_DATA_DIR: the editor's files, as UnityLocal/README.md says (TOOLS, JOBS, RULE_SET as there)
#   OUT: a scratch folder. BASE_REF: what to compare with, default f3093699. ROUNDS: default 11
#   APPS=1: the two programs in OUT are built already, only measure
#
# Builds this checkout and a worktree of BASE_REF, each into a program of its own with Unity's linker, il2cpp and
# libil2cpp, and runs them in turn, this checkout with register code and without. OUT/report.md has the best and the
# middle time of each loop, their ratios (registers / base, stack / base; base / base is a second process of the base,
# the noise) and the sizes. The first build takes about 25 minutes
# with 2 jobs, the second as long.
set -euo pipefail
if [ $# -lt 2 ]; then
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
  exit 2
fi
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../.." && pwd)"
data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; base="${3:-f3093699}"; rounds="${4:-11}"
loops="$here/../VmLoops"

if [ "${APPS:-0}" != 1 ]; then
  [ -d "$out/base-src" ] || git -C "$repo" worktree add --detach "$out/base-src" "$base"
  for build in base this; do
    if [ $build = base ]; then src="$out/base-src"; else src="$repo"; fi
    "$src/tools/upm/stage-local-package.sh"
    "$src/src/DevTools/Research/UnityLocal/unity-il2cpp.sh" "$data" "$out/$build" "$here/Il2Cpp.cs"
  done
fi

rm -rf "$out/runs"; mkdir -p "$out/runs"
run() { (cd "$out/$1/build" && REGISTER_VM=$([ "$2" = this ] && echo 1 || echo 0) ./app "$3" "$4" 5 0.5) >> "$out/runs/$2.$5"; }
for k in $(seq "$rounds"); do
  order=(base this again off)
  for i in 0 1 2 3; do
    name=${order[$(((i + k) % 4))]}
    case $name in again) app=base ;; off) app=this ;; *) app=$name ;; esac
    run "$app" "$name" "$loops/ops.lua" game_ "$k"
    run "$app" "$name" "$loops/numeric.lua" "" "$k"
  done
  echo "round $k of $rounds"
done

python3 - "$out" "$rounds" > "$out/report.md" <<'P'
import sys, os, statistics as st
out, rounds = sys.argv[1], int(sys.argv[2])
times = {}
for name in ('base', 'this', 'again', 'off'):
    for k in range(1, rounds + 1):
        for line in open('%s/runs/%s.%d' % (out, name, k)):
            p = line.rstrip().split('\t')
            times.setdefault(p[0], {}).setdefault(name, []).append(float(p[1]))
print('| Loop | base ns | registers ns | best | middle | stack / base | base / base |\n|---|---:|---:|---:|---:|---:|---:|')
best, off = {'game': [], 'numeric': []}, {'game': [], 'numeric': []}
for loop, t in times.items():
    b, a, c, o = min(t['base']), min(t['this']), min(t['again']), min(t['off'])
    best['game' if loop.startswith('game_') else 'numeric'].append(a / b)
    print('| `%s` | %.1f | %.1f | %.3f | %.3f | %.3f | %.3f |' % (loop, b, a, a / b, st.median(t['this']) / st.median(t['base']), o / b, c / b))
    off['game' if loop.startswith('game_') else 'numeric'].append(o / b)
for group, r in best.items():
    print('| %s, geometric mean | | | %.3f | | %.3f | |' % (group, st.geometric_mean(r), st.geometric_mean(off[group])))
print('\n| File | base | this | difference |\n|---|---:|---:|---:|')
def size(build, name):
    for folder, _, files in os.walk('%s/%s/build' % (out, build)):
        if name in files:
            return os.path.getsize(os.path.join(folder, name))
    return 0
for name in ('app', 'global-metadata.dat'):
    b, a = size('base', name), size('this', name)
    print('| %s | %d | %d | %+d |' % (name, b, a, a - b))
P
cat "$out/report.md"
