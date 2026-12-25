#!/usr/bin/env bash
# check.sh [TEXTS]: the tests of packages, and of parts with a network and a disk that break (SEEDS=5000 for more random ones). With the folder of npm.sh the real libraries too, in their usual state and after a script has replaced almost all functions of the library. Ends with 1
# when something is not as it should be. How much of test262 temporal-polyfill passes: TEXT=TEXTS/temporal.js ../../Temporal/Tests/test262.sh RUNNER.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; bad=0
dotnet build "$here" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" || exit 1
ours() { timeout 100 dotnet "$here/bin/Release/net10.0/package-tests.dll" "$@"; }
ours host || bad=1
ours late host || bad=1
ours parts "${SEEDS:-1000}" || bad=1
# The page has no code that is not in PartsPage.cs, which runs. The options of the engine there have a console too.
while IFS= read -r line; do
  line="$(sed 's/^[[:space:]]*//; s/ } });$//' <<< "$line")"; [ -z "$line" ] || grep -qF -- "$line" "$here/PartsPage.cs" || { echo "parts.md has a line that PartsPage.cs does not have: $line"; bad=1; }
done < <(sed -n '/^```csharp$/,/^```$/p' "$here/../parts.md" | grep -v '^```')
if [ -n "${1:-}" ]; then
  got="$(ours run "$here/libraries.js" "Temporal=$1/temporal.js" "Intl=$1/intl.js")"; echo "$got"
  [ "$got" = "$(cat "$here/libraries.txt")" ] || { echo "the libraries of npm do not say what libraries.txt has"; bad=1; }
fi
[ $bad = 0 ] && echo PACKAGE_TESTS_PASS
exit $bad
