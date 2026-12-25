#!/bin/bash
# build.sh <name> [aot]: the interpreter of this checkout and the harness, into $WORK/<name>/{core,mono}, and with
# "aot" also as NativeAOT code into $WORK/<name>/aot (needs clang)
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; root="$here/../../../.."; out="${WORK:?}/$1"
dotnet build "$root/src/MoonSharp.Interpreter" -c Release -f netstandard2.0 -p:MinVerSkip=true -p:ContinuousIntegrationBuild=true -o "$out/dll" -nologo -v q
for f in core:net8.0 mono:net472; do
  dotnet build "$here" -c Release -f "${f#*:}" -p:MoonSharpDll="$out/dll/MoonSharp.Interpreter.dll" \
    -p:BaseIntermediateOutputPath="$WORK/obj-numtext/" -o "$out/${f%:*}" -nologo -v q
  cp "$here/fmt.lua" "$out/${f%:*}/"
done
gcc -shared -fPIC -o "$out/mono/libcg.so" "$here/../VmLoops/cg.c" && cp "$out/mono/libcg.so" "$out/core/"
if [ "${2:-}" = aot ]; then
  dotnet publish "$here" -c Release -r linux-x64 -p:NativeAot=true -p:MoonSharpDll="$out/dll/MoonSharp.Interpreter.dll" \
    -p:BaseIntermediateOutputPath="$WORK/obj-numtext-aot/" -o "$out/aot" -nologo -v q
  cp "$here/fmt.lua" "$out/mono/libcg.so" "$out/aot/"
fi
