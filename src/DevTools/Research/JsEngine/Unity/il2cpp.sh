#!/usr/bin/env bash
# il2cpp.sh DATA OUT: the staged package as a program that Unity's own linker, il2cpp and libil2cpp make, and a run of its samples and tests in it. No editor, no engine and
# no licence: Check/UnityStub.cs stands for UnityEngine. DATA and the options (DEFINES, ARCH, TOOLS, INCREMENTAL ..) are those of ../../UnityLocal/unity-il2cpp.sh.
# BORDER=1 runs the tests of the border to C# instead (Interop/Tests), whose classes have the names of the samples.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; repo="$(cd "$research/../../.." && pwd)"; mkdir -p "$2"; out="$(cd "$2" && pwd)"
[ -d "$repo/.upm-staging" ] || "$repo/tools/upm/stage-local-package.sh" > /dev/null
"$here/stage.sh" "$out/package"
if [ -n "${BORDER:-}" ]; then what=("$out/package/Runtime" "$here/../Interop/Tests"); main=BorderTests; else what=("$out/package" "$here/Check" "$here/../Interop/Tests/Unity/Values.cs" "$here/../Tests/Api"); main=All; fi
{
  echo "-analyzer:\"$out/package/Runtime/Analyzers/JsEngine.Generator.dll\""; echo "-main:$main"
  find "${what[@]}" -name '*.cs' ! -path '*/obj/*' ! -path '*/bin/*' ! -path '*/Refused/*' ! -path '*/Tests/Api/Program.cs' ! -path '*/Interop/Tests/Unity/Unity*.cs' | LC_ALL=C sort
} > "$out/all.rsp"
rm -rf "$out/project"; mkdir "$out/project"
"$research/UnityLocal/unity-il2cpp.sh" "$1" "$out" "@$out/all.rsp" "$out/package" "$out/project"
