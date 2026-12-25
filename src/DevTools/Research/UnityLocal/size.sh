#!/usr/bin/env bash
# The size of a program as IL2CPP code, with Unity's own linker, il2cpp and libil2cpp, without the engine and the debugger. Prints
# a table row: name, machine code, stripped file, global-metadata.dat, the two compressed, together, the last line it wrote.
#
# Usage: size.sh UNITY_DATA_DIR OUT NAME {x64|arm64} RULE_SET [main.cs]
#   main.cs: a program with the library; without it an empty program and no library
#   RULE_SET: Minimal (the default of IL2CPP) to Experimental (High), see unity-link.sh
#   ROOT (optional): another checkout with a staged package (tools/upm/stage-local-package.sh)
#   OPT (optional): -Os is Android's flag; default -O3. INCREMENTAL=3 as in Unity's default projects.
#   WITHOUT (optional): parts of the library to leave out, with PARTSIZE, the built PartSize.dll: ../PartSize/README.md
#   LIBRARY (optional): a folder with the DLLs of another library, and its link.xml, to use in place of the package
#   ENGINE (optional, with LIBRARY): the DLLs of Unity that the library uses, such as UnityEngine.CoreModule.dll; they are stripped as Unity strips its own
#   GENERICS (optional): EnableFullSharing is the setting "Faster (smaller) builds" of Unity
#   CROSS_ROOT and RUN for arm64, and the tools and files it needs: README.md. Also llvm-strip, llvm-size and ninja
set -euo pipefail
if [ $# -lt 5 ]; then awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"; exit 2; fi
ROOT=${ROOT:-$(cd "$(dirname "$0")/../../../.." && pwd)}; export INCREMENTAL=${INCREMENTAL:-3}
U=$(cd "$1" && pwd); mkdir -p "$2/$3"; OUT=$(cd "$2/$3" && pwd); NAME=$3; ARCH=$4; RULES=$5; MAIN=${6:-}
HERE=$(cd "$(dirname "$0")" && pwd); H=$HERE/il2cpp; CORE=$ROOT/.upm-staging/org.moonsharp.moonsharp/Runtime; IN=$OUT/in
rm -rf "$IN" "$OUT/linked" "$OUT/cpp"; mkdir -p "$IN"
csc() {
  dotnet "$U/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -deterministic -warn:0 \
    "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_IL2CPP;NETSTANDARD;NETSTANDARD2_1;MEASURE_SIZE" \
    "-r:$U/NetStandard/ref/2.1.0/netstandard.dll" $(find "$U/NetStandard/compat/2.1.0/shims" "$IN" -name '*.dll' | sed 's/^/-r:/') "$@"
}
roots=(app.exe); xmls=("$OUT/app.xml")
if [ -n "${LIBRARY:-}" ]; then
  find "$LIBRARY" -maxdepth 1 -name '*.dll' -exec cp {} "$IN/" \;
  # shellcheck disable=SC2086 # several files
  if [ -n "${ENGINE:-}" ]; then cp $ENGINE "$IN/"; fi
  for d in "$LIBRARY"/*.dll; do if [ -f "$d" ]; then roots+=("$(basename "$d")"); fi; done
  if [ -f "$LIBRARY/link.xml" ]; then xmls+=("$LIBRARY/link.xml"); fi
  analyzers=(); for d in "$LIBRARY"/analyzers/*.dll; do if [ -f "$d" ]; then analyzers+=("-analyzer:$d"); fi; done
  csc -target:exe "${analyzers[@]}" -out:"$IN/app.exe" "$MAIN"
elif [ -n "$MAIN" ]; then
  csc -target:library -out:"$IN/UnityEngine.CoreModule.dll" "$H/EngineStub.cs"
  find "$CORE" -name '*.cs' | LC_ALL=C sort > "$OUT/core.rsp"
  csc -target:library -out:"$IN/MoonSharp.Interpreter.dll" "@$OUT/core.rsp"
  if [ -n "${WITHOUT:-}" ]; then
    # shellcheck disable=SC2086 # several parts
    REFERENCES="$U/NetStandard/ref/2.1.0:$U/NetStandard/compat/2.1.0/shims/netfx:$IN" dotnet "${PARTSIZE:?}" "$IN/MoonSharp.Interpreter.dll" "$HERE/../PartSize/parts.txt" $WITHOUT
  fi
  csc -target:exe "-analyzer:$CORE/Analyzers/MoonSharp.SourceGenerator.dll" -out:"$IN/app.exe" "$MAIN"
  roots+=(MoonSharp.Interpreter.dll); xmls+=("$CORE/link.xml")
else
  echo 'static class Program { static void Main() { System.Console.WriteLine("abab42"); } }' > "$OUT/Main.cs"
  csc -target:exe -out:"$IN/app.exe" "$OUT/Main.cs"
fi
echo '<linker><assembly fullname="app" preserve="all"/></linker>' > "$OUT/app.xml"
cp "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll "$IN/"
args=(--out="$OUT/linked" --search-directory="$IN" --include-directory="$IN" --dotnetruntime=il2cpp --dotnetprofile=unityaot-linux
  --use-editor-options --rule-set="$RULES" --platform=Linux --architecture=x64)
for x in "${xmls[@]}"; do args+=(--include-link-xml="$x"); done
for x in "${roots[@]}"; do args+=(--include-unity-root-assembly="$IN/$x"); done
if "$U/il2cpp/build/deploy/UnityLinker" --help | grep -q -- --allowed-assembly; then for d in "$IN"/*; do args+=(--allowed-assembly="$d"); done; fi
"$U/il2cpp/build/deploy/UnityLinker" "${args[@]}" > "$OUT/link.log"
"$U/il2cpp/build/deploy/il2cpp" --convert-to-cpp --directory="$OUT/linked" --generatedcppdir="$OUT/cpp" --data-folder="$OUT/build/Data" \
  --dotnetprofile=unityaot-linux --platform=Linux --architecture="$ARCH" --emit-null-checks --enable-array-bounds-check ${GENERICS:+--generics-option=$GENERICS} > "$OUT/build.log" 2>&1
python3 "$H/build.py" "$U/il2cpp" "$OUT/cpp" "$OUT/build" "$ARCH" "${CROSS_ROOT:-}" >> "$OUT/build.log" 2>&1 || { grep -m 5 -A 3 'error:' "$OUT/build.log"; exit 1; }
cd "$OUT/build"; said=$(timeout 100 ${RUN:-} ./app 2>&1 | tail -1) || true
llvm-strip --strip-unneeded -o s app; meta=$(find Data -name global-metadata.dat)
text=$(llvm-size -A s | awk '$1==".text"||$1=="il2cpp"{t+=$2} END{print t}')
rm -f z.zip; python3 -I -c "
import zipfile,sys
z=zipfile.ZipFile('z.zip','w',zipfile.ZIP_DEFLATED,compresslevel=9); z.write('s'); z.write(sys.argv[1]); z.close()
a,b=[i.compress_size for i in zipfile.ZipFile('z.zip').infolist()]; import os
print('|',sys.argv[2],'|',sys.argv[3],'|',os.path.getsize('s'),'|',os.path.getsize(sys.argv[1]),'|',a,'|',b,'|',a+b,'|',sys.argv[4],'|')" "$meta" "$NAME" "$text" "$said"
