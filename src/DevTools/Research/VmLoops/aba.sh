#!/bin/bash
# aba.sh <base> <build>[,<build>...] <rounds> <core|mono|aot> [filter] [repetitions] [scale]: like ab.sh, for any
# number of builds, with a second process of the base ("again") in every round. Prints for each case and build the
# best time / the best of the base, and the middle of the ratios of each round; "again" is the noise. A shared
# machine has slow phases of minutes: run it again with the same RAW folder, at another time, and all rounds count.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; A=$1 N=$3 R=$4 F=${5:-} P=${6:-4} S=${7:-0.25}
RAW="${RAW:-$(mktemp -d "${WORK:?}/aba.XXXXXX")}"; mkdir -p "$RAW"; tag=$(date +%s)
order=(base again $(echo "$2" | tr , ' ')); n=${#order[@]}
run() {
  case "$R" in
    core) DOTNET_TC_CallCountingDelayMs=0 dotnet "$WORK/$1/core/ops.dll" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
    aot) "$WORK/$1/aot/ops" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
    mono) mono "$WORK/$1/mono/ops.exe" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
  esac
}
for k in $(seq "$N"); do
  for i in $(seq 0 $((n - 1))); do
    name=${order[$(((i + k) % n))]}; build=$name
    case $name in base | again) build=$A ;; esac
    run "$build" > "$RAW/$name.$tag-$k"
  done
done
python3 - "$RAW" <<'P'
import sys,glob,os,math,statistics as st
d={}
for f in sorted(glob.glob(sys.argv[1]+'/*')):
    w,k=os.path.basename(f).rsplit('.',1)
    for l in open(f):
        p=l.rstrip().split('\t'); d.setdefault(p[0],{}).setdefault(w,{})[k]=float(p[1])
names=sorted({w for c in d.values() for w in c}-{'base','again'})+['again']
best={w:[] for w in names}; middle={w:[] for w in names}
print('%-16s %11s'%('best / middle','base ns'),*('%15s'%w for w in names))
for c,r in d.items():
    base=min([*r['base'].values(),*r['again'].values()])
    for w in names:
        best[w].append(min(r[w].values())/(min(r['base'].values()) if w=='again' else base))
        middle[w].append(st.median(r[w][k]/r['base'][k] for k in r[w]))
    print('%-16s %11.1f'%(c,base),*('  %6.3f %6.3f'%(best[w][-1],middle[w][-1]) for w in names))
mean=lambda x: math.exp(sum(map(math.log,x))/len(x))
print('%-16s %11s'%('geometric mean',''),*('  %6.3f %6.3f'%(mean(best[w]),mean(middle[w])) for w in names))
P
