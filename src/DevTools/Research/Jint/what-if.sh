#!/usr/bin/env bash
# what-if.sh: what three changes of Jint would win, tried in the C++ that il2cpp wrote from its released DLL. Needs WORK and UNITY, and
# WORK/out-jint of ../Rivals/javascript.sh build. Makes bin/{jintA,jintAB,jintABC}: A GetArrayDataReference without a search for a type,
# B no write barrier for the current syntax element, C IsSuspended is false (right only for scripts without yield and await).
. "$(cd "$(dirname "$0")" && pwd)/../Rivals/originals.sh"
previous=out-jint
for step in A AB ABC; do
  rm -rf "out-jint$step"; cp -r "$previous" "out-jint$step"; previous="out-jint$step"
  python3 - "$previous" "${step: -1}" <<'P'
import glob, re, sys
rules = {
    "A": (r"(RuntimeObject\*\* MemoryMarshalPolyfills_GetArrayDataReference_TisRuntimeObject_m\w+_gshared \([^)]*\) \n\{\n)",
          r"\1\tif (___0_array != NULL) return (RuntimeObject**)___0_array->m_Items;\n"),
    "B": (r"[ \t]*Il2CppCodeGenWriteBarrier\(\(void\*\*\)\(&\w+->____lastSyntaxElement\), [^;]*;\n", ""),
    "C": (r"(bool EvaluationContext_IsSuspended_m\w+ \([^)]*\)\s*\n\{\n)", r"\1\treturn false;\n"),
}
count = 0
for f in glob.glob(sys.argv[1] + "/cpp/*.cpp"):
    text = open(f, encoding="utf-8-sig", errors="surrogateescape").read()
    text, n = re.subn(*rules[sys.argv[2]], text)
    if n:
        open(f, "w", encoding="utf-8-sig", errors="surrogateescape").write(text)
        count += n
print(sys.argv[2], count, "places")
sys.exit(count == 0)
P
  orders "jint$step" "$previous"
done
