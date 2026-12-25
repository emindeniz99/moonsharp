#!/usr/bin/env python3
"""record-results.py FOLDER: writes StackEngineResults.Recorded.cs of the unit tests from the files that the tests left in FOLDER.

    mkdir /tmp/results
    cd src/TestRunners/DotNetCoreTestRunner/bin/Release/net10.0
    MOONSHARP_TEST_LUA=5.5 MOONSHARP_RECORD_RESULTS=/tmp/results dotnet DotNetCoreTestRunner.dll /unit
    MOONSHARP_TEST_LUA=5.2 MOONSHARP_RECORD_RESULTS=/tmp/results dotnet DotNetCoreTestRunner.dll /unit
    python3 src/DevTools/record-results.py /tmp/results      # from the root of the repository

With that variable the tests that use StackEngineResults check nothing, so run them once more without it.
"""
import sys
from pathlib import Path

parts = []

for path in sorted(Path(sys.argv[1]).glob("* Lua5?.txt")):
    test, version = path.stem.rsplit(" ", 1)
    texts = []

    for v in ("Lua52", "Lua55"):
        file = path.with_name("%s %s.txt" % (test, v))
        texts.append(file.read_text(encoding="utf-8").replace('"%s %s"' % (test, v), '"%s"' % test, 1) if file.exists() else v)

    # The same in both languages: once, with the name of the test alone.
    if texts[0] != texts[1]:
        parts.append(path.read_text(encoding="utf-8"))
    elif version == "Lua52":
        parts.append(texts[0])

target = Path(__file__).resolve().parents[1] / "MoonSharp.Interpreter.Tests/EndToEnd/StackEngineResults.Recorded.cs"
target.write_text("""using System.Collections.Generic;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// Written by src/DevTools/record-results.py. For each test which text each of its cases gave, and the texts.
	internal static partial class StackEngineResults
	{
		static readonly Dictionary<string, string[]> s_Recorded = new Dictionary<string, string[]>
		{
""" + "".join(parts) + "\t\t};\n\t}\n}\n", encoding="utf-8")
print("%d recordings, %d bytes" % (len(parts), target.stat().st_size))
