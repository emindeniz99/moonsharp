#!/usr/bin/env bash
# ticks.sh DATA OUT: what each tick of Project Settings > JavaScript Engine adds to the download of a game, with size.sh, and writes it into ../Editor/JsSizes.cs, where the page has it from.
# PARTS="PROXY SMALL": measures only these and leaves the other numbers. DATA and the options are those of size.sh. JOBS=2 at the same time. About an hour; OUT keeps what was measured.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; page="$here/../Editor/JsModules.cs"; list="$here/../Editor/JsSizes.cs"
parts() { sed -n "s/.*Part(\"[^\"]*\", \"\([A-Z_]*\)\", \($1\),.*/\1/p" "$page"; }
bytes() { # NAME LEVEL: the download of the game with ticks as NAME says, into a file
  [ ! -s "$out/$1-$2.txt" ] || return 0
  export KINDS=player DEFINES="" MODULE=""
  case "$1" in FULL) ;; TEMPORAL) MODULE=Temporal;; SOURCEMAPS) MODULE=SourceMaps;; JSX) MODULE=Jsx;; PACKAGES) MODULE=Packages;; DEBUGGER) DEFINES=JSENGINE_DEBUGGER;; SMALL) DEFINES="$(parts false | sed 's/^/JSENGINE_NO_/' | paste -sd ';')";; *) DEFINES="JSENGINE_NO_$1";; esac
  [ -n "$MODULE" ] || unset MODULE
  "$here/size.sh" "$data" "$out/$1" "game-$2" 2> "$out/$1-$2.log" | grep '^| game' | cut -d'|' -f8 | tr -d ' ' > "$out/$1-$2.txt"
}
names="${PARTS:-$(parts 'false\|true') SMALL TEMPORAL SOURCEMAPS JSX PACKAGES DEBUGGER}"
export -f bytes parts; export here data out page PACKAGE="$out/package"
[ -d "$PACKAGE" ] || "$here/../stage.sh" "$PACKAGE" > /dev/null
# One of both levels after the other, for they share what was compiled.
printf '%s\n' FULL $names | xargs -P "${JOBS:-2}" -I{} bash -euc 'set -o pipefail; bytes {} Experimental; bytes {} Minimal'
for name in $names; do
  case "$name" in SMALL) symbol=SMALL;; TEMPORAL | SOURCEMAPS | JSX | PACKAGES | DEBUGGER) symbol="JSENGINE_$name";; *) symbol="JSENGINE_NO_$name";; esac
  kb=(); for level in Experimental Minimal; do more=$(($(< "$out/FULL-$level.txt") - $(< "$out/$name-$level.txt"))); kb+=($(((${more#-} + 500) / 1000))); done
  echo "$symbol ${kb[*]}"
  line="				case \"$symbol\": return isHigh ? ${kb[0]} : ${kb[1]};"
  if grep -q "case \"$symbol\"" "$list"; then sed -i "s|.*case \"$symbol\".*|$line|" "$list"; else sed -i "s|^				default: return 0;|$line\n&|" "$list"; fi
done
