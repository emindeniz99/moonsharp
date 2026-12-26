#!/usr/bin/env bash
# check.sh [ZIP]: stages the package, also as ZIP, and checks it: a .meta with a GUID of its own for everything, no IL that il2cpp cannot convert, and the samples played on
# stubs of Unity as in the editor and as in a player. For each folder in UNITY_DATA, "/opt/2021.3/Editor/Data /opt/6000.0/Editor/Data", it is also compiled with that
# editor's own compiler and reference assemblies (unity-csc.sh); without one, with compilers as old as Unity's, which proves less.
# TYPESCRIPT_TGZ: typescript-6.0.3.tgz of npm, for the check of types in the Console.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../../.." && pwd)"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
package="$work/package"; "$here/stage.sh" "$package" "${1:-$work/package.zip}"
bad=0
while IFS= read -r path; do grep -Eqs '^guid: [0-9a-f]{32}$' "$path.meta" || { echo "no GUID for $path"; bad=1; }; done < <(find "$package" -mindepth 1 ! -name '*.meta' ! -name '*~' ! -path '*/Documentation~/*' ! -path '*/VSCode~/*')
twice="$(find "$package" -name '*.meta' -exec sed -n 's/^guid: //p' {} + | sort | uniq -d)"; [ -z "$twice" ] || { echo "GUIDs used twice: $twice"; bad=1; }
for json in "$package"/package.json "$package"/*/*.asmdef; do python3 -m json.tool "$json" > /dev/null || bad=1; done
for sample in "$package"/Samples~/*/; do grep -q "Samples~/$(basename "$sample")\"" "$package/package.json" || { echo "package.json does not name $sample"; bad=1; }; done
build() { dotnet build "$here/Check/$1.csproj" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" "-p:Package=$package" "-p:Work=$work" -o "$work/$2" "${@:3}"; }
symbols="$(grep -oh 'JSENGINE_[A-Z_]*' "$package"/Modules/*/*.asmdef | paste -sd ' ' | sed 's/ /%3B/g')"
for kind in "editor false false" "ticks false true" "player true true"; do # the editor without a tick and with all, and a player
  read -r name player ticks <<< "$kind"; mkdir "$work/project-$name"
  build Check "play-$name" -p:Player=$player -p:Ticks=$ticks "-p:Symbols=$symbols" && dotnet "$work/play-$name/JsEngine.Editor.dll" "$package" "$work/project-$name" ${TYPESCRIPT_TGZ:+"$TYPESCRIPT_TGZ"} || { echo "$name: failed"; bad=1; }
done
# The page's Small, with all samples, and the game without any part that has a tick.
parts() { sed -n "s/.*Part(\"[^\"]*\", \"\([A-Z_]*\)\", \($1\),.*/JSENGINE_NO_\1/p" "$package/Editor/JsModules.cs" | paste -sd ' ' | sed 's/ /%3B/g'; }
mkdir "$work/project-small"
build Check play-small -p:Player=true "-p:Symbols=$symbols" "-p:Without=$(parts false)" && dotnet "$work/play-small/JsEngine.Editor.dll" "$package" "$work/project-small" || bad=1
build Check play-none -p:Player=true "-p:Symbols=" "-p:Without=$(parts 'false\|true')" && dotnet "$work/play-none/JsEngine.Editor.dll" "$package" "$work" none || bad=1
if [ -n "${UNITY_DATA:-}" ]; then
  for data in $UNITY_DATA; do
    "$here/unity-csc.sh" "$data" "$package" "$work/unity" || bad=1
    for off in false 'false\|true'; do DEFINES="$(parts "$off" | sed 's/%3B/;/g')" "$here/unity-csc.sh" "$data" "$package" "$work/unity-off" || bad=1; done
    "$here/types.sh" "$work/unity" "$work/unity.d.ts" || bad=1
    diff <(sort "$here/../Interop/Tests/types/unity.d.ts") <(sort "$work/unity.d.ts") > /dev/null || { echo "Interop/Tests/types/unity.d.ts is not what types.sh writes"; bad=1; }
  done
else
  echo "not compiled with an editor's own compiler: no UNITY_DATA"
  for compiler in 3.8.0 4.3.0; do
    build Old "old-$compiler" "-p:UnityCompiler=$compiler" "-p:Symbols=$symbols" && echo "compiled with $compiler" || bad=1
    # Zones first, which others use.
    for module in "$package"/Modules/Zones/ $(printf '%s\n' "$package"/Modules/*/ | grep -v /Zones/); do build OldModule "old-$compiler" "-p:UnityCompiler=$compiler" "-p:Symbols=$symbols" "-p:Module=$(basename "$module")" "-p:IntermediateOutputPath=$work/obj-$compiler-$(basename "$module")/" && echo "$(basename "$module") too" || bad=1; done
  done
fi
dotnet build "$repo/src/TestRunners/Il2cppInstructions" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/il"
dlls="$(find "$work/unity/player" "$work/old-4.3.0" -name 'JsEngine*.dll' ! -name '*Generator*' 2> /dev/null || true)"
dotnet "$work/il/Il2cppInstructions.dll" $dlls || bad=1
# Every member of .NET that the package uses, against members.txt; with UNITY_LIBRARIES, against the class libraries of Unity, which writes that list (Members/README.md).
for player in false true; do for part in Physics Physics2D Console; do build $part "std-$player" -p:Player=$player "-p:Symbols=$symbols" -p:Library=netstandard2.1 > /dev/null || { echo "$part does not compile for netstandard2.1"; bad=1; }; done; done
dotnet build "$here/Members" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/members"
dotnet "$work/members/Members.dll" ${UNITY_LIBRARIES:+--update} "$here/members.txt" ${UNITY_LIBRARIES:+"$UNITY_LIBRARIES"} "$work"/std-*/JsEngine*.dll $dlls || bad=1
# What ScriptErrors.cs takes of Unity by reflection. An editor without it is no fault, but the errors in its Console then stay after they are repaired.
for data in ${UNITY_DATA:-}; do
  dotnet "$work/members/Members.dll" --has "$data/Managed/UnityEngine" UnityEngine.Debug "static Void LogSticky(Int32, UnityEngine.LogType, UnityEngine.LogOption, String, UnityEngine.Object)" "static Void RemoveLogEntriesByIdentifier(Int32)" || echo "  so repaired errors stay in the Console of $data"
done
[ $bad = 0 ] && echo "PACKAGE_PASS" || { echo "PACKAGE_FAIL"; exit 1; }
