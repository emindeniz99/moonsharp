#!/usr/bin/env bash
# check.sh [NODE]: builds the tests of Temporal and runs those that need nothing else; with a Node that has Temporal (random.sh) those that compare with it too, and with the
# time zones of ../../Zones/Tool/zones.sh, which come from the network the first time. test262.sh and faults.py stand alone. Ends with 1 when something is not as it should be. SEEDS=20 runs more random calls.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; node="${1:-}"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" || exit 1
ours() { timeout 100 dotnet "$here/bin/Release/net10.0/temporal-tests.dll" "$@"; }
says() { echo "$1: $2"; [ "$2" = "$3" ] || bad=1; }
ours host || bad=1
says "plain-time.js" "$(ours run "$here/plain-time.js" | head -1 | cut -c1-34)" "13:00:00 23:03:00 01:02:09.004 fun"
{ echo "const SEED = 1, COUNT = 50000;"; cat "$here/hostile.js"; } > "$tmp/hostile.js"; says "hostile calls" "$(ours run "$tmp/hostile.js" | grep -c '^[A-Z]')" 50000
{ sed -n '/^```js$/,/^```$/p' "$here/../guide.md" | grep -v '^```'; cat "$here/guide.js"; } > "$tmp/guide.js"
if [ -n "$node" ]; then
  FILE="$("$here/../../Zones/Tool/zones.sh")"; export FILE
  says "guide.js" "$(ours run "$tmp/guide.js" "$FILE")" "guide.md: 15 good, 0 bad"
  says "guide.js in Node" "$("$node" -p "(0, eval)(require('fs').readFileSync('$tmp/guide.js', 'utf8'))")" "guide.md: 15 good, 0 bad"
  "$here/random.sh" "$node" 1 "${SEEDS:-4}" 20000 || bad=1
  SCRIPT=texts "$here/random.sh" "$node" 1 "${SEEDS:-4}" 20000 || bad=1
  SCRIPT=calendars "$here/random.sh" "$node" 1 "${SEEDS:-4}" 20000 || bad=1
  SCRIPT=hostile "$here/random.sh" "$node" 1 "${SEEDS:-4}" 20000 || bad=1
  "$here/zones.sh" "$node" || bad=1
fi
[ $bad = 0 ] && echo TEMPORAL_PASS
exit $bad
