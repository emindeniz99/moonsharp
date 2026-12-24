# Lua 5.5 mode against Lua 5.5.1

Tools behind [docs/research/2026-12-24-lua-5.5.md](../../../../docs/research/2026-12-24-lua-5.5.md).
They need a `lua` 5.5.1 built from `lua-5.5.1.tar.gz` of <https://www.lua.org/ftp/>, checked against the SHA-256
published there.

| File | What it does |
|---|---|
| `number-cases.txt` | One chunk per line, grouped by `# title` lines: integers and operators, conversions, comparisons, `for` loops, table keys |
| `expected.lua` | Run by Lua 5.5.1 on the cases: the results of each chunk as `tostring` gives them, or its error |
| `number-tests.py` | Writes `src/MoonSharp.Interpreter.Tests/EndToEnd/Lua55NumberTests.cs` from the cases and the expected lines: one test per group |

```sh
cd src/DevTools/Research/Lua55
lua expected.lua number-cases.txt > /tmp/expected.txt
python3 number-tests.py number-cases.txt /tmp/expected.txt ../../../MoonSharp.Interpreter.Tests/EndToEnd/Lua55NumberTests.cs
```

A case whose expected line is not what the fork gives is a bug of the fork or a documented difference; the
expected line is never edited by hand.

The existing tools take the mode from the environment: `LUA_VERSION=5.5` for `Lua52/msrun` and for
`VmLoops` (`count.sh`, `ab.sh`).
