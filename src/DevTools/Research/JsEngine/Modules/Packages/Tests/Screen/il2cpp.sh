#!/usr/bin/env bash
# il2cpp.sh UNITY_DATA OUT: this program with Unity's il2cpp, OUT/app, for screen.sh: ../../../../Tests/il2cpp.sh with the C# here and the code that the source generator writes for Box.cs.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; engine="$here/../../../.."; mkdir -p "$2/program"; out="$(cd "$2" && pwd)"
cp "$here"/*.cs "$engine/Tests/Api/Check.cs" "$out/program/"
dotnet build "$engine/Interop/Generator" -c Release -v q -nologo -clp:"ErrorsOnly;NoSummary" -o "$out/generator"
PROGRAM="$out/program" ANALYZER="$out/generator/JsEngine.Generator.dll" "$engine/Tests/il2cpp.sh" "$1" "$out"
