#!/usr/bin/env bash
# check.sh [ZIP]: stages the package, also as ZIP, and checks it: a .meta with a GUID of its own for everything, no IL that il2cpp cannot convert, and the samples played on
# stubs of Unity as in the editor and as in a player. For each folder in UNITY_DATA, "/opt/2021.3/Editor/Data /opt/6000.0/Editor/Data", it is also compiled with that
# editor's own compiler and reference assemblies (unity-csc.sh); without one, with compilers as old as Unity's, which proves less.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../../.." && pwd)"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
package="$work/package"; "$here/stage.sh" "$package" "${1:-$work/package.zip}"
bad=0
while IFS= read -r path; do grep -Eqs '^guid: [0-9a-f]{32}$' "$path.meta" || { echo "no GUID for $path"; bad=1; }; done < <(find "$package" -mindepth 1 ! -name '*.meta' ! -name '*~' ! -path '*/Documentation~/*')
twice="$(find "$package" -name '*.meta' -exec sed -n 's/^guid: //p' {} + | sort | uniq -d)"; [ -z "$twice" ] || { echo "GUIDs used twice: $twice"; bad=1; }
for json in "$package"/package.json "$package"/*/*.asmdef; do python3 -m json.tool "$json" > /dev/null || bad=1; done
for sample in "$package"/Samples~/*/; do grep -q "Samples~/$(basename "$sample")\"" "$package/package.json" || { echo "package.json does not name $sample"; bad=1; }; done
build() { dotnet build "$1" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" "-p:BaseIntermediateOutputPath=$work/obj-$2/" -o "$work/$2" "${@:3}"; }
for player in false true; do
  mkdir "$work/project-$player"
  build "$here/Check/Check.csproj" "play-$player" "-p:Package=$package" -p:Player=$player && dotnet "$work/play-$player/Check.dll" "$package" "$work/project-$player" || bad=1
done
if [ -n "${UNITY_DATA:-}" ]; then
  for data in $UNITY_DATA; do "$here/unity-csc.sh" "$data" "$package" "$work/unity" || bad=1; done
else
  echo "not compiled with an editor's own compiler: no UNITY_DATA"
  for compiler in 3.8.0 4.3.0; do build "$here/Check/Old.csproj" "old-$compiler" "-p:Package=$package" "-p:UnityCompiler=$compiler" && echo "compiled with $compiler" || bad=1; done
fi
dotnet build "$repo/src/TestRunners/Il2cppInstructions" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$work/il"
dlls="$(find "$work/unity/player" "$work/old-4.3.0" -name 'JsEngine*.dll' ! -name '*Generator*' 2> /dev/null || true)"
dotnet "$work/il/Il2cppInstructions.dll" $dlls || bad=1
[ $bad = 0 ] && echo "PACKAGE_PASS" || { echo "PACKAGE_FAIL"; exit 1; }
