#!/bin/bash
# run.sh <rounds> <command...>: every case, the counts and the retained memory with one runtime, each in
# a process of its own. Build first, and hold the lock around the whole run:
#   flock -o /tmp/moonsharp-heavy.lock run.sh 15 dotnet <out>/udcache.dll
#   flock -o /tmp/moonsharp-heavy.lock run.sh 15 mono <out>/udcache.exe
rounds=$1; shift
cases="call_same typed_same typed_kept typed_100 typed_1000 typed_new typed_struct property_same method_this method_new"
date -u; uptime
echo "| Case | Cache | ns per operation, median (range) | Ratio to off, median (range) |"
echo "|---|---|---:|---:|"
for c in $cases; do
	timeout 300 "$@" "$c" "$rounds" || echo "| $c | FAILED |"
done
echo
echo "| Case | Cache | Bytes per operation | Collections (gen 0/1/2) in 2M | ns per operation alone, median of 5 (range) |"
echo "|---|---|---:|---:|---:|"
for c in $cases; do
	for m in None WeakTable Recent; do
		timeout 300 "$@" count "$c" "$m" || echo "| $c | $m | FAILED |"
	done
done
echo
echo "| Cache | Live objects | Managed bytes per object | Resident bytes per object | Collect(0) ms | Collect() ms |"
echo "|---|---:|---:|---:|---:|---:|"
for m in None WeakTable Recent; do
	timeout 300 "$@" retained "$m" 100000 || echo "| $m | FAILED |"
done
uptime
