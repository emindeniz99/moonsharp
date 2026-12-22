#!/usr/bin/env bash
# Checks what Unity needs of the interpreter's UPM package, which no editor opens in CI: a .meta file for
# every file and folder, unique GUIDs, the GUIDs that projects refer to, and importer code that stays in
# the editor.
# Usage: check-package.sh PACKAGE_DIR (.upm-staging/org.moonsharp.moonsharp, or an unpacked tarball)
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
done < <(find . -mindepth 1 ! -name '*.meta')

while IFS= read -r meta; do
  [ -e "${meta%.meta}" ] || fail "${meta} belongs to no file"
done < <(find . -name '*.meta')

duplicates="$(find . -name '*.meta' -exec sed -n 's/^guid: //p' {} + | sort | uniq -d)"
[ -z "${duplicates}" ] || fail "GUIDs used twice: ${duplicates}"

# Projects store these GUIDs: the .meta of every imported .lua file names LuaImporter.cs, and assembly
# definitions refer to others by GUID. They must be the same in every release.
while read -r guid path; do
  if [ ! -f "${path}.meta" ]; then
    fail "${path} is missing"
  elif [ "$(guid_of "${path}.meta")" != "${guid}" ]; then
    fail "${path} has GUID $(guid_of "${path}.meta"), released packages have ${guid}"
  fi
done <<'GUIDS'
b853308904cd452e2d727af5319566ce Runtime/MoonSharp.Interpreter.asmdef
2919d037465f7823d5d15e59afdb0f2f Editor/MoonSharp.UnityImporter.asmdef
feebf2c81a46cd9946ec832429bd7412 Editor/LuaImporter.cs
GUIDS

# UnityEditor does not exist in a player.
[ "$(jq -c .includePlatforms Editor/MoonSharp.UnityImporter.asmdef)" = '["Editor"]' ] ||
  fail "the importer assembly is not limited to the editor"
[ "$(jq -r '"\(.name) \(.unity)"' package.json)" = "org.moonsharp.moonsharp 2021.3" ] ||
  fail "package.json does not declare org.moonsharp.moonsharp for Unity 2021.3"

[ "${status}" -ne 0 ] || echo "check-package: $(find . -name '*.meta' | wc -l) files and folders, all with a .meta file"
exit "${status}"
