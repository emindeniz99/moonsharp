#!/usr/bin/env bash
# cases.sh [--shorten | --rewrite] [--only TEXT] [--show N] [--reasons] [-- PROGRAM...]: TypeScript's own test cases against our engine; README.md says how they are judged.
# Names what got better and worse against expected.txt and ends with 1 when something got worse. --shorten takes what got better out of expected.txt and writes cases.md anew: commit both.
# --rewrite puts everything that fails into expected.txt. The cases (Apache-2.0) and the package are downloaded once into TS_DIR, by commit and hash, and never committed.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; dir="${TS_DIR:-$HOME/.cache/typescript-judge}"; mkdir -p "$dir"
commit=c63de15a992d37f0d6cec03ac7631872838602cb # v5.9.3
if [ ! -d "$dir/typescript" ]; then
  curl -fsSL https://registry.npmjs.org/typescript/-/typescript-5.9.3.tgz -o "$dir/typescript.tgz"
  echo "10e108c9cf7d5f2879053dff18515fb405abf2ccef63eaaf017d9c571687a1d3  $dir/typescript.tgz" | sha256sum -c --quiet
  mkdir "$dir/typescript.part"; tar xzf "$dir/typescript.tgz" -C "$dir/typescript.part" --strip-components 1; mv "$dir/typescript.part" "$dir/typescript"
fi
if [ ! -d "$dir/cases/tests/cases/compiler" ]; then
  git clone -q --depth 1 --filter=blob:none --sparse --branch v5.9.3 https://github.com/microsoft/TypeScript "$dir/cases" -c advice.detachedHead=false
  git -C "$dir/cases" sparse-checkout set tests/cases/conformance tests/cases/compiler
fi
[ "$(git -C "$dir/cases" rev-parse HEAD)" = "$commit" ] || { echo "$dir/cases is not at $commit"; exit 2; }
options=(); while [ $# -gt 0 ] && [ "$1" != "--" ]; do options+=("$1"); shift; done
if [ $# -gt 0 ]; then shift; app=("$@"); else dotnet build -v q -nologo -clp:ErrorsOnly -c Release "$here/../../Host" -o "$dir/host"; app=(dotnet "$dir/host/app.dll"); fi
export DOTNET_TieredPGO=0 DOTNET_gcConcurrent=0
exec node "$here/cases.cjs" "$dir/typescript" "$dir/cases/tests/cases" "$dir" "${options[@]}" -- "${app[@]}"
