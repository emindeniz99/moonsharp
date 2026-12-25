#!/usr/bin/env bash
# The tests of the border as IL2CPP code, or with a third argument "unity" those of Unity's types and behaviours. Usage: il2cpp.sh UNITY_DATA_DIR OUT [unity], as Bench/bench.sh. Memory is not counted there: Bench does that.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
RESEARCH="$(cd "$HERE/../../.." && pwd)"
mkdir -p "$2"; OUT="$(cd "$2" && pwd)"
dotnet build "$HERE/../Generator" -c Release -o "$OUT/generator" -v q -nologo
{
  echo "-analyzer:$OUT/generator/JsEngine.Generator.dll"
  find "$RESEARCH/JsEngine/Engine" "$RESEARCH/JsEngine/Interop/Runtime" "$RESEARCH/JavaScriptOnRegisters/Parsing" "$RESEARCH/JavaScriptRegExp/Engine" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' | LC_ALL=C sort
  if [ "${3:-}" = unity ]; then ls "$HERE"/Unity/*.cs "$RESEARCH"/JsEngine/Unity/Types/*.cs; else echo "$HERE/Game.cs"; echo "$HERE/Program.cs"; fi
} > "$OUT/tests.rsp"
"$RESEARCH/UnityLocal/unity-il2cpp.sh" "$1" "$OUT" "@$OUT/tests.rsp"
