#!/usr/bin/env bash
# check.sh [COUNT] [SEED]: one command for a branch that touches the text of numbers or string.format. Builds the
# interpreter of this checkout, writes COUNT doubles (default 400,000, a minute; 4,000,000 takes nine) and fails
# unless a Lua 5.2 and a Lua 5.5 script write each of them, on .NET 8 and on Mono, as lua5.2 5.2.4 and Lua 5.5.1
# do, and unless the shortest text (C#, JSON) is the same on Mono as on .NET. Lua 5.5.1 is LUA55, or is compiled
# from the pinned source. Needs lua5.2, mono, a C compiler, curl and the .NET SDK.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
export WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT

if [ -z "${LUA55:-}" ]; then
  LUA_URL=https://www.lua.org/ftp/lua-5.5.1.tar.gz
  LUA_SHA256=1c4b4068d67061f2a2231ad2b5422e77acea1487ea9890f6320af614f4373dce
  curl -fsSL -o "$WORK/lua.tar.gz" "$LUA_URL"
  echo "$LUA_SHA256  $WORK/lua.tar.gz" | sha256sum -c - >/dev/null
  tar -xzf "$WORK/lua.tar.gz" -C "$WORK"
  # The sources and a compiler, not the makefile of the download.
  rm "$WORK/lua-5.5.1/src/luac.c"
  "${CC:-cc}" -O2 -std=gnu99 -DLUA_USE_LINUX -o "$WORK/lua55" "$WORK"/lua-5.5.1/src/*.c -lm -ldl
  export LUA55="$WORK/lua55"
fi

"$here/build.sh" new
"$here/prove.sh" new "${1:-400000}" "${2:-1}"
