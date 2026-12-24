#!/bin/bash
# build.sh <name>: the interpreter and the source generator of this checkout and the harness, into $WORK/<name>/{core,mono}
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; root="$here/../../../.."; out="${WORK:?}/$1"
dotnet build "$root/src/MoonSharp.Interpreter" -c Release -f netstandard2.0 -p:MinVerSkip=true -p:ContinuousIntegrationBuild=true -o "$out/dll" -nologo -v q
dotnet build "$root/src/MoonSharp.SourceGenerator" -c Release -o "$out/gen" -nologo -v q
for f in core:net8.0 mono:net472; do
  dotnet build "$here" -c Release -f "${f#*:}" -p:MoonSharpDll="$out/dll/MoonSharp.Interpreter.dll" -p:GeneratorDll="$out/gen/MoonSharp.SourceGenerator.dll" \
    -p:BaseIntermediateOutputPath="$WORK/obj/" -o "$out/${f%:*}" -nologo -v q
done
gcc -O2 -w -shared -fPIC -o "$out/mono/libcg.so" "$here/../VmLoops/cg.c" && cp "$out/mono/libcg.so" "$out/core/" || echo "no libcg.so: count.sh needs gcc and valgrind"
