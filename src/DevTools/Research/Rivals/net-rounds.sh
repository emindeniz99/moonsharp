#!/bin/bash
# net-rounds.sh OUT ROUNDS "BUILD[,VAR=x...] ..." COMMAND...: the builds of out/net in turn, shuffled each round, on .NET 10.
# On cores 2 and 3: with one core .NET's background compiler does not finish (measured: a loop at 1187 ns instead of 282). The time is
# the processor time of the thread that runs the loop.
# The first build runs twice a round ("again"). A round in which the two differ by more than 5% (geometric mean of its loops) is
# repeated, at most ROUNDS times in all; its files go to OUT/bad. KEEP=1 keeps every round: .NET's profile-guided compiler gives a
# process one of several versions of an interpreter's main method, and two runs of one build then differ by themselves. Files: OUT/<column>.<round>
. /home/user/rivals/env.sh; . $R/report/limits.sh; o=$1; r=$2; V=$3; shift 3; mkdir -p $o/bad; extra=$r; k=1
while [ $k -le $r ]; do
  echo "round $k, $(date +%T), load $(cut -d' ' -f1-3 /proc/loadavg)"
  for v in $(python3 -c "import random,sys; l=sys.argv[1].split(); l=['%d:%s'%(i,x) for i,x in enumerate(l)]+['again:'+l[0]]; random.shuffle(l); print(*l)" "$V"); do
    t=${v%%:*}; x=${v#*:}; b=${x%%,*}; e=$(echo "$x" | tr ',' '\n' | tail -n +2); quiet
    env WARM=1 $e flock /home/user/ab/core3.lock timeout 600 taskset -c ${CORES:-2,3} dotnet $R/out/net/$b/app.dll "$@" > $o/$t.$k 2>&1 || echo "$v failed in round $k: $(tail -1 $o/$t.$k)"
  done
  if python3 $R/report/noise.py $o/0.$k $o/again.$k || [ $extra -le 0 ] || [ "${KEEP:-}" = 1 ]; then k=$((k + 1)); else extra=$((extra - 1)); mv $o/*.$k $o/bad/; fi
done; echo ROUNDS DONE
