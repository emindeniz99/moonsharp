#!/usr/bin/env bash
# test.sh [output directory]: the unit suite on .NET, as NativeAOT code and on Mono (when there is a mono), and the
# conformance corpus on .NET, on the machine it runs on. A failure does not stop the rest. Prints a Markdown table,
# under GitHub Actions also into the job summary, and fails when something failed.
#
# Needs the .NET SDK and runtime of mise.toml, clang and zlib1g-dev; on macOS Xcode's tools and GNU timeout (coreutils).
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$(mkdir -p "${1:-$root/tools/arm64/bin}" && cd "${1:-$root/tools/arm64/bin}" && pwd)"
report="$out/report.md"
status=0
cd "$root" || exit 1

# The failed tests in the log of a test runner, each with all lines of its message.
failures() {
  awk '/^[A-Za-z_][A-Za-z0-9_]* - / { failed = !/ - (ok|skipped.*)$/ } /^$/ { failed = 0 } failed' "$1" | head -n 300
}

# step <name> <pattern of the line with the result> <command...>
step() {
  local name="$1" pattern="$2" log="$out/${1//[^A-Za-z0-9]/-}.log" result=passed
  shift 2
  echo "== $name"
  "$@" > "$log" 2>&1 || { result="failed ($?)"; status=1; }
  local line
  line="$(grep -a -E "$pattern" "$log" | tail -n 3 | tr -s '[:space:]' ' ' | tr '|' '/')"
  echo "$result: $line"
  if [ "$result" != passed ]; then
    # What the failed tests say; the end shows how a crash looked.
    failures "$log"
    tail -n 30 "$log"
  fi
  echo "| $name | $result | $line |" >> "$report"
}

in_folder() (cd "$1" && shift && "$@")

{
  echo "## $(uname -sm), $(if [ "$(uname)" = Darwin ]; then sysctl -n machdep.cpu.brand_string; else lscpu | sed -n 's/^Model name: *//p' | paste -sd, -; fi)"
  echo
  echo "| | | |"
  echo "|---|---|---|"
} > "$report"

host="src/Hosting/MoonSharp.Hosting.Cli/bin/Release/net8.0/moonsharp-host.dll"
runners=src/TestRunners

step "Unit suite, .NET and NativeAOT" '^(JIT|NativeAOT): ' $runners/DotNetCoreTestRunner/nativeaot.sh "$out/nativeaot"
for log in jit aot; do
  if [ -f "$out/nativeaot/$log.log" ]; then failures "$out/nativeaot/$log.log"; fi
done

# One minute of scripts on many threads, and how often this processor shows two plain stores in the other order.
threads() {
  local test
  for test in FirstCallsOnManyThreads PlainStoresKeepTheirOrderOnX64; do
    MOONSHARP_THREAD_SECONDS=60 timeout 180 "$@" /unit "/test:SharedStateTests.SharedState_$test" || return
  done
}

step "Threads, .NET" ' rounds of | plain stores ' in_folder $runners/DotNetCoreTestRunner/bin/Release/net8.0 threads dotnet DotNetCoreTestRunner.dll
step "Threads, NativeAOT" ' rounds of | plain stores ' in_folder "$out/nativeaot" threads ./DotNetCoreTestRunner

if command -v mono > /dev/null; then
  step "Build for Mono" 'Error|Warn' dotnet build -c Release $runners/ConsoleTestRunner
  step "Unit suite, Mono, with a minute of threads" '^OK : | rounds of | plain stores ' in_folder $runners/ConsoleTestRunner/bin/Release/net45 \
    env MOONSHARP_THREAD_SECONDS=60 timeout 900 mono ConsoleTestRunner.exe
fi

step "Build of the host" 'Error|Warn' dotnet build -c Release src/Hosting/MoonSharp.Hosting.Cli
step "Corpus, from source" '^dotnet: ' timeout 600 dotnet $host test src/Hosting/fixtures
step "Corpus, decimal comma" '^dotnet-tr-TR: ' env LANG=tr_TR.UTF-8 timeout 600 dotnet $host test --host dotnet-tr-TR src/Hosting/fixtures
step "Corpus, from bytecode" '^dotnet-bytecode: ' timeout 600 dotnet $host test --bytecode src/Hosting/fixtures
step "Host checks" '.' timeout 600 dotnet run -c Release --project $runners/HostCheck

echo
cat "$report"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then cat "$report" >> "$GITHUB_STEP_SUMMARY"; fi
exit "$status"
