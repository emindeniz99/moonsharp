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
  if [ $kind = player ]; then for more in DEVELOPMENT_BUILD JSENGINE_DEBUGGER; do mkdir -p "$o/$more"; csc "$o/$more/JsEngine.dll" "$package/Runtime" "-define:$d;$more"; done; fi
  # A module in a folder of its own, with the engine as a project has it whose settings have the module's tick.
  for module in "$package"/Modules/*/; do
    name="$(basename "$module")"; asmdef="$module/JsEngine.$name.asmdef"; symbol="$(grep -o 'JSENGINE_[A-Z_]*' "$asmdef" | paste -sd ';')"; others=(); mkdir -p "$o/$name"
    csc "$o/$name/JsEngine.dll" "$package/Runtime" "-define:$d;$symbol"
    # A module that others use, such as Zones, refers to no engine and no module.
    for other in $(sed -n '/"references"/,/]/s/.*"JsEngine\.\([A-Za-z]*\)".*/\1/p' "$asmdef"); do csc "$o/$name/JsEngine.$other.dll" "$package/Modules/$other" "-define:$d;$symbol"; others+=("-r:$o/$name/JsEngine.$other.dll"); done
    csc "$o/$name/JsEngine.$name.dll" "$module" "-define:$d;$symbol" "-r:$o/$name/JsEngine.dll" ${others[@]+"${others[@]}"}
    # The components with the tick: they give the module to all scripts.
    [ "$name" = Zones ] || { mkdir -p "$o/$name/unity"; csc "$o/$name/unity/JsEngine.Unity.dll" "$package/Components" "-define:$d;$symbol" "${r[@]}" "-r:$o/$name/JsEngine.dll" "-r:$o/$name/JsEngine.$name.dll" ${others[@]+"${others[@]}"}; }
  done
  csc "$o/Assembly-CSharp.dll" "$package/Samples~" "-define:$d" "${r[@]}" "-r:$o/JsEngine.dll" "-r:$o/JsEngine.Unity.dll"
  # The sample Parts is empty without its tick.
  p="$o/Package"; csc "$p/unity/Assembly-CSharp.dll" "$package/Samples~" "-define:$d;JSENGINE_PACKAGE" "${r[@]}" "-r:$p/JsEngine.dll" "-r:$p/JsEngine.Package.dll" "-r:$p/unity/JsEngine.Unity.dll"
  echo "compiled for the $kind with $(basename "$data"): $(cd "$o" && wc -c *.dll | awk '$2 != "total" { printf "%s %s ", $2, $1 }')"
done
