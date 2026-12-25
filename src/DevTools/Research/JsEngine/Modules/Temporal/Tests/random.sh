#!/usr/bin/env bash
# random.sh NODE [FROM [SEEDS [COUNT]]]: the same random calls in our engine and in NODE, a Node that has Temporal (26.15.1 was used, whose V8 14 has it without a flag). Prints what differs, and
# ends with 1 when something does. ZONES='"Europe/Paris"' adds zones to those of the script. Build Tests.csproj first. SCRIPT=hostile runs hostile.js, and texts and calendars theirs. FILE=zones.txt takes its zones in place of TimeZoneInfo.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; node="$1"; from="${2:-1}"; seeds="${3:-4}"; count="${4:-20000}"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
"$node" -e "Temporal.Now" || { echo "$node has no Temporal"; exit 2; }
one() { # SEED
  { echo "const SEED = $1, COUNT = $count, ZONES = [${ZONES:-}];"; cat "$here/${SCRIPT:-random}.js"; } > "$tmp/$1.js"
  "$node" --max-old-space-size=500 -e "console.log((0, eval)(require('fs').readFileSync('$tmp/$1.js', 'utf8')))" > "$tmp/$1.node" 2>&1
  dotnet "$here/bin/Release/net10.0/temporal-tests.dll" run "$tmp/$1.js" ${FILE:-} > "$tmp/$1.ours" 2>&1
  # V8 looks at the size of a number before it reads the next field or argument, and the standard only after the last one: then that one's error comes first, in hostile calls.
  # When two fields are wrong, the standard and V8 do not always begin with the same one, so of two errors with calendars any is right here; test262 looks at the order.
  paste "$tmp/$1.node" "$tmp/$1.ours" | awk -F'\t' -v h="${SCRIPT:-}" '$1 != $2 { a = $1; b = $2; if (h == "hostile") sub(/ (TypeError|thrown .*)$/, " RangeError", b)
    if (h == "calendars") { sub(/ (Type|Range)Error$/, " Error", a); sub(/ (Type|Range)Error$/, " Error", b) } if (a != b) print "node " $1 "\nours " $2 }' > "$tmp/$1.diff"
}
for seed in $(seq "$from" $((from + seeds - 1))); do one "$seed" & [ $((seed % 4)) = 0 ] && wait; done; wait
cat "$tmp"/*.diff > "$tmp/all"; head -"${LINES_SHOWN:-40}" "$tmp/all" | cut -c1-400
echo "${SCRIPT:-random} calls: $(cat "$tmp"/*.node | wc -l) lines, $(grep -c '^node' "$tmp/all") differ, $(cat "$tmp"/*.node | grep -c 'Error$') errors"
[ ! -s "$tmp/all" ] && [ "$(cat "$tmp"/*.node | wc -l)" -ge $((seeds * count)) ]
