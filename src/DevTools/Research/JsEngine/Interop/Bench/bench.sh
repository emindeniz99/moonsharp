#!/usr/bin/env bash
# Builds Bench.cs as IL2CPP code and runs it. Usage: bench.sh UNITY_DATA_DIR OUT (UnityLocal/README.md). Needs the staged package.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
RESEARCH="$(cd "$HERE/../../.." && pwd)"
mkdir -p "$2"; OUT="$(cd "$2" && pwd)"
dotnet build "$HERE/../Generator" -c Release -o "$OUT/generator" -v q -nologo
{
  echo "-analyzer:$OUT/generator/JsEngine.Generator.dll"
  find "$RESEARCH/JsEngine/Engine" "$RESEARCH/JsEngine/Debugger" "$RESEARCH/JsEngine/Interop/Runtime" "$RESEARCH/JavaScriptOnRegisters/Parsing" "$RESEARCH/JavaScriptRegExp/Engine" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' | LC_ALL=C sort
  echo "$HERE/Bench.cs"
} > "$OUT/bench.rsp"
"$RESEARCH/UnityLocal/unity-il2cpp.sh" "$1" "$OUT" "@$OUT/bench.rsp"
