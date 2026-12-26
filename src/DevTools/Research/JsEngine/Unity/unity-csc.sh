#!/usr/bin/env bash
# unity-csc.sh DATA PACKAGE OUT: compiles the staged package as the editor whose folder Editor/Data is DATA does: with its own compiler, its reference assemblies, the
# source generator, and the defines of the editor and then of a player. A warning is an error. The DLLs are in OUT. CSC_OPTIONS: more options of the compiler; DEFINES: more symbols, as ticks of the project; KINDS: editor, player or both. ../../UnityLocal/README.md says how to get DATA.
set -euo pipefail
data="$1"; package="$2"; out="$3"; mkdir -p "$out"
refs=(-r:"$data/NetStandard/ref/2.1.0/netstandard.dll"); while read -r dll; do refs+=(-r:"$dll"); done < <(find "$data/NetStandard/compat/2.1.0/shims" -name '*.dll')
engine=(); while read -r dll; do engine+=(-r:"$dll"); done < <(find "$data/Managed/UnityEngine" -name 'UnityEngine*.dll')
editor=("${engine[@]}"); while read -r dll; do editor+=(-r:"$dll"); done < <(find "$data/Managed/UnityEngine" -name 'UnityEditor*.dll')
defines="UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER"
grep -aq "ReflectionProbeModule.*6000\|6000\.0\." "$data/Managed/UnityEngine/UnityEngine.CoreModule.dll" 2>/dev/null && defines="$defines;UNITY_6000_0_OR_NEWER"
defines="$defines${DEFINES:+;$DEFINES}"
csc() { # NAME FOLDER OPTIONS
  local name="$1" folder="$2"; shift 2
  DOTNET_ROLL_FORWARD=LatestMajor dotnet "$data/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -langversion:9.0 -optimize+ -warnaserror+ ${CSC_OPTIONS:-} -nowarn:1701,1702 -deterministic \
    -analyzer:"$package/Runtime/Analyzers/JsEngine.Generator.dll" "${refs[@]}" -out:"$name" "$@" $(find "$folder" -name '*.cs' | LC_ALL=C sort) | grep -v '^info JSX003' || [ "${PIPESTATUS[0]}" = 0 ]
}
for kind in ${KINDS:-editor player}; do
  d="$defines"; r=("${engine[@]}"); [ $kind = player ] && d="$d;ENABLE_IL2CPP" || { d="$d;UNITY_EDITOR;ENABLE_PROFILER"; r=("${editor[@]}"); }
  o="$out/$kind"; mkdir -p "$o"
  csc "$o/JsEngine.dll" "$package/Runtime" "-define:$d"
  csc "$o/JsEngine.Unity.dll" "$package/Components" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll"
  [ $kind = editor ] && csc "$o/JsEngine.Editor.dll" "$package/Editor" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  for pack in Physics Physics2D; do csc "$o/JsEngine.Unity.$pack.dll" "$package/$pack" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"; done
  # A development build, and the tick for the debugger
  if [ $kind = player ]; then for more in DEVELOPMENT_BUILD JSENGINE_DEBUGGER JSENGINE_HEAP; do mkdir -p "$o/$more"; csc "$o/$more/JsEngine.dll" "$package/Runtime" "-define:$d;$more"; done; fi
  # The console in the game, as a project has it with its tick: in the editor, a development build and a finished game.
  mkdir -p "$o/Console"; csc "$o/Console/JsEngine.dll" "$package/Runtime" "-define:$d;JSENGINE_CONSOLE"
  csc "$o/Console/JsEngine.Unity.Console.dll" "$package/Console" "-define:$d;JSENGINE_CONSOLE" "${r[@]}" "-r:$o/Console/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  if [ $kind = player ]; then
    mkdir -p "$out/development"; csc "$out/development/JsEngine.dll" "$package/Runtime" "-define:$d;JSENGINE_CONSOLE;DEVELOPMENT_BUILD"
    csc "$out/development/JsEngine.Unity.dll" "$package/Components" "-define:$d;DEVELOPMENT_BUILD" "${r[@]}" "-r:$out/development/JsEngine.dll"
    csc "$out/development/JsEngine.Unity.Console.dll" "$package/Console" "-define:$d;JSENGINE_CONSOLE;DEVELOPMENT_BUILD" "${r[@]}" "-r:$out/development/JsEngine.dll" "-r:$out/development/JsEngine.Unity.dll"
  fi
  # A module in a folder of its own, with the engine as a project has it whose settings have the module's tick.
  for module in "$package"/Modules/*/; do
    name="$(basename "$module")"; asmdef="$module/JsEngine.$name.asmdef"; symbols="$(grep -o 'JSENGINE_[A-Z_]*' "$asmdef" | paste -sd ';')"; mkdir -p "$o/$name/unity"
    csc "$o/$name/JsEngine.dll" "$package/Runtime" "-define:$d;$symbols"; parts=("-r:$o/$name/JsEngine.dll")
    for one in $(grep -o '"JsEngine\.[A-Za-z]*"' "$asmdef" | tr -d '"' | cut -d. -f2 | grep -vx "$name") "$name"; do # with the modules that it needs
      csc "$o/$name/JsEngine.$one.dll" "$package/Modules/$one" "-define:$d;$symbols" "${parts[@]}"; parts+=("-r:$o/$name/JsEngine.$one.dll")
    done
    [ "$name" != Zones ] || continue # Temporal and Intl bring it, and it has no tick
    csc "$o/$name/unity/JsEngine.Unity.dll" "$package/Components" "-define:$d;$symbols" "${r[@]}" "${parts[@]}"
    [ $kind = player ] || csc "$o/$name/unity/JsEngine.Editor.dll" "$package/Editor" "-define:$d;$symbols" "${r[@]}" "${parts[@]}" "-r:$o/$name/unity/JsEngine.Unity.dll"
    if grep -rq "JSENGINE_${name^^}" "$package/Samples~"; then csc "$o/$name/unity/Assembly-CSharp.dll" "$package/Samples~" "-define:$d;$symbols" "${r[@]}" "${parts[@]}" "-r:$o/$name/unity/JsEngine.Unity.dll"; echo "the samples with $name too"; fi
  done
  csc "$o/Assembly-CSharp.dll" "$package/Samples~" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  echo "compiled for the $kind with $(basename "$data"): $(cd "$o" && wc -c *.dll | awk '$2 != "total" { printf "%s %s ", $2, $1 }')"
done
