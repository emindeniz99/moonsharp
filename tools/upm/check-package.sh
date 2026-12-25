#!/usr/bin/env bash
# Checks what Unity needs of the UPM packages, which no editor opens in CI: a .meta file for every file and
# folder, unique GUIDs, the GUIDs that projects refer to, the link.xml that PackageLinkXml.cs gives to
# stripping, and, for the interpreter, importer code that stays in the editor and the samples that package.json lists.
# Usage: check-package.sh PACKAGE_DIR (a folder of .upm-staging, or an unpacked tarball)
set -euo pipefail

cd "$1"
status=0

fail() {
  echo "check-package: $1"
  status=1
}

guid_of() {
  sed -n 's/^guid: //p' "$1"
}

while IFS= read -r path; do
  if [ ! -f "${path}.meta" ]; then
    fail "no .meta file for ${path}"
  elif ! guid_of "${path}.meta" | grep -Eqx '[0-9a-f]{32}'; then
    fail "no GUID in ${path}.meta"
  fi
done < <(find . -mindepth 1 ! -name '*.meta' ! -name '*~')

while IFS= read -r meta; do
  [ -e "${meta%.meta}" ] || fail "${meta} belongs to no file"
done < <(find . -name '*.meta')

duplicates="$(find . -name '*.meta' -exec sed -n 's/^guid: //p' {} + | sort | uniq -d)"
[ -z "${duplicates}" ] || fail "GUIDs used twice: ${duplicates}"

name="$(jq -r .name package.json)"
case "${name}" in
  org.moonsharp.moonsharp) assembly="MoonSharp.Interpreter" ;;
  org.moonsharp.debugger.vscode) assembly="MoonSharp.VsCodeDebugger" ;;
  *) fail "unknown package ${name}"; exit 1 ;;
esac

[ "$(jq -r .unity package.json)" = "2021.3" ] || fail "package.json does not declare Unity 2021.3"
if [ "$assembly" = MoonSharp.Interpreter ]; then
  grep -Fq "<assembly fullname=\"${assembly}\"" Runtime/link.xml || fail "Runtime/link.xml does not name ${assembly}"
fi

for file in LICENSE THIRD-PARTY-NOTICES.md CHANGELOG.md README.md; do
  [ -s "${file}" ] || fail "${file} is missing"
done
grep -Fq 'Lua.org, PUC-Rio' THIRD-PARTY-NOTICES.md || fail "THIRD-PARTY-NOTICES.md does not name Lua"
grep -Eq '\]\((docs|src|tools)/' CHANGELOG.md && fail "CHANGELOG.md has links that only work in the repository"
for link in documentationUrl changelogUrl licensesUrl; do
  jq -e ".${link}" package.json >/dev/null || fail "package.json has no ${link}"
done

# A path of the machine that packed it is of no use to anyone else.
grep -Eq 'file:(/|[A-Za-z]:)' README.md && fail "README.md names an absolute path"

# Projects store these GUIDs: the .meta of every imported .lua file names LuaImporter.cs, and assembly
# definitions refer to others by GUID. They must be the same in every release.
while read -r package guid path; do
  [ "${package}" = "${name}" ] || continue
  if [ ! -f "${path}.meta" ]; then
    fail "${path} is missing"
  elif [ "$(guid_of "${path}.meta")" != "${guid}" ]; then
    fail "${path} has GUID $(guid_of "${path}.meta"), released packages have ${guid}"
  fi
done <<'GUIDS'
org.moonsharp.moonsharp b853308904cd452e2d727af5319566ce Runtime/MoonSharp.Interpreter.asmdef
org.moonsharp.moonsharp 2919d037465f7823d5d15e59afdb0f2f Editor/MoonSharp.UnityImporter.asmdef
org.moonsharp.moonsharp feebf2c81a46cd9946ec832429bd7412 Editor/LuaImporter.cs
org.moonsharp.moonsharp d594b9ff17544a16104aecec6b721c88 Editor/LuaCats/MoonSharp.LuaCats.asmdef
org.moonsharp.debugger.vscode 9b15041abfbc787cccbe1fb0aa1c24b9 Runtime/MoonSharp.VsCodeDebugger.asmdef
GUIDS

if [ "${name}" = org.moonsharp.moonsharp ]; then
  # Without it no type gets generated bindings, and nothing else says so.
  grep -qs '^- RoslynAnalyzer$' Runtime/Analyzers/MoonSharp.SourceGenerator.dll.meta && [ -s Runtime/Analyzers/MoonSharp.SourceGenerator.dll ] ||
    fail "the source generator is missing"
  [ -f Editor/PackageLinkXml.cs ] || fail "Editor/PackageLinkXml.cs is missing: stripping would not see link.xml"
  # A project can turn off a module of Unity that no package asks for, and then code that uses it does not compile.
  if grep -rqs JsonUtility Runtime Editor --include=*.cs; then
    fail "the package uses JsonUtility, which needs the module com.unity.modules.jsonserialize"
  fi
  # UnityEditor does not exist in a player.
  for assembly in MoonSharp.UnityImporter LuaCats/MoonSharp.LuaCats; do
    [ "$(jq -c .includePlatforms "Editor/${assembly}.asmdef")" = '["Editor"]' ] ||
      fail "Editor/${assembly}.asmdef is not limited to the editor"
  done

  # npm pack leaves out some names, and Package Manager shows an Import button for what package.json lists.
  listed="$(jq -r '.samples[].path' package.json | sort)"
  found="$(find 'Samples~' -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort || true)"
  if [ -z "${found}" ] || [ "${listed}" != "${found}" ]; then
    fail "package.json lists the samples ${listed}, the package has ${found}"
  fi
  for sample in ${found}; do
    for kind in cs lua; do
      [ -n "$(find "${sample}" -name "*.${kind}")" ] || fail "${sample} has no .${kind} file"
    done
  done
  while IFS= read -r meta; do
    grep -Fq "script: {fileID: 11500000, guid: $(guid_of Editor/LuaImporter.cs.meta), type: 3}" "${meta}" || fail "${meta} does not name LuaImporter.cs"
  done < <(find . -name '*.lua.meta')
fi

[ "${status}" -ne 0 ] || echo "check-package: $(find . -name '*.meta' | wc -l) files and folders, all with a .meta file"
exit "${status}"
