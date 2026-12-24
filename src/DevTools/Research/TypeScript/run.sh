#!/usr/bin/env bash
# run.sh WORK: compiles programs/*.ts with TypeScriptToLua and compares what they print in node, in real Lua 5.2 (wasm) and here;
# then use.ts (calls to C#) and the nine games against the Lua ones. WORK is a folder outside the repository: npm installs into it.
set -euo pipefail
[ $# = 1 ] || { sed -n '2,3s/^# //p' "$0"; exit 2; }
HERE="$(cd "$(dirname "$0")" && pwd)"; REPO="$(cd "$HERE/../../../.." && pwd)"
mkdir -p "$1/src" "$1/games" "$1/use" "$1/o"; cd "$1"
[ -d node_modules ] || { npm init -y; npm install --ignore-scripts typescript-to-lua@1.37.6 typescript@6.0.2 @typescript-to-lua/language-extensions@1.19.0 lua-wasm-bindings@0.5.3; } > npm.log
options='"target":"ESNext","lib":["ESNext"],"module":"ESNext","moduleResolution":"bundler","moduleDetection":"force","strict":true,"types":["@typescript-to-lua/language-extensions"]'
project() { # NAME SOURCES OUT TSTL-OPTIONS
  echo "{\"compilerOptions\":{$options,\"rootDir\":\"$2\",\"outDir\":\"$3\"},\"include\":[\"$2\"],\"tstl\":{\"luaTarget\":\"5.2\"$4}}" > "$1.json"
}
for f in "$HERE"/programs/*.ts; do
  { echo 'declare function out(this: void, ...a: any[]): void; function JSONish(o: any) { return Object.keys(o).sort().map(k => k + "=" + o[k]).join(","); }'
    cat "$f"; echo 'export {};'; } > "src/$(basename "$f")"
done
cp "$HERE/games.ts" games/; cp "$HERE/use.ts" "$HERE/game.d.ts" use/; cp "$HERE"/{prelude.lua,node.mjs,ref.cjs} .
cp "$REPO/src/DevTools/Research/VmLoops/ops.lua" .
project programs src lua ''; project games games games-out ',"noImplicitSelf":true'; project use use use-out ',"noImplicitSelf":true'
sed 's/"ESNext","lib"/"ES2022","lib"/;s/"outDir":"lua"/"outDir":"js"/;s/,"types":\[[^]]*\]/,"types":[]/' programs.json > js.json
# The programs use what the compilers warn about, on purpose; both write their files all the same.
npx tsc -p js.json > tsc.log || true; echo '{"type":"module"}' > js/package.json
npx tstl -p programs.json > tstl.log || true
npx tstl -p games.json; npx tstl -p use.json
dotnet build -c Release -nologo -v quiet -clp:ErrorsOnly "$HERE/host" -p:Ms="$REPO" -o "$PWD/host"
dotnet build -c Release -nologo -v quiet -clp:ErrorsOnly "$REPO/src/MoonSharp" -f net10.0

same=0; all=0
for f in js/*.js; do
  n="$(basename "$f" .js)"; all=$((all + 1))
  node node.mjs "./$f" > "o/$n.node" 2>&1 || true
  node ref.cjs 52 lua "$n" > "o/$n.lua" 2>&1 || true
  { cat prelude.lua; echo "require('$n')"; } > "lua/run_$n.lua"
  (cd lua && timeout 30 dotnet "$REPO/src/MoonSharp/bin/Release/net10.0/MoonSharp.dll" "run_$n.lua") > "o/$n.here" 2>&1 || true
  if cmp -s "o/$n.node" "o/$n.here"; then same=$((same + 1)); else echo "not as node: $n"; diff "o/$n.node" "o/$n.here" | grep '^[<>]' | cut -c1-160 | head -4 || true; fi
done
echo "$same of $all print what node prints"
dotnet host/host.dll use use-out
dotnet host/host.dll bench games-out | grep '^|\|^mean'
