#!/bin/bash
# bnet.sh NAME ENGINE LIB GENERATOR
. /home/user/rivals/env.sh; cd $R; rm -rf report/net/obj
taskset -c 0,1 dotnet build report/net/Rivals.csproj -c Release -m:2 -v q -nologo -p:Engine=$2 -p:Lib=$R/lib/$3 -p:Generator=$R/lib/gen/$4 -o $R/out/net/$1 2>&1 | grep -E 'error|Error' | sort -u | head -12
