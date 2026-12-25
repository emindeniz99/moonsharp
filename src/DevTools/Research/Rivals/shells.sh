#!/usr/bin/env bash
# shells.sh ROUNDS: the nine games of ../VmLoops/games.js in the JavaScript shells of Ubuntu 24.04, without their JIT, beside this repository on .NET 10.
# Needs: apt-get install quickjs mujs duktape libjavascriptcoregtk-bin libmozjs-115-dev, node, and tsc's typescript.js in TYPESCRIPT (for the ES5 text).
# Environment: WORK, a folder; CPU, the core of the runs (3); COLUMNS, some of the columns. Then shells-table.py $WORK/res-shells makes the table.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../.." && pwd)"
: "${WORK:?}" "${TYPESCRIPT:?}"; mkdir -p "$WORK/res-shells" "$WORK/net-ours"; cd "$WORK"
python3 - "$here" > games-shell.js <<'PY'
import sys
s = open(sys.argv[1] + '/../VmLoops/games.js').read().rstrip().rstrip(';')
i = s.index('(function () {')
print(s[:i] + 'var GAMES = ' + s[i:] + ';\n' + open(sys.argv[1] + '/shells.js').read())
PY
node -e 'const ts = require(process.argv[1]), fs = require("fs"); fs.writeFileSync("games-es5.js", ts.transpileModule(fs.readFileSync("games-shell.js", "utf8"), {compilerOptions: {target: "ES5"}}).outputText)' "$TYPESCRIPT"
python3 "$here/games-only.py" "$here/../VmLoops/ops.lua" > games.lua
cat > net-ours/ours.csproj <<XML
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AssemblyName>app</AssemblyName>
<EnableDefaultCompileItems>false</EnableDefaultCompileItems><NoWarn>CS0436</NoWarn></PropertyGroup><ItemGroup><Compile Include="$here/src/Main.cs;$here/src/Host.MoonSharp.cs" />
<ProjectReference Include="$repo/src/MoonSharp.Interpreter/MoonSharp.Interpreter.csproj" />
<ProjectReference Include="$repo/src/MoonSharp.SourceGenerator/MoonSharp.SourceGenerator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" /></ItemGroup></Project>
XML
dotnet build -c Release -v q -nologo net-ours > net-ours.log || { grep -m 3 error net-ours.log; exit 1; }
for round in $(seq "${1:-5}"); do for name in $(shuf -e ${COLUMNS:-ours again node jsc qjs js115 mujs duk}); do
  case "$name" in
    ours|again) command="env LUA=55 REGISTER_VM=1 DOTNET_TieredCompilation=0 DOTNET_gcConcurrent=0 dotnet net-ours/bin/Release/net10.0/app.dll games games.lua game_ 40 0.3" ;;
    node) command="node --jitless games-shell.js" ;;
    jsc) command="env JSC_useJIT=0 jsc games-shell.js" ;;
    qjs) command="qjs --std games-shell.js" ;;
    js115) command="js115 --no-jit-backend games-shell.js" ;;
    mujs|duk) command="$name games-es5.js" ;;
  esac
  # shellcheck disable=SC2086 # a command with its arguments
  taskset -c "${CPU:-3}" timeout 120 $command > "res-shells/$name.$round"
done; done
