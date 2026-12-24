#!/bin/bash
# build.sh <name>: the interpreter of this checkout and the harness, into $WORK/<name>/{core,mono}
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; root="$here/../../../.."; out="${WORK:?}/$1"
dotnet build "$root/src/MoonSharp.Interpreter" -c Release -f netstandard2.0 -p:MinVerSkip=true -p:ContinuousIntegrationBuild=true -o "$out/dll" -nologo -v q
for f in core:net8.0 mono:net472; do
  dotnet build "$here" -c Release -f "${f#*:}" -p:MoonSharpDll="$out/dll/MoonSharp.Interpreter.dll" \
    -p:BaseIntermediateOutputPath="$WORK/obj/" -o "$out/${f%:*}" -nologo -v q
done
gcc -O2 -w -shared -fPIC -o "$out/mono/libcg.so" "$here/cg.c" && cp "$out/mono/libcg.so" "$out/core/" || echo "no libcg.so: count.sh needs gcc and valgrind"
# AOT=1: also a NativeAOT program (clang, zlib1g-dev), for "ab.sh ... aot"; RID names another platform than linux-x64
if [ "${AOT:-0}" = 1 ]; then
  mkdir -p "$WORK/aotsrc/$1/aot"; cp "$here/Program.cs" "$WORK/aotsrc/$1/"; cp "$here/aot/aot.csproj" "$WORK/aotsrc/$1/aot/"
  dotnet publish "$WORK/aotsrc/$1/aot" -c Release -r "${RID:-linux-x64}" -p:MoonSharpDll="$out/dll/MoonSharp.Interpreter.dll" -o "$out/aot" -nologo -v q
  cp "$out/mono/libcg.so" "$out/aot/" || true
fi
