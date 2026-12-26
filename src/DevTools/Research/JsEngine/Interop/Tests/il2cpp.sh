#!/usr/bin/env bash
# The tests of the border as IL2CPP code. Usage: il2cpp.sh UNITY_DATA_DIR OUT, as Bench/bench.sh. Memory is not counted there: Bench does that.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
RESEARCH="$(cd "$HERE/../../.." && pwd)"
mkdir -p "$2"; OUT="$(cd "$2" && pwd)"
dotnet build "$HERE/../Generator" -c Release -o "$OUT/generator" -v q -nologo
{
  echo "-analyzer:$OUT/generator/JsEngine.Generator.dll"
  find "$RESEARCH/JsEngine/Engine" "$RESEARCH/JsEngine/Debugger" "$RESEARCH/JsEngine/Interop/Runtime" "$RESEARCH/JavaScriptOnRegisters/Parsing" "$RESEARCH/JavaScriptRegExp/Engine" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' | LC_ALL=C sort
  find "$HERE" -maxdepth 1 -name "*.cs" | LC_ALL=C sort
} > "$OUT/tests.rsp"
"$RESEARCH/UnityLocal/unity-il2cpp.sh" "$1" "$OUT" "@$OUT/tests.rsp"
