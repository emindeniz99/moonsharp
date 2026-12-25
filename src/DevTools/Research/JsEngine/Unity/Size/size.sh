#!/usr/bin/env bash
# size.sh DATA OUT [NAME..]: what the package adds to a game (Program.cs), as ../../../UnityLocal/size.sh measures it, for ARM64 with Android's flags. NAME is unity, engine, types, game or
# physics, then -Minimal or -Experimental, which is the stripping level High. DATA is the folder of an editor with a Linux player, whose UnityEngine DLLs are used: C# is the same on Android, but what
# Unity's own C++ library grows by is not in the numbers. The options are those of that script.
# PACKAGE: the staged package, when it is there already. DEFINES="JSENGINE_NO_PROXY" compiles it as a project with that tick; MODULE=Temporal: with a module. ticks.sh does it for each tick.
# WITHOUT="proxy eval" measures it without these parts of parts.txt; PARTSIZE is the built ../../../PartSize.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; shift 2
player="$data/PlaybackEngines/LinuxStandaloneSupport/Variations/il2cpp/Managed"
if [ ! -d "$out/dll" ]; then if [ -n "${PACKAGE:-}" ]; then cp -r "$PACKAGE" "$out/package"; else "$here/../stage.sh" "$out/package" > /dev/null; fi; CSC_OPTIONS=-debug:embedded "$here/../unity-csc.sh" "$data" "$out/package" "$out/dll" > /dev/null; fi
export OPT="${OPT:--Os}" ENGINE; ENGINE="$(find "$player" -name 'UnityEngine.*Module.dll' -printf '%p ')$player/UnityEngine.dll"
[ $# -gt 0 ] || set -- {unity,engine,types,game,physics}-{Minimal,Experimental}
for one in "$@"; do
  kind="${one%-*}"; lib="$out/lib-$one"; rm -rf "$lib"; mkdir -p "$lib/analyzers"
  # Unity gives UnityLinker the assemblies that the game refers to, and what they refer to.
  case "$kind" in unity) dlls="";; engine) dlls="JsEngine";; physics) dlls="JsEngine JsEngine.Unity JsEngine.Unity.Physics JsEngine.Unity.Physics2D";; *) dlls="JsEngine JsEngine.Unity";; esac
  for dll in $dlls ${MODULE:+JsEngine.$MODULE}; do from="$out/dll/player"; [ -n "${MODULE:-}" ] && case "$dll" in JsEngine | "JsEngine.$MODULE") from="$from/$MODULE";; JsEngine.Unity) from="$from/$MODULE/unity";; esac; cp "$from/$dll.dll" "$lib/"; done
  # Zones, when the module uses it.
  [ ! -e "$out/dll/player/${MODULE:-}/JsEngine.Zones.dll" ] || cp "$out/dll/player/$MODULE/JsEngine.Zones.dll" "$lib/"
  refs="$data/NetStandard/ref/2.1.0:$data/NetStandard/compat/2.1.0/shims/netfx:$lib"
  # shellcheck disable=SC2086 # several parts
  if [ -n "${WITHOUT:-}" ]; then REFERENCES="$refs" dotnet "${PARTSIZE:?}" "$lib/JsEngine.dll" "$here/parts.txt" $WITHOUT; fi
  { echo "#define ${kind^^}"; [ -z "${MODULE:-}" ] || echo "#define ${MODULE^^}"; cat "$here/Program.cs"; } > "$out/$one.cs"
  LIBRARY="$lib" "$here/../../../UnityLocal/size.sh" "$data" "$out" "$one" arm64 "${one#*-}" "$out/$one.cs"
done
