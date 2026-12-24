#!/bin/bash
# ab.sh <A> <B> <rounds> <core|mono|aot> [filter] [repetitions] [scale]: builds of build.sh in alternating
# processes; prints the minimum and the median per case. TC=0 turns tiered compilation off: on a busy
# machine the optimised code can come after the warm-up, and the row then compares two compilers.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; A=$1 B=$2 N=$3 R=$4 F=${5:-} P=${6:-3} S=${7:-0.5}
T="$(mktemp -d "${WORK:?}/ab.XXXXXX")"
run() {
  if [ "$R" = core ]; then DOTNET_TC_CallCountingDelayMs=0 DOTNET_TieredCompilation=${TC:-1} dotnet "$WORK/$1/core/ops.dll" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S"
  elif [ "$R" = aot ]; then "$WORK/$1/aot/ops" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S"
  else mono "$WORK/$1/mono/ops.exe" time "${OPS:-$here/ops.lua}" "$F" "$P" "$S"; fi
}
for k in $(seq "$N"); do
  if [ $((k % 2)) = 1 ]; then run "$A" > "$T/a$k"; run "$B" > "$T/b$k"; else run "$B" > "$T/b$k"; run "$A" > "$T/a$k"; fi
done
python3 - "$T" "$N" <<'P'
import sys,statistics as st,collections
T,N=sys.argv[1],int(sys.argv[2]); d=collections.OrderedDict(); by={}
for k in range(1,N+1):
    for s in 'ab':
        for l in open('%s/%s%d'%(T,s,k)):
            p=l.rstrip().split('\t'); d.setdefault(p[0],{'a':[],'b':[]})[s].append(float(p[1])); by[p[0],s]=p[2]
rs=[];ms=[]
for n,v in d.items():
    a,b=v['a'],v['b']; r1=min(b)/min(a); r2=st.median(b)/st.median(a); rs.append(r1);ms.append(r2)
    print('%-16s min %9.1f %9.1f %6.3f  med %9.1f %9.1f %6.3f  B %s/%s%s'%(n,min(a),min(b),r1,st.median(a),st.median(b),r2,by[n,'a'],by[n,'b'],'  <-- slower' if r1>1.02 and r2>1.02 else ''))
g=lambda x: st.geometric_mean(x)
print('geomean min %.3f med %.3f'%(g(rs),g(ms)))
P
