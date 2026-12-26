#!/usr/bin/env bash
# test262.sh RUNNER [--out FILE]: the tests of test262 for SharedArrayBuffer and Atomics, wherever they are, with the runner in the folder RUNNER, a checkout of
# src/DevTools/Research/JavaScriptConformance (branch research/javascript-conformance). Says what got better and worse against expected.txt and ends with 1 when something got worse.
# Before that it says what it leaves out, and why: those are neither passed nor failed.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; runner="$(cd "$1" && pwd)"; shift
export JS_CONFORMANCE="${JS_CONFORMANCE:-$HOME/.cache/javascript-conformance}"
"$runner/setup.sh" --test262
out="$here/obj/test262"; mkdir -p "$out"; tests="$JS_CONFORMANCE/test262"
(cd "$tests" && grep -rlE --include='*.js' '^ *- *(SharedArrayBuffer|Atomics)|features:.*(SharedArrayBuffer|Atomics)' test/built-ins test/language) | grep -v _FIXTURE | sort > "$out/tests.txt"
leave() { # REASON, PATTERN: the tests with this in their text
  (cd "$tests" && xargs grep -lE "$2" < "$out/tests.txt" || true) | grep -vxFf <(sed 's/^path //; s/ # .*//' "$out/left-out.txt") > "$out/some.txt" || true
  sed "s/\$/ # $1/; s/^/path /" "$out/some.txt" >> "$out/left-out.txt"; echo "left out: $(wc -l < "$out/some.txt") tests, $1"
}
grep -v '^path' "$runner/left-out/new-engine.txt" > "$out/left-out.txt"
leave 'they start a second agent, and an engine is one thread' '\$262\.agent\.start'
leave 'they are for an agent that may block' 'CanBlockIsTrue'
leave 'their timeout needs a clock that the runner does not move: atomics-tests check has one' '\$262\.agent'
# The adapter of the runner with one line more.
line='Library.BigInts.Install(m_Runtime);'; grep -qF "$line" "$runner/Bench/OwnEngine.cs"; sed "s/$line/& JsAtomics.Library.Install(m_Runtime);/" "$runner/Bench/OwnEngine.cs" > "$out/OwnEngine.cs"
dotnet build "$runner/Bench" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -p:Others=false "-p:Engine=$here/../../../Engine/" "-p:AtomicsAdapter=$out/OwnEngine.cs" "-p:CustomAfterMicrosoftCommonTargets=$here/test262.targets" -o "$out/bench"
only=(); while read -r test; do only+=(--only "$test"); done < "$out/tests.txt"
dotnet "$out/bench/bench.dll" run own --left-out "$out/left-out.txt" --timeout 10 --known "$here/expected.txt" "${only[@]}" "$@" 2> /dev/null
