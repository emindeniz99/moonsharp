#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
VERSION="${1:-2.0.0-local}"
source "$REPO_ROOT/tools/upm/upm-common.sh"

CORE_SRC_DIR="$REPO_ROOT/src/MoonSharp.Interpreter"
CORE_OUT_DIR="$REPO_ROOT/.upm-staging/org.moonsharp.moonsharp"

IMPORTER_SRC_DIR="$REPO_ROOT/src/MoonSharp.UnityImporter"
LUACATS_SRC_DIR="$REPO_ROOT/src/Tools/MoonSharp.LuaCats"
SAMPLES_SRC_DIR="$REPO_ROOT/src/Unity/Samples"

DEBUG_SRC_DIR="$REPO_ROOT/src/MoonSharp.VsCodeDebugger"
DEBUG_OUT_DIR="$REPO_ROOT/.upm-staging/org.moonsharp.debugger.vscode"

stage_core_package() {
  rm -rf "$CORE_OUT_DIR"
  mkdir -p "$CORE_OUT_DIR/Runtime"

  upm_rsync_filtered "$CORE_SRC_DIR" "$CORE_OUT_DIR/Runtime"
  upm_rsync_filtered "$IMPORTER_SRC_DIR" "$CORE_OUT_DIR/Editor"
  upm_rsync_filtered "$LUACATS_SRC_DIR" "$CORE_OUT_DIR/Editor/LuaCats"
  upm_rsync_filtered "$SAMPLES_SRC_DIR" "$CORE_OUT_DIR/Samples~"

  # The trimming descriptor embedded in the .NET assembly doubles as Unity's link.xml, so
  # IL2CPP stripping keeps the reflection-registered standard library (one file, no drift).
  cp "$CORE_SRC_DIR/ILLink.Descriptors.xml" "$CORE_OUT_DIR/Runtime/link.xml"

  cat > "$CORE_OUT_DIR/package.json" <<JSON
{
  "name": "org.moonsharp.moonsharp",
  "version": "$VERSION",
  "displayName": "MoonSharp",
  "description": "A Lua interpreter for Unity and .NET.",
  "unity": "2021.3",
  "author": {
    "name": "MoonSharp Contributors"
  },
  "license": "BSD-3-Clause",
$(upm_links_json)
  "samples": $(upm_samples_json)
}
JSON

  cat > "$CORE_OUT_DIR/Runtime/MoonSharp.Interpreter.asmdef" <<'JSON'
{
  "name": "MoonSharp.Interpreter",
  "rootNamespace": "MoonSharp.Interpreter",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
JSON

  cp "$REPO_ROOT/LICENSE" "$REPO_ROOT/THIRD-PARTY-NOTICES.md" "$CORE_OUT_DIR/"
  upm_changelog > "$CORE_OUT_DIR/CHANGELOG.md"

  cat > "$CORE_OUT_DIR/README.md" <<README
# MoonSharp Unity Package

To install, put this folder into \`Packages\` of your project as \`Packages/org.moonsharp.moonsharp\`. Unity finds it there by itself.
As a tarball ("Add package from tarball...") it works up to Unity 6.6: it has no signature, and Unity 6.7 blocks such
tarballs by default. Remove any other copy of MoonSharp from the project first, such as the folder \`Assets/Plugins/MoonSharp\`.

**Coming from MoonSharp 2?** A new \`Script\` runs Lua 5.5 now. This line, before the first one, keeps your scripts as they are:

    Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;

[What else such a game meets](${REPO_URL}/blob/master/docs/upgrading.md) is on one page.

[First steps](${REPO_URL}/blob/master/README.md#2-write-a-script-and-a-type-for-it): a script, a type for it, and the build for a phone.

In IL2CPP players, bind your types with generated code: put \`[MoonSharpUserData]\` on them and call
\`MoonSharp.Generated.GeneratedUserData.RegisterAll()\` once at the start. That is about three times faster than
\`UserData.RegisterType<T>()\` alone, up to five.

Samples, in Window > Package Manager > MoonSharp > Samples: a first script, game rules in Lua, scripts from players, new
scripts for an app that is in the store, a script that waits for C#, functions of a script that run over many frames, and
what each function costs.
README

  generate_unity_metas_recursive "$CORE_OUT_DIR" "org.moonsharp.moonsharp"
  upm_add_source_generator "$CORE_OUT_DIR/Runtime" "org.moonsharp.moonsharp"

  echo "Staged: $CORE_OUT_DIR"
}

stage_vscode_debugger_package() {
  rm -rf "$DEBUG_OUT_DIR"
  mkdir -p "$DEBUG_OUT_DIR/Runtime"

  upm_rsync_filtered "$DEBUG_SRC_DIR" "$DEBUG_OUT_DIR/Runtime"

  cat > "$DEBUG_OUT_DIR/package.json" <<JSON
{
  "name": "org.moonsharp.debugger.vscode",
  "version": "$VERSION",
  "displayName": "MoonSharp VSCode Debugger",
  "description": "Optional VSCode debug server for MoonSharp.",
  "unity": "2021.3",
  "author": {
    "name": "MoonSharp Contributors"
  },
  "license": "BSD-3-Clause",
$(upm_links_json)
  "dependencies": {
    "org.moonsharp.moonsharp": "$VERSION"
  }
}
JSON

  cat > "$DEBUG_OUT_DIR/Runtime/MoonSharp.VsCodeDebugger.asmdef" <<'JSON'
{
  "name": "MoonSharp.VsCodeDebugger",
  "rootNamespace": "MoonSharp.VsCodeDebugger",
  "references": [
    "MoonSharp.Interpreter"
  ],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
JSON

  cp "$REPO_ROOT/LICENSE" "$REPO_ROOT/THIRD-PARTY-NOTICES.md" "$DEBUG_OUT_DIR/"
  upm_changelog > "$DEBUG_OUT_DIR/CHANGELOG.md"

  cat > "$DEBUG_OUT_DIR/README.md" <<README
# MoonSharp VSCode Debugger Unity Package

To install, put this folder into \`Packages\` of your project as \`Packages/org.moonsharp.debugger.vscode\`. Unity finds it there by itself. It needs
\`org.moonsharp.moonsharp\` next to it.
As a tarball ("Add package from tarball...") it works up to Unity 6.6: it has no signature, and Unity 6.7 blocks such
tarballs by default.
README

  generate_unity_metas_recursive "$DEBUG_OUT_DIR" "org.moonsharp.debugger.vscode"

  echo "Staged: $DEBUG_OUT_DIR"
}

stage_core_package
stage_vscode_debugger_package
