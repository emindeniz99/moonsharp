#!/usr/bin/env bash

# The names of the Unity packages, for everything in tools/upm and for upm-release.yml. The one other place in code is
# src/MoonSharp.UnityImporter/PackageLinkXml.cs; check-package.sh fails when it has another name. The names on NuGet are
# the PackageId of the two projects. docs/release-readiness.md says how to change them.
UPM_CORE_NAME="${UPM_CORE_NAME:-org.moonsharp.moonsharp}"
# shellcheck disable=SC2034 # for the scripts that source this file
UPM_DEBUGGER_NAME="${UPM_DEBUGGER_NAME:-org.moonsharp.debugger.vscode}"

# What the GUIDs of the .meta files are made from. Not the names above: projects store these GUIDs, so they stay when a
# package gets another name.
UPM_CORE_GUIDS="org.moonsharp.moonsharp"
# shellcheck disable=SC2034
UPM_DEBUGGER_GUIDS="org.moonsharp.debugger.vscode"

make_guid() {
  local rel_path="$1"
  if command -v shasum >/dev/null 2>&1; then
    printf '%s' "$rel_path" | shasum -a 1 | awk '{print substr($1,1,32)}'
  else
    printf '%s' "$rel_path" | md5 | awk '{print $NF}'
  fi
}

write_meta_for_dir() {
  local abs_path="$1"
  local rel_path="$2"
  local scope="$3"
  local guid
  guid="$(make_guid "dir:${scope}:${rel_path}")"
  cat > "${abs_path}.meta" <<META
fileFormatVersion: 2
guid: ${guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
META
}

write_meta_for_file() {
  local abs_path="$1"
  local rel_path="$2"
  local scope="$3"
  local ext="${abs_path##*.}"
  local guid
  guid="$(make_guid "file:${scope}:${rel_path}")"

  case "$ext" in
    cs)
      cat > "${abs_path}.meta" <<META
fileFormatVersion: 2
guid: ${guid}
MonoImporter:
  externalObjects: {}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {instanceID: 0}
  userData:
  assetBundleName:
  assetBundleVariant:
META
      ;;
    asmdef)
      cat > "${abs_path}.meta" <<META
fileFormatVersion: 2
guid: ${guid}
AssemblyDefinitionImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
META
      ;;
    lua)
      # What Unity writes for a file that Editor/LuaImporter.cs imports, with the GUID of that file.
      cat > "${abs_path}.meta" <<META
fileFormatVersion: 2
guid: ${guid}
ScriptedImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 2
  userData:
  assetBundleName:
  assetBundleVariant:
  script: {fileID: 11500000, guid: feebf2c81a46cd9946ec832429bd7412, type: 3}
META
      ;;
    *)
      cat > "${abs_path}.meta" <<META
fileFormatVersion: 2
guid: ${guid}
DefaultImporter:
  externalObjects: {}
  userData:
  assetBundleName:
  assetBundleVariant:
META
      ;;
  esac
}

generate_unity_metas_recursive() {
  local root="$1"
  local scope="$2"
  find "$root" -name '*.meta' -delete

  while IFS= read -r dir; do
    # Unity does not import a folder that ends in ~ and warns about a .meta file of it.
    [ "$dir" = "$root" ] || [[ "$dir" == *~ ]] && continue
    local rel="${dir#"$root"/}"
    write_meta_for_dir "$dir" "$rel" "$scope"
  done < <(find "$root" -type d | LC_ALL=C sort)

  while IFS= read -r file; do
    local rel="${file#"$root"/}"
    write_meta_for_file "$file" "$rel" "$scope"
  done < <(find "$root" -type f ! -name '*.meta' | LC_ALL=C sort)
}

# prefix is the path of root inside the package, such as "Editor/". With it the GUIDs are those of
# generate_unity_metas_recursive.
generate_unity_metas_shallow() {
  local root="$1"
  local scope="$2"
  local prefix="${3:-}"

  find "$root" -mindepth 1 -maxdepth 1 -name '*.meta' -delete

  shopt -s dotglob nullglob
  for entry in "$root"/*; do
    local name rel
    name="$(basename "$entry")"
    if [[ "$name" == *.meta || "$name" == *~ ]]; then
      continue
    fi

    rel="${prefix}${entry#"$root"/}"
    if [ -d "$entry" ]; then
      write_meta_for_dir "$entry" "$rel" "$scope"
    else
      write_meta_for_file "$entry" "$rel" "$scope"
    fi
  done
  shopt -u dotglob nullglob
}

# The "samples" of package.json: Package Manager shows an Import button for each. The folders are those of
# src/Unity/Samples (check-package.sh compares the two).
upm_samples_json() {
  cat <<'JSON'
[
    {
      "displayName": "First script",
      "description": "Add FirstScript to a cube and press Play: a .lua file turns it, called in every frame without garbage.",
      "path": "Samples~/FirstScript"
    },
    {
      "displayName": "Game rules in Lua",
      "description": "Enemies as Lua tables, a C# event with a Lua handler, rules that change while the game plays in the Editor, and mistakes that show their line.",
      "path": "Samples~/GameRules"
    },
    {
      "displayName": "Scripts from players",
      "description": "Runs a script that somebody else wrote, with limits on time, instructions and memory, and shows what the player sees at each.",
      "path": "Samples~/PlayerScripts"
    },
    {
      "displayName": "Script updates",
      "description": "Downloads newer scripts at the start, checks their signature, and goes back to the last ones that work. Without a URL it runs the scripts of the app.",
      "path": "Samples~/ScriptUpdates"
    },
    {
      "displayName": "A script that waits",
      "description": "A script that calls C# methods which return a task: it loads a text in the background, shows it and counts down, while the frames go on.",
      "path": "Samples~/Loading"
    },
    {
      "displayName": "Scripts over many frames",
      "description": "Functions of a script that wait for seconds or for a condition and run side by side, without garbage in a frame; the ones of an object end when it is destroyed.",
      "path": "Samples~/Routines"
    },
    {
      "displayName": "What does a function cost?",
      "description": "Writes the ten most expensive functions of a script to the Console, every 300 frames: for the example, or for a script of your game.",
      "path": "Samples~/ScriptCosts"
    }
  ]
JSON
}

REPO_URL="https://github.com/emindeniz99/moonsharp"

# What Package Manager shows as links. upm-release.yml puts the tag of the release in place of master.
upm_links_json() {
  cat <<JSON
  "documentationUrl": "$REPO_URL/blob/master/README.md#unity-package",
  "changelogUrl": "$REPO_URL/blob/master/CHANGELOG.md",
  "licensesUrl": "$REPO_URL/blob/master/LICENSE",
JSON
}

# CHANGELOG.md with links that work outside the repository.
upm_changelog() {
  sed -E "s#\]\(((docs|src|tools)/[^)]*|README\.md[^)]*)\)#](${REPO_URL}/blob/master/\1)#g" "$REPO_ROOT/CHANGELOG.md"
}

upm_should_exclude_name() {
  local name="$1"
  local base_no_meta="$name"

  if [[ "$name" == *.meta ]]; then
    base_no_meta="${name%.meta}"
  fi

  case "$name" in
    *.meta|bin|obj|_Projects|*.csproj|*.sln|*.snk|nuget-readme.md|ILLink.Descriptors.xml|ILLink.Substitutions.xml)
      return 0
      ;;
  esac

  case "$base_no_meta" in
    bin|obj|_Projects|*.csproj|*.sln|*.snk|nuget-readme.md|ILLink.Descriptors.xml|ILLink.Substitutions.xml)
      return 0
      ;;
    *)
      return 1
      ;;
  esac
}

upm_rsync_filtered() {
  local src_dir="$1"
  local dst_dir="$2"

  rsync -a \
    --exclude 'bin/' \
    --exclude 'obj/' \
    --exclude '_Projects/' \
    --exclude '*.csproj' \
    --exclude '*.sln' \
    --exclude '*.snk' \
    --exclude 'nuget-readme.md' \
    --exclude 'ILLink.Descriptors.xml' \
    --exclude 'ILLink.Substitutions.xml' \
    "$src_dir/" \
    "$dst_dir/"
}

upm_link_top_level_entries() {
  local src_dir="$1"
  local runtime_dir="$2"
  local linked_count=0

  mkdir -p "$runtime_dir"
  shopt -s dotglob nullglob
  for entry in "$src_dir"/*; do
    local name
    name="$(basename "$entry")"

    if upm_should_exclude_name "$name"; then
      continue
    fi

    ln -s "$entry" "$runtime_dir/$name"
    linked_count=$((linked_count + 1))
  done
  shopt -u dotglob nullglob

  echo "Linked $linked_count entries from $src_dir -> $runtime_dir"
}

# Builds MoonSharp.SourceGenerator and puts it in <runtime_dir>/Analyzers with the RoslynAnalyzer
# label, so Unity runs it for the MoonSharp.Interpreter assembly and every assembly that references
# it (docs/source-generator.md). Call it after the .meta files are generated: it writes its own.
upm_add_source_generator() {
  local runtime_dir="$1"
  local scope="$2"
  local project="$REPO_ROOT/src/MoonSharp.SourceGenerator/MoonSharp.SourceGenerator.csproj"
  local out_dir="$REPO_ROOT/src/MoonSharp.SourceGenerator/bin/Release/netstandard2.0"

  dotnet build "$project" -c Release -v quiet -nologo >/dev/null
  mkdir -p "$runtime_dir/Analyzers"
  cp "$out_dir/MoonSharp.SourceGenerator.dll" "$runtime_dir/Analyzers/"

  write_meta_for_dir "$runtime_dir/Analyzers" "Runtime/Analyzers" "$scope"

  # A plugin for no platform, labelled RoslynAnalyzer: Unity loads it into the compiler only.
  cat > "$runtime_dir/Analyzers/MoonSharp.SourceGenerator.dll.meta" <<META
fileFormatVersion: 2
guid: $(make_guid "file:${scope}:Runtime/Analyzers/MoonSharp.SourceGenerator.dll")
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
}
