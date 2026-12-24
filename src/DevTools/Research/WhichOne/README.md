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

MoonSharp `a92c9969`, xLua-NG `dcca5e2a`, both built with Unity 6000.0.85f1's tools, stripping Minimal, clang 18, on a shared
virtual machine (Xeon, 2.1 GHz, Linux x64). 25 runs of each in turn, on one core, while other programs used the other three. A
cell is the best of the 25. MoonSharp's medians are 3 to 7% higher, for `csharp_reads_field` 20%.

Nanoseconds per step:

| Program | MoonSharp | xLua-NG, Lua 5.5.1 | LuaJIT | LuaJIT, compiler off |
|---|---:|---:|---:|---:|
| `game_entities` | 10,754 | 3,247 | 310 | 2,325 |
| `game_vectors` | 1,543 | 464 | 1.6 | 243 |
| `game_particles` | 6,960 | 2,181 | 168 | 1,657 |
| `game_path` | 229,562 | 69,778 | 24,222 | 38,498 |
| `game_events` | 912 | 197 | 9.6 | 111 |
| `game_inventory` | 16,196 | 6,554 | 2,275 | 3,161 |
| `game_results` | 282 | 98.5 | 5.0 | 40.1 |
| `game_behaviour` | 754 | 223 | 77.2 | 141 |
| `game_parse` | 5,238 | 1,370 | 659 | 720 |

All of this is without the incremental collector, which Unity has on by default. With it MoonSharp's programs take about 1.75 times as
long ([the price of write barriers](../../../../docs/research/2026-12-24-collection-length.md#the-price-of-write-barriers)). xLua-NG runs
Lua in native code, which has no such barriers; it was not measured in that mode.

LuaJIT's compiler leaves out work whose result nothing reads, so 1.6 ns for `game_vectors` is not the cost of that work.
docs/choosing.md leaves that program out of its LuaJIT range.

Calls, against Lua 5.5.1:

| Call | MoonSharp, ns | xLua-NG, ns | MoonSharp, bytes | xLua-NG, bytes |
|---|---:|---:|---:|---:|
| `call_method` | 266 | 73.1 | 0 | 0 |
| `read_property` | 173 | 70.4 | 0 | 0 |
| `write_property` | 176 | 66.3 | 0 | 0 |
| `call_string` | 213 | 167 | 0 | 64 |
| `call_struct` | 369 | 192 | 96 | 0 |
| `csharp_calls_numbers` | 163 | 55.0 | 0 | 0 |
| `csharp_calls_object` | 192 | 96.0 | 64 | 0 |
| `csharp_calls_string` | 118 | 137 | 0 | 64 |
| `csharp_reads_field` | 30.7 | 82.4 | 0 | 0 |

- **Compare the columns, not this table with an older one.** On the morning of the same day the machine was faster: the medians
  of the LuaJIT column are 1.34 times what they were then, those of MoonSharp's programs 1.31 times.
- Against xLua-NG, MoonSharp's calls got faster since that morning (`155419a`, `2464ffe`): a Lua function with two numbers took
  6.5 times as long and takes 3.0 now, one with an object 13.5 and 2.0, a struct there and back 4.4 and 1.9.
  [What was cut](../../../../docs/research/2026-12-24-host-calls.md).
- MoonSharp's bytes are a `UserData` for each object from C#, and for a struct its box as well. The first
  version of this program collected before every round. New objects then filled holes in old blocks, the heap grew less, and it
  showed 44 bytes for the 64 of a `UserData`.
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

MoonSharp `759adf3`, xLua-NG `97445951`, in the morning of 2026-12-24. Not run again since.

**Not measured:** ARM, phones, Windows, macOS, Unity's Mono, LuaJIT on ARM, reflection bindings, Lua's own garbage collector.
