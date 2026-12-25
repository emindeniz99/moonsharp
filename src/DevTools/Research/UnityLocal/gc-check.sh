#!/usr/bin/env bash
# Runs a program with weak references, the test suite, the samples and the soak with Unity's incremental collector and looks for references that were
# stored without a write barrier (il2cpp/GcCheck.cpp). About 20 minutes with 4 jobs, the first time of a Unity version
# about 10 more.
#
# Usage: gc-check.sh UNITY_DATA_DIR UNITY_VERSION OUT      for example ... 6000.0.85f1 /tmp/gc
#   UNITY_DATA_DIR, TOOLS (2021.3 needs it), JOBS: as for unity-il2cpp.sh
# Exit code 0: nothing found. A test that fails is listed and does not count: some fail on every IL2CPP build
# (docs/research/2026-12-24-incremental-collector.md).
set -uo pipefail
if [ $# -ne 3 ]; then
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
  exit 2
fi
here="$(cd "$(dirname "$0")" && pwd)"; repo="$(cd "$here/../../../.." && pwd)"
data="$1"; version="$2"; mkdir -p "$3"; out="$(cd "$3" && pwd)"
case "$version" in
  2021.*) DEFINES="" ;;
  2022.*|2023.*) DEFINES="UNITY_2022_1_OR_NEWER" ;;
  *) DEFINES="UNITY_2022_1_OR_NEWER;UNITY_6000_0_OR_NEWER" ;;
esac
export DEFINES ARCH=x64 INCREMENTAL=3 GC_CHECK=1 RULE_SET="${RULE_SET:-Conservative}"
"$repo/tools/upm/stage-local-package.sh" > "$out/stage.log" || { cat "$out/stage.log"; exit 1; }
printf '%s\n' "$here/il2cpp/Samples.cs" "$repo/src/TestRunners/UnitySamplesCheck/UpdatesCheck.cs" "$repo"/src/Unity/Samples/*/*.cs > "$out/samples.rsp"
printf '%s\n' "$repo"/src/DevTools/Soak/*.cs > "$out/soak.rsp"

failed=0
check() { # name, then the arguments for unity-il2cpp.sh after OUT
  local name="$1" result; shift
  "$here/unity-il2cpp.sh" "$data" "$out/$name" "$@" > "$out/$name.log" 2>&1
  result="$(grep -a '^GC_CHECK \(PASS\|FAIL\)' "$out/$name.log")"
  echo "$name: ${result:-no result, see $out/$name.log}"
  grep -a '^OK :\|^GC_CHECK .* times' "$out/$name.log"
  case "$result" in *PASS*) ;; *) failed=1 ;; esac
}
check weak "$here/il2cpp/WeakTables.cs"
check suite
grep '^FAIL' "$out/suite/results.tsv" | cut -f 2
STUB="$repo/src/TestRunners/PhoneCheck/UnityStub.cs" check samples "@$out/samples.rsp" "$repo/src/Unity/Samples"
check soak "@$out/soak.rsp" 100000 5000 objects coroutines events errors values scripts heap
exit $failed
