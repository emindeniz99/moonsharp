#!/usr/bin/env bash
# il2cpp.sh DATA OUT: the staged package as a program that Unity's own linker, il2cpp and libil2cpp make, and a run of its samples and tests in it. No editor, no engine and
# no licence: Check/UnityStub.cs stands for UnityEngine. DATA and the options (DEFINES, ARCH, TOOLS, INCREMENTAL ..) are those of ../../UnityLocal/unity-il2cpp.sh.
# ../Interop/Tests/il2cpp.sh does it with the tests of the border to C#.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; repo="$(cd "$research/../../.." && pwd)"; mkdir -p "$2"; out="$(cd "$2" && pwd)"
[ -d "$repo/.upm-staging" ] || "$repo/tools/upm/stage-local-package.sh" > /dev/null
"$here/stage.sh" "$out/package"
# A game with the tick of each module
DEFINES="${DEFINES:-}$(grep -oh 'JSENGINE_[A-Z_]*' "$out"/package/Modules/*/*.asmdef | sed 's/^/;/' | tr -d '\n')"; export DEFINES="${DEFINES#;}"
what=("$out/package" "$here/Check" "$here/../Tests/Api")
{
  echo "-analyzer:\"$out/package/Runtime/Analyzers/JsEngine.Generator.dll\""; echo "-main:All"
  find "${what[@]}" -name '*.cs' ! -path '*/obj/*' ! -path '*/bin/*' ! -path '*/Tests/Api/Program.cs' | LC_ALL=C sort
} > "$out/all.rsp"
rm -rf "$out/project"; mkdir "$out/project"
"$research/UnityLocal/unity-il2cpp.sh" "$1" "$out" "@$out/all.rsp" "$out/package" "$out/project"
