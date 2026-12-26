#!/usr/bin/env bash
# The types for TypeScript that the generator writes, checked with tsc. The compiler is the one of ../../Tests/typescript.sh, in TS_DIR: that script downloads it.
set -euo pipefail
cd "$(dirname "$0")"
out="$(mktemp -d)"; trap 'rm -rf "$out"' EXIT
tsc="${TS_DIR:-${TMPDIR:-/tmp}/typescript-judge}/typescript/bin/tsc"
[ -f "$tsc" ] || { echo "no $tsc: run Tests/typescript.sh first" >&2; exit 1; }
dotnet run -c Release --project Tests.csproj -- "$out/game.d.ts"
for one in game unity; do
  mkdir "$out/$one"; cp types/$one.ts "$out/$one/use.ts"; cp ../../types/engine.d.ts ../../types/timers.d.ts ../../types/abort.d.ts ../../types/tsconfig.json "$out/$one/"
  if [ $one = game ]; then cp "$out/game.d.ts" "$out/$one/"; else cp types/unity.d.ts "$out/$one/"; cp ../../Unity/Editor/Types/unity.d.ts "$out/$one/more.d.ts"; fi
  sed -i 's/"skipLibCheck": true/"skipLibCheck": false/' "$out/$one/tsconfig.json"
  node "$tsc" -p "$out/$one" --strict --noImplicitOverride && echo "types/$one.ts: as tsc says"
done
