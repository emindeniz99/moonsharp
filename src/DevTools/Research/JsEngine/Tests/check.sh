#!/usr/bin/env bash
# check.sh PROGRAM...: the tests of the engine against Node. PROGRAM: the host, such as "dotnet out/app.dll" or a NativeAOT program. SEEDS=20 random files of each kind.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; games="$here/../../VmLoops/games.js"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; bad=0
node_text() { node --no-warnings -e "process.on('unhandledRejection', e => console.log('unhandled: ' + e)); const v=require('vm').runInThisContext(require('fs').readFileSync('$1','utf8')); if (typeof v === 'function') setTimeout(() => console.log(v()), 20); else console.log(v)" > "$tmp/node" 2> "$tmp/error"; }
compare() { # name, file
  node_text "$2"; "${app[@]}" run "$2" > "$tmp/ours" 2> "$tmp/error"
  if [ -s "$tmp/node" ] && cmp -s "$tmp/node" "$tmp/ours"; then lines=$((lines + $(wc -l < "$tmp/node"))); else echo "$1: differs"; diff "$tmp/node" "$tmp/ours" | head -4 | cut -c1-300; head -3 "$tmp/error"; bad=1; fi
}
app=("$@")
zone() { export TZ="$1" JS_ZONE="$2"; }; zone UTC "0 Coordinated Universal Time"
for f in "$games" "$here/more.js"; do
  node -e "const g=(0,eval)(require('fs').readFileSync('$f','utf8'));for(const k in g){const r=g[k](Math.max(1,Math.floor(g[k].steps*0.05)));console.log(k+'\t'+(r===undefined?'nil':Number(r.toPrecision(10))))}" > "$tmp/node"
  "${app[@]}" check "$f" > "$tmp/ours"; if cmp -s "$tmp/node" "$tmp/ours"; then echo "$(basename "$f"): $(wc -l < "$tmp/node") the same"; else echo "$(basename "$f"): differs"; diff "$tmp/node" "$tmp/ours" | head -4; bad=1; fi
done
# A debugger that stops at each statement of the games changes nothing: its stops stand in the code. JS_DEBUG=step check.sh does so with all files.
"${app[@]}" check "$games" > "$tmp/plain"; JS_DEBUG=step "${app[@]}" check "$games" > "$tmp/ours"; if cmp -s "$tmp/plain" "$tmp/ours"; then echo "games.js, in steps: $(wc -l < "$tmp/ours") the same"; else echo "games.js, in steps: differs"; diff "$tmp/plain" "$tmp/ours" | head -4; bad=1; fi
for f in "$here"/*.js; do case "$(basename "$f")" in more.js | bits-time.js | big.js | throw.js | stack.js | async-stack.js | mistakes.js | console.js | using.js | library-2027.js | same-math.js) continue ;; esac; lines=0; compare "$(basename "$f")" "$f"; echo "$(basename "$f"): $lines lines the same"; done
app+=(late); lines=0 # every function compiled at its first call, also the shortest
for f in "$here"/*.js; do case "$(basename "$f")" in more.js | bits-time.js | big.js | throw.js | stack.js | async-stack.js | mistakes.js | console.js | using.js | library-2027.js | same-math.js) continue ;; esac; compare "all late: $(basename "$f")" "$f"; done
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/fuzz.py" programs 2000 "$seed" > "$tmp/f.js"; compare "all late: programs $seed" "$tmp/f.js"; done
app=("$@"); echo "all functions late: $lines lines the same"
lines=0; export JS_DEBUG=step; for f in chains known-math known-calls; do compare "$f.js with a debugger" "$here/$f.js"; done; unset JS_DEBUG; echo "with a debugger at each statement: $lines lines the same"
# With the names of files and lines. NAME.txt has the lines that are another on purpose: what Node says and what this engine says.
for f in stack async-stack mistakes console; do
  node "$here/named.cjs" "$here/$f.js" > "$tmp/node" 2>&1; "${app[@]}" run "$here/$f.js" > "$tmp/ours" 2>&1; diff "$tmp/node" "$tmp/ours" | grep '^[<>]' > "$tmp/diff"
  [ -n "${UPDATE:-}" ] && cp "$tmp/diff" "$here/$f.txt"
  if cmp -s "$tmp/diff" "$here/$f.txt"; then echo "$f.js: $(wc -l < "$tmp/node") lines, $(grep -c '^<' "$here/$f.txt") other ones on purpose"; else echo "$f.js: differs"; diff "$here/$f.txt" "$tmp/diff" | head -8; bad=1; fi
done
# The library by the steps of the standard: what a proxy, a getter or an odd argument sees. The same way with NAME.txt; most of those lines are where this version of Node is older than ES2025.
for f in "$here"/library/*.js; do
  name="$(basename "$f" .js)"; { echo '(function () {'; cat "$here/library/head.txt" "$f"; echo 'return out.join("\n"); })()'; } > "$tmp/$name.js"
  node_text "$tmp/$name.js"; "${app[@]}" run "$tmp/$name.js" 20000 2000000000 > "$tmp/ours" 2>&1; diff "$tmp/node" "$tmp/ours" | grep '^[<>]' > "$tmp/diff"
  [ -n "${UPDATE:-}" ] && cp "$tmp/diff" "${f%.js}.txt"
  if [ -s "$tmp/node" ] && cmp -s "$tmp/diff" "${f%.js}.txt"; then echo "library/$name.js: $(wc -l < "$tmp/node") lines, $(grep -c '^<' "${f%.js}.txt") other ones on purpose"; else echo "library/$name.js: differs"; diff "${f%.js}.txt" "$tmp/diff" | head -8 | cut -c1-300; bad=1; fi
done
for f in "$here"/failing/*.*s; do echo "== $(basename "$f")"; "${app[@]}" error "$f"; done > "$tmp/ours" 2>&1; [ -n "${UPDATE:-}" ] && cp "$tmp/ours" "$here/failing/expected.txt"
if cmp -s "$tmp/ours" "$here/failing/expected.txt"; then echo "failing: $(ls "$here"/failing/*.*s | wc -l) as expected"; else echo "failing: differs"; diff "$here/failing/expected.txt" "$tmp/ours" | head -8; bad=1; fi
"${app[@]}" run "$here/types.ts" 2>&1 | diff "$here/types.txt" - > "$tmp/ours" && echo "types.ts: as expected" || { echo "types.ts: differs"; head -4 "$tmp/ours"; bad=1; }
"${app[@]}" run "$here/using.js" 2>&1 | diff "$here/using.txt" - > "$tmp/ours" && echo "using.js: as expected" || { echo "using.js: differs"; head -4 "$tmp/ours"; bad=1; }
"${app[@]}" run "$here/library-2027.js" 2>&1 | diff "$here/library-2027.txt" - > "$tmp/ours" && echo "library-2027.js: as expected" || { echo "library-2027.js: differs"; head -4 "$tmp/ours"; bad=1; }
"${app[@]}" late run "$here/types.ts" 2>&1 | diff "$here/types.txt" - > "$tmp/ours" && echo "types.ts late: as expected" || { echo "types.ts late: differs"; head -4 "$tmp/ours"; bad=1; }
for f in main hoisted1 turns; do
  node "$here/modules/$f.mjs" > "$tmp/node" 2>&1; "${app[@]}" run "$here/modules/$f.mjs" > "$tmp/ours" 2>&1
  if cmp -s "$tmp/node" "$tmp/ours"; then echo "modules/$f: $(wc -l < "$tmp/node") lines the same"; else echo "modules/$f: differ"; diff "$tmp/node" "$tmp/ours" | head -40 | cut -c1-300; bad=1; fi
done
zone Etc/GMT-3 "180 GMT+03:00"; lines=0; compare "dates.js east" "$here/dates.js"; zone Etc/GMT+8 "-480 GMT-08:00"; compare "dates.js west" "$here/dates.js"; echo "dates.js in two other zones: $lines lines the same"
export JS_MATH=same; lines=0; compare same-math.js "$here/same-math.js"; echo "same-math.js: $lines lines the same"; unset JS_MATH
for kind in programs regexp numbers dates strings bigints; do
  lines=0
  for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/fuzz.py" $kind 2000 "$seed" > "$tmp/f.js"; compare "$kind $seed" "$tmp/f.js"; done
  echo "random $kind: $lines lines the same"
done
lines=0
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/declarations-fuzz.py" 2000 "$seed" > "$tmp/f.js"; compare "declarations $seed" "$tmp/f.js"; done
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/arrays-fuzz.py" 1000 "$seed" > "$tmp/f.js"; compare "arrays $seed" "$tmp/f.js"; done
echo "random calls of arrays and maps: $lines lines the same"
lines=0
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/shortways-fuzz.py" 500 "$seed" > "$tmp/f.js"; compare "short ways $seed" "$tmp/f.js"; done
echo "random programs with a changed library: $lines lines the same"
lines=0
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do python3 "$here/reads-fuzz.py" 1000 "$seed" > "$tmp/f.js"; compare "reads $seed" "$tmp/f.js"; app+=(late); compare "reads $seed, late" "$tmp/f.js"; app=("$@"); done
echo "random reads and calls in one step: $lines lines the same"
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do # an old object after a reload against a new one
  python3 "$here/reload-fuzz.py" 200 "$seed" > "$tmp/f.txt"; "${app[@]}" reload "$tmp/f.txt" > "$tmp/ours" 2>&1 || { head -20 "$tmp/ours" | cut -c1-600; bad=1; }; echo "reload $seed: $(tail -1 "$tmp/ours" | cut -c1-200)"
done
"$here/chains.sh" "${app[@]}" 2> /dev/null > "$tmp/ours" && echo "long texts: $(wc -l < "$tmp/ours") end well" || { grep -v "^ok" "$tmp/ours"; bad=1; }
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do # nothing may end the host
  python3 "$here/hostile.py" "$seed" 20000 > "$tmp/f.js"; got=$("${app[@]}" run "$tmp/f.js" 20000 500000000 2>&1 | grep -v "^unhandled" | tail -1); [ "$got" = "done true" ] || { echo "hostile $seed: ${got:0:300}"; bad=1; }
done; echo "hostile calls: ${SEEDS:-5} times 20,000"
"$here/left-out.sh" NONE || bad=1 # nothing but the core: the whole of it is left-out.sh without an argument
exit $bad
