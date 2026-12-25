#!/usr/bin/env bash
# stage.sh OUT [UNITY_DATA]: the prototype as a folder for the Assets of a Unity project that has the package JavaScript Engine. With UNITY_DATA it is compiled against the DLLs of that
# editor, and nothing is run: that needs an editor with a licence. Nothing of the package `typescript` is in it.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$1/TypeCheck/Editor"; out="$(cd "$1/TypeCheck/Editor" && pwd)"
cp "$here/CompilerPackage.cs" "$here/TypeChecker.cs" "$here/Editor/TypeErrors.cs" "$out/"; cp "$here/check.js" "$out/check.js.txt"
printf 'fileFormatVersion: 2\nguid: b7f1c86f5c0e4b6c9b0c1f3a3f6f0a51\n' > "$out/check.js.txt.meta" # TypeErrors.cs finds it by this
cat > "$out/JsEngine.TypeCheck.asmdef" <<'J'
{ "name": "JsEngine.TypeCheck", "references": ["JsEngine"], "includePlatforms": ["Editor"], "autoReferenced": false }
J
[ $# -gt 1 ] || exit 0
data="$(cd "$2" && pwd)"; tmp="$(mktemp -d)"; refs=(); research="$here/../.."
while read -r dll; do refs+=("-r:$dll"); done < <(find "$data/NetStandard/ref/2.1.0/netstandard.dll" "$data/NetStandard/compat/2.1.0/shims" "$data/Managed/UnityEngine" -name '*.dll')
csc() { DOTNET_ROLL_FORWARD=LatestMajor dotnet "$data/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -langversion:9.0 -optimize+ -nowarn:1701,1702 "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_EDITOR" "${refs[@]}" "$@"; }
csc -warn:0 -out:"$tmp/JsEngine.dll" $(find "$here/../Engine" "$here/../Debugger" "$here/../Interop/Runtime" "$research/JavaScriptOnRegisters/Parsing" "$research/JavaScriptRegExp/Engine" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*')
csc -warnaserror+ -r:"$tmp/JsEngine.dll" -out:"$tmp/JsEngine.TypeCheck.dll" "$out"/*.cs
echo "compiled with $(basename "$(dirname "$(dirname "$(dirname "$(dirname "$(dirname "$data")")")")")"): JsEngine.TypeCheck.dll $(wc -c < "$tmp/JsEngine.TypeCheck.dll") bytes"; rm -r "$tmp"
