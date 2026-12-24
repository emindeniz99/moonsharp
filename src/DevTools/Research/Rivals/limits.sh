# limits.sh, sourced: what every process of an engine gets here. 1.5 GB of managed heap on .NET (a failed allocation is then the
# engine's OutOfMemoryException), 8 GB of address space for a program without .NET's setting (IL2CPP), and never the whole machine.
export DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcConcurrent=0
capped() { (ulimit -v 8388608; exec "$@"); }
# A timing starts only when nothing else computes on core 3 and the machine is not crowded; it waits at most MAXWAIT seconds and
# then says so. Two samples of /proc/stat, 2 seconds apart.
busy3() { local a b; a=($(grep '^cpu3 ' /proc/stat)); sleep 2; b=($(grep '^cpu3 ' /proc/stat)); local t=0 i; for i in 1 2 3 4 5 6 7 8; do t=$((t + b[i] - a[i])); done; echo $((100 - 100 * (b[4] + b[5] - a[4] - a[5]) / (t > 0 ? t : 1))); }
quiet() { local n=0 u; while :; do u=$(busy3); [ "$u" -le 4 ] && ! pgrep -f 'bash .*ab/ab\.sh' > /dev/null && return 0; n=$((n + 1)); [ $n -ge $((${MAXWAIT:-600} / 5)) ] && { echo "core 3 was still $u% busy"; return 0; }; sleep 3; done; }
