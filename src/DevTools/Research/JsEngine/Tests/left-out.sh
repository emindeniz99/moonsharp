#!/usr/bin/env bash
# left-out.sh [PART]..: the engine without each of its parts (Engine/LeftOut.cs), and without all of them. Every test file has to give what the whole engine gives, but for the files that use the
# part; and an error has to say where the tick is: left-out/expected.txt, which UPDATE=1 writes. About four minutes.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT; bad=0
all=(PROXY EVAL DECORATORS CONSOLE_TEXT WEAKREF TYPED_ARRAYS BIG_INTEGERS UNICODE_PATTERNS REGEXP TYPESCRIPT); parts=("$@"); [ $# -gt 0 ] || parts=("${all[@]}" NONE)
declare -A uses=([PROXY]='Proxy' [EVAL]='eval|Function\(|with \(' [DECORATORS]='@' [CONSOLE_TEXT]='console' [WEAKREF]='WeakRef|Finalization|Suppressed|Disposable|dispose|using' [BIG_INTEGERS]='BigInt|[0-9]n\b'
  [TYPED_ARRAYS]='ArrayBuffer|DataView|(Int|Uint|Float)[0-9]+(Clamped)?Array' [UNICODE_PATTERNS]='\\p\{' [REGEXP]='RegExp|[=(,:!&|?{}; [][/][^/* ]|match|search' [TYPESCRIPT]='^$x')
mkdir "$work/in"; cp "$here"/*.js "$work/in/"; for slow in big throw bits-time; do rm -f "$work/in/$slow.js"; done
for f in "$here"/library/*.js; do { echo '(function () {'; cat "$here/library/head.txt" "$f"; echo 'return out.join("\n"); })()'; } > "$work/in/lib-$(basename "$f")"; done
build() { dotnet build "$here/../Host" -c Release -v q -nologo -o "$work/$1" "-p:Variant=$2" > "$work/log" 2>&1 || { grep ' error ' "$work/log" | head -5; return 1; }; }
run() { mkdir -p "$1/out"; for f in in/*.js; do timeout 60 dotnet "$1/app.dll" run "$f" 20000 2000000000 > "$1/out/$(basename "$f")" 2>&1; done; }; export -f run
build FULL "" || exit 1
for part in "${parts[@]}"; do
  symbols="JSENGINE_NO_$part"; [ "$part" != NONE ] || symbols="$(printf 'JSENGINE_NO_%s%%3B' "${all[@]}")"
  build "$part" "$symbols" || { echo "$part: does not compile"; bad=1; }
done
cd "$work"; printf '%s\n' FULL "${parts[@]}" | xargs -P "$(nproc)" -I{} bash -c 'run {}' 2> /dev/null
for part in "${parts[@]}"; do
  same=0; other=0
  for f in in/*.js; do
    n="$(basename "$f")"
    if grep -q 'Unhandled exception' "$part/out/$n"; then echo "$part: $n ends with an exception of .NET"; bad=1; fi
    if cmp -s "FULL/out/$n" "$part/out/$n"; then same=$((same + 1))
    elif [ "$part" = NONE ] || grep -Eq -- "${uses[$part]}" "$f"; then other=$((other + 1))
    else echo "$part: $n differs and does not use it"; diff "FULL/out/$n" "$part/out/$n" | head -3 | cut -c1-200; bad=1; fi
  done
  echo "$part: $same files as before, $other use it"
done
for part in FULL "${parts[@]}"; do for f in "$here"/left-out/*.*s; do dotnet "$part/app.dll" run "$f" 2>&1 | sed -E "s/^/$part $(basename "$f") /" | grep -E "^FULL|\| .*not in this game|: .*not in this game| all \|"; done; done > "$work/errors"
# What the whole engine compiled into a file: what it gives there, and where that is something else.
for f in "$here"/left-out/*.js "$here"/left-out/types.ts; do n="$(basename "$f")"; [ "$n" = errors.js ] || JS_BYTECODE=places dotnet FULL/app.dll save "$f" "saved-$n"; done
for part in FULL "${parts[@]}"; do for f in saved-*; do
  dotnet "$part/app.dll" run-file "$f" > "$part/out/$f" 2>&1; [ "$part" != FULL ] && cmp -s "FULL/out/$f" "$part/out/$f" || sed "s/^/$part $f /" "$part/out/$f"
done; done >> "$work/errors"
if [ -n "${UPDATE:-}" ]; then cp "$work/errors" "$here/left-out/expected.txt"; elif [ $# -eq 0 ]; then diff "$here/left-out/expected.txt" "$work/errors" && echo "errors: as expected" || bad=1; fi
[ $bad = 0 ] && echo LEFT_OUT_PASS || { echo LEFT_OUT_FAIL; exit 1; }
