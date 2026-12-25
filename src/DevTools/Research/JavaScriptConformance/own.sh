#!/bin/bash
# own.sh [--shorten] [--engine FOLDER] [test/language/...]...: our engine through test262, in about half a minute with 4 cores.
# Names what got better and worse against expected/own.txt and ends with 1 when something got worse. --shorten takes what got better out of
# expected/own.txt and writes own.md anew; commit both. --engine: the folder JsEngine/Engine of another checkout. More options go to the bench as they are.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); export JS_CONFORMANCE=${JS_CONFORMANCE:-$HOME/.cache/javascript-conformance}
build=() run=()
while [ $# -gt 0 ]; do
	case $1 in
		--engine) build+=("-p:Engine=$(cd "$2" && pwd)/"); shift ;;
		--shorten) run+=(--shorten --table "$here/own.md") ;;
		test/*) run+=(--only "$1") ;;
		*) run+=("$1" "$2"); shift ;;
	esac
	shift
done
"$here/setup.sh" --test262
dotnet build -v q -nologo -clp:ErrorsOnly -c Release -p:Others=false "$here/Bench" "${build[@]}"
exec dotnet "$here/Bench/bin/Release/net10.0/bench.dll" run own --left-out "$here/left-out/new-engine.txt" --timeout 10 --known "$here/expected/own.txt" "${run[@]}" 2> /dev/null
