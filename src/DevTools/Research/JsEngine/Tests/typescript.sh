#!/usr/bin/env bash
# typescript.sh PROGRAM...: .ts files against the package `typescript` and Node. The package is downloaded once, by version and hash, into TS_DIR (outside the repository) and never committed.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; dir="${TS_DIR:-${TMPDIR:-/tmp}/typescript-judge}"; mkdir -p "$dir"
get() { # name, version, sha256
  [ -d "$dir/$1" ] && return
  curl -fsSL "https://registry.npmjs.org/$1/-/$1-$2.tgz" -o "$dir/$1.tgz"; echo "$3  $dir/$1.tgz" | sha256sum -c --quiet
  mkdir "$dir/$1.part"; tar xzf "$dir/$1.tgz" -C "$dir/$1.part" --strip-components 1; mv "$dir/$1.part" "$dir/$1"
}
get typescript 5.9.3 10e108c9cf7d5f2879053dff18515fb405abf2ccef63eaaf017d9c571687a1d3
get rxjs 7.8.2 2312f8ffd9726ffd7bd53ea12c5f13663d09a3dc3326f448c70b88f5ef6fac82 # its sources, only read
bad=0
node "$here/typescript.cjs" run "$dir/typescript" "$here/typescript" -- "$@" || bad=1
node "$here/typescript.cjs" errors "$dir/typescript" "$here/typescript/errors.txt" -- "$@" || bad=1
node "$here/typescript.cjs" game "$dir/typescript" "$here/typescript/game" "$here/typescript/game-errors.txt" -- "$@" || bad=1
if node "$here/typescript-library.cjs" "$dir/typescript" "$here/.." -- "$@" | diff "$here/typescript-library.txt" -; then echo "types/: what the engine has, but for $(grep -c . "$here/typescript-library.txt") names"; else bad=1; fi
node "$here/typescript.cjs" parse "$dir/typescript" "$here" "$dir/typescript/lib" "$dir/rxjs" -- "$@" || bad=1
random="$(mktemp -d)"; for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-2} - 1))); do node "$here/typescript-decorators.cjs" "$seed" 400 > "$random/$seed.ts"; done
node "$here/typescript.cjs" run "$dir/typescript" "$random" -- "$@" | sed 's/run:/decorators:/' || bad=1; rm -r "$random"
for seed in $(seq "${FROM:-1}" $((${FROM:-1} + ${SEEDS:-2} - 1))); do SHOW=3 node "$here/typescript.cjs" random "$dir/typescript" "$seed" 500 -- "$@" || bad=1; done
exit $bad
