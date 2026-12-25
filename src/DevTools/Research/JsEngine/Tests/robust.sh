#!/usr/bin/env bash
# robust.sh PROGRAM...: about a minute of programs, texts and hosts that nobody would write. PROGRAM: the host, as for check.sh.
#   mixed   random functions with everything inside everything (fuzz_mixed.py), line by line against Node
#   broken  texts of the tests cut, doubled and mixed: a SyntaxError or it runs, and whether it is one is compared with Node, but for what this Node does not know and f() = 1 in strict code
#   host    C# that uses engines at the wrong time (Robust/Host.cs)
#   reload  a module that gets new texts while its objects live, against an engine that begins with the newest (Robust/Reloads.cs)
# SCALE=100 is a hundred times as much, FROM=1000 other seeds. Each line of a fault has the seed that makes it again.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; export here tmp; scale="${SCALE:-1}" from="${FROM:-1}" bad=0
one() { # seed, program...: nothing when both say the same
  seed="$1"; shift; f="$tmp/$seed"; python3 -B "$here/fuzz.py" mixed 1000 "$seed" > "$f.js"
  "$@" run "$f.js" 20000 2000000000 2> /dev/null | grep -v '^unhandled: ' > "$f.ours"
  if head -1 "$f.ours" | grep -q '^\(Error: the time limit is over\|RangeError: out of memory\)'; then echo "long $seed"; else
    node --max-old-space-size=3000 --no-warnings -e "process.on('unhandledRejection', () => 0); const v = require('vm').runInThisContext(require('fs').readFileSync('$f.js', 'utf8')); setTimeout(() => console.log(v()), 300);" > "$f.node" 2> /dev/null
    if grep -q '^#\|FATAL' "$f.node" || [ ! -s "$f.node" ]; then echo "long $seed"; elif cmp -s "$f.node" "$f.ours"; then echo "same $seed"
    elif ! paste -d '\001' "$f.node" "$f.ours" | awk -F '\001' '$1 != $2' | grep -qv '! RangeError'; then echo "long $seed"; else # lists, texts and depths that one of the two still takes
      echo "WRONG mixed $seed (python3 fuzz.py mixed 1000 $seed):"; diff "$f.node" "$f.ours" | head -4 | cut -c1-400; fi
  fi
  rm -f "$f.js" "$f.ours" "$f.node"
}
export -f one
seq "$from" $((from + 25 * scale - 1)) | xargs -P "$(nproc)" -I{} bash -c 'one "$@"' _ {} "$@" > "$tmp/mixed"
grep -v '^same\|^long' "$tmp/mixed" && bad=1
echo "mixed: $(grep -c '^same' "$tmp/mixed") files of 1,000 functions the same, $(grep -c '^long' "$tmp/mixed") with one that has no end"
command -v dotnet > /dev/null || { echo "broken, host: not run, they need dotnet"; exit 1; }
dotnet build "$here/Robust" -c Release -o "$tmp/robust" -v q -nologo -clp:"ErrorsOnly;NoSummary" || exit 1
dotnet "$tmp/robust/Robust.dll" broken "$from" $((20000 * scale)) "$tmp/texts" || bad=1
node "$here/Robust/node-takes.cjs" "$tmp/texts" | grep -v '^[^\t]*\t.*\(using\|accessor\|@\)\|^Node takes.*) *\(--\|++\|=\)' > "$tmp/other"; tail -1 "$tmp/other" | sed 's/^/broken against Node: /'
[ "$(wc -l < "$tmp/other")" = 1 ] || { head -5 "$tmp/other" | cut -c1-400; bad=1; }
for kind in host reload; do dotnet "$tmp/robust/Robust.dll" $kind "$from" $((1500 * scale)) || bad=1; done
exit $bad
