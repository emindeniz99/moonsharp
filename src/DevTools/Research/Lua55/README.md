# Lua 5.5 mode against Lua 5.5.1

Tools behind [docs/research/2026-12-24-lua-5.5.md](../../../../docs/research/2026-12-24-lua-5.5.md).
They need a `lua` 5.5.1 built from `lua-5.5.1.tar.gz` of <https://www.lua.org/ftp/>, checked against the SHA-256
published there.

| File | What it does |
|---|---|
| `number-cases.txt` | One chunk per line, grouped by `# title` lines: integers and operators, conversions, comparisons, `for` loops, table keys |
| `library-cases.txt` | The same for the library: `string`, `utf8`, `table`, the basic functions, `math`, `coroutine`, `os`. Only chunks whose result is the same here and in Lua 5.5.1; the note lists what was left out and why. `utf8` only on ASCII: the fork reads text where Lua reads bytes, and `Lua55_Utf8ReadsText` in `Lua55HostTests.cs` has the rest |
| `close-cases.txt` | The same for `<const>`, `<close>`, `coroutine.close` and the read-only loop variables |
| `syntax-cases.txt` | The same for `global`, named varargs, the label rule and the metamethod rules of 5.3 and 5.4 |
| `official-suite.md` | The official test suite of Lua 5.5.1 file by file: what passes, where the others stop and why, and how it was run |
| `generate.py` | `generate.py <count> [seed]` writes small random programs in the form of the case files, for a comparison of the two engines on thousands of them |
| `expected.lua` | Run by Lua 5.5.1 on the cases: the results of each chunk as `tostring` gives them, or its error |
| `programs/patterns.py SEED COUNT` | One Lua program of random patterns, broken ones too, on random texts, through `find`, `match`, `gmatch`, `gsub`, `sub` and `byte` as a game calls them. It runs in Lua 5.2 and later and in MoonSharp; the outputs have to be the same |
| `programs/numbers.py SEED COUNT [kind,...]` | Random programs around the limits of integers and floats: `mixed` (one of each, next to each other), `expr`, `cond`, `loops`, `keys`, `maths`, `texts`, `steps`; the library: `pack`, `utf`, `tables`, `strs`, `coros`; the syntax: `close`, `names`. The same value is a constant, a local, an upvalue, a field or an argument |
| `programs/library.py SEED COUNT`, `programs/library.lua`, `programs/compare_library.py` | Random calls of the whole library with arguments near the edges: integers around 2^31, 2^32 and 2^63, floats with and without an integer value, numerals as strings, tables with metamethods. Left are the differences of docs/lua-differences.md, `os.date` of two moments, and wording |
| `programs/run/`, `programs/harness.lua` | Run the programs in Lua 5.5 mode: as usual, without fused instructions, in a coroutine that yields every seven instructions, and after the host stopped the same program in the middle. `lua harness.lua FILE` runs them on Lua 5.5.1 |
| `programs/compare.py` | Compares the two outputs and groups the differences. What is left are the differences of docs/lua-differences.md; `#t` of a table with holes is another border |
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

```sh
cd src/DevTools/Research/Lua55/programs
python3 numbers.py 1 1000 expr,cond,loops,maths,steps > /tmp/n.txt
lua harness.lua /tmp/n.txt > /tmp/n.lua
dotnet run -c Release -f net8.0 --project run -- harness.lua /tmp/n.txt /tmp/n.ms
python3 compare.py /tmp/n.lua /tmp/n.ms /tmp/n.txt
```

`programs/against-lua.sh [SEED] [COUNT] [KINDS]` does the same from nothing: it downloads the source of Lua 5.5.1,
checks its hash, compiles it and compares. CI runs it with seed 1 (`devtools-build` in `ci.yml`), with the kinds
in which the fork and Lua agree on every program; the head of the script says what the other kinds meet.

```sh
cd src/DevTools/Research/Lua55/programs
python3 library.py 1 10000 > /tmp/l.txt
lua library.lua /tmp/l.txt < /dev/null > /tmp/l.lua.txt
LUA_LOCATIONS=1 LUA_VERSION=5.5 dotnet msrun.dll library.lua /tmp/l.txt < /dev/null > /tmp/l.fork.txt
python3 compare_library.py /tmp/l.txt /tmp/l.lua.txt /tmp/l.fork.txt
```

A case whose expected line is not what the fork gives is a bug of the fork or a documented difference; the
expected line is never edited by hand.

The generated programs are compared in `loose` mode, which leaves out the position and the variable name of
a message, addresses and the sign of a NaN:

```sh
python3 generate.py 6000 1 > /tmp/r1.txt
lua expected.lua /tmp/r1.txt loose > /tmp/r1.lua.txt
LUA_VERSION=5.5 dotnet msrun.dll expected.lua /tmp/r1.txt loose > /tmp/r1.fork.txt
diff /tmp/r1.lua.txt /tmp/r1.fork.txt
```

The existing tools take the mode from the environment: `LUA_VERSION=5.5` for `Lua52/msrun` and for
`VmLoops` (`count.sh`, `ab.sh`). `msrun` also reads `LUA_LOCATIONS=1` (positions as `chunk:line:`),
`MS_STACK=1` (the Lua calls of an error) and `MS_BYTES=1` (the source one byte into each char).
