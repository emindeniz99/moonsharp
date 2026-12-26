#!/usr/bin/env bash
# stage.sh OUT [ZIP]: the Unity package in the folder OUT, which is written anew: the sources of the engine, the parser and the patterns, the source generator, and a
# .meta file for everything. With ZIP also as a zip with one folder, org.moonsharp.jsengine, for the folder Packages of a project. Needs the .NET SDK and rsync.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; repo="$(cd "$research/../../.." && pwd)"
. "$repo/tools/upm/upm-common.sh"
out="${1:?stage.sh OUT [ZIP]}"; scope=org.moonsharp.jsengine
if [ -e "$out" ] && ! grep -qs "\"$scope\"" "$out/package.json"; then echo "$out is there and is not this package" >&2; exit 1; fi
rm -rf "$out"; mkdir -p "$out/Runtime/Parsing" "$out/Runtime/RegExp" "$out/Documentation~"; out="$(cd "$out" && pwd)"
cp "$here/package.json" "$here/README.md" "$here/THIRD-PARTY-NOTICES.md" "$here/LICENSE" "$out/"
# Links that point into the repository
for page in API Profiler Heap; do sed -E 's/\[([^]]*)\]\((Engine|Tests|Unity|Interop|Modules)[^)]*\)/`\1`/g' "$here/../$page.md" > "$out/Documentation~/$page.md"; done
sed -E 's/\[([^]]*)\]\(\.\.[^)]*\)/\1/g' "$here/../Modules/Temporal/guide.md" > "$out/Documentation~/dates.md"
sed -E 's/\[([^]]*)\]\((\.\.|README)[^)]*\)/\1/g' "$here/../Modules/Package/parts.md" > "$out/Documentation~/parts.md"
cp -r "$here/Editor" "$here/Components" "$here/Physics" "$here/Physics2D" "$here/Console" "$out/"; cp -r "$here/Samples" "$out/Samples~"; cp -r "$here/VSCode" "$out/VSCode~"; cp "$here/JsEngine.asmdef" "$out/Runtime/"
upm_rsync_filtered "$here/../Engine" "$out/Runtime/Engine"; upm_rsync_filtered "$here/../Interop/Runtime" "$out/Runtime/Interop"; mkdir "$out/Runtime/Debugger"; cp "$here"/../Debugger/*.cs "$out/Runtime/Debugger/"
# Unity compiles a module only when the project has its scripting define symbol (Editor/JsModules.cs).
for module in "$here"/../Modules/*/; do to="$out/Modules/$(basename "$module")"; mkdir -p "$to"; cp "$module"*.cs "$module"*.asmdef "$to/"; find "$module" -maxdepth 1 \( -name '*.js' -o -name '*.d.ts' \) -exec cp {} "$to/" \;; if [ -d "$module/Languages" ]; then cp -r "$module/Languages" "$to/"; fi; done
# The kind of Intl in TypeScript, which its build.mjs makes a file of the game from. Unity does not look into this folder.
cp -r "$here/../Modules/Intl/Script" "$out/Modules/Intl/Script~"
# The check of types, in the editor only; TypeScript itself is not in the package.
mkdir "$out/Editor/TypeCheck"; cp "$here"/../TypeCheck/{CompilerPackage,TypeChecker}.cs "$here"/../TypeCheck/Editor/*.cs "$out/Editor/TypeCheck/"; cp "$here/../TypeCheck/check.js" "$out/Editor/TypeCheck/check.js.txt"
cp "$here"/../types/*.d.ts "$here/../types/tsconfig.json" "$out/Editor/Types/"
cp "$research"/JavaScriptOnRegisters/Parsing/*.cs "$out/Runtime/Parsing/"; cp "$research"/JavaScriptRegExp/Engine/*.cs "$out/Runtime/RegExp/"
generate_unity_metas_recursive "$out" "$scope"

# Unity runs the generator for the assembly JsEngine and each one that refers to it.
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
dotnet build "$here/../Interop/Generator" -c Release -v quiet -nologo -clp:ErrorsOnly -o "$work" > "$work/log" 2>&1 || { cat "$work/log"; echo "the source generator was not built, so there is no package" >&2; exit 1; }
analyzers="$out/Runtime/Analyzers"; mkdir "$analyzers"; cp "$work/JsEngine.Generator.dll" "$analyzers/"
write_meta_for_dir "$analyzers" Runtime/Analyzers "$scope"
cat > "$analyzers/JsEngine.Generator.dll.meta" <<META
fileFormatVersion: 2
guid: $(make_guid "file:$scope:Runtime/Analyzers/JsEngine.Generator.dll")
labels:
- RoslynAnalyzer
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  iconMap: {}
  executionOrder: {}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      : Any
    second:
      enabled: 0
      settings:
        Exclude Editor: 1
        Exclude Linux64: 1
        Exclude OSXUniversal: 1
        Exclude Win: 1
        Exclude Win64: 1
  - first:
      Any:
    second:
      enabled: 0
      settings: {}
  - first:
      Editor: Editor
    second:
      enabled: 0
      settings:
        DefaultValueInitialized: true
  userData:
  assetBundleName:
  assetBundleVariant:
META

importer="$(sed -n 's/^guid: //p' "$out/Editor/JsImporter.cs.meta")"
find "$out" -name '*.ts' -o -name '*.js' | while read -r file; do # as Unity writes it for a file of JsImporter
  guid="$(sed -n 's/^guid: //p' "$file.meta")"
  printf 'fileFormatVersion: 2\nguid: %s\nScriptedImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 2\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n  script: {fileID: 11500000, guid: %s, type: 3}\n' "$guid" "$importer" > "$file.meta"
done
find "$out" -name '*.shader' | while read -r file; do
  guid="$(sed -n 's/^guid: //p' "$file.meta")"
  printf 'fileFormatVersion: 2\nguid: %s\nShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n' "$guid" > "$file.meta"
done
echo "$out: $(find "$out" -name '*.cs' | wc -l) source files"

if [ -n "${2:-}" ]; then
  python3 - "$out" "$2" "$scope" <<'PY'
import pathlib, sys, zipfile
out, target, scope = pathlib.Path(sys.argv[1]), sys.argv[2], sys.argv[3]
with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
    for path in sorted(p for p in out.rglob("*") if p.is_file()):
        info = zipfile.ZipInfo(scope + "/" + path.relative_to(out).as_posix(), (2026, 1, 1, 0, 0, 0)) # the same files give the same zip
        info.compress_type, info.external_attr = zipfile.ZIP_DEFLATED, 0o644 << 16
        z.writestr(info, path.read_bytes())
print(target, pathlib.Path(target).stat().st_size, "bytes")
PY
fi
