#!/bin/bash
# attached.sh <empty folder>
# Copies the repository there and gives every Script of the copy a debugger (AutoDebugger.cs.txt) when DBGMODE is set.
# Builds the unit tests, the corpus runner and msrun, whose output with and without DBGMODE can be compared then.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); root=$(git -C "$here" rev-parse --show-toplevel); out=$(realpath "$1")
git -C "$root" ls-files -z | tar -C "$root" --null -T - -c | tar -x -C "$out"
cp "$here/AutoDebugger.cs.txt" "$out/src/MoonSharp.Interpreter/AutoDebugger.cs"
line='m_GlobalTable = new Table(this).RegisterCoreModules(coreModules);'
grep -qF "$line" "$out/src/MoonSharp.Interpreter/Script.cs"
sed -i "s/$line/& if (!string.IsNullOrEmpty(AutoDbg.Mode)) AttachDebugger(new AutoDbg(this));/" "$out/src/MoonSharp.Interpreter/Script.cs"

for project in TestRunners/DotNetCoreTestRunner Hosting/MoonSharp.Hosting.Cli DevTools/Research/Lua52/msrun; do
	dotnet build -c Release "$out/src/$project"
done
