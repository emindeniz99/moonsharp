#!/usr/bin/env bash
# check.sh [NODE PACKAGES FOLDER]: builds the tests of the source maps and runs them; with a Node, a folder whose node_modules has esbuild and typescript, and a new folder also random.sh.
# COUNT=100 makes more broken maps, in hundreds, and more programs. faults.py stands alone. Ends with 1 when something is not as it should be.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bad=0; count="${COUNT:-20}"
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" || exit 1
ours() { timeout 600 dotnet "$here/bin/Release/net10.0/sourcemaps-tests.dll" "$@"; }
ours host || bad=1
ours broken 1 "$((count * 100))" "$here/bundle/game.js.map" || bad=1
timeout 100 python3 "$here/debugger.py" || bad=1
if [ -n "${1:-}" ]; then "$here/random.sh" "$1" "$2" "$3" 1 "$count" || bad=1; fi
[ $bad = 0 ] && echo SOURCEMAPS_PASS
exit $bad
