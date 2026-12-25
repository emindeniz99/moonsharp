#!/usr/bin/env bash
# The tests of the border, then what the generator refuses.
set -euo pipefail
cd "$(dirname "$0")"
timeout 300 dotnet run -c Release --project Tests.csproj
{ timeout 300 dotnet build Refused/Refused.csproj -c Release --no-incremental 2>&1 || true; } | grep -oE '(Refused\.cs\([0-9]+,[0-9]+\)|CSC ?): (warning|error) JSX.*' | sed -E 's/ in [^ ]*\/Refused.cs/ in Refused.cs/' | sed 's/ \[[^[]*\.csproj\]$//' | LC_ALL=C sort -u |
  diff Refused/expected.txt - && echo "the generator refuses what it should"
