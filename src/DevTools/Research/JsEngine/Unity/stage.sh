#!/usr/bin/env bash
# stage.sh OUT: the Unity package, with the sources of the engine, the parser, the patterns and the border to C#, the source generator, and a .meta file for everything. OUT is written anew.
# In a game: "org.moonsharp.jsengine": "file:/path/of/OUT" in Packages/manifest.json.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; repo="$(cd "$research/../../.." && pwd)"
. "$repo/tools/upm/upm-common.sh"
out="${1:?stage.sh OUT}"; scope=org.moonsharp.jsengine
if [ -e "$out" ] && ! grep -qs "\"$scope\"" "$out/package.json"; then echo "$out is there and is not this package" >&2; exit 1; fi
rm -rf "$out"; mkdir -p "$out/Runtime"
cp "$here/package.json" "$repo/LICENSE" "$out/"; cp "$here/../API.md" "$out/README.md"
cp -r "$here/Editor" "$out/Editor"; cp -r "$here/Samples" "$out/Samples~"; cp "$here/Runtime/JsEngine.asmdef" "$out/Runtime/"; cp -r "$here/Types" "$out/Unity"
upm_rsync_filtered "$here/../Engine" "$out/Runtime/Engine"
mkdir "$out/Runtime/Parsing" "$out/Runtime/RegExp"
mkdir "$out/Runtime/Interop" "$out/Runtime/Analyzers"; cp "$here"/../Interop/Runtime/*.cs "$out/Runtime/Interop/"
built="$(mktemp -d)"; trap 'rm -rf "$built"' EXIT
dotnet build "$here/../Interop/Generator" -c Release -nologo -v q -clp:"ErrorsOnly;NoSummary" -o "$built"; cp "$built/JsEngine.Generator.dll" "$out/Runtime/Analyzers/"
cp "$research"/JavaScriptOnRegisters/Parsing/*.cs "$out/Runtime/Parsing/"; cp "$research"/JavaScriptRegExp/Engine/*.cs "$out/Runtime/RegExp/"
# Links of API.md that point into the repository
sed -i -E 's/\[([^]]*)\]\((Engine|Tests|Unity|Interop)[^)]*\)/`\1`/g' "$out/README.md"
generate_unity_metas_recursive "$out" "$scope"
# A plugin for no platform, labelled RoslynAnalyzer: Unity loads it into the compiler only, for JsEngine and every assembly that refers to it.
dll="$out/Runtime/Analyzers/JsEngine.Generator.dll"; guid="$(sed -n 's/^guid: //p' "$dll.meta")"
printf 'fileFormatVersion: 2\nguid: %s\nlabels:\n- RoslynAnalyzer\nPluginImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  iconMap: {}\n  executionOrder: {}\n  defineConstraints: []\n  isPreloaded: 0\n  isOverridable: 0\n  isExplicitlyReferenced: 0\n  validateReferences: 1\n  platformData:\n  - first:\n      : Any\n    second:\n      enabled: 0\n      settings:\n        Exclude Editor: 1\n        Exclude Linux64: 1\n        Exclude OSXUniversal: 1\n        Exclude Win: 1\n        Exclude Win64: 1\n  - first:\n      Any:\n    second:\n      enabled: 0\n      settings: {}\n  - first:\n      Editor: Editor\n    second:\n      enabled: 0\n      settings:\n        DefaultValueInitialized: true\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n' "$guid" > "$dll.meta"
importer="$(sed -n 's/^guid: //p' "$out/Editor/ScriptImporter.cs.meta")"
find "$out" -name '*.ts' | while read -r file; do # as Unity writes it for a file of ScriptImporter
  guid="$(sed -n 's/^guid: //p' "$file.meta")"
  printf 'fileFormatVersion: 2\nguid: %s\nScriptedImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 2\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n  script: {fileID: 11500000, guid: %s, type: 3}\n' "$guid" "$importer" > "$file.meta"
done
echo "$out: $(find "$out/Runtime" -name '*.cs' | wc -l) source files"
