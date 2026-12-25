#!/usr/bin/env bash
# mono.sh: builds the host for netstandard2.1 in a copy and runs check.sh with Mono, whose class library is another one than that of .NET. SEEDS=1 is enough.
# Mono 6.8 of Debian has the indexer of ReadOnlySpan without the modifier that netstandard2.1 and the class libraries of Unity have (Unity/Members/README.md): so the
# reference to it in the copy's DLLs loses it too, and the code is the same. Known: line "near" of numbers.js, and the sine and cosine of 4503599627370497.5 in known-math.js, where Mono 6.8 gives other digits.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; copy="$(mktemp -d)"; trap 'rm -rf "$copy"' EXIT
cd "$here/../.."; tar -c --exclude=bin --exclude=obj --exclude=out JsEngine JavaScriptOnRegisters/Parsing JavaScriptRegExp/Engine | tar -x -C "$copy"
cd "$copy/JsEngine"; sed -i "s|net10.0|netstandard2.1|" Host/Host.csproj; dotnet build Host -c Release -o out -v q -nologo -clp:"ErrorsOnly;NoSummary"
python3 - out/JsEngine.dll out/app.dll <<'P'
import re, sys
for path in sys.argv[1:]:
    data = open(path, "rb").read()
    # A signature: its length, an instance method with one parameter, modreq(a type) !0&, int.
    data, count = re.subn(rb"(?s)([\x08\x09])\x20\x01\x1f(.{1,2}?)\x10\x13\x00\x08", lambda m: bytes([6]) + b"\x20\x01\x10\x13\x00\x08" + bytes(1 + len(m[2])) if m[1][0] == 7 + len(m[2]) else m[0], data)
    open(path, "wb").write(data)
    print(path, count, "references to the indexer of ReadOnlySpan changed")
P
LC_ALL=C.UTF-8 "$here/check.sh" mono "$copy/JsEngine/out/app.dll"
