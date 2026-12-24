#!/usr/bin/env bash
# run.sh <seed>...: random classes under every binding mode on .NET 8. MONO=1 adds Mono and Hardwire, TYPES=n sets the
# number of types (40).
cd "$(dirname "$0")"
b() { dotnet build -c Release ${MONO:+-m:2} $([ -z "$MONO" ] && echo -f net8.0) -v quiet -nologo 2>&1 | grep ': error' | sort -u | head -20; }
for s in "$@"; do
  echo "=== seed $s"
  rm -rf out Hw.*.cs; mkdir out
  python3 gen.py "$s" "${TYPES:-40}" ${MONO:+plain}
  b
  if [ -n "$MONO" ]; then
    dotnet bin/Release/net8.0/ClrInterop.dll dump Hw.net8.0.cs 2>&1 | grep -v Event
    mono bin/Release/net472/ClrInterop.exe dump Hw.net472.cs 2>/dev/null
    b
  fi
  for m in Reflection LazyOptimized Preoptimized gen ${MONO:+hw}; do
    dotnet bin/Release/net8.0/ClrInterop.dll $m probes.lua > out/net.$m 2>&1
    [ -z "$MONO" ] || mono bin/Release/net472/ClrInterop.exe $m probes.lua > out/mono.$m 2>&1
  done
  for m in LazyOptimized gen; do dotnet bin/Release/net8.0/ClrInterop.dll $m oracle | tail -20; done
  python3 compare.py
done
