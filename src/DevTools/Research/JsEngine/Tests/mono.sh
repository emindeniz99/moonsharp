#!/usr/bin/env bash
# mono.sh: builds the host for netstandard2.1 in a copy and runs check.sh with Mono, whose class library is another one than that of .NET: a member that is
# missing there stops the program at its start. SEEDS=1 is enough. Known: line "near" of numbers.js, where Mono 6.8 gives other last digits for Math.pow and such.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; copy="$(mktemp -d)"; trap 'rm -rf "$copy"' EXIT
cd "$here/../.."; tar -c --exclude=bin --exclude=obj --exclude=out JsEngine JavaScriptOnRegisters/Parsing JavaScriptRegExp/Engine | tar -x -C "$copy"
cd "$copy/JsEngine"; sed -i "s|net10.0|netstandard2.1|" Host/Host.csproj; dotnet build Host -c Release -o out -v q -nologo -clp:ErrorsOnly
LC_ALL=C.UTF-8 "$here/check.sh" mono "$copy/JsEngine/out/app.dll"
