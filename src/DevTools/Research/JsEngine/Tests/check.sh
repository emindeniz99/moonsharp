#!/usr/bin/env bash
# check.sh PROGRAM...: the tests of the engine against Node. PROGRAM: the host, such as "dotnet out/app.dll" or a NativeAOT program. SEEDS=20 random files of each kind.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; games="$here/../../VmLoops/games.js"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
node_text() { node --no-warnings -e "process.on('unhandledRejection', e => console.log('unhandled: ' + e)); const v=require('vm').runInThisContext(require('fs').readFileSync('$1','utf8')); if (typeof v === 'function') setTimeout(() => console.log(v()), 1); else console.log(v)" > "$tmp/node" 2> "$tmp/error"; }
compare() { # name, file
  node_text "$2"; "${app[@]}" run "$2" > "$tmp/ours" 2> "$tmp/error"
  if [ -s "$tmp/node" ] && cmp -s "$tmp/node" "$tmp/ours"; then lines=$((lines + $(wc -l < "$tmp/node"))); else echo "$1: differs"; diff "$tmp/node" "$tmp/ours" | head -4 | cut -c1-300; head -3 "$tmp/error"; bad=1; fi
}
app=("$@")
for f in "$games" "$here/more.js"; do
  node -e "const g=(0,eval)(require('fs').readFileSync('$f','utf8'));for(const k in g){const r=g[k](Math.max(1,Math.floor(g[k].steps*0.05)));console.log(k+'\t'+(r===undefined?'nil':Number(r.toPrecision(10))))}" > "$tmp/node"
  "${app[@]}" check "$f" > "$tmp/ours"; if cmp -s "$tmp/node" "$tmp/ours"; then echo "$(basename "$f"): $(wc -l < "$tmp/node") the same"; else echo "$(basename "$f"): differs"; diff "$tmp/node" "$tmp/ours" | head -4; bad=1; fi
done
for f in "$here"/*.js; do [ "$f" = "$here/more.js" ] || { lines=0; compare "$(basename "$f")" "$f"; echo "$(basename "$f"): $lines lines the same"; }; done
"${app[@]}" run "$here/types.ts" 2>&1 | diff "$here/types.txt" - > "$tmp/ours" && echo "types.ts: as expected" || { echo "types.ts: differs"; head -4 "$tmp/ours"; bad=1; }
node "$here/modules/main.mjs" > "$tmp/node" 2>&1; "${app[@]}" run "$here/modules/main.mjs" > "$tmp/ours" 2>&1
if cmp -s "$tmp/node" "$tmp/ours"; then echo "modules: $(wc -l < "$tmp/node") lines the same"; else echo "modules: differ"; diff "$tmp/node" "$tmp/ours" | head -40 | cut -c1-300; bad=1; fi
for kind in programs regexp numbers strings; do
  lines=0
  for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/fuzz.py" $kind 2000 "$seed" > "$tmp/f.js"; compare "$kind $seed" "$tmp/f.js"; done
  echo "random $kind: $lines lines the same"
done
lines=0
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/arrays-fuzz.py" 1000 "$seed" > "$tmp/f.js"; compare "arrays $seed" "$tmp/f.js"; done
echo "random calls of arrays and maps: $lines lines the same"
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do # nothing may end the host
  python3 "$here/hostile.py" "$seed" 20000 > "$tmp/f.js"; got=$("${app[@]}" run "$tmp/f.js" 20000 500000000 2>&1 | grep -v "^unhandled"); [ "$got" = "done true" ] || { echo "hostile $seed: ${got:0:300}"; bad=1; }
done; echo "hostile calls: ${SEEDS:-5} times 20,000"
exit $bad
