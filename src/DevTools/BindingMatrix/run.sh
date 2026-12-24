#!/usr/bin/env bash
# Builds the matrix with reflection, generated and Hardwire descriptors, runs it in every language version the
# interpreter has, and compares the results. With --aot also as a NativeAOT program with generated descriptors.
# Then scripts of every version on 8 threads at once against the same registered types (Threads.cs), 10 s for each
# kind of descriptor; MATRIX_THREAD_SECONDS changes that, 0 skips it.
#   src/DevTools/BindingMatrix/run.sh [--aot] [output folder]
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
aot=false
if [ "${1:-}" = "--aot" ]; then aot=true; shift; fi
out="${1:-$here/obj/matrix}"
mkdir -p "$out"

build() { dotnet build "$here" -c Release -nologo -v quiet -p:Mode="$1" -o "$out/bin-$1" > "$out/build-$1.log" 2>&1 || { tail -n 30 "$out/build-$1.log"; exit 1; }; }

build reflection
build generated
build generate
dotnet "$out/bin-generate/BindingMatrix.dll" "$here/obj/Hardwired.cs" > "$out/hardwire-generator.log"
build hardwired
if $aot; then
    rid="linux-x64"; [ "$(uname -m)" = "aarch64" ] && rid="linux-arm64"
    dotnet publish "$here" -c Release -r "$rid" -nologo -p:Mode=generated -p:Aot=true -o "$out/aot-generated" > "$out/publish-aot.log" 2>&1 || { tail -n 30 "$out/publish-aot.log"; exit 1; }
fi

# What Hardwire is known to do differently: a write to a struct, and a method that changes one, work on a copy
# (docs/MIGRATING.md, "Methods on structs mutate the userdata in every access mode").
struct_cases='^(pt\.[IXL]|pt:Bump|FPt\.I) '

failed=0
for version in $(dotnet "$out/bin-reflection/BindingMatrix.dll" versions); do
    for mode in reflection generated hardwired; do
        dotnet "$out/bin-$mode/BindingMatrix.dll" "$version" "$out/$mode-$version.txt" 2> "$out/$mode-$version.log"
        grep -q "descriptor of C: " "$out/$mode-$version.log"
    done
    results=$(wc -l < "$out/reflection-$version.txt")
    if cmp -s "$out/reflection-$version.txt" "$out/generated-$version.txt"; then
        echo "$version: generated equals reflection, $results results"
    else
        failed=1; echo "$version: GENERATED DIFFERS FROM REFLECTION"
        diff --text "$out/reflection-$version.txt" "$out/generated-$version.txt" | head -n 20 || true
    fi
    known=$(diff --text "$out/reflection-$version.txt" "$out/hardwired-$version.txt" | grep -a -c -E "^< $(echo "$struct_cases" | cut -c2-)" || true)
    if diff --text <(grep -a -v -E "$struct_cases" "$out/reflection-$version.txt") <(grep -a -v -E "$struct_cases" "$out/hardwired-$version.txt") > "$out/hardwired-$version.diff"; then
        echo "$version: hardwired equals reflection, apart from $known results where a script changes a struct"
    else
        failed=1; echo "$version: HARDWIRED DIFFERS FROM REFLECTION"; head -n 20 "$out/hardwired-$version.diff"
    fi
    if $aot; then
        "$out/aot-generated/BindingMatrix" "$version" "$out/aot-generated-$version.txt" 2> "$out/aot-generated-$version.log"
        if cmp -s "$out/generated-$version.txt" "$out/aot-generated-$version.txt"; then
            echo "$version: NativeAOT with generated descriptors equals the JIT"
        else
            failed=1; echo "$version: NATIVEAOT DIFFERS FROM THE JIT"
            diff --text "$out/generated-$version.txt" "$out/aot-generated-$version.txt" | head -n 20 || true
        fi
    fi
done

seconds="${MATRIX_THREAD_SECONDS:-10}"
if [ "$seconds" != "0" ]; then
    for mode in reflection generated hardwired; do
        dotnet "$out/bin-$mode/BindingMatrix.dll" threads "$seconds" 8 || failed=1
    done
fi
exit $failed
