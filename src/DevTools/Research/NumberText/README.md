# Numbers as text: proof and cost

What a number costs on its way to a text, and whether the text is the one Lua writes. The findings are in
[docs/research/2026-12-24-number-text.md](../../../../docs/research/2026-12-24-number-text.md).

| File | What |
|---|---|
| `Program.cs` | `gen` writes doubles of eight kinds (random bits, ordinary sizes, few decimals, halves, powers of ten and their neighbours, whole numbers around 2^53, results of arithmetic, numbers below 2.2e-308); `texts` writes the lines of `fmt.lua` for them in a Lua 5.2 or 5.5 script; `shortest` the text for C# and JSON; `time` ns and bytes of 17 ways; `count` the same ways under callgrind |
| `fmt.lua` | The texts of one number: `tostring`, `..` on both sides, `%s`, `%.14g`, `%.2f`, `%.0f`, `%g`, `%.3f`, `%6.1f`, `%.17g`, `%e` |
| `real.lua` | The same lines from the real Lua: `lua5.2 real.lua d.bin`, and with Lua 5.5 |
| `build.sh` | The interpreter of the checkout and the harness for .NET 8 and Mono, with `aot` also as NativeAOT code |
| `prove.sh` | Generates, runs all of them and compares |
| `check.sh` | Builds, gets Lua 5.5.1 and runs `prove.sh`: the one command |
| `count.sh` | x86-64 instructions for one conversion of each way (callgrind) |

One command, for a branch that touches the text of numbers or `string.format`; it fails when a text differs:

```sh
mise exec -- src/DevTools/Research/NumberText/check.sh            # 400,000 doubles, a minute
mise exec -- src/DevTools/Research/NumberText/check.sh 4000000 7  # count and seed
```

The steps one by one:

```sh
export WORK=$(mktemp -d)
src/DevTools/Research/NumberText/build.sh new
src/DevTools/Research/NumberText/prove.sh new 4000000 11
src/DevTools/Research/NumberText/count.sh new mono 5.2
```

It needs `lua5.2`, a Lua 5.5 as `lua5.5` or in `LUA55`, Mono, and valgrind for `count.sh`. For the base, build its checkout
with its own `build.sh` under another name, or build the interpreter there and pass `-p:MoonSharpDll`.
