#!/usr/bin/env bash
# vscode.sh VSCODE VSIX PROGRAM...: installs the extension that Unity/vsix.sh has built into a new profile of VS Code and lets VS Code debug a script with it, without a screen.
# VSCODE: the folder of a VS Code for Linux (https://code.visualstudio.com/sha/ has the hashes). PROGRAM: the host, such as "dotnet out/app.dll". Needs xvfb-run.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; code="$1"; vsix="$(realpath "$2")"; shift 2; tmp="$(mktemp -d)"; trap 'kill $game 2> /dev/null; rm -rf "$tmp"' EXIT; game=
mkdir "$tmp/work"
cat > "$tmp/work/main.js" <<'S'
import { area } from "./lib.ts";
let total = 0;
for (let k = 1; k < 4; k++) {
  total += area(k);
}
function say(total) {
  const text = "total ";
  console.log(text + total); // stop here
}
say(total);
S
cat > "$tmp/work/lib.ts" <<'S'
interface Size { n: number }
export function area(n: number): number {
  const size: Size = { n };
  const twice: number = n * 2;
  const sum = size.n + twice; // stop here
  return sum - n;
}
S
port="$(node -p "require('$here/../Unity/VSCode/package.json').contributes.debuggers[0].initialConfigurations[0].debugServer")"
# The arguments of a VS Code that runs as root in a container and must not ask the network for anything.
options=(--no-sandbox --disable-gpu --user-data-dir "$tmp/user" --extensions-dir "$tmp/extensions")
mkdir -p "$tmp/user/User"; echo '{ "update.mode": "none", "telemetry.telemetryLevel": "off", "extensions.autoUpdate": false, "security.workspace.trust.enabled": false, "workbench.startupEditor": "none" }' > "$tmp/user/User/settings.json"
"$code/bin/code" "${options[@]}" --install-extension "$vsix" > "$tmp/install" 2>&1 || { cat "$tmp/install"; exit 1; }
JS_DEBUG_PORT=$port "$@" game "$tmp/work" main.js > "$tmp/game" 2>&1 & game=$!
VSIX_NAME=jsengine VSIX_ID=moonsharp.jsengine-debug FILES=lib.ts,main.js RESULTS="$tmp/results" timeout 240 xvfb-run -a "$code/code" "${options[@]}" --disable-updates --skip-welcome --skip-release-notes \
  --extensionDevelopmentPath="$here/vscode" --extensionTestsPath="$here/vscode/index.js" "$tmp/work" > "$tmp/log" 2>&1
cat "$tmp/results" 2> /dev/null || { tail -30 "$tmp/log"; exit 1; }
echo "the program said: $(tail -1 "$tmp/game")"
! grep -q FAILED "$tmp/results"
