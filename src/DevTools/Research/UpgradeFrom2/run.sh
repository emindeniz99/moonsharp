#!/usr/bin/env bash
# Runs the tutorials of the original and a host of 2016 on MoonSharp 2.0.0 from NuGet, then on this repository with
# Lua 5.2 set and as Lua 5.5, on Mono, and shows what differs. Needs dotnet, mono and nuget.org. About two minutes.
#   src/DevTools/Research/UpgradeFrom2/run.sh [folder for the builds]      results/ gets the six outputs
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
work=${1:-$(mktemp -d)}
plain() { sed -E 's/(table|function): [0-9A-Fa-f]{8}/\1: ADDR/g' | head -c 400000; }

for what in host tutorials; do
    rm -rf "$here/$what/obj"    # the two builds have other packages
    dotnet build -c Release "$here/$what" -p:Old=true -o "$work/$what-old" -clp:ErrorsOnly -v quiet
    rm -rf "$here/$what/obj"
    dotnet build -c Release "$here/$what" -o "$work/$what-new" -clp:ErrorsOnly -v quiet
    rm -rf "$here/$what/obj"
    rm -f "$work/dump-2.0.0.bin"
    (cd "$work/$what-old" && timeout 120 mono $what.exe 2>&1 | plain > "$here/results/$what-2.0.0.txt") || true
    (cd "$work/$what-new" && LUA52=1 timeout 120 mono $what.exe 2>&1 | plain > "$here/results/$what-lua52.txt") || true
    (cd "$work/$what-new" && timeout 120 mono $what.exe 2>&1 | plain > "$here/results/$what-lua55.txt") || true
    for version in lua52 lua55; do
        echo "== $what: $(wc -l < "$here/results/$what-2.0.0.txt") lines on 2.0.0, $(diff "$here/results/$what-2.0.0.txt" "$here/results/$what-$version.txt" | grep -c '^<' || true) differ as $version"
    done
done
echo "diff $here/results/host-2.0.0.txt $here/results/host-lua52.txt shows them"
