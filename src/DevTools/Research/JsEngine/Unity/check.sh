#!/usr/bin/env bash
# check.sh: stages the package and checks it without Unity: a .meta with a GUID of its own for everything, the sources with compilers as old as Unity's, no IL
# that il2cpp cannot convert, and the sample played on stubs. UNITY_DATA=/opt/unity/Editor/Data also compiles it with that editor's own compiler and DLLs.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../../.." && pwd)"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
package="$work/package"; "$here/stage.sh" "$package"
bad=0
while IFS= read -r path; do grep -Eqs '^guid: [0-9a-f]{32}$' "$path.meta" || { echo "no GUID for $path"; bad=1; }; done < <(find "$package" -mindepth 1 ! -name '*.meta' ! -name '*~')
twice="$(find "$package" -name '*.meta' -exec sed -n 's/^guid: //p' {} + | sort | uniq -d)"; [ -z "$twice" ] || { echo "GUIDs used twice: $twice"; bad=1; }
for json in "$package"/package.json "$package"/*/*.asmdef; do python3 -m json.tool "$json" > /dev/null || bad=1; done
for sample in "$package"/Samples~/*/; do grep -q "Samples~/$(basename "$sample")\"" "$package/package.json" || { echo "package.json does not name $sample"; bad=1; }; done
build() { dotnet build "$here/Check" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" "-p:Package=$package" "-p:BaseIntermediateOutputPath=$work/obj-$1/" -o "$work/$1" "${@:2}"; }
for compiler in "" 3.8.0 4.3.0; do build "runtime$compiler" -p:Runtime=true "-p:UnityCompiler=$compiler" && echo "compiled with ${compiler:-the compiler of the SDK}" || bad=1; done
dotnet build "$repo/src/TestRunners/Il2cppInstructions" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/il"
dotnet "$work/il/Il2cppInstructions.dll" "$work/runtime/JsEngine.dll" || bad=1
build play && dotnet "$work/play/Check.dll" "$package" || bad=1
if [ -n "${UNITY_DATA:-}" ]; then
  refs=$(find "$UNITY_DATA/NetStandard/compat/2.1.0/shims" -name '*.dll' | sed 's/^/-r:/'); engine=$(find "$UNITY_DATA/Managed/UnityEngine" -name '*.dll' | sed 's/^/-r:/')
  csc() { dotnet "$UNITY_DATA/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -langversion:9.0 -optimize+ -warnaserror+ -nowarn:1701,1702 "-r:$UNITY_DATA/NetStandard/ref/2.1.0/netstandard.dll" $refs "$@"; }
  mkdir "$work/unity"
  csc -define:UNITY_5_3_OR_NEWER -define:ENABLE_IL2CPP -out:"$work/unity/JsEngine.dll" $(find "$package/Runtime" -name '*.cs') &&
    csc $engine "-out:$work/unity/JsEngine.Editor.dll" $(find "$package/Editor" -name '*.cs') &&
    csc $engine "-r:$work/unity/JsEngine.dll" -nowarn:0649 "-out:$work/unity/Assembly-CSharp.dll" $(find "$package/Samples~" -name '*.cs') &&
    "$here/types.sh" "$UNITY_DATA" "$work/unity/JsEngine.dll" "$package/Runtime/Analyzers/JsEngine.Generator.dll" "$work/types" &&
    { diff "$package/Unity/unity.d.ts" "$work/types/unity.d.ts" > /dev/null || { echo "Types/unity.d.ts is not what types.sh writes"; false; }; } && echo "compiled with $UNITY_DATA" || bad=1
else echo "not compiled with an editor's own compiler: no UNITY_DATA"; fi
[ $bad = 0 ] && echo "PACKAGE_PASS" || { echo "PACKAGE_FAIL"; exit 1; }
