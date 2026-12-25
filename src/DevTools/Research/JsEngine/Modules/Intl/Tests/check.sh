#!/usr/bin/env bash
# check.sh [NAME]...: the module against Node, which has to have the ICU and CLDR that ../Data/fetch.sh names (Node 24.22.1: ICU 78.3, whose data is that of CLDR 48.2). Each
# NAME.js here runs in both, in every language, and has to give the same lines. NAME.txt, if it is there, has the lines that are other ones on purpose; UPDATE=1 writes it anew.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
icu="$(node -p process.versions.icu)"; [ "$icu" = 78.3 ] || { echo "Node has ICU $icu and not 78.3: lines will differ because of that"; bad=1; }
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -o "$tmp/out" > "$tmp/build" || { cat "$tmp/build"; exit 1; }
[ $# -gt 0 ] || set -- $(cd "$here" && ls ./*.js | sed 's/^..//; s/\.js$//')
for name in "$@"; do
  node -e "process.stdout.write(String((0, eval)(require('fs').readFileSync('$here/$name.js', 'utf8'))) + '\n')" > "$tmp/node" 2> "$tmp/error" || { echo "$name: Node fails"; head -5 "$tmp/error"; bad=1; }
  dotnet "$tmp/out/intl-tests.dll" run "$here/$name.js" > "$tmp/ours" 2> "$tmp/error"
  diff "$tmp/node" "$tmp/ours" | grep '^[<>]' > "$tmp/diff"
  if [ -n "${UPDATE:-}" ]; then if [ -s "$tmp/diff" ]; then cp "$tmp/diff" "$here/$name.txt"; fi; fi
  known="$here/$name.txt"; [ -e "$known" ] || known=/dev/null
  if [ -s "$tmp/node" ] && cmp -s "$tmp/diff" "$known"; then echo "$name: $(wc -l < "$tmp/node") lines, $(grep -c '^<' "$known") other ones on purpose"; else echo "$name: differs"; diff "$known" "$tmp/diff" | head -8 | cut -c1-300; head -3 "$tmp/error"; bad=1; fi
done
exit $bad
