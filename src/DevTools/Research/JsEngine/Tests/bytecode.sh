#!/usr/bin/env bash
# bytecode.sh PROGRAM...: files with compiled code (../Bytecode.md). Every test runs as a text and from a file, and must print the same. The host (JS_BYTECODE) also saves what it has loaded once more, and those bytes must be the same.
# cache: from what another engine has kept (JsCache), which must do all that the text does.
# Without the text in the file (places) functions have no text and messages name less: bytecode-places.txt has those lines, "<" with the text and ">" without. UPDATE=1 writes it anew, and bytecode-version.txt.
# Before that the files that are wrong: `hostile`, by hand, one for each rule; `hidden`, functions of the library with values that no script has; `damage`, random ones, MORE=500 for each of four seeds from FROM=1 on.
# SEEDS=5 random scripts of each kind, JOBS=4 at a time, MODES="source places cache". FIRST=1: ends with the first thing that is wrong.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT; export tmp here LC_ALL=C.UTF-8; bad=0; from="${FROM:-1}"; jobs="${JOBS:-4}"
export TZ=UTC JS_ZONE="0 Coordinated Universal Time" MODES="${MODES:-source places cache}"
wrong() { bad=1; [ -z "${FIRST:-}" ] || exit 1; }

# Another set of instructions needs another number: raise Bytecode.Version, then UPDATE=1. What an instruction does can change without this seeing it.
"$@" instructions > "$tmp/version"; [ -n "${UPDATE:-}" ] && cp "$tmp/version" "$here/bytecode-version.txt"
if ! cmp -s "$tmp/version" "$here/bytecode-version.txt"; then
  [ "$(head -1 "$tmp/version")" = "$(head -1 "$here/bytecode-version.txt")" ] && echo "the instructions are other ones and Bytecode.Version is the same" || echo "a new version: run this with UPDATE=1"
  wrong
fi

damage() { # a seed for each of the four; the memory of the process is limited too
  local broken=() f; for f in language.js semantics.js iterators.js patterns.js private.js using.js closures.js rest.js pairs.js data.js mathcalls.js errors.js typescript/decorators.ts modules/main.mjs; do broken+=("$here/$f"); done
  JS_BYTECODE=places "$@" damage "${MORE:-500}" "$seed" "${broken[@]}" > "$tmp/damage$seed" 2>&1 || { echo "damaged files, seed $seed:"; grep -a "^FAILURE\|^SLOW\|overflow" "$tmp/damage$seed" | head -5; touch "$tmp/bad"; }; tail -1 "$tmp/damage$seed"
}
export DOTNET_GCHeapHardLimit=0x20000000
timeout 60 "$@" hostile || { echo "hostile ended with $?"; wrong; }
"$@" hidden 5 "$from" > "$tmp/hidden" 2>&1 || { echo "hidden values:"; head -5 "$tmp/hidden"; wrong; }
# A host that asks the values of damaged files everything.
JS_BYTECODE=places "$@" exposed "${ENGINES:-400}" "$from" "$here"/{language,semantics,iterators,patterns,closures,data,errors}.js "$here/typescript/decorators.ts" "$here/modules/main.mjs" || wrong
for seed in $(seq "$from" $((from + 3))); do damage "$@" & [ "$jobs" -ge 4 ] || wait; done; wait
[ ! -e "$tmp/bad" ] || wrong
unset DOTNET_GCHeapHardLimit

one() { # command, file, limits: a line for each difference
  local word="$1" file="$2" id mode; shift 2; id="$tmp/$word-$(basename "$file")"; local limits=(); while [ "$1" != -- ]; do limits+=("$1"); shift; done; shift
  JS_BYTECODE= "$@" "$word" "$file" "${limits[@]}" > "$id.text" 2>&1
  for mode in $MODES; do
    JS_BYTECODE=$mode "$@" "$word" "$file" "${limits[@]}" > "$id.$mode" 2>&1
    if cmp -s "$id.text" "$id.$mode"; then echo "same $mode"
    elif grep -aq "^Unhandled exception" "$id.$mode"; then echo "DIFFERS $mode $(basename "$file")"; grep -a -m1 "^Unhandled exception" "$id.$mode" | cut -c1-300
    elif [ $mode = places ] && [[ "$(basename "$file")" != *-[0-9]*.js ]]; then { echo "== $(basename "$file")"; diff -a "$id.text" "$id.$mode" | grep -a '^[<>]'; } > "$id.other"; echo "other $mode"
    else echo "DIFFERS $mode $(basename "$file")"; diff -a "$id.text" "$id.$mode" | head -4 | cut -c1-300; fi
  done
}
export -f one
{
  for f in "$here/../../VmLoops/games.js" "$here/more.js"; do [ -f "$f" ] && echo "check $f"; done
  for f in "$here"/*.js "$here"/*.ts "$here/modules/main.mjs"; do case "$(basename "$f")" in more.js | bits-time.js | big.js | throw.js) ;; *) echo "run $f" ;; esac; done
  for f in "$here"/failing/*.*s; do echo "error $f"; done
  for f in "$here"/typescript/*.ts; do echo "run $f"; done
  for f in "$here"/library/*.js; do
    { echo '(function () {'; cat "$here/library/head.txt" "$f"; echo 'return out.join("\n"); })()'; } > "$tmp/library-$(basename "$f")"; echo "run $tmp/library-$(basename "$f") 20000 2000000000"
  done
  for seed in $(seq "$from" $((from + ${SEEDS:-5} - 1))); do
    for kind in programs regexp numbers dates strings bigints; do python3 "$here/fuzz.py" $kind 2000 "$seed" > "$tmp/$kind-$seed.js"; echo "run $tmp/$kind-$seed.js"; done
    python3 "$here/arrays-fuzz.py" 1000 "$seed" > "$tmp/arrays-$seed.js"; echo "run $tmp/arrays-$seed.js"
  done
} | xargs -P "$jobs" -I{} bash -c 'set -- {} -- "$@"; one "$@"' _ "$@" > "$tmp/all"
grep -av "^same\|^other" "$tmp/all"
for mode in $MODES; do echo "$mode: $(grep -c "^same $mode" "$tmp/all") the same, $(grep -c "^other $mode" "$tmp/all") with other messages on purpose, $(grep -c "^DIFFERS $mode" "$tmp/all") differ"; done
if [[ $MODES = *places* ]]; then
  cat "$tmp"/*.other > "$tmp/places"; [ -n "${UPDATE:-}" ] && cp "$tmp/places" "$here/bytecode-places.txt"
  cmp -s "$tmp/places" "$here/bytecode-places.txt" || { echo "places: not the differences of bytecode-places.txt"; diff -a "$here/bytecode-places.txt" "$tmp/places" | head -20 | cut -c1-300; bad=1; }
fi
grep -q "^DIFFERS" "$tmp/all" && bad=1; exit $bad
