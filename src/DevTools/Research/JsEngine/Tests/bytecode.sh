#!/usr/bin/env bash
# bytecode.sh PROGRAM...: every test runs as a text and from a file with compiled code, and must print the same. The host (JS_BYTECODE) also saves what it has loaded once more, and those bytes must be the same.
# Without the text in the file (places) functions have no text and messages name less: bytecode-places.txt has those lines, "<" with the text and ">" without. UPDATE=1 writes it anew.
# SEEDS=5 random files of each kind, JOBS=4 at a time, MODES="source places".
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; export tmp here
export TZ=UTC JS_ZONE="0 Coordinated Universal Time"
one() { # command, file, limits: a line for each difference
  local word="$1" file="$2" id mode; shift 2; id="$tmp/$(echo "$file" | tr '/' '_')"; local limits=(); while [ "$1" != -- ]; do limits+=("$1"); shift; done; shift
  JS_BYTECODE= "$@" "$word" "$file" "${limits[@]}" > "$id.text" 2>&1
  for mode in $MODES; do
    JS_BYTECODE=$mode "$@" "$word" "$file" "${limits[@]}" > "$id.$mode" 2>&1
    if cmp -s "$id.text" "$id.$mode"; then echo "same $mode"
    elif [ $mode = places ] && [[ "$file" != *-[0-9]*.js ]]; then { echo "== $(basename "$file")"; diff -a "$id.text" "$id.$mode" | grep -a '^[<>]'; } > "$id.other"; echo "other $mode"
    else echo "DIFFERS $mode $(basename "$file")"; diff -a "$id.text" "$id.$mode" | head -4 | cut -c1-300; fi
  done
}
export -f one; export MODES="${MODES:-source places}"
{
  for f in "$here/../../VmLoops/games.js" "$here/more.js"; do echo "check $f"; done
  for f in "$here"/*.js "$here"/*.ts "$here/modules/main.mjs"; do case "$(basename "$f")" in more.js | bits-time.js | big.js | throw.js) ;; *) echo "run $f" ;; esac; done
  for f in "$here"/failing/*.*s; do echo "error $f"; done
  for f in "$here"/typescript/*.ts; do echo "run $f"; done
  for f in "$here"/library/*.js; do
    { echo '(function () {'; cat "$here/library/head.txt" "$f"; echo 'return out.join("\n"); })()'; } > "$tmp/library-$(basename "$f")"; echo "run $tmp/library-$(basename "$f") 20000 2000000000"
  done
  for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-5} - 1))); do
    for kind in programs regexp numbers dates strings bigints; do python3 "$here/fuzz.py" $kind 2000 "$seed" > "$tmp/$kind-$seed.js"; echo "run $tmp/$kind-$seed.js"; done
    python3 "$here/arrays-fuzz.py" 1000 "$seed" > "$tmp/arrays-$seed.js"; echo "run $tmp/arrays-$seed.js"
  done
} | xargs -P "${JOBS:-4}" -I{} bash -c 'set -- {} -- "$@"; one "$@"' _ "$@" > "$tmp/all"
grep -av "^same\|^other" "$tmp/all"
for mode in $MODES; do echo "$mode: $(grep -c "^same $mode" "$tmp/all") the same, $(grep -c "^other $mode" "$tmp/all") with other messages on purpose, $(grep -c "^DIFFERS $mode" "$tmp/all") differ"; done
if [[ $MODES = *places* ]]; then
  cat "$tmp"/*.other > "$tmp/places"; [ -n "${UPDATE:-}" ] && cp "$tmp/places" "$here/bytecode-places.txt"
  cmp -s "$tmp/places" "$here/bytecode-places.txt" || { echo "places: not the differences of bytecode-places.txt"; diff -a "$here/bytecode-places.txt" "$tmp/places" | head -20 | cut -c1-300; exit 1; }
fi
! grep -q "^DIFFERS" "$tmp/all"
