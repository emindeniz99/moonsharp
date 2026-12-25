#!/usr/bin/env bash
# unity-csc.sh DATA PACKAGE OUT: compiles the staged package as the editor whose folder Editor/Data is DATA does: with its own compiler, its reference assemblies, the
# source generator, and the defines of the editor and then of a player. A warning is an error. The DLLs are in OUT. ../../UnityLocal/README.md says how to get DATA.
set -euo pipefail
data="$1"; package="$2"; out="$3"; mkdir -p "$out"
refs=(-r:"$data/NetStandard/ref/2.1.0/netstandard.dll"); while read -r dll; do refs+=(-r:"$dll"); done < <(find "$data/NetStandard/compat/2.1.0/shims" -name '*.dll')
engine=(); while read -r dll; do engine+=(-r:"$dll"); done < <(find "$data/Managed/UnityEngine" -name 'UnityEngine*.dll')
editor=("${engine[@]}"); while read -r dll; do editor+=(-r:"$dll"); done < <(find "$data/Managed/UnityEngine" -name 'UnityEditor*.dll')
defines="UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;JSENGINE_PHYSICS;JSENGINE_PHYSICS2D"
grep -aq "ReflectionProbeModule.*6000\|6000\.0\." "$data/Managed/UnityEngine/UnityEngine.CoreModule.dll" 2>/dev/null && defines="$defines;UNITY_6000_0_OR_NEWER"
csc() { # NAME FOLDER OPTIONS
  local name="$1" folder="$2"; shift 2
  DOTNET_ROLL_FORWARD=LatestMajor dotnet "$data/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -langversion:9.0 -optimize+ -warnaserror+ -nowarn:1701,1702 -deterministic \
    -analyzer:"$package/Runtime/Analyzers/JsEngine.Generator.dll" "${refs[@]}" -out:"$name" "$@" $(find "$folder" -name '*.cs' | LC_ALL=C sort) | grep -v '^info JSX003' || [ "${PIPESTATUS[0]}" = 0 ]
}
for kind in editor player; do
  d="$defines"; r=("${engine[@]}"); [ $kind = player ] && d="$d;ENABLE_IL2CPP" || { d="$d;UNITY_EDITOR"; r=("${editor[@]}"); }
  o="$out/$kind"; mkdir -p "$o"
  csc "$o/JsEngine.dll" "$package/Runtime" "-define:$d"
  csc "$o/JsEngine.Unity.dll" "$package/Components" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll"
  [ $kind = editor ] && csc "$o/JsEngine.Editor.dll" "$package/Editor" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  [ $kind = player ] && mkdir -p "$out/no-physics" && csc "$out/no-physics/JsEngine.Unity.dll" "$package/Components" "-define:${d//;JSENGINE_PHYSICS*2D/}" "${r[@]}" "-r:$o/JsEngine.dll" # a project without the modules
  csc "$o/Assembly-CSharp.dll" "$package/Samples~" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  echo "compiled for the $kind with $(basename "$data"): $(cd "$o" && wc -c *.dll | awk '$2 != "total" { printf "%s %s ", $2, $1 }')"
done
