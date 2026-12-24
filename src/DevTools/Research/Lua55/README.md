# Lua 5.5 mode against Lua 5.5.1

Tools behind [docs/research/2026-12-24-lua-5.5.md](../../../../docs/research/2026-12-24-lua-5.5.md).
They need a `lua` 5.5.1 built from `lua-5.5.1.tar.gz` of <https://www.lua.org/ftp/>, checked against the SHA-256
published there.

| File | What it does |
|---|---|
| `number-cases.txt` | One chunk per line, grouped by `# title` lines: integers and operators, conversions, comparisons, `for` loops, table keys |
| `library-cases.txt` | The same for the library: `string`, `utf8`, `table`, the basic functions, `math`, `coroutine`, `os`. Only chunks whose result is the same here and in Lua 5.5.1; the note lists what was left out and why |
| `close-cases.txt` | The same for `<const>`, `<close>`, `coroutine.close` and the read-only loop variables |
| `syntax-cases.txt` | The same for `global`, named varargs, the label rule and the metamethod rules of 5.3 and 5.4 |
| `official-suite.md` | The official test suite of Lua 5.5.1 file by file: what passes, where the others stop and why, and how it was run |
| `expected.lua` | Run by Lua 5.5.1 on the cases: the results of each chunk as `tostring` gives them, or its error |
| `number-tests.py` | Writes a test class (`Lua55NumberTests.cs`, `Lua55LibraryTests.cs`, `Lua55CloseTests.cs`, `Lua55SyntaxTests.cs` in `src/MoonSharp.Interpreter.Tests/EndToEnd`) from a case file and its expected lines: one test per group |

```sh
cd src/DevTools/Research/Lua55
lua expected.lua number-cases.txt > /tmp/expected.txt
python3 number-tests.py number-cases.txt /tmp/expected.txt ../../../MoonSharp.Interpreter.Tests/EndToEnd/Lua55NumberTests.cs
lua expected.lua library-cases.txt > /tmp/expected.txt
python3 number-tests.py library-cases.txt /tmp/expected.txt ../../../MoonSharp.Interpreter.Tests/EndToEnd/Lua55LibraryTests.cs Lua55LibraryTests
lua expected.lua close-cases.txt > /tmp/expected.txt
python3 number-tests.py close-cases.txt /tmp/expected.txt ../../../MoonSharp.Interpreter.Tests/EndToEnd/Lua55CloseTests.cs Lua55CloseTests
lua expected.lua syntax-cases.txt > /tmp/expected.txt
python3 number-tests.py syntax-cases.txt /tmp/expected.txt ../../../MoonSharp.Interpreter.Tests/EndToEnd/Lua55SyntaxTests.cs Lua55SyntaxTests
```

A case whose expected line is not what the fork gives is a bug of the fork or a documented difference; the
expected line is never edited by hand.

The existing tools take the mode from the environment: `LUA_VERSION=5.5` for `Lua52/msrun` and for
`VmLoops` (`count.sh`, `ab.sh`). `msrun` also reads `LUA_LOCATIONS=1` (positions as `chunk:line:`),
`MS_STACK=1` (the Lua calls of an error) and `MS_BYTES=1` (the source one byte into each char).
