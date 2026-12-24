#!/bin/bash
# il2cpp-rounds.sh OUT ROUNDS inc|plain "BUILD[,VAR=x...] ..." COMMAND...: the builds of out/il2cpp in turn on core 3, in each round
# all four link orders, shuffled. The first build runs twice in a block ("again"). A block (one order) in which the two differ by more
# than 5% (geometric mean of its loops) is repeated, at most 4 * ROUNDS times in all; its files go to OUT/bad. Files: OUT/<column>.<round><order>
. /home/user/rivals/env.sh; . $R/report/limits.sh; o=$1; r=$2; m=$3; V=$4; shift 4; mkdir -p $o/bad; o=$(cd $o && pwd); extra=$((4 * r))
for k in $(seq $r); do for n in ${ORDERS:-0 1 2 3}; do while :; do
  quiet
  for v in $(python3 -c "import random,sys; l=sys.argv[1].split(); l=['%d:%s'%(i,x) for i,x in enumerate(l)]+['again:'+l[0]]; random.shuffle(l); print(*l)" "$V"); do
    t=${v%%:*}; x=${v#*:}; b=${x%%,*}; e=$(echo "$x" | tr ',' '\n' | tail -n +2)
    (cd $R/out/il2cpp/$b/$m && ulimit -v 8388608 && env $e flock /home/user/ab/core3.lock timeout 600 taskset -c 3 ./app-$n "$@") > $o/$t.$k$n 2>&1 || echo "$v failed in round $k order $n: $(tail -1 $o/$t.$k$n)"
  done
  if python3 $R/report/noise.py $o/0.$k$n $o/again.$k$n || [ $extra -le 0 ]; then break; fi; extra=$((extra - 1)); mv $o/*.$k$n $o/bad/
done; done; echo "round $k $(date +%T), load $(cut -d' ' -f1-3 /proc/loadavg)"; done; echo ROUNDS DONE
