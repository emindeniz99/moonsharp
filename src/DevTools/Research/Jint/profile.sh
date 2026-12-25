#!/usr/bin/env bash
# profile.sh OUT: counts the instructions of each game in Jint as an IL2CPP program, inside the timed calls only (callgrind).
# Needs WORK, where ../Rivals/javascript.sh build has made bin/jint. shares.py OUT sorts them by cause.
set -euo pipefail
: "${WORK:?}"; mkdir -p "$1"; out="$(cd "$1" && pwd)"; here="$(cd "$(dirname "$0")" && pwd)"; cd "$WORK/bin/jint"
# The overload that the others end in: counting begins when it is entered and ends when it returns.
toggle="${TOGGLE:-Engine_Invoke_mDB656046E872EA6880C6FF56D6955AD05EF0EC6A}"
for game in entities vectors particles path events inventory results behaviour parse; do
  sed "s/return games;/for (const k in games) if (k !== 'game_$game') delete games[k]; return games;/" "$here/../VmLoops/games.js" > "$out/$game.js"
  valgrind --tool=callgrind --toggle-collect="$toggle" --callgrind-out-file="$out/game_$game.out" ./app-0 games "$out/$game.js" 20 0.3 > /dev/null 2>&1
done
