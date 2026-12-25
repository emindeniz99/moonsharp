#!/usr/bin/env bash
# random.sh NODE [FROM [SEEDS [COUNT]]]: the same random calls in our engine and in NODE, a Node that has Temporal (26.15.1 was used, whose V8 14 has it without a flag). Prints what differs, and
# ends with 1 when something does. ZONES='"Europe/Paris"' adds zones to those of the script. Build Tests.csproj first.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; node="$1"; from="${2:-1}"; seeds="${3:-4}"; count="${4:-20000}"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
one() { # SEED
  { echo "const SEED = $1, COUNT = $count, ZONES = [${ZONES:-}];"; cat "$here/random.js"; } > "$tmp/$1.js"
  "$node" -e "console.log((0, eval)(require('fs').readFileSync('$tmp/$1.js', 'utf8')))" > "$tmp/$1.node" 2>&1
  dotnet "$here/bin/Release/net10.0/temporal-tests.dll" run "$tmp/$1.js" > "$tmp/$1.ours" 2>&1
  diff "$tmp/$1.node" "$tmp/$1.ours" | grep '^[<>]' > "$tmp/$1.diff"
}
for seed in $(seq "$from" $((from + seeds - 1))); do one "$seed" & [ $((seed % 4)) = 0 ] && wait; done; wait
cat "$tmp"/*.diff > "$tmp/all"; head -"${LINES_SHOWN:-40}" "$tmp/all" | cut -c1-400
echo "random calls: $(cat "$tmp"/*.node | wc -l) lines, $(grep -c '^<' "$tmp/all") differ, $(cat "$tmp"/*.node | grep -c 'Error$') errors"
[ ! -s "$tmp/all" ]
