#!/usr/bin/env bash
# test262.sh RUNNER [--intl402] [--shorten] [PATH]... [--out FILE]: the tests of Temporal in test262 with the runner in the folder RUNNER, a checkout of
# src/DevTools/Research/JavaScriptConformance (branch research/javascript-conformance). Says what got better and worse against expected.txt and ends with 1 when something got
# worse. --shorten takes what passes now out of the list, which may only get shorter. --intl402: test/intl402/Temporal, with expected-intl402.txt.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; runner="$(cd "$1" && pwd)"; shift
export JS_CONFORMANCE="${JS_CONFORMANCE:-$HOME/.cache/javascript-conformance}"
wanted=(built-ins/Temporal built-ins/Date/prototype/toTemporalInstant) list=expected run=()
while [ $# -gt 0 ]; do
  case $1 in
    --intl402) wanted=(intl402/Temporal) list=expected-intl402 ;;
    --shorten) run+=("$1") ;;
    test/*) run+=(--only "$1") ;;
    *) run+=("$1" "$2"); shift ;;
  esac
  shift
done
"$runner/setup.sh" --test262
out="$here/obj/test262"; mkdir -p "$out"
# Everything but the wanted folders is left out by its path, because the runner shortens a list only after a run of all that is not left out.
others() { # FOLDER
  local path name
  for path in "$JS_CONFORMANCE/test262/test/$1"*; do
    name="${path#"$JS_CONFORMANCE/test262/test/"}"
    case " ${wanted[*]} " in *" $name "*) ;; *" $name/"*) others "$name/" ;; *) echo "path test/$name$([ -d "$path" ] && echo /) # not Temporal" ;; esac
  done
}
# Calendars with other months than ISO's, by the names of their tests. Tests of all calendars together stay in the list of what fails.
calendars() {
  (cd "$JS_CONFORMANCE/test262" && find test/intl402/Temporal -name '*.js' | grep -E 'chinese|coptic|dangi|ethioaa|ethiopic|hebrew|indian|islamic|persian' | sort | sed 's/$/ # a calendar that waits until a user asks for it/; s/^/path /')
}
{ grep -v -e '^feature Temporal' -e '^path ' "$runner/left-out/new-engine.txt"; others ""; calendars; } > "$out/left-out.txt"
# The adapter of the runner with one line more, and the zones of zones.txt; ZONES=system asks TimeZoneInfo.
zones="$("$here/../../Zones/Tool/zones.sh")"
if [ "${ZONES:-}" = system ]; then temporal='JsTemporal.With(JsZones.OfSystem)'; else temporal="JsTemporal.With(JsZones.Read(System.IO.File.ReadAllText(\"$(sed 's/\//\\\//g' <<< "$zones")\")))"; fi
# TEXT=FILE.js: Temporal from this text instead, with ../../Package.
if [ -n "${TEXT:-}" ]; then temporal="JsPackage.Global(\"Temporal\", () => System.IO.File.ReadAllText(\"$(realpath "$TEXT" | sed 's/\//\\\//g')\"))"; list=none; : > "$out/none.txt"; fi
line='Library.BigInts.Install(m_Runtime);'; grep -qF "$line" "$runner/Bench/OwnEngine.cs"; sed "s/$line/& ${temporal}.Install(m_Runtime);/" "$runner/Bench/OwnEngine.cs" > "$out/OwnEngine.cs"
dotnet build "$runner/Bench" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -p:Others=false "-p:Engine=$here/../../../Engine/" "-p:TemporalAdapter=$out/OwnEngine.cs" "-p:CustomAfterMicrosoftCommonTargets=$here/test262.targets" -o "$out/bench"
dotnet "$out/bench/bench.dll" run own --left-out "$out/left-out.txt" --timeout 10 --known "$([ $list = none ] && echo "$out" || echo "$here")/$list.txt" "${run[@]}" 2> /dev/null
