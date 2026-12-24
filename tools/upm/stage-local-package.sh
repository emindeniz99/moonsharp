#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
VERSION="${1:-2.0.0-local}"
source "$REPO_ROOT/tools/upm/upm-common.sh"

CORE_SRC_DIR="$REPO_ROOT/src/MoonSharp.Interpreter"
CORE_OUT_DIR="$REPO_ROOT/.upm-staging/org.moonsharp.moonsharp"

IMPORTER_SRC_DIR="$REPO_ROOT/src/MoonSharp.UnityImporter"
SAMPLES_SRC_DIR="$REPO_ROOT/src/Unity/Samples"

DEBUG_SRC_DIR="$REPO_ROOT/src/MoonSharp.VsCodeDebugger"
DEBUG_OUT_DIR="$REPO_ROOT/.upm-staging/org.moonsharp.debugger.vscode"

stage_core_package() {
  rm -rf "$CORE_OUT_DIR"
  mkdir -p "$CORE_OUT_DIR/Runtime"

  upm_rsync_filtered "$CORE_SRC_DIR" "$CORE_OUT_DIR/Runtime"
  upm_rsync_filtered "$IMPORTER_SRC_DIR" "$CORE_OUT_DIR/Editor"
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

  cp "$REPO_ROOT/LICENSE" "$CORE_OUT_DIR/LICENSE"

  cat > "$CORE_OUT_DIR/README.md" <<README
# MoonSharp Unity Package

Install options:

1. A copy of this folder in the project, in \`Packages/manifest.json\` with a path relative to \`Packages\`:
   \`"org.moonsharp.moonsharp": "file:../LocalPackages/org.moonsharp.moonsharp"\`
2. Tarball via Unity Package Manager:
   Use "Add package from tarball..." and select a release \`.tgz\` asset.

In IL2CPP players, bind your types with generated code: put \`[MoonSharpUserData]\` on them and call
\`MoonSharp.Generated.GeneratedUserData.RegisterAll()\` once at the start. With \`UserData.RegisterType<T>()\` alone each call
from Lua takes three to six times as long.

Three samples, in Window > Package Manager > MoonSharp > Samples: a first script, game rules in Lua, scripts from players.
README

  generate_unity_metas_recursive "$CORE_OUT_DIR" "org.moonsharp.moonsharp"
  upm_add_source_generator "$CORE_OUT_DIR/Runtime" "org.moonsharp.moonsharp"

  echo "Staged: $CORE_OUT_DIR"
}

stage_vscode_debugger_package() {
  rm -rf "$DEBUG_OUT_DIR"
  mkdir -p "$DEBUG_OUT_DIR/Runtime"

  upm_rsync_filtered "$DEBUG_SRC_DIR" "$DEBUG_OUT_DIR/Runtime"
  cp "$DEBUG_SRC_DIR/ILLink.Descriptors.xml" "$DEBUG_OUT_DIR/Runtime/link.xml"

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

  cp "$REPO_ROOT/LICENSE" "$DEBUG_OUT_DIR/LICENSE"

  cat > "$DEBUG_OUT_DIR/README.md" <<README
# MoonSharp VSCode Debugger Unity Package

Install options:

1. A copy of this folder in the project, in \`Packages/manifest.json\` with a path relative to \`Packages\`:
   \`"org.moonsharp.debugger.vscode": "file:../LocalPackages/org.moonsharp.debugger.vscode"\`
2. Tarball via Unity Package Manager:
   Use "Add package from tarball..." and select a release \`.tgz\` asset.
README

  generate_unity_metas_recursive "$DEBUG_OUT_DIR" "org.moonsharp.debugger.vscode"

  echo "Staged: $DEBUG_OUT_DIR"
}

stage_core_package
stage_vscode_debugger_package
