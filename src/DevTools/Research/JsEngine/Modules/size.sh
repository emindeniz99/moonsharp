#!/usr/bin/env bash
# size.sh DATA OUT [NAME..]: what a module adds to a finished game, as ../../UnityLocal/size.sh measures it: C# of the game as IL2CPP code for ARM64 with Android's flags. NAME is none, Zones, Parts or
# the name of a module, then -Minimal or -Experimental, which is the stripping level High. "none" has the engine without a module: what it says must not change to the byte when a
# module changes. PARTS: some of Web in place of all, for -Experimental. DATA and the options are those of that script. Several can run beside each other when OUT has the DLLs already.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; shift 2
if [ ! -d "$out/dll" ]; then "$here/../Unity/stage.sh" "$out/package" > /dev/null; "$here/../Unity/unity-csc.sh" "$data" "$out/package" "$out/dll" > /dev/null; fi
export OPT="${OPT:--Os}"
for one in "$@"; do
  kind="${one%-*}"; lib="$out/lib-$one"; mkdir -p "$lib"
  # Zones is Temporal with the reader of zones.txt, Parts the installer in Package.
  if [ "$kind" = Zones ]; then cp "$out/dll/player/Temporal"/*.dll "$lib/"; line='JsLibrary.TypedArrays, JsTemporal.With(JsZones.Read(null))'
  elif [ "$kind" = Parts ]; then cp "$out/dll/player/Package"/*.dll "$lib/"; line='JsLibrary.TypedArrays, JsLibrary.BigIntegers, new JsParts("a", (d, s) => true, (f, done) => done(null), f => null, (f, b) => { }).Library'
  elif [ "$kind" = none ]; then cp "$out/dll/player/JsEngine.dll" "$lib/"; line='JsLibrary.TypedArrays'
  else cp "$out/dll/player/$kind"/*.dll "$lib/"; line="JsLibrary.TypedArrays, Js$kind.Library"; fi
  # Its text is not in the number.
  if [ "$kind" = Package ]; then line='JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsPackage.Global("Temporal", () => null)'; fi
  if [ "$kind" = Web ]; then
    line="JsLibrary.TypedArrays"
    for part in ${PARTS:-DOMException Events Url Base64 Encoding StructuredClone Performance Crypto Fetch WebSocket}; do
      case $part in
        Fetch) more=', r => r.Answer(200)' ;;
        WebSocket) more=', s => { s.SendText = s.Received; s.SendBytes = s.Received; s.Close = (code, reason) => s.Closed(code, reason, true); s.Opened(); }' ;;
        *) more='' ;;
      esac
      line="$line, JsWeb.$part(() => null$more)"
    done
  fi
  [ "$kind" != Packages ] || line='JsLibrary.TypedArrays, new JsPackages(System.IO.File.Exists, System.IO.File.ReadAllText).Library'
  sed "s/LIBRARIES/$line/" "$here/Size.cs" > "$out/$one.cs"
  LIBRARY="$lib" "$here/../../UnityLocal/size.sh" "$data" "$out" "$one" arm64 "${one#*-}" "$out/$one.cs"
done
