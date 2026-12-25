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

## Result

The numbers of 2026-12-25, with today's engine, Lua 5.5 in both libraries and Unity's collector in both settings:
[PageNumbers](../PageNumbers/results-2026-12-25.md), which builds and runs `Bench.cs` as well. Those of the day before, with MoonSharp's stack engine and
Lua 5.2, are in the history of this file.

- **Compare columns, not tables of different days.** The machine changes its speed by up to a third.
- LuaJIT's compiler leaves out work whose result nothing reads, so 1.4 ns for `game_vectors` is not the cost of that work.
  docs/choosing.md leaves that program out of its LuaJIT range.
- MoonSharp's bytes are a `UserData` for each object from C#, and for a struct its box as well. The first
  version of this program collected before every round. New objects then filled holes in old blocks, the heap grew less, and it
  showed 44 bytes for the 64 of a `UserData`.
- xLua-NG makes a C# string for a Lua string that reaches C#, unless it is short and came before. Structs and objects stay in Lua's own memory,
  which the byte columns do not count.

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
