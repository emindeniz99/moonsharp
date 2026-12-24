#!/usr/bin/env bash
# How much native stack a script needs that calls itself through C#: the smallest main thread (KB, in steps
# of 4) on which 90 levels work, and on which endless recursion ends with an error and not with the process.
# Usage: stack.sh PROGRAM   (built from il2cpp/Stack.cs, see README.md; needs the limits of `ulimit -s`)
set -uo pipefail
APP="$(realpath "$1")"

needs() { # KIND LEVELS
  local want low=32 high=8192 middle
  want="$("$APP" "$1" "$2")"
  while [ $((high - low)) -gt 4 ]; do
    middle=$(((low + high) / 2))
    if [ "$( (ulimit -s "$middle" && exec "$APP" "$1" "$2") 2>/dev/null)" = "$want" ]; then high=$middle; else low=$middle; fi
  done
  echo "$high"
}

printf 'kind\tKB for 90 levels\tKB for 5000\tresult of 5000\n'
for kind in none gsub sort wrap context method delegate pcallgsub paren func brace json jsonp; do
  printf '%s\t%s\t%s\t%s\n' "$kind" "$(needs "$kind" 90)" "$(needs "$kind" 5000)" "$("$APP" "$kind" 5000)"
done 2>/dev/null
