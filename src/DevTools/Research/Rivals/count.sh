#!/bin/bash
# count.sh BUILD FILE LOOP SCALE [VAR=x...]: instructions of one loop of the IL2CPP program without the incremental collector, by
# callgrind; the first functions by their own instructions, and the total per operation. Four runs of the loop.
. /home/user/rivals/env.sh; b=$1; f=$2; l=$3; s=$4; shift 4; o=$R/out/cg/$b.$l; mkdir -p $R/out/cg
cd $R/out/il2cpp/$b/plain && env "$@" taskset -c 0-2 timeout 280 valgrind --tool=callgrind --callgrind-out-file=$o --toggle-collect='App_Time*' ./app-0 games $f $l 3 $s > $o.log 2>&1
echo "== $b $l"; grep 'Collected' $o.log; callgrind_annotate --threshold=95 $o | grep -E '^ *[0-9,]+ \(' | sed -E 's/_m[0-9A-F]{40}//; s/\[.*//; s/\?\?\?://' | head -${TOP:-22}
