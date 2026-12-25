#!/usr/bin/env bash
# random.sh NODE PACKAGES FOLDER [SEED] [COUNT]: random programs that esbuild and TypeScript made into scripts with maps, 7 of each: the engine has to print the same places and names as
# node --enable-source-maps. PACKAGES has node_modules with esbuild 0.28.2 and typescript 5.9.3; FOLDER is a new one that gets the programs and what they print.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; node="$1"; packages="$(cd "$2" && pwd)"; seed="${4:-1}"; count="${5:-20}"; mkdir -p "$3"; folder="$(cd "$3" && pwd)"
"$node" "$here/random.cjs" "$packages" "$folder" "$seed" "$count" || exit 1
files=(); for ((k = seed; k < seed + count; k++)); do files+=("$folder/p$k"/out/*.mjs "$folder/p$k/tsc/main.js"); done
for f in "${files[@]}"; do echo "== $(basename "$(dirname "$(dirname "$f")")")/$(basename "$(dirname "$f")")/$(basename "$f")"; timeout 20 "$node" --enable-source-maps "$f" 2>&1; done > "$folder/node.txt"
timeout 100 dotnet "$here/bin/Release/net10.0/sourcemaps-tests.dll" run "${files[@]}" > "$folder/ours.txt" 2>&1
python3 "$here/compare.py" "$folder" "$folder/node.txt" "$folder/ours.txt"
