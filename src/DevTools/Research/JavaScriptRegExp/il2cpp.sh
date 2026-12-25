#!/usr/bin/env bash
# il2cpp.sh UNITY_DATA_DIR OUT {x64|arm64} [NAME...]: this engine as IL2CPP code, with ../UnityLocal/size.sh (its README has the files it needs).
#   size: empty, regex (.NET's Regex), engine (without \p), engine-unicode. A row each: machine code, stripped file, metadata, compressed.
#   speed (x64): OUT/speed/build/app {ours|dotnet} {match|compile} ROUNDS, and app-1 to app-3 with other orders of the linker.
set -euo pipefail
if [ $# -lt 3 ]; then awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"; exit 2; fi
here="$(cd "$(dirname "$0")" && pwd)"; data="$1"; mkdir -p "$2"; out="$(cd "$2" && pwd)"; arch="$3"; shift 3
[ $# -gt 0 ] || set -- empty regex engine engine-unicode
library() { # folder, files
  local to="$1"; shift; mkdir -p "$to"
  dotnet "$data/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -optimize+ -deterministic -target:library \
    "-r:$data/NetStandard/ref/2.1.0/netstandard.dll" "-out:$to/JavaScriptRegExp.dll" "$@"
}
main() { echo "static class Program { static void Main(string[] a) { $2 System.Console.WriteLine(\"abab42\"); } }" > "$out/$1.cs"; }
use='var p = new JavaScriptRegExp.RegExpProgram(a.Length > 0 ? a[0] : "(b)", "i"); var m = new JavaScriptRegExp.RegExpMatcher(); if (m.Execute(p, "abab", 0) != JavaScriptRegExp.RegExpResult.Match || m.Start(1) != 1) return;'
core=(); for f in "$here"/Engine/*.cs; do case "$f" in */Unicode*) ;; *) core+=("$f") ;; esac; done
size() { "$here/../UnityLocal/size.sh" "$data" "$out" "$1" "$arch" "${RULES:-Minimal}" ${2:+"$2"}; }
for name in "$@"; do
  case "$name" in
    empty) size empty ;;
    regex) main regex 'var r = new System.Text.RegularExpressions.Regex(a.Length > 0 ? a[0] : "(b)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (r.Match("abab").Groups[1].Index != 1) return;'
      echo 'static class Nothing { }' > "$out/Nothing.cs"; library "$out/none" "$out/Nothing.cs"; LIBRARY="$out/none" size regex "$out/regex.cs" ;;
    engine) library "$out/dll" "${core[@]}"; main engine "$use"; LIBRARY="$out/dll" size engine "$out/engine.cs" ;;
    engine-unicode) library "$out/dll-unicode" "$here"/Engine/*.cs; main engine-unicode "JavaScriptRegExp.RegExpUnicode.Use(); $use"; LIBRARY="$out/dll-unicode" size engine-unicode "$out/engine-unicode.cs" ;;
    speed) library "$out/dll-unicode" "$here"/Engine/*.cs; LIBRARY="$out/dll-unicode" size speed "$here/Speed.cs"
      cd "$out/speed/build"; cp app app-0
      for n in 1 2 3; do ORDER=$n INCREMENTAL=3 python3 "$here/../UnityLocal/il2cpp/build.py" "$data/il2cpp" "$out/speed/cpp" . "$arch" > order.log 2>&1; cp app "app-$n"; done ;;
  esac
done
