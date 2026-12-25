#!/bin/bash
# own.sh [--staging] [--shorten] [--engine FOLDER] [test/language/...]...: our engine through test262, in about half a minute with 4 cores.
# --staging: only test/staging, the tests that the engines gave test262, most of them from SpiderMonkey; expected/staging.txt is its list.
# Names what got better and worse against expected/own.txt and ends with 1 when something got worse. --shorten takes what got better out of
# expected/own.txt and writes own.md anew; commit both. --engine: the folder JsEngine/Engine of another checkout. More options go to the bench as they are.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); export JS_CONFORMANCE=${JS_CONFORMANCE:-$HOME/.cache/javascript-conformance}
build=() run=() list=own staging=
while [ $# -gt 0 ]; do
	case $1 in
		--engine) build+=("-p:Engine=$(cd "$2" && pwd)/"); shift ;;
		--staging) list=staging staging=1; run+=(--only test/staging/) ;;
		--shorten) shorten=1 ;;
		test/*) run+=(--only "$1") ;;
		*) run+=("$1" "$2"); shift ;;
	esac
	shift
done
[ -z "${shorten:-}" ] || run+=(--shorten)
[ -z "${shorten:-}" ] || [ -n "$staging" ] || run+=(--table "$here/own.md")
leave=$here/left-out/new-engine.txt
if [ -n "$staging" ]; then leave=$(mktemp); trap 'rm -f "$leave"' EXIT; grep -v '^path test/staging/' "$here/left-out/new-engine.txt" > "$leave"; fi
"$here/setup.sh" --test262
dotnet build -v q -nologo -clp:ErrorsOnly -c Release -p:Others=false "$here/Bench" "${build[@]}"
dotnet "$here/Bench/bin/Release/net10.0/bench.dll" run own --left-out "$leave" --timeout 10 --known "$here/expected/$list.txt" "${run[@]}" 2> /dev/null
