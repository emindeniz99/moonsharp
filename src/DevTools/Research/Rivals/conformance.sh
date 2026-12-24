#!/bin/bash
# conformance.sh NAME [VAR=x...]: the 6,097 cases of MoonSharp.Interpreter.Tests/Lua52Differential on one engine (its .NET build),
# compared with the output of the reference Lua 5.2.4. A case that ends the process counts as crash.
# Each process gets the limits of limits.sh, and 20 s a case (HANG).
. /home/user/rivals/env.sh; . $R/report/limits.sh; n=$1; shift; D=$R/ms-b/src/MoonSharp.Interpreter.Tests/Lua52Differential; W=$R/tmp/conf-$n$(echo "$*" | tr -d ' =')
rm -rf $W; mkdir -p $W; cp -r $D/{run.lua,run_fork.sh,compare.py,cases,expected} $W/; mkdir -p $W/observed; sed -i 's/timeout -k 5 60/timeout -k 5 20/' $W/run_fork.sh
for c in $(cd $W/cases && ls *.lua | sed 's/\.lua//'); do env "$@" taskset -c 0-2 $W/run_fork.sh $c dotnet $R/out/net/$n/app.dll run; echo "$c $(python3 -I $W/compare.py $W/expected/$c.txt $W/observed/$c.txt 2>&1 | tail -1)"; done
