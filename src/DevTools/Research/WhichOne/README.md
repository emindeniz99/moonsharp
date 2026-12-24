# MoonSharp and xLua-NG on one machine

The program behind the speed and garbage rows of [docs/choosing.md](../../../../docs/choosing.md). `Bench.cs` runs in both
libraries, each compiled as a Unity IL2CPP player compiles it, without an editor or a licence:

- the nine `game_*` programs of [VmLoops/ops.lua](../VmLoops/ops.lua), 15 repetitions at twice their size, the best counts;
- calls between C# and Lua, 15 rounds of 20,000, the best counts, the loop included. Types and delegates have generated
  bindings in both;
- the bytes that the managed heap grows by per call while the collector is off. IL2CPP's collector rounds each object up to
  one of its sizes.

## Run

`U` is `Editor/Data` of the 6000.0.85f1 image ([UnityLocal](../UnityLocal/README.md) says how to get it), `X` a checkout of
xLua-NG with a library built by `build/make_linux_lua55.sh`.

```sh
export BENCH_OPS=$PWD/src/DevTools/Research/VmLoops/ops.lua
tools/upm/stage-local-package.sh
src/DevTools/Research/UnityLocal/unity-il2cpp.sh "$U" /tmp/which-ms src/DevTools/Research/WhichOne/Bench.cs
python3 "$X/Test/UnityMatrix/il2cpp_linux.py" --unity-data "$U" --unity-version 6000.0.85f1 --output /tmp/which-xl \
  --plugin "$X/build/plugin_lua55/Plugins/x86_64/libxlua.so" --main src/DevTools/Research/WhichOne/Bench.cs
```

Each builds in 2 to 3 minutes with four jobs and runs once. To repeat a run, start `build/app` in the output folder; xLua-NG's
script prints the command. For LuaJIT put its `libxlua.so` (`build/make_linux64_luajit.sh`) and `libxlua_host.so` into one
folder and name it in `LD_LIBRARY_PATH`. `BENCH_LUA="jit.off()"` turns its compiler off.

## Result, 2026-12-24

MoonSharp `155419a`, xLua-NG `97445951`, both built with Unity 6000.0.85f1's tools, stripping Minimal, clang 18, on a shared
virtual machine (Xeon, 2.3 GHz, Linux x64). 25 runs of each in turn, on one core. A cell is the median of the 25.

Nanoseconds per step:

| Program | MoonSharp | xLua-NG, Lua 5.5.1 | LuaJIT | LuaJIT, compiler off |
|---|---:|---:|---:|---:|
| `game_entities` | 7,965 | 2,550 | 243 | 1,779 |
| `game_vectors` | 1,321 | 349 | 1.3 | 186 |
| `game_particles` | 5,639 | 1,727 | 136 | 1,300 |
| `game_path` | 185,355 | 52,995 | 21,500 | 30,158 |
| `game_events` | 683 | 153 | 7.6 | 87.1 |
| `game_inventory` | 13,448 | 4,858 | 1,785 | 2,385 |
| `game_results` | 226 | 74.6 | 3.9 | 30.6 |
| `game_behaviour` | 593 | 174 | 65.2 | 109 |
| `game_parse` | 4,023 | 1,029 | 512 | 548 |

LuaJIT's compiler leaves out work whose result nothing reads, so 1.3 ns for `game_vectors` is not the cost of that work.
docs/choosing.md leaves that program out of its LuaJIT range.

Calls, against Lua 5.5.1:

| Call | MoonSharp, ns | xLua-NG, ns | MoonSharp, bytes | xLua-NG, bytes |
|---|---:|---:|---:|---:|
| `call_method` | 203 | 59.7 | 0 | 0 |
| `read_property` | 214 | 68.0 | 36 | 0 |
| `write_property` | 142 | 56.5 | 26 | 0 |
| `call_string` | 158 | 129 | 0 | 64 |
| `call_struct` | 648 | 146 | 109 | 0 |
| `csharp_calls_numbers` | 243 | 37.6 | 0 | 0 |
| `csharp_calls_object` | 892 | 66.2 | 44 | 0 |
| `csharp_calls_string` | 195 | 93.9 | 0 | 64 |
| `csharp_reads_field` | 21.0 | 48.7 | 0 | 0 |

- MoonSharp's three `csharp_calls_*` rows are from a second run of 25, with `2464ffe`. In the first one `Bench.cs` did not
  list its delegate types, so they had no generated bindings: 309, 904 and 209 ns. xLua-NG's calls differed by at most 3%
  between the two runs, although the machine compiled something else during part of the second.
- `write_property` in MoonSharp allocates a `DynValue` for the number (.NET 8 counts 32 bytes), except for small whole numbers,
  which are cached. A benchmark that writes a constant shows 0.
- xLua-NG makes a C# string for each Lua string that reaches C#. Structs and objects stay in Lua's own memory, which the
  byte columns do not count.

## Generated bindings against reflection

[Bindings.cs](Bindings.cs), built and run in the same way (name it in place of `Bench.cs`), calls the same members of a type
with generated bindings and of one without. 25 runs of each library in turn, the median, nanoseconds:

| Step | MoonSharp, generated | reflection | ratio | xLua-NG, generated | reflection | ratio |
|---|---:|---:|---:|---:|---:|---:|
| `static_method` | 113 | 604 | 5.3 | 19.5 | 216 | 11.1 |
| `two_ints` | 211 | 1,342 | 6.4 | 63.0 | 718 | 11.4 |
| `string_method` | 161 | 511 | 3.2 | 122 | 665 | 5.5 |
| `read_property` | 209 | 712 | 3.4 | 70.5 | 604 | 8.6 |
| `write_property` | 161 | 644 | 4.0 | 59.2 | 614 | 10.4 |

MoonSharp `759adf3`, xLua-NG as in "Result".

**Not measured:** ARM, phones, Windows, macOS, Unity's Mono, LuaJIT on ARM, reflection bindings, Lua's own garbage collector.
