#!/usr/bin/env bash
# check.sh [TEXTS]: the tests of packages. With the folder of npm.sh the real libraries too, in their usual state and after a script has replaced almost all functions of the library. Ends with 1
# when something is not as it should be. How much of test262 temporal-polyfill passes: TEXT=TEXTS/temporal.js ../../Temporal/Tests/test262.sh RUNNER.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bad=0
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" || exit 1
ours() { timeout 100 dotnet "$here/bin/Release/net10.0/package-tests.dll" "$@"; }
ours host || bad=1
if [ -n "${1:-}" ]; then
  got="$(ours run "$here/libraries.js" "Temporal=$1/temporal.js" "Intl=$1/intl.js")"; echo "$got"
  [ "$got" = "$(cat "$here/libraries.txt")" ] || { echo "the libraries of npm do not say what libraries.txt has"; bad=1; }
fi
[ $bad = 0 ] && echo PACKAGE_TESTS_PASS
exit $bad
