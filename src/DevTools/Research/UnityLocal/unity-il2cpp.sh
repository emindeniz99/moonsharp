#!/usr/bin/env bash
# Builds a program with the package and Unity's own linker, il2cpp and libil2cpp, and runs it: the test
# suite, or your own Main. No engine and no licence: il2cpp/EngineStub.cs stands in for UnityEngine.
#
# Usage: unity-il2cpp.sh UNITY_DATA_DIR OUT [main.cs [arguments for the program...]]
#   UNITY_DATA_DIR: as for unity-link.sh
#   RULE_SET (optional): the stripping level, default Minimal; see unity-link.sh
#   TOOLS (optional): a folder with UnityLinker.dll and il2cpp.dll that the installed .NET runs, for 2021.3
#     (README.md); default the programs in UNITY_DATA_DIR
#   JOBS (optional): compilers at once, default 2. The first build takes about 25 minutes with 2, a build
#     after a change of the package a few minutes.
#   INCREMENTAL (optional): the time slice in ms of the incremental collector, which Unity's projects turn on by default;
#     without it the collector does its work at once. Use another OUT for it: all is compiled again
#   GC_CHECK (optional): 1 looks for missing write barriers while the program runs, with INCREMENTAL and ARCH; see
#     il2cpp/GcCheck.cpp. Use another OUT for it
#   ARCH (optional): x64 or arm64. Then il2cpp/build.py compiles instead of Unity's driver: the same flags, one more
#     architecture, and with ccache libil2cpp is compiled once. arm64 needs CROSS_ROOT and RUN, see README.md
#   DEFINES (optional): more symbols, such as UNITY_6000_0_OR_NEWER, which 6000.0 needs
#   STUB (optional): the C# file that stands in for the engine
#   main.cs can be @FILE, a response file with several sources
#   COUNT_BARRIERS (optional): 1 makes the program count the write barriers of its code, with ARCH=x64; see README.md of VmLoops
#   RUN (optional): the command that runs the program, such as qemu for arm64
# Needs the staged package (tools/upm/stage-local-package.sh), clang and lld or ld.
set -euo pipefail
if [ $# -lt 2 ]; then
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
  exit 2
fi
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../../../.." && pwd)"
U="$1"; mkdir -p "$2"; OUT="$(cd "$2" && pwd)"; MAIN="${3:-}"
shift "$(( $# < 3 ? $# : 3 ))"
CORE="$REPO/.upm-staging/org.moonsharp.moonsharp/Runtime"
DEBUGGER="$REPO/.upm-staging/org.moonsharp.debugger.vscode/Runtime"
TESTS="$REPO/src/MoonSharp.Interpreter.Tests"
IN="$OUT/in"
rm -rf "$IN" "$OUT/linked" "$OUT/cpp"
mkdir -p "$IN" "$OUT/scripts"

# il2cpp looks for baselib in its own folder. The player folder has it, in 6000.0 as LLVM bitcode.
BASELIB="$U/il2cpp/build/baselib/release_linux64/baselib.a"
if [ ! -f "$BASELIB" ]; then
  mkdir -p "$OUT/baselib" "$(dirname "$BASELIB")"
  (cd "$OUT/baselib" && ar x "$U/PlaybackEngines/LinuxStandaloneSupport/Variations/linux64_player_nondevelopment_il2cpp/baselib.a" &&
    for f in *.o; do
      if [ "$(head -c 2 "$f")" = BC ]; then clang -Wno-override-module -x ir -c -O2 -fPIC "$f" -o "$f.bin"; else cp "$f" "$f.bin"; fi
    done && ar rcs "$BASELIB" ./*.bin)
fi

csc() {
  # shellcheck disable=SC2046 # one argument per reference
  dotnet "$U/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -warn:0 \
    "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_IL2CPP;NETSTANDARD;NETSTANDARD2_1;${DEFINES:-}" \
    "-r:$U/NetStandard/ref/2.1.0/netstandard.dll" $(find "$U/NetStandard/compat/2.1.0/shims" "$IN" -name '*.dll' | sed 's/^/-r:/') \
    "-analyzer:$CORE/Analyzers/MoonSharp.SourceGenerator.dll" "$@"
}
csc -target:library -out:"$IN/UnityEngine.CoreModule.dll" "${STUB:-$HERE/il2cpp/EngineStub.cs}"
find "$CORE" -name '*.cs' > "$OUT/core.rsp"
csc -target:library -out:"$IN/MoonSharp.Interpreter.dll" "@$OUT/core.rsp"
find "$DEBUGGER" -name '*.cs' > "$OUT/debugger.rsp"
csc -target:library -out:"$IN/MoonSharp.VsCodeDebugger.dll" "@$OUT/debugger.rsp"

keep='<assembly fullname="app" preserve="all"/>'
if [ -n "$MAIN" ]; then
  csc -target:exe -out:"$IN/app.exe" "$MAIN"
else
  # Sorted, because the tests run in the order of the files.
  find "$TESTS" -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' | LC_ALL=C sort > "$OUT/tests.rsp"
  csc -target:exe -out:"$IN/app.exe" "$HERE/il2cpp/Suite.cs" "@$OUT/tests.rsp"
  cp "$TESTS"/TestMore/*.t "$TESTS"/TestMore/Modules/Test/*.lua \
    "$TESTS"/Lua52Differential/{run.lua,known-differences.txt,cases/*.lua,expected/*.txt} "$OUT/scripts/"
  # The tests use framework types from Lua, as src/Unity/UnityTestBed/Assets/link.xml says.
  for name in mscorlib System System.Core; do keep="$keep<assembly fullname=\"$name\" preserve=\"all\"/>"; done
  set -- "$OUT/scripts" "$OUT/results.tsv"
fi
echo "<linker>$keep</linker>" > "$OUT/app.xml"
cp "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll "$IN/"

args=(--out="$OUT/linked" --search-directory="$IN" --include-directory="$IN" --dotnetruntime=il2cpp
  --dotnetprofile=unityaot-linux --use-editor-options --rule-set="${RULE_SET:-Minimal}" --platform=Linux --architecture=x64)
for xml in "$OUT/app.xml" "$CORE/link.xml"; do args+=(--include-link-xml="$xml"); done
for name in app.exe MoonSharp.Interpreter.dll MoonSharp.VsCodeDebugger.dll; do args+=(--include-unity-root-assembly="$IN/$name"); done
tool() {
  local name="$1"; shift
  if [ -n "${TOOLS:-}" ]; then dotnet "$TOOLS/$name.dll" "$@"; else "$U/il2cpp/build/deploy/$name" "$@"; fi
}
if tool UnityLinker --help | grep -q -- --allowed-assembly; then
  for dll in "$IN"/*; do args+=(--allowed-assembly="$dll"); done
fi
tool UnityLinker "${args[@]}" > "$OUT/link.log"

if [ -n "${ARCH:-}" ]; then
  tool il2cpp --convert-to-cpp --directory="$OUT/linked" --generatedcppdir="$OUT/cpp" --data-folder="$OUT/build/Data" \
    --dotnetprofile=unityaot-linux --platform=Linux --architecture="$ARCH" --emit-null-checks --enable-array-bounds-check > "$OUT/build.log" 2>&1
  if [ -n "${COUNT_BARRIERS:-}" ]; then python3 "$HERE/il2cpp/barriers.py" "$OUT/cpp"; fi
  python3 "$HERE/il2cpp/build.py" "$U/il2cpp" "$OUT/cpp" "$OUT/build" "$ARCH" "${CROSS_ROOT:-}" >> "$OUT/build.log" 2>&1 ||
    { grep -m 5 -A 3 'error:' "$OUT/build.log"; exit 1; }
else
  tool il2cpp --convert-to-cpp --compile-cpp --libil2cpp-static --directory="$OUT/linked" \
    --generatedcppdir="$OUT/cpp" --data-folder="$OUT/build/Data" --outputpath="$OUT/build/app" --cachedirectory="$OUT/cache" \
    --dotnetprofile=unityaot-linux --platform=Linux --architecture=x64 --configuration=Release \
    --emit-null-checks --enable-array-bounds-check ${INCREMENTAL:+"--incremental-g-c-time-slice=$INCREMENTAL"} --jobs="${JOBS:-2}" > "$OUT/build.log" 2>&1 ||
    { grep -m 5 -A 3 'error:' "$OUT/build.log"; exit 1; }
fi

# il2cpp cuts the quotient of two ulong to 32 bits where it waits in a ? : of C#, as in Of(rest ? a % b : a / b). Write two statements.
if grep -lE 'G_B[0-9]+_[0-9]+ = \(\(int32_t\)\(\(\(int64_t\)\(\(uint64_t\).*[/%]' "$OUT"/cpp/*.cpp; then echo "a quotient of 64 bits in a ? :, which il2cpp cuts to 32"; exit 1; fi

cd "$OUT/build"
# shellcheck disable=SC2086 # RUN is a command with its options
exec ${RUN:-} ./app "$@"
