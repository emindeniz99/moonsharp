#!/usr/bin/env bash
# vsix.sh OUT.vsix: the extension of VSCode/ as a file for "Extensions: Install from VSIX...". Needs Node; takes the version of vsce that the extension for Lua uses. Publishes nothing.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; out="$(realpath -m "$1")"; repo="$(cd "$here/../../../../.." && pwd)"; tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
version="$(node -p "require('$repo/src/moonsharp-vscode-debug/package.json').devDependencies['@vscode/vsce']")"
cp -r "$here/VSCode/." "$tmp"; cp "$here/LICENSE" "$tmp/LICENSE"
cd "$tmp"; npx --yes "@vscode/vsce@$version" package --no-dependencies --allow-missing-repository --out "$out"
