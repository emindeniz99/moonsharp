#!/usr/bin/env bash
# unity-mono.sh UNITY_DATA OUT: the host on Unity's own Mono (the player's library, no licence), OUT/app, compiled as Unity compiles it. The scripts of the Unity editor run on this one.
# DEBUG=1: as an editor whose Code Optimization is Debug, its default: without the C# compiler's optimizations, and with Mono's debugger agent, which the editor starts too.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; research="$here/../.."; unity="$(cd "$1" && pwd)"; mkdir -p "$2/lib/mono"; out="$(cd "$2" && pwd)"
mono="$unity/PlaybackEngines/LinuxStandaloneSupport/Variations/linux64_player_nondevelopment_mono/Data/MonoBleedingEdge"
[ -d "$out/lib/mono/4.5" ] || cp -r "$unity/MonoBleedingEdge/lib/mono/unityaot-linux" "$out/lib/mono/4.5"
sources() { find "$@" -name '*.cs' -not -path '*/obj/*' -not -path '*/bin/*' -not -path '*/TypeCheck/Editor/*' -exec realpath {} +; }
modules() { for one in Jsx Packages DeterministicMath; do find "$here/../Modules/$one" -maxdepth 1 -name '*.cs' -exec realpath {} +; done; }
# Each file once: PROGRAM can name one of a module.
{ sources "$here/../Engine" "$here/../Debugger" "$here/../TypeCheck" "$here/../Interop/Runtime" "$research/JavaScriptOnRegisters/Parsing" "$research/JavaScriptRegExp/Engine"; modules; sources ${PROGRAM:-"$here/../Host"}; } | sort -u > "$out/files.rsp"
# shellcheck disable=SC2046 # one argument per reference
rm -f "$out/app.exe"; dotnet "$unity/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 "-optimize${DEBUG:+-}" -warn:0 -target:exe -out:"$out/app.exe" \
  "-define:UNITY_5_3_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_STANDALONE;DEVELOPMENT_BUILD;JSENGINE_JSX;JSENGINE_PACKAGES;JSENGINE_PACKAGE;NETSTANDARD;NETSTANDARD2_1" \
  "-r:$unity/NetStandard/ref/2.1.0/netstandard.dll" $(find "$unity/NetStandard/compat/2.1.0/shims" -name '*.dll' | sed 's/^/-r:/') "@$out/files.rsp"
cat > "$out/mono.c" <<'C'
#include <dlfcn.h>
#include <stdio.h>
#include <stdlib.h>
// By its path: a Mono of the system has the same name.
int main(int argc, char *argv[]) {
  void *mono = dlopen(getenv("MONO_LIBRARY"), RTLD_NOW | RTLD_GLOBAL);
  if (!mono) { fprintf(stderr, "%s\n", dlerror()); return 1; }
  ((void (*)(const char *, const char *))dlsym(mono, "mono_set_dirs"))(getenv("MONO_LIB"), getenv("MONO_ETC"));
  return ((int (*)(int, char **))dlsym(mono, "mono_main"))(argc, argv);
}
C
cc -O2 -rdynamic "$out/mono.c" -o "$out/mono" -ldl
cat > "$out/app" <<S
#!/bin/sh
export MONO_LIBRARY="$mono/x86_64/libmonobdwgc-2.0.so" MONO_LIB="$out/lib" MONO_ETC="$mono/etc" MONO_PATH="$out/lib/mono/4.5:$out/lib/mono/4.5/Facades" LD_LIBRARY_PATH="$out"
exec "$out/mono" ${DEBUG:+--debug --debugger-agent=transport=dt_socket,server=y,suspend=n,address=127.0.0.1:0} "$out/app.exe" "\$@"
S
chmod +x "$out/app"; cp "$mono/x86_64/libmono-native.so" "$out/libSystem.Native.so"
