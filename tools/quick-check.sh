#!/usr/bin/env bash
# The least to run before a push: what a change to one part breaks in another, chosen from the red CI runs of
# 2026-12-24 (a test that fails only as Lua 5.2, the lists of the public API, the LuaCATS samples, the phone test, the
# soak). It does not replace the suites that cover your change (AGENTS.md, "Tests").
#
#   tools/quick-check.sh
#
# Needs the .NET SDK (run it through mise, or where mise is active), Python 3, rsync and, once, the network. Every check runs, also after
# one that failed; the exit code is 1 when one did, and the logs of those that failed stay.
set -uo pipefail

cd "$(dirname "$0")/.."
command -v dotnet > /dev/null || { echo "dotnet is not on the PATH: mise exec -- tools/quick-check.sh"; exit 2; }

runners=src/TestRunners
luacats=src/Tools/MoonSharp.LuaCats
logs="$(mktemp -d)"
failed=0

# Runs a function of this script with its output in a log and leaves "<exit code> <seconds>" in a file next to it.
run() {
  local start=$SECONDS code=0
  "$1" > "$logs/$1.log" 2>&1 || code=$?
  echo "$code $((SECONDS - start))" > "$logs/$1.done"
}

# Says how a check ended: its name for people, and the end of its log when it failed.
report() {
  local code seconds
  read -r code seconds < "$logs/$1.done"
  if [ "$code" -eq 0 ]; then
    echo "ok     $2, $seconds s"
    rm "$logs/$1.log"
  else
    failed=1
    echo "FAILED $2, $seconds s, exit code $code, all of it in $logs/$1.log:"
    { grep -E ' - [A-Za-z.]*Exception|^FAIL|official-suite.txt says: |^RegisterLoop calls|error [A-Z]+[0-9]+|_FAIL|^stale|^Unhandled' "$logs/$1.log" || tail -n 15 "$logs/$1.log"; } | head -n 15 | sed 's/^/         /'
  fi
}

check() {
  run "$1"
  report "$1" "$2"
}

build() {
  local project
  for project in $runners/DotNetCoreTestRunner src/Hosting/MoonSharp.Hosting.Cli $luacats.Cli $luacats.Tests; do
    dotnet build -c Release -nologo -v quiet "$project" || return 1
  done
}

# The runner reads TestMore/ relative to its working directory.
unit() { cd $runners/DotNetCoreTestRunner/bin/Release/net10.0 && MOONSHARP_TEST_LUA=$1 timeout 600 dotnet DotNetCoreTestRunner.dll /unit; }
unit55() { (unit 5.5); }
unit52() { (unit 5.2); }

corpus() { timeout 300 dotnet src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll test src/Hosting/fixtures; }
loops() { dotnet run -c Release -v quiet --project $runners/LibraryLoops; }
inlining() { timeout 60 python3 src/DevTools/Research/VmLoops/inlining.py src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net10.0/moonsharp-host.dll; }
api() { dotnet run -c Release -v quiet --project $runners/ApiCheck; }
# The package against the .NET Framework, as Unity's editor compiles it (CS0104 in Unity 6000.3).
as_editor() { dotnet build -c Release -clp:ErrorsOnly -p:UnitySources=true -p:NetFramework=true -p:OutputType=Library $runners/UnityImporterCheck; }
as_unity() { dotnet build -c Release -clp:ErrorsOnly $runners/UnityTestSources && as_editor && dotnet run -c Release --project $runners/Il2cppInstructions; }
soak() { dotnet build -c Release -nologo -v quiet src/DevTools/Soak && timeout 300 dotnet src/DevTools/Soak/bin/Release/net10.0/Soak.dll 100000 5000; }
phone() { timeout 600 python3 $runners/PhoneCheck/check.py; }
# Downloads the suite once (150 KB, checked against its SHA-256) into ~/.cache/moonsharp-lua-tests.
official() { timeout 600 python3 src/DevTools/Research/Lua55/official-suite.py; }

definitions() {
  local host
  for host in "CreateScript expected" "CreateLua52Script expected-5.2"; do
    dotnet $luacats.Cli/bin/Release/net10.0/moonsharp-luacats.dll $luacats.Tests/bin/Release/net10.0/MoonSharp.LuaCats.Tests.dll \
      "Sample.SampleApi.${host% *}" "$luacats.Tests/expected${host#* expected}" --check || return 1
  done
}

check build "the builds"
[ "$failed" -eq 0 ] || exit 1

# The two unit runs beside each other: each uses little more than one core.
run unit55 & run unit52 &
wait
report unit55 "unit suite as Lua 5.5"
report unit52 "unit suite as Lua 5.2"

check corpus "conformance corpus"
check loops "loops of the library that ask no limit"
check inlining "what .NET inlines in the loop of register code"
check api "public API against its lists"
check definitions "LuaCATS definitions of the sample hosts"
check as_unity "compiled as Unity compiles it, and no IL that il2cpp cannot convert"
check soak "100,000 frames of a made-up game"
check phone "phone test without a phone"
check official "the official tests of Lua 5.5.1: what passed still passes, what stops stops where it did"

[ "$failed" -eq 0 ] && { rm -rf "$logs"; echo "all ok, $SECONDS s"; }
exit "$failed"
