#!/usr/bin/env bash
# jsx.sh PROGRAM...: JSX against TypeScript 5.9.3 and Node. PROGRAM: the host, such as "dotnet out/app.dll". SEEDS=2000 random files, FROM=1 the first. The package is downloaded
# once, by version and hash, into TS_DIR (outside the repository) and never committed. TypeScript's own cases, those with JSX too: ../../../Tests/typescript-cases/cases.sh.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; dir="${TS_DIR:-$HOME/.cache/typescript-judge}"; mkdir -p "$dir"
if [ ! -d "$dir/typescript" ]; then
  curl -fsSL https://registry.npmjs.org/typescript/-/typescript-5.9.3.tgz -o "$dir/typescript.tgz"
  echo "10e108c9cf7d5f2879053dff18515fb405abf2ccef63eaaf017d9c571687a1d3  $dir/typescript.tgz" | sha256sum -c --quiet
  mkdir "$dir/typescript.part"; tar xzf "$dir/typescript.tgz" -C "$dir/typescript.part" --strip-components 1; mv "$dir/typescript.part" "$dir/typescript"
fi
exec node "$here/jsx.cjs" "$dir/typescript" "${FROM:-1}" "${SEEDS:-500}" -- "$@"
