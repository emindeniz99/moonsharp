#!/usr/bin/env bash
# Strips the package as an IL2CPP player build does, with Unity's own linker, and says what is left of
# the members that only reflection reaches. The game is one script that runs Lua code and a file.
#
# Usage: unity-link.sh UNITY_DATA_DIR DLL_DIR RULE_SET OUT [link.xml...]
#   UNITY_DATA_DIR: as for unity-compile.sh, with il2cpp, MonoBleedingEdge/lib/mono/unityaot-linux and
#     PlaybackEngines/LinuxStandaloneSupport as well
#   DLL_DIR: the output of unity-compile.sh in player mode
#   RULE_SET: Minimal (the default of IL2CPP), Conservative (Low), Aggressive (Medium) or Experimental (High)
#   link.xml: what a build finds under Assets or gets from an IUnityLinkerProcessor
#   LINKER (optional): a command that runs UnityLinker, default the one in UNITY_DATA_DIR (README.md)
set -euo pipefail
if [ $# -lt 4 ]; then
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
  exit 2
fi
U="$1"; DLLS="$2"; RULES="$3"; OUT="$4"; shift 4
IN="$OUT/in"
rm -rf "$OUT"
mkdir -p "$IN"

cp "$U"/PlaybackEngines/LinuxStandaloneSupport/Variations/il2cpp/Managed/*.dll "$DLLS/MoonSharp.Interpreter.dll" "$IN/"
cat > "$OUT/Main.cs" <<'CS'
public class Main : UnityEngine.MonoBehaviour
{
  void Start()
  {
    var script = new MoonSharp.Interpreter.Script();
    UnityEngine.Debug.Log(script.DoString("return string.rep('ab', 2)").String);
    script.DoFile("main.lua");
  }
}
CS
# shellcheck disable=SC2046 # one argument per reference
dotnet "$U/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -out:"$IN/Assembly-CSharp.dll" \
  "-r:$U/NetStandard/ref/2.1.0/netstandard.dll" \
  $(find "$U/NetStandard/compat/2.1.0/shims" "$IN" -name '*.dll' | sed 's/^/-r:/') "$OUT/Main.cs"
cp "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/*.dll "$U"/MonoBleedingEdge/lib/mono/unityaot-linux/Facades/*.dll "$IN/"

# The editor writes this file for the components in the scenes.
echo '<linker><assembly fullname="Assembly-CSharp"><type fullname="Main"/></assembly></linker>' > "$OUT/scenes.xml"

read -ra linker <<< "${LINKER:-$U/il2cpp/build/deploy/UnityLinker}"
args=(--out="$OUT/out" --search-directory="$IN" --include-directory="$IN" --dotnetruntime=il2cpp
  --dotnetprofile=unityaot-linux --use-editor-options --rule-set="$RULES" --platform=Linux --architecture=x64)
for xml in "$OUT/scenes.xml" "$@"; do args+=(--include-link-xml="$xml"); done
for name in Assembly-CSharp MoonSharp.Interpreter; do args+=(--include-unity-root-assembly="$IN/$name.dll"); done
# Unity 6 also wants every assembly of the build named.
if "${linker[@]}" --help | grep -q -- --allowed-assembly; then
  for dll in "$IN"/*.dll; do args+=(--allowed-assembly="$dll"); done
fi
"${linker[@]}" "${args[@]}" > "$OUT/log.txt" 2>&1 || { tail -n 20 "$OUT/log.txt"; exit 1; }

# Looks for the member's name in the metadata: each of these is the only one of its assembly.
left() {
  if LC_ALL=C grep -qaP "$2\\x00" "$OUT/out/$1.dll"; then echo "kept    $1: $2"; else echo "removed $1: $2"; fi
}
left UnityEngine.CoreModule LoadAll    # Resources.LoadAll and TextAsset.text: the default script loader
left UnityEngine.CoreModule get_text
left MoonSharp.Interpreter gmatch      # string.gmatch: the standard library
left MoonSharp.Interpreter setvbuf     # file:setvbuf: userdata of the library
