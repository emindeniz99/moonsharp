#!/usr/bin/env bash
# types.sh UNITY_DATA DLL ANALYZER OUT: compiles Components against the engine DLLs of an editor and JsEngine.dll, and writes the types for TypeScript into OUT/unity.d.ts.
# check.sh compares them with ../Interop/Tests/types/unity.d.ts, which tsc checks; copy it there after a change.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; U="$1"; mkdir -p "$4"
dotnet "$U/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -target:library -langversion:9.0 -optimize+ -warnaserror+ -define:UNITY_5_3_OR_NEWER "-define:JS_EXPORT_TYPES;JSENGINE_PHYSICS;JSENGINE_PHYSICS2D" \
  "-r:$U/NetStandard/ref/2.1.0/netstandard.dll" $(find "$U/NetStandard/compat/2.1.0/shims" -name '*.dll' | sed 's/^/-r:/') $(find "$U/Managed/UnityEngine" -name 'UnityEngine*.dll' | sed 's/^/-r:/') \
  "-r:$2" "-analyzer:$3" "-out:$4/JsEngine.Unity.dll" "-generatedfilesout:$4" "$here"/Components/*.cs | { grep -v '^info JSX003' || true; }
python3 -I - "$(find "$4" -name JsExports.g.cs)" "$4/unity.d.ts" <<'P'
import json, re, sys
text = re.search(r'public const string TypeScript = (".*");', open(sys.argv[1]).read()).group(1)
open(sys.argv[2], 'w').write('// Written by JsEngine.Generator for Unity/Components; Unity/types.sh makes it anew.\n' + json.loads(text))
P
