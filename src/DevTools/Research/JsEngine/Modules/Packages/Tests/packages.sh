#!/usr/bin/env bash
# packages.sh PROGRAM...: packages against Node.js 24, which file a specifier means and what modules of both kinds see of each other. PROGRAM: the host, such as "dotnet out/app.dll".
# Then Preact and React in .tsx with a renderer in C#: Screen. SEEDS=400 random packages, FROM=1 the first. The packages of npm themselves: ../../../Tests/packages/run.py.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bad=0
node -e 'if (+process.versions.node.split(".")[0] < 24) { console.error("this needs Node.js 24"); process.exit(2); }' || exit 2
node "$here/packages.cjs" "$@" || bad=1
node "$here/resolve.cjs" "${FROM:-1}" "${SEEDS:-400}" -- "$@" || bad=1
"$here/Screen/screen.sh" || bad=1
exit $bad
