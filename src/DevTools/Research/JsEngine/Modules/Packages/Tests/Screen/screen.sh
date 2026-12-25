#!/usr/bin/env bash
# screen.sh [PROGRAM]: the app in app/ on Preact and on React, both drawing on the boxes of Box.cs, touched by Program.cs; for production and development. expected.txt is what React's screen
# shows, preact.diff where Preact's differs: it draws at once and so before the first frame. UPDATE=1 writes both. The packages come from ../../../../Tests/packages/run.py, by hash.
# PROGRAM: another build of it, such as the IL2CPP program that il2cpp.sh here makes.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; out="$(mktemp -d)"; trap 'rm -rf "$out"' EXIT; bad=0
export SCREEN_APP="$here/app"; app=("$@")
if [ $# = 0 ]; then dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -o "$out/screen"; app=(dotnet "$out/screen/screen.dll"); fi
"${app[@]}" api || bad=1
python3 - "$here/../../../../Tests/packages" "$out/packages" <<'PY'
import sys; sys.path.insert(0, sys.argv[1]); import run; run.install(['preact', 'react', 'react-reconciler'], sys.argv[2])
PY
for env in production development; do
  for library in react preact; do NODE_ENV=$env "${app[@]}" "$out/packages" $library > "$out/$library.txt" 2>&1 || true; done
  diff "$out/react.txt" "$out/preact.txt" > "$out/preact.diff" || true
  [ -n "${UPDATE:-}" ] && cp "$out/react.txt" "$here/expected.txt" && cp "$out/preact.diff" "$here/preact.diff"
  diff "$here/expected.txt" "$out/react.txt" | head -20 && diff "$here/preact.diff" "$out/preact.diff" | head -20 && echo "Preact and React, $env: $(grep -c '^---' "$here/expected.txt") screens as expected" || { echo "Preact and React, $env: differ"; bad=1; }
done
exit $bad
