#!/usr/bin/env bash
# size.sh DATA OUT [NAME..]: what the assembly JsEngine.Unity adds to a game, as ../../../UnityLocal/size.sh measures it, for ARM64 at the stripping levels Minimal and High (which UnityLinker calls
# Experimental). NAME is engine, types or game, with -Minimal or -Experimental. DATA has a Linux player, whose UnityEngine DLLs are used. The options are those of that script.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; shift 2
player="$data/PlaybackEngines/LinuxStandaloneSupport/Variations/il2cpp/Managed"
"$here/../stage.sh" "$out/package" > /dev/null; "$here/../unity-csc.sh" "$data" "$out/package" "$out/dll" > /dev/null
export OPT="${OPT:--Os}"
ENGINE="$(find "$player" -name 'UnityEngine.*Module.dll' -printf '%p ')$player/UnityEngine.dll"
for name in "${@:-engine-Minimal types-Minimal game-Minimal engine-Experimental types-Experimental game-Experimental}"; do for one in $name; do
  kind="${one%-*}"; lib="$out/lib-$one"; rm -rf "$lib"; mkdir -p "$lib/analyzers"; cp "$out/dll/player/JsEngine.dll" "$lib/"
  if [ "$kind" != engine ]; then cp "$out/dll/player/JsEngine.Unity.dll" "$lib/"; fi
  { if [ "$kind" != engine ]; then echo "#define ${kind^^}"; fi; cat "$here/Program.cs"; } > "$out/$one.cs"
  LIBRARY="$lib" ENGINE="$([ "$kind" = engine ] || echo "$ENGINE")" "$here/../../../UnityLocal/size.sh" "$data" "$out" "$one" arm64 "${one#*-}" "$out/$one.cs"
done; done
