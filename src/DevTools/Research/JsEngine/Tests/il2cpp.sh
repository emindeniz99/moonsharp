#!/usr/bin/env bash
# il2cpp.sh UNITY_DATA OUT: the host as an IL2CPP program for Linux, OUT/app, for check.sh and limits.sh: faults that .NET hides show there. No engine and no
# licence; UNITY_DATA and what it needs are in ../../UnityLocal/README.md. RULE_SET: the stripping level, default Experimental, which is High in the editor (Aggressive is
# Medium). As in ../../UnityLocal/unity-il2cpp.sh: ARCH=arm64 with CROSS_ROOT and RUN, INCREMENTAL=3 for the incremental collector, which is Unity's default, DEFINES for another Unity,
# GC_CHECK=1 for the search for missing write barriers, which OUT/app adds to the file GC_LOG. CAST_CHECK=1: ../../UnityLocal/il2cpp/CastCheck.cpp.
# ANALYZER: the source generator, for a program with [JsExport]. PROGRAM: other folders or files in place of ../Host, such as ../Modules/Temporal, whose tests are a program. MAIN and DLLS: another program, a .cs file, and the folder with the library
# that it uses, of which nothing is stripped. DEVELOPMENT_BUILD is for the debugger, the profiler and Reload, which a finished game does not have.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; unity="$(cd "$1" && pwd)"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; in="$out/in"; arch="${ARCH:-x64}"
rm -rf "$in" "$out/linked" "$out/cpp" "$out/build"; mkdir -p "$in" "$out/build"
baselib="$unity/il2cpp/build/baselib/release_linux64/baselib.a"
if [ ! -f "$baselib" ]; then # the player has it, as LLVM bitcode
  mkdir -p "$out/baselib" "$(dirname "$baselib")"
  (cd "$out/baselib" && ar x "$unity/PlaybackEngines/LinuxStandaloneSupport/Variations/linux64_player_nondevelopment_il2cpp/baselib.a" &&
    for f in *.o; do if [ "$(head -c 2 "$f")" = BC ]; then clang -Wno-override-module -x ir -c -O2 -fPIC "$f" -o "$f.bin"; else cp "$f" "$f.bin"; fi; done && ar rcs "$baselib" ./*.bin)
fi
if [ -n "${MAIN:-}" ]; then echo "$MAIN" > "$out/files.rsp"; cp "$DLLS"/*.dll "$in/"; others=("$DLLS"/*.dll); else others=()
find "$here/../Engine" "$here/../Debugger" ${PROGRAM:-"$here/../Host" "$here/../Modules/DeterministicMath"} "$here/../TypeCheck" "$here/../Modules/Jsx" "$here/../Modules/Packages" "$here/../Interop/Runtime" "$research/JavaScriptOnRegisters/Parsing" "$research/JavaScriptRegExp/Engine" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' -not -path '*/TypeCheck/Editor/*' -not -path '*/Modules/Jsx/Tests/*' -not -path '*/Modules/Packages/Tests/*' -not -path '*/Modules/DeterministicMath/Tests/*' > "$out/files.rsp"; fi
# shellcheck disable=SC2046 # one argument per reference
dotnet "$unity/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -warn:0 -target:exe -out:"$in/app.exe" \
  "-define:JSENGINE_PACKAGE;UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;${DEFINES-UNITY_6000_0_OR_NEWER};UNITY_STANDALONE;DEVELOPMENT_BUILD;ENABLE_IL2CPP;JSENGINE_JSX;JSENGINE_PACKAGES;NETSTANDARD;NETSTANDARD2_1" \
  "-r:$unity/NetStandard/ref/2.1.0/netstandard.dll" $(find "$unity/NetStandard/compat/2.1.0/shims" -name '*.dll' | sed 's/^/-r:/') "${others[@]/#/-r:}" ${ANALYZER:+"-analyzer:$ANALYZER"} "@$out/files.rsp"
{ echo "<linker>"; for dll in "${others[@]}"; do echo "<assembly fullname=\"$(basename "$dll" .dll)\" preserve=\"all\"/>"; done; echo "</linker>"; } > "$out/app.xml"
cp "$unity"/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll "$unity"/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll "$in/"
args=(--out="$out/linked" --search-directory="$in" --include-directory="$in" --dotnetruntime=il2cpp --dotnetprofile=unityaot-linux --use-editor-options
  --rule-set="${RULE_SET:-Experimental}" --platform=Linux --architecture=x64 --include-link-xml="$out/app.xml" --include-unity-root-assembly="$in/app.exe")
for dll in "$in"/*; do args+=(--allowed-assembly="$dll"); done
"$unity/il2cpp/build/deploy/UnityLinker" "${args[@]}" > "$out/link.log"
"$unity/il2cpp/build/deploy/il2cpp" --convert-to-cpp --directory="$out/linked" --generatedcppdir="$out/cpp" --data-folder="$out/build/Data" \
  --dotnetprofile=unityaot-linux --platform=Linux --architecture="$arch" --emit-null-checks --enable-array-bounds-check > "$out/build.log" 2>&1
# IL2CPP cuts a quotient of ulong to 32 bits when it stands in a ? : of C#.
if grep -nE 'G_B[0-9]+_[0-9]+ = \(\(int32_t\)\(\(\(int64_t\)\(\(uint64_t\).*[/%]' "$out"/cpp/app*.cpp; then echo "a quotient of 64 bits in a ? :, which IL2CPP cuts"; exit 1; fi
# A double that does not fit 8 or 16 bits becomes another number on ARM64.
if grep -nE 'cast_double_to_int<int(8|16)_t|cast_floating_point<uint16_t' "$out"/cpp/app*.cpp; then echo "a cast from double to 16 bits: cast to int before"; exit 1; fi
python3 "$research/UnityLocal/il2cpp/build.py" "$unity/il2cpp" "$out/cpp" "$out/build" "$arch" "${CROSS_ROOT:-}" >> "$out/build.log" 2>&1 || { grep -m 5 -A 3 'error:' "$out/build.log"; exit 1; }
printf '#!/bin/sh\nexec %s "%s" "$@"\n' "${RUN:-}" "$out/build/app" > "$out/app"; chmod +x "$out/app"
