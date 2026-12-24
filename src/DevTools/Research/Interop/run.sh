#!/usr/bin/env bash
# run.sh [seed...]: random types and snippets under every binding mode on .NET 8.
#   SHORT=1   a smaller seed, about a minute      MONO=1  Mono too
#   I64=1     with ExactInt64Interop              HW=1    Hardwire too (and leaves out struct changes and events, which it does not do)
#   TYPES (40), SNIPPETS (700) and CALLS (1000) set the size of a seed; Src is the source folder to test.
cd "$(dirname "$0")" || exit 1
build() {
  rm -f bin/Release/*/Interop.*
  dotnet build -c Release $([ -n "$MONO" ] || echo -f net8.0) -m:1 -v q -nologo -clp:ErrorsOnly 2>&1 | grep -E 'error' | sort -u | head -20
  [ -f bin/Release/net8.0/Interop.dll ]
}
net() { timeout 600 dotnet bin/Release/net8.0/Interop.dll "$@"; }
mono() { timeout 600 "$(type -P mono)" bin/Release/net472/Interop.exe "$@"; }
[ -z "$SHORT" ] || SNIPPETS=${SNIPPETS:-200} CALLS=${CALLS:-300}
mkdir -p out
bad=0
for seed in "${@:-1}"; do
  echo "=== seed $seed"
  rm -f out/* Hw.*.cs
  python3 gen.py "$seed" "${TYPES:-40}" "${SNIPPETS:-700}" ${HW:+plain}
  build || { bad=1; continue; }
  if [ -n "$HW" ]; then
    net dump Hw.net8.0.cs
    [ -z "$MONO" ] || mono dump Hw.net472.cs
    build || { bad=1; continue; }
  fi
  for m in Reflection LazyOptimized Preoptimized BackgroundOptimized gen ${HW:+hw}; do net $m snippets.txt out/net.$m; done
  # The methods' caches filled in another order, and by three threads at once.
  for m in LazyOptimized gen; do
    SHUFFLE=$seed net $m snippets.txt out/net.$m.shuffle
    THREADS=3 SHUFFLE=$seed net $m snippets.txt out/net.$m.threads
  done
  if [ -n "$MONO" ]; then for m in Reflection LazyOptimized gen ${HW:+hw}; do mono $m snippets.txt out/mono.$m; done; fi
  python3 compare.py out/net.Reflection $(ls out/* | grep -v 'net.Reflection$') || bad=1
  for m in Reflection LazyOptimized Preoptimized gen; do net $m shapes.lua out/shapes.$m; done
  python3 compare.py out/shapes.Reflection out/shapes.LazyOptimized out/shapes.Preoptimized out/shapes.gen || bad=1
  python3 calls.py "$seed" "${CALLS:-1000}" ${HW:+plain}
  for m in Reflection LazyOptimized Preoptimized gen ${HW:+hw}; do net $m calls.txt out/calls.$m; done
  for m in Reflection LazyOptimized gen; do CONV=1 net $m calls.txt out/convcalls.$m; done
  if [ -n "$MONO" ]; then for m in Reflection LazyOptimized gen; do mono $m calls.txt out/monocalls.$m; done; fi
  python3 compare.py out/calls.Reflection $(ls out/calls.* out/mono* 2>/dev/null | grep 'calls' | grep -v '/calls.Reflection$') || bad=1
  python3 compare.py out/convcalls.Reflection out/convcalls.LazyOptimized out/convcalls.gen || bad=1
  for m in Reflection LazyOptimized gen; do
    echo "$m: $(net $m "$seed" "${NUMBERS:-30}" conversions)"
    [ -z "$MONO" ] || echo "mono $m: $(mono $m "$seed" "${NUMBERS:-30}" conversions)"
  done
done
exit $bad
