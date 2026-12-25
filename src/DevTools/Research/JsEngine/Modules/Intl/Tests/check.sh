#!/usr/bin/env bash
# check.sh [NAME]...: the module against Node, which has to have the ICU and CLDR that ../Data/fetch.sh names (Node 24.22.1: ICU 78.3, whose data is that of CLDR 48.2). Each
# NAME.js here runs in both, in every language, and has to give the same lines. NAME.txt, if it is there, has the lines that are other ones on purpose; UPDATE=1 writes it anew.
# hostile.js runs in ours alone: Node 24 does not come back from one of its calls. Then the limits, Limits.cs, in three parts. SCRIPT="A.ts B.ts": with these parts in TypeScript in place of those in C#, ../Script. JOBS files at the same time, one for each two processors when it is not set: a file runs in two programs.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
icu="$(node -p process.versions.icu)"; [ "$icu" = 78.3 ] || { echo "Node has ICU $icu and not 78.3: lines will differ because of that"; bad=1; }
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -o "$tmp/out" > "$tmp/build" || { cat "$tmp/build"; exit 1; }
[ $# -gt 0 ] || set -- $(cd "$here" && ls ./*.js | sed 's/^..//; s/\.js$//')
one() { # NAME
  local name="$1" node="$tmp/$1.node" ours="$tmp/$1.ours" error="$tmp/$1.error" other="$tmp/$1.diff" known="$here/$1.txt" good=0
  dotnet "$tmp/out/intl-tests.dll" run "$here/$name.js" ${SCRIPT:+--script $SCRIPT} > "$ours" 2> "$error" &
  if [ "$name" = hostile ]; then echo "done true" > "$node"; else node -e "process.stdout.write(String((0, eval)(require('fs').readFileSync('$here/$name.js', 'utf8'))) + '\n')" > "$node" 2> "$node.error" || { echo "$name: Node fails"; head -5 "$node.error"; good=1; }; fi
  wait
  diff "$node" "$ours" | grep '^[<>]' > "$other"
  if [ -n "${UPDATE:-}" ] && [ -s "$other" ]; then cp "$other" "$known"; fi
  [ -e "$known" ] || known=/dev/null
  if [ -s "$node" ] && cmp -s "$other" "$known"; then echo "$name: $(wc -l < "$node") lines, $(grep -c '^<' "$known") other ones on purpose"; else echo "$name: differs"; diff "$known" "$other" | head -8 | cut -c1-300; head -3 "$error"; good=1; fi
  return $good
}
export -f one; export here tmp
jobs="${JOBS:-$((($(nproc) + 1) / 2))}"
printf '%s\n' "$@" | xargs -P "$jobs" -I{} bash -c 'one "$1" > "$tmp/$1.said" 2>&1 || touch "$tmp/$1.bad"' _ {}
for k in 0 1 2; do dotnet "$tmp/out/intl-tests.dll" limits $k 3 > "$tmp/limits$k" 2>&1 & done; wait
for k in 0 1 2; do grep -q '^LIMITS_PASS' "$tmp/limits$k" || bad=1; head -8 "$tmp/limits$k"; done
for name in "$@"; do cat "$tmp/$name.said"; [ ! -e "$tmp/$name.bad" ] || bad=1; done
exit $bad
