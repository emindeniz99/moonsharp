#!/usr/bin/env bash
# check.sh [NAME]...: both kinds of the module, the one in C# and the one in TypeScript, which ../Script/build.mjs makes one text of, against Node, which has to have the ICU and CLDR that
# ../Data/fetch.sh names (Node 24.22.1: ICU 78.3, whose data is that of CLDR 48.2). Each NAME.js here runs in all three, in every language, and has to give the same lines. NAME.txt,
# if it is there, has the lines that are other ones on purpose; UPDATE=1 writes it anew. hostile.js runs in ours alone: Node 24 does not come back from one of its calls.
# temporal.js needs a Node with Temporal, 26.15.1 with the same ICU: TEMPORAL_NODE=PATH. Without it the two kinds are only compared with each other. Then the
# files, Files.cs, and the limits, Limits.cs, in three parts for each kind. JOBS files at the same time, one for each two processors when it is not set.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
ZONES="$("$here/../../Zones/Tool/zones.sh")" || bad=1; export ZONES # from the network the first time
icu="$(node -p process.versions.icu)"; [ "$icu" = 78.3 ] || { echo "Node has ICU $icu and not 78.3: lines will differ because of that"; bad=1; }
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -o "$tmp/out" > "$tmp/build" || { cat "$tmp/build"; exit 1; }
node --no-warnings "$here/../Script/build.mjs" "$here"/../Languages/*.txt "$ZONES" > "$tmp/intl.js" || exit 1
[ $# -gt 0 ] || set -- $(cd "$here" && ls ./*.js | sed 's/^..//; s/\.js$//')
one() { # NAME
  local name="$1" node="$tmp/$1.node" known="$here/$1.txt" good=0 kind; [ -e "$known" ] || known=/dev/null
  dotnet "$tmp/out/intl-tests.dll" run "$here/$name.js" > "$tmp/$name.cs" 2> "$tmp/$name.cs.error" &
  dotnet "$tmp/out/intl-tests.dll" run "$here/$name.js" --text "$tmp/intl.js" > "$tmp/$name.ts" 2> "$tmp/$name.ts.error" &
  local program=node; [ "$name" != temporal ] || program="${TEMPORAL_NODE:-}"
  if [ "$name" = hostile ]; then echo "done true" > "$node"; elif [ -z "$program" ]; then wait; cp "$tmp/$name.cs" "$node"; known=/dev/null; echo "no TEMPORAL_NODE: temporal.js is not compared with Node"; else TZ=UTC "$program" -e "process.stdout.write(String((0, eval)(require('fs').readFileSync('$here/$name.js', 'utf8'))) + '\n')" > "$node" 2> "$node.error" || { echo "$name: Node fails"; head -5 "$node.error"; good=1; }; fi
  wait
  if [ -n "${UPDATE:-}" ]; then diff "$node" "$tmp/$name.cs" | grep '^[<>]' > "$tmp/$name.new" && { known="$here/$name.txt"; cp "$tmp/$name.new" "$known"; }; fi
  for kind in cs ts; do
    diff "$node" "$tmp/$name.$kind" | grep '^[<>]' > "$tmp/$name.$kind.diff"
    if ! [ -s "$node" ] || ! cmp -s "$tmp/$name.$kind.diff" "$known"; then echo "$name.$kind: differs"; diff "$known" "$tmp/$name.$kind.diff" | head -8 | cut -c1-300; head -3 "$tmp/$name.$kind.error"; good=1; fi
  done
  [ $good = 1 ] || echo "$name: $(wc -l < "$node") lines, $(grep -c '^<' "$known") other ones on purpose"
  return $good
}
export -f one; export here tmp
jobs="${JOBS:-$((($(nproc) + 1) / 2))}"
printf '%s\n' "$@" | xargs -P "$jobs" -I{} bash -c 'one "$1" > "$tmp/$1.said" 2>&1 || touch "$tmp/$1.bad"' _ {}
dotnet "$tmp/out/intl-tests.dll" files --text "$tmp/intl.js" || bad=1
for k in 0 1 2; do dotnet "$tmp/out/intl-tests.dll" limits $k 3 > "$tmp/limits$k" 2>&1 & done; wait
for k in 0 1 2; do dotnet "$tmp/out/intl-tests.dll" limits $k 3 --text "$tmp/intl.js" > "$tmp/limits$((k + 3))" 2>&1 & done; wait
for k in 0 1 2 3 4 5; do grep -q '^LIMITS_PASS' "$tmp/limits$k" || bad=1; head -8 "$tmp/limits$k"; done
for name in "$@"; do cat "$tmp/$name.said"; [ ! -e "$tmp/$name.bad" ] || bad=1; done
exit $bad
