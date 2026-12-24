#!/bin/bash
# aba.sh <base> <build> <rounds> <core|mono|aot> [filter] [repetitions] [scale]: like ab.sh, with a second process
# of the base in every round. Prints the best time of each case, their ratio and best / best of the two base
# processes, which is the noise. A shared machine has slow phases of minutes: run it again with the same RAW folder,
# at another time, and all rounds count together.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; A=$1 B=$2 N=$3 R=$4 F=${5:-} P=${6:-4} S=${7:-0.25}
RAW="${RAW:-$(mktemp -d "${WORK:?}/aba.XXXXXX")}"; mkdir -p "$RAW"; tag=$(date +%s)
run() {
  case "$R" in
    core) DOTNET_TC_CallCountingDelayMs=0 dotnet "$WORK/$1/core/ops.dll" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
    aot) "$WORK/$1/aot/ops" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
    mono) mono "$WORK/$1/mono/ops.exe" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S" ;;
  esac
}
for k in $(seq "$N"); do
  case $((k % 3)) in 0) order="b1 r b2" ;; 1) order="r b2 b1" ;; *) order="b2 b1 r" ;; esac
  for w in $order; do if [ "$w" = r ]; then run "$B"; else run "$A"; fi > "$RAW/$w.$tag.$k"; done
done
python3 - "$RAW" <<'P'
import sys,glob,os,statistics as st
d={}
for f in sorted(glob.glob(sys.argv[1]+'/*')):
    for l in open(f):
        p=l.rstrip().split('\t'); d.setdefault(p[0],{}).setdefault(os.path.basename(f).split('.')[0],[]).append(float(p[1]))
g=[];n=[]
for c,v in d.items():
    b=min(v['b1']+v['b2']); g.append(min(v['r'])/b); n.append(min(v['b2'])/min(v['b1']))
    print('%-16s %10.1f %10.1f %6.3f   base/base %.3f   %d rounds'%(c,b,min(v['r']),g[-1],n[-1],len(v['r'])))
print('geomean %.3f   base/base %.3f'%(st.geometric_mean(g),st.geometric_mean(n)))
P
