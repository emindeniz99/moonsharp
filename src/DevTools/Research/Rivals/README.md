# Four Lua engines in C#, one program

MoonSharp in three states, Lua-CSharp, Lunil and NovaSharp run the same Lua code and make the same calls between C# and Lua:
as Unity IL2CPP code and on .NET 10. Measured on 2026-12-24.

## Engines

| Column | What | Commit | Lua |
|---|---|---|---|
| `ms-a` | MoonSharp, `next`, today's engine | `aa8f941d` | 5.2 |
| `ms-b` | MoonSharp, `feat/register-vm`, with `ScriptOptions.RegisterVm = true` | `3f9abafb` | 5.2 |
| `ms-b2` | The same branch three hours later, with `next` merged and with work on calls | `99248545` | 5.2 |
| `luacs` | [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) `main`, 0.5.8 and later commits (MIT) | `0fb05ff0`, 2026-11-12 | 5.2 |
| `lunil` | [Lunil](https://github.com/dlqw/Lunil) 0.22.2 (MIT) | `4d225771`, 2026-12-16 | 5.4, its default |
| `nova` | [NovaSharp](https://github.com/wallstop/NovaSharp) 3.0.0 (BSD-3; a fork of MoonSharp) | `04a16ff9`, 2026-12-23 | 5.4, its default |

**`ms-a` is `next` from noon of that day.** Later the same day `perf/write-barriers` took the games to 0.69 of the time with the incremental
collector ([numbers](../../../../docs/research/2026-12-24-collection-length.md#implemented-write-barriers)), and `ms-b2` has that change too. So the 0.44 of
`ms-b2` below is not what the register engine alone gives: against a stack engine with the same change it measured 0.72 in Unity's default mode and
0.65 without the incremental collector (nine games, measured on their own the same day).

None of their code is in this folder.

## Result in one table

Geometric mean of the nine `game_*` programs of [VmLoops/ops.lua](../VmLoops/ops.lua), as a multiple of the time of `ms-a`. Lower is
faster. The last column is `ms-a` measured a second time.

| | `ms-a` | `ms-b` | `ms-b2` | `luacs` | `lunil` | `nova` | `ms-a` again |
|---|---:|---:|---:|---:|---:|---:|---:|
| IL2CPP, incremental collector (Unity's default) | 1.00 | 0.60 | 0.44 | 1.77 | 8.79 (20.13 in a large script) | 4.45 | 1.00 |
| IL2CPP, without it | 1.00 | 0.59 | 0.60 | 2.07 | not run | 6.16 | 1.00 |
| .NET 10, default | 1.00 | 0.82 | 0.81 | 1.18 | 9.69 | 2.50 | 1.01 |
| .NET 10, fixed (`TieredCompilation=0`) | 1.00 | 0.73 | 0.73 | 1.10 | 10.91 (13.46 in a large script) | 2.38 | 1.00 |

## The original MoonSharp (2026-12-25)

How far is this fork from the MoonSharp that most games have? The same programs as IL2CPP code, with Unity's default incremental collector:

| Column | What | Version |
|---|---|---|
| ours | this repository, register engine, as Lua 5.5 and as Lua 5.2 | `71f1f9c8` (`batch/2026-12-25-f`) |
| MoonSharp 2.0.0 | the DLL for `netstandard1.6` of the [NuGet package](https://www.nuget.org/packages/MoonSharp/2.0.0) | 2.0.0 |
| MoonSharp master | [upstream](https://github.com/moonsharp-devs/moonsharp)'s last commit, its sources compiled as Unity compiles a package | `fbd03678`, 2026-10-14 |
| Lua-CSharp | the DLL for `netstandard2.1` of the [NuGet package](https://www.nuget.org/packages/LuaCSharp/0.5.8), its newest version | 0.5.8 |

**In the nine games the original takes 24 times as long as this fork, and Lua-CSharp 4.6 times.** On .NET 10 the original takes 6.9 times as long.

Nanoseconds per step, in brackets the ratio to the first column. Lower is faster. The last column is the first program a second time.

| Game | ours, Lua 5.5 | ours, Lua 5.2 | MoonSharp 2.0.0 | MoonSharp master | Lua-CSharp 0.5.8 | ours, Lua 5.5, again |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 5259 | 5139 (0.98) | 151429 (28.80) | 147388 (28.03) | 26118 (4.97) | 5279 (1.00) |
| `game_vectors` | 775 | 794 (1.02) | 11296 (14.57) | 11063 (14.27) | 3186 (4.11) | 792 (1.02) |
| `game_particles` | 2968 | 3232 (1.09) | 148097 (49.90) | 144952 (48.84) | 16390 (5.52) | 2954 (1.00) |
| `game_path` | 105436 | 104246 (0.99) | 3631362 (34.44) | 3482240 (33.03) | 553294 (5.25) | 106477 (1.01) |
| `game_events` | 496 | 503 (1.01) | 9906 (19.98) | 9715 (19.60) | 1569 (3.16) | 492 (0.99) |
| `game_inventory` | 7973 | 8237 (1.03) | 102933 (12.91) | 97210 (12.19) | 31445 (3.94) | 8184 (1.03) |
| `game_results` | 170 | 162 (0.96) | 4867 (28.71) | 4890 (28.85) | 742 (4.38) | 170 (1.00) |
| `game_behaviour` | 370 | 376 (1.01) | 9070 (24.49) | 8647 (23.35) | 1895 (5.12) | 374 (1.01) |
| `game_parse` | 1796 | 1837 (1.02) | 38290 (21.32) | 38165 (21.25) | 9031 (5.03) | 1805 (1.00) |
| **geometric mean of the ratios** | **1.00** | **1.01** | **24.14** | **23.52** | **4.55** | **1.01** |

| Load | ours, Lua 5.5 | ours, Lua 5.2 | MoonSharp 2.0.0 | MoonSharp master | Lua-CSharp 0.5.8 | ours, Lua 5.5, again |
|---|---:|---:|---:|---:|---:|---:|
| `load_5kb_new` | 774537 | 809706 (1.05) | 911942 (1.18) | 895748 (1.16) | 628655 (0.81) | 788661 (1.02) |

| Call | ours, Lua 5.5 | ours, Lua 5.2 | MoonSharp 2.0.0 | 2.0.0, `Reflection` | MoonSharp master | Lua-CSharp 0.5.8 | ours, Lua 5.5, again |
|---|---:|---:|---:|---:|---:|---:|---:|
| `call_method` | 85.2 | 85.2 (1.00) | 4006 (47.03) | 2908 (34.14) | 3005 (35.28) | 970 (11.39) | 85.2 (1.00) |
| `read_property` | 30.8 | 30.5 (0.99) | 1286 (41.73) | 831 (26.95) | 866 (28.09) | 449 (14.55) | 30.7 (1.00) |
| `write_property` | 38.4 | 39.1 (1.02) | 1581 (41.14) | 1094 (28.48) | 1094 (28.48) | 558 (14.51) | 38.8 (1.01) |
| `call_string` | 91.8 | 91.2 (0.99) | 2546 (27.73) | 1757 (19.14) | 1744 (19.00) | 803 (8.75) | 92.2 (1.00) |
| `call_struct` | 235 | 232 (0.99) | 3057 (13.00) | 2274 (9.67) | 2185 (9.30) | 890 (3.79) | 235 (1.00) |
| `csharp_calls_numbers` | 152 | 162 (1.06) | 1880 (12.38) | 1884 (12.41) | 1847 (12.17) | 486 (3.20) | 153 (1.01) |
| `csharp_calls_object` | 235 | 236 (1.00) | 1172 (4.98) | 1190 (5.06) | 1131 (4.81) | 442 (1.88) | 235 (1.00) |
| `csharp_calls_string` | 156 | 156 (1.00) | 1001 (6.40) | 986 (6.30) | 961 (6.14) | 396 (2.53) | 158 (1.01) |
| `csharp_reads_field` | 22.3 | 22.8 (1.02) | 42.3 (1.90) | 42.1 (1.89) | 42.3 (1.90) | 131 (5.86) | 22.0 (0.99) |
| `csharp_calls_numbers(array)` | - | - | - | - | - | 732 | - |
| **geometric mean of the ratios** | **1.00** | **1.01** | **14.09** | **11.54** | **11.46** | **5.77** | **1.00** |

- **Loading a script is the one thing where the fork is not far ahead**: 1.18 times for 2.0.0, and Lua-CSharp is faster than the fork (0.81).
- **`Reflection`**: 2.0.0 runs C# members through compiled expression trees by default. Its DLL does not notice here that nothing can be compiled, and they are
  interpreted. With `UserData.DefaultAccessMode = InteropAccessMode.Reflection` its calls are faster, so it has a column for them. Which of the
  two it picks in a player that the Unity editor built was not tried. The games use no C# objects.
- **Why 24 here and 6.9 on .NET.** A value of the original is an object (`DynValue`), so nearly each instruction allocates one, and IL2CPP's allocation, collection
  and write barriers cost more than .NET's. In a profile of two games (callgrind, start of the program included) marking objects is the
  largest entry, then clearing memory; the instruction loop itself is 5%. Without any collection (`GC_DONT_GC=1`, one short run) the games still take about
  17 times as long.
- All programs returned the same results from all nine games (`app check`). No engine failed in any of them.
- Lua-CSharp's 4.6 agrees with the table above, where 1.77 beside 0.44 is 4.0; the fork has become faster since.

How: [originals.sh](originals.sh) builds and runs, [src/Host.Original.cs](src/Host.Original.cs) is the program's part for the original, written as its tutorials show
(`UserData.RegisterType`, `Script.Call`). Stripping level Minimal, clang 18.1.3, il2cpp and libil2cpp of Unity 6000.0.85f1. Six rounds in four link orders, each
process on core 1, in a new order each time. A cell is the best of 40 repetitions (calls: 20) and six rounds, then the geometric mean of the four orders. The machine
is a virtual one with four cores of an Intel Xeon at 2.30 GHz whose core had slow phases of 1.6 times, a part of a second long; that is why so many short repetitions.
.NET 10 (SDK 10.0.402): `DOTNET_TieredCompilation=0`, the best of two processes, on the same core:

| .NET 10 | games | calls between C# and Lua |
|---|---:|---:|
| MoonSharp 2.0.0, geometric mean of the ratios to ours, Lua 5.5 | 6.93 | 4.07 |

Not measured: phones, ARM64, Mono, the player without the incremental collector, memory.

```sh
export WORK=/some/folder UNITY=/path/to/6000.0.85f1/Editor/Data   # nothing in WORK may be published
./originals.sh build && CPU=1 ./originals.sh run 6 && python3 originals-table.py $WORK/res
```

The output of every process is in `originals.tar.xz`.

## JavaScript engines without a JIT (2026-12-25)

What would the same games cost in JavaScript? Only engines that also work on iOS, where no program may make machine code: so none with a JIT.

| Column | What | Version |
|---|---|---|
| ours | this repository, register engine, as Lua 5.5, as IL2CPP code | `91789895` (`batch/2026-12-25-g`) |
| Jint | [a JavaScript interpreter in C#](https://github.com/sebastienros/jint), the DLL for `netstandard2.1` of its NuGet package, as IL2CPP code | 4.18.2, with Acornima 1.9.1 |
| QuickJS-ng | [an interpreter in C](https://github.com/quickjs-ng/quickjs), without PuerTS or any other binding | `v0.19.0`, `1be9d97b` |
| Lua | the real one in C, for the reader | 5.5.1 |

**Over the nine games QuickJS-ng is as fast as this fork (0.97), and Jint takes 9.8 times as long.** Real Lua takes half the time (0.47). QuickJS-ng is ahead
where a program makes objects and calls their methods (0.52 to 0.94), and behind in arrays of numbers (1.33), and where a program returns two results (1.80) or
passes a list of arguments on (1.92).

Nanoseconds per step, in brackets the ratio to the first column. Lower is faster. IL2CPP with Unity's default incremental collector.

| Game | ours, Lua 5.5 | Jint 4.18.2 | QuickJS-ng 0.19.0 | Lua 5.5.1, C | ours, again |
|---|---:|---:|---:|---:|---:|
| `game_entities` | 5257 | 45415 (8.64) | 4922 (0.94) | 2754 (0.52) | 5271 (1.00) |
| `game_vectors` | 779 | 4716 (6.05) | 407 (0.52) | 302 (0.39) | 777 (1.00) |
| `game_particles` | 2934 | 50501 (17.21) | 3913 (1.33) | 1793 (0.61) | 2936 (1.00) |
| `game_path` | 102092 | 806416 (7.90) | 84207 (0.82) | 54130 (0.53) | 101507 (0.99) |
| `game_events` | 489 | 9952 (20.34) | 942 (1.92) | 151 (0.31) | 489 (1.00) |
| `game_inventory` | 7679 | 20155 (2.62) | 5051 (0.66) | 4239 (0.55) | 7525 (0.98) |
| `game_results` | 167 | 2675 (16.02) | 300 (1.80) | 71.1 (0.43) | 166 (0.99) |
| `game_behaviour` | 369 | 5693 (15.44) | 242 (0.66) | 165 (0.45) | 368 (1.00) |
| `game_parse` | 1793 | 15947 (8.90) | 1649 (0.92) | 971 (0.54) | 1787 (1.00) |
| **geometric mean of the ratios** | **1.00** | **9.80** | **0.97** | **0.47** | **1.00** |

.NET 10 with `DOTNET_TieredCompilation=0`, the best of five processes:

| Game | ours, .NET 10 | Jint, .NET 10 |
|---|---:|---:|
| `game_entities` | 4959 | 20006 (4.03) |
| `game_vectors` | 613 | 1862 (3.04) |
| `game_particles` | 3864 | 17452 (4.52) |
| `game_path` | 96444 | 438316 (4.54) |
| `game_events` | 469 | 4759 (10.15) |
| `game_inventory` | 5599 | 7450 (1.33) |
| `game_results` | 177 | 1267 (7.16) |
| `game_behaviour` | 355 | 2339 (6.60) |
| `game_parse` | 1171 | 6160 (5.26) |
| **geometric mean of the ratios** | **1.00** | **4.56** |

**Size.** Jint adds 15.6 MB of program and 2.6 MB of metadata to an empty IL2CPP program for x64, MoonSharp 3.9 and 0.7. Both whole: stripping level Minimal keeps an assembly
that the program names. A game that strips more gets less of both. The C hosts are 1.1 MB (QuickJS-ng) and 0.3 MB (Lua) in all, stripped.

[games.js](../VmLoops/games.js) is the JavaScript text. It follows the Lua one line by line, all engines return the same results, and it calls no function of a host. Its head
lists where the languages differ. It is plain ES2015, so that a phone can load the same file in other engines. Three choices were tried the other way
in both engines, the best of three processes each:

| Instead of | | QuickJS-ng | Jint |
|---|---|---:|---:|
| an object for two results | an array, `const [a, b]` | `game_results` 434 for 304 | 3,526 for 2,740 |
| `for (const dir of dirs)`, as `ipairs` | a loop by index | `game_path` 78,139 for 83,631 | 613,550 for 812,266 |
| an object for `dist` | an array | `game_path` 85,209 for 83,631 | 735,250 for 812,266 |

How: [javascript.sh](javascript.sh) builds and runs, with [src/Jint.cs](src/Jint.cs) and [src/Host.C.c](src/Host.C.c), which time as [src/Main.cs](src/Main.cs) does: the host calls each
function once per repetition. The C programs are built with clang 18.1.3 `-O2`, as their makers do or nearly so, IL2CPP's code with Unity's `-O3`. Eight rounds in four link orders, 40
repetitions each, on the machine and in the way of the [section above](#the-original-moonsharp-2026-12-25). Jint has its default options, which set no limits.

Not measured: phones, calls between the host and JavaScript, loading, memory, PuerTS. An engine with a JIT, such as V8 on Android, is another matter.

```sh
export WORK=/some/folder UNITY=/path/to/6000.0.85f1/Editor/Data CPU=1   # nothing in WORK may be published
./javascript.sh build && ./javascript.sh run 8 && ./javascript.sh net 5 && ./javascript.sh size
python3 originals-table.py $WORK/res "ours=ours, Lua 5.5" jint=Jint qjs=QuickJS-ng "lua=Lua 5.5.1, C" "again=ours, again"
```

The output of every process is in `javascript.tar.xz`.

### Other engines without their JIT

[shells.sh](shells.sh) runs the same nine games in the shells that Ubuntu 24.04 packages: V8, JavaScriptCore, SpiderMonkey, QuickJS of 2021, MuJS and
Duktape, beside this repository on .NET 10. [shells.js](shells.js) does the timing and [shells-table.py](shells-table.py) the table; the output of 2026-12-25 is in
`shells.tar.xz`. Results: [the field of JavaScript engines](../../../../docs/research/2026-12-25-javascript-field.md#3-speed-without-a-jit).

## How it was made fair

- **One program.** [src/Main.cs](src/Main.cs) loads `ops.lua` and calls each loop from C#, as a game calls a script each frame. One
  `Host.*.cs` per engine does what the engine's own documentation shows:
  - MoonSharp: `[MoonSharpUserData]` with the source generator, `ToDelegate` for calls from C#.
  - Lua-CSharp: `[LuaObject]` with its source generator and the stack API (`Push`, `CallAsync(index, index)`, `ReadStack`), which its
    README names for calls without an array. Every `ValueTask` completed at once; the program stops if one does not.
  - Lunil: `LuaHost`, `[LuaClrGenerateBinding]` with a registry and allowlists, delegates of the bridge for calls from C#. The loops
    are started with `LuaHost.Execute`, which uses its JIT on .NET. The instruction limit is off.
  - NovaSharp: `LuaEngine`, `[LuaObject]` with its source generator, `LuaFunction.Call`.
- **The same results.** `app check` prints what each loop returns. The nine programs return the same in all engines, with one exception:
  Lunil in its 5.2 mode writes `item1.0` where Lua 5.2 writes `item1`. It therefore runs in 5.4 here, where it returns the same.
- **The same build.** Release builds, no debugger. For IL2CPP all assemblies of an engine are kept (stripping level Minimal), the
  rivals as the `netstandard2.1` DLLs that they ship, MoonSharp from the sources of its Unity package. The compiler flags are Unity's
  for a Release build.
- **The same limits.** 1.5 GB of managed heap on .NET, 8 GB of address space on IL2CPP.
- **Turns.** One process at a time, on core 3, under a lock, in a new order each round. IL2CPP: five rounds, each in four link orders
  ([why](../UnityLocal/README.md#comparing-two-builds)). A cell is the best time of an order, then the geometric mean of the orders.
  .NET: a cell is the best of all processes; the loop first runs for two seconds in pieces, with pauses for .NET's background compiler.
- **Noise.** `ms-a` runs twice in every block. On IL2CPP and with .NET's fixed setting, a block in which the two differed by more than 5% was
  thrown away and repeated. Other programs used cores 0 to 2 while this ran (load 2 to 20), so single times move. The last column shows how
  much a whole table moves.
- **.NET.** Time is the processor time of the thread, with `DOTNET_gcConcurrent=0`, so that the collector's work counts. Two settings:
  - *default*: what a user gets. The process has cores 2 and 3. A first series on core 3 alone was thrown away: the background
    compiler did not finish there (`str_find_pat` in `ms-b`: 1,187 ns, with a second core and a longer warm-up 282 ns). .NET's
    profile-guided compiler gives a process one of several versions of an interpreter's main method, so two runs of one build
    differ by up to 2 times in one loop. No round was thrown away.
  - *fixed*: `DOTNET_TieredCompilation=0`. Every process gets the same code. This is the setting to compare two builds with.

Machine: a virtual machine with 4 cores of an Intel Xeon at 2.10 GHz, 16 GB, Ubuntu 24.04. .NET 10.0.13 (SDK 10.0.402). Unity 6000.0.85f1's
compiler, linker, il2cpp and libil2cpp for Linux x64, clang 18.1.3.

## IL2CPP with the incremental collector

This is Unity's default. The C++ has write barriers. Nanoseconds per step; the lower rows are small loops.

| Program | ms-a | ms-b | ms-b2 | luacs | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_2_ret1` | 202.0 | 89.90 | 45.25 | 405.3 | 750.6 | 203.8 |
| `closure_new` | 328.3 | 318.0 | 277.1 | 468.4 | 908.4 | 332.9 |
| `field_get` | 109.5 | 79.87 | 33.82 | 242.2 | 695.7 | 117.2 |
| `field_set` | 56.29 | 41.26 | 24.06 | 117.8 | 539.2 | 58.65 |
| `array_read` | 88.15 | 55.77 | 24.10 | 167.2 | 591.2 | 93.70 |
| `method_get` | 214.6 | 100.3 | 67.94 | 542.4 | 1136 | 214.9 |
| `method_add` | 256.6 | 115.4 | 72.34 | 516.6 | 1339 | 255.9 |
| `pcall_ok` | 328.4 | 256.6 | 163.2 | 876.7 | 2045 | 324.0 |
| `coro_switch` | 546.7 | 551.1 | 439.4 | 1809 | 1334 | 542.6 |
| `concat_num` | 484.7 | 346.3 | 287.0 | 1572 | 672.9 | 475.5 |
| `concat_float` | 2553 | 2475 | 2414 | 869.5 | 1443 | 2516 |
| `str_format_d` | 546.1 | 523.1 | 464.7 | 1167 | 1247 | 554.5 |
| `tostring_flt` | 2878 | 2813 | 2745 | 970.4 | 1486 | 2874 |
| `tinsert` | 20561 | 16953 | 14849 | 74215 | 146135 | 20245 |
| `tsort_cmp100` | 246257 | 221756 | 125715 | 535750 | 691325 | 246516 |
| `game_entities` | 20879 | 10108 | 7891 | 39420 | 114216 | 20974 |
| `game_vectors` | 2655 | 1329 | 1133 | 5000 | 9735 | 2616 |
| `game_particles` | 14328 | 8873 | 4921 | 23405 | 98134 | 14440 |
| `game_path` | 334047 | 254368 | 167390 | 693365 | 2222906 | 333635 |
| `game_events` | 2046 | 930.9 | 728.5 | 2861 | 7982 | 2083 |
| `game_inventory` | 21964 | 15505 | 12180 | 40790 | 72153 | 22335 |
| `game_results` | 623.2 | 384.9 | 242.3 | 1205 | 3678 | 629.8 |
| `game_behaviour` | 1630 | 746.5 | 565.6 | 3222 | 6663 | 1640 |
| `game_parse` | 7205 | 6823 | 6083 | 10495 | 17427 | 7115 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 0.60 | 0.44 | 1.77 | 4.45 | 1.00 |
| **small loops, geometric mean of the ratio to the first** | 1.00 | 0.74 | 0.51 | 1.81 | 3.17 | 1.01 |

`lunil` was measured in blocks of its own, in one link order, because the programs of the other three orders end with a segmentation
fault at the start (not looked into). Its numbers beside `ms-a` in the same blocks:

| Program | ms-a | lunil | the first again |
|---|---:|---:|---:|
| `call_2_ret1` | 196.1 | 1239 | 205.5 |
| `closure_new` | 366.2 | 22752 | 328.2 |
| `field_get` | 119.0 | 1860 | 117.2 |
| `field_set` | 58.00 | 1471 | 58.30 |
| `array_read` | 93.10 | 498.1 | 87.90 |
| `method_get` | 217.6 | 2324 | 208.1 |
| `method_add` | 259.4 | 2948 | 252.2 |
| `pcall_ok` | 333.1 | 2165 | 320.0 |
| `coro_switch` | 555.6 | 2320 | 537.0 |
| `concat_num` | 489.6 | 21875 | 470.2 |
| `str_format_d` | 529.2 | 12761 | 530.0 |
| `tinsert` | 18260 | 600040 | 18120 |
| `tsort_cmp100` | 249240 | 2628940 | 247560 |
| `game_entities` | 23020 | 479750 | 23263 |
| `game_vectors` | 2481 | 234174 | 2540 |
| `game_particles` | 15587 | 123060 | 15173 |
| `game_path` | 350500 | 14905000 | 351100 |
| `game_events` | 2085 | 12394 | 2064 |
| `game_inventory` | 22083 | 2366220 | 23700 |
| `game_results` | 655.4 | 4525 | 632.2 |
| `game_behaviour` | 1647 | 12974 | 1658 |
| `game_parse` | 6845 | 162655 | 6625 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 20.13 | 1.00 |
| **small loops, geometric mean of the ratio to the first** | 1.00 | 14.28 | 0.97 |

With only the nine programs in the script instead of all 105 loops ([games-only.py](games-only.py)):

| Program | ms-a | lunil | the first again |
|---|---:|---:|---:|
| `game_entities` | 24440 | 317985 | 23915 |
| `game_vectors` | 2742 | 37585 | 2822 |
| `game_particles` | 15403 | 92173 | 16470 |
| `game_path` | 332550 | 3737600 | 411300 |
| `game_events` | 2116 | 12248 | 2126 |
| `game_inventory` | 24620 | 382053 | 21857 |
| `game_results` | 634.4 | 4730 | 619.2 |
| `game_behaviour` | 1668 | 12660 | 1607 |
| `game_parse` | 8360 | 43131 | 6893 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 8.79 | 0.99 |

NovaSharp in Lua 5.2 instead of 5.4, two rounds: 4.51 instead of 4.41 for the games, in the same blocks.

## IL2CPP without the incremental collector

| Program | ms-a | ms-b | ms-b2 | luacs | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_2_ret1` | 61.02 | 40.40 | 42.65 | 258.8 | 500.2 | 61.15 |
| `closure_new` | 155.4 | 139.8 | 129.7 | 285.5 | 721.6 | 153.9 |
| `field_get` | 60.68 | 34.75 | 35.82 | 79.91 | 541.5 | 60.29 |
| `field_set` | 36.48 | 23.17 | 24.27 | 45.88 | 433.8 | 36.80 |
| `array_read` | 43.89 | 24.65 | 25.50 | 47.12 | 442.8 | 43.79 |
| `method_get` | 82.96 | 52.97 | 55.87 | 355.8 | 820.8 | 84.42 |
| `method_add` | 116.1 | 66.49 | 70.37 | 319.6 | 1010 | 116.4 |
| `pcall_ok` | 135.3 | 112.5 | 120.8 | 483.9 | 1431 | 137.4 |
| `coro_switch` | 304.1 | 329.6 | 347.0 | 1188 | 1043 | 303.6 |
| `concat_num` | 390.1 | 318.2 | 288.3 | 1496 | 549.1 | 381.2 |
| `concat_float` | 2471 | 2416 | 2435 | 785.0 | 1294 | 2488 |
| `str_format_d` | 382.8 | 376.0 | 399.0 | 953.2 | 995.6 | 385.5 |
| `tostring_flt` | 2673 | 2663 | 2652 | 809.7 | 1231 | 2709 |
| `tinsert` | 14186 | 11879 | 11999 | 52631 | 99851 | 14292 |
| `tsort_cmp100` | 108789 | 106899 | 99484 | 299034 | 513699 | 108806 |
| `game_entities` | 11798 | 6219 | 6466 | 26406 | 91941 | 11925 |
| `game_vectors` | 1597 | 705.3 | 811.7 | 3721 | 7526 | 1590 |
| `game_particles` | 7513 | 4771 | 4904 | 10153 | 79687 | 7529 |
| `game_path` | 189251 | 138996 | 119713 | 451586 | 1720258 | 189202 |
| `game_events` | 950.0 | 493.5 | 536.9 | 1943 | 6083 | 942.0 |
| `game_inventory` | 17346 | 8365 | 8229 | 27661 | 59784 | 17255 |
| `game_results` | 302.0 | 192.3 | 193.1 | 863.7 | 2763 | 304.0 |
| `game_behaviour` | 780.6 | 400.2 | 412.5 | 2196 | 4991 | 776.5 |
| `game_parse` | 4656 | 4473 | 4435 | 7500 | 12917 | 4662 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 0.59 | 0.60 | 2.07 | 6.16 | 1.00 |
| **small loops, geometric mean of the ratio to the first** | 1.00 | 0.78 | 0.80 | 1.94 | 4.35 | 1.00 |

## .NET 10

The nine programs in a script of their own. Default settings, 8 to 13 processes each:

| Program | ms-a | ms-b | ms-b2 | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|---:|
| `game_entities` | 8619 | 6649 | 6789 | 14050 | 114243 | 25170 | 8480 |
| `game_vectors` | 843.7 | 639.7 | 629.8 | 1270 | 11372 | 2563 | 852.5 |
| `game_particles` | 7387 | 6331 | 6157 | 6397 | 47627 | 20086 | 7433 |
| `game_path` | 158230 | 134363 | 129652 | 174205 | 1754131 | 498720 | 162601 |
| `game_events` | 872.7 | 598.2 | 595.5 | 824.5 | 6922 | 1638 | 845.8 |
| `game_inventory` | 7072 | 5352 | 5244 | 9787 | 85729 | 18068 | 7358 |
| `game_results` | 246.7 | 220.9 | 227.8 | 294.3 | 2702 | 794.8 | 252.9 |
| `game_behaviour` | 670.1 | 558.9 | 530.5 | 872.9 | 7916 | 1327 | 670.0 |
| `game_parse` | 2412 | 2481 | 2465 | 2248 | 11426 | 3887 | 2461 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 0.82 | 0.81 | 1.18 | 9.69 | 2.50 | 1.01 |

`DOTNET_TieredCompilation=0`, four rounds:

| Program | ms-a | ms-b | ms-b2 | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|---:|
| `game_entities` | 10433 | 7200 | 6922 | 15781 | 183699 | 29840 | 10576 |
| `game_vectors` | 1095 | 725.4 | 644.9 | 1540 | 17598 | 3107 | 1095 |
| `game_particles` | 8703 | 6708 | 6455 | 6302 | 56058 | 20559 | 8678 |
| `game_path` | 192633 | 150069 | 135700 | 194815 | 2369680 | 588727 | 190814 |
| `game_events` | 1032 | 697.4 | 634.9 | 927.7 | 9074 | 2090 | 1017 |
| `game_inventory` | 9763 | 6396 | 9930 | 12234 | 135454 | 23118 | 9402 |
| `game_results` | 314.5 | 237.1 | 226.8 | 358.8 | 3387 | 871.7 | 330.3 |
| `game_behaviour` | 832.5 | 545.0 | 537.5 | 1040 | 10946 | 1574 | 823.3 |
| `game_parse` | 3149 | 3132 | 3266 | 2938 | 17787 | 5280 | 3260 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 0.73 | 0.73 | 1.10 | 10.91 | 2.38 | 1.00 |

With the other loops in the script (`ops.lua`), `DOTNET_TieredCompilation=0`, three rounds on core 3 alone:

| Program | ms-a | ms-b | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_2_ret1` | 77.40 | 47.80 | 96.30 | 10.30 | 106.4 | 77.00 |
| `closure_new` | 82.30 | 75.90 | 87.70 | 3467 | 188.1 | 81.30 |
| `field_get` | 56.30 | 35.20 | 67.90 | 67.70 | 112.1 | 56.60 |
| `field_set` | 34.30 | 27.60 | 38.20 | 65.30 | 132.3 | 33.40 |
| `array_read` | 50.50 | 25.90 | 53.50 | 11.60 | 76.90 | 53.10 |
| `method_get` | 95.40 | 64.60 | 151.9 | 1446 | 287.8 | 92.10 |
| `method_add` | 120.3 | 82.50 | 173.7 | 1552 | 368.8 | 118.0 |
| `pcall_ok` | 149.7 | 125.9 | 198.9 | 1271 | 623.5 | 146.6 |
| `coro_switch` | 266.3 | 302.9 | 579.3 | 3053 | 472.2 | 269.0 |
| `concat_num` | 166.2 | 129.4 | 276.9 | 1740 | 117.0 | 166.0 |
| `str_format_d` | 277.3 | 281.6 | 262.9 | 3215 | 697.3 | 273.0 |
| `tinsert` | 10791 | 8663 | 14671 | 172153 | 36268 | 10793 |
| `tsort_cmp100` | 125897 | 131392 | 121604 | 1159818 | 208652 | 121043 |
| `game_entities` | 11285 | 8210 | 16215 | 185508 | 29405 | 11303 |
| `game_vectors` | 1091 | 692.5 | 1591 | 33445 | 3010 | 1111 |
| `game_particles` | 9047 | 6313 | 6359 | 58877 | 19701 | 9173 |
| `game_path` | 191066 | 149903 | 190170 | 3434454 | 578243 | 191381 |
| `game_events` | 1007 | 647.1 | 941.8 | 9171 | 2053 | 995.2 |
| `game_inventory` | 9500 | 6365 | 12063 | 172677 | 23065 | 9404 |
| `game_results` | 309.2 | 233.8 | 349.9 | 3347 | 877.5 | 311.8 |
| `game_behaviour` | 823.4 | 528.8 | 1008 | 11251 | 1585 | 813.6 |
| `game_parse` | 3161 | 3161 | 2885 | 31843 | 5415 | 3196 |
| **game programs, geometric mean of the ratio to the first** | 1.00 | 0.72 | 1.09 | 13.46 | 2.35 | 1.00 |
| **small loops, geometric mean of the ratio to the first** | 1.00 | 0.79 | 1.28 | 4.92 | 2.18 | 0.99 |

## Calls between C# and Lua

Nanoseconds per call, the loop around it included. `call_*`, `read_*` and `write_*` are Lua code that uses a C# object; `csharp_*` is C# that
calls a Lua function or reads a field of a table.

IL2CPP, incremental collector:

| Program | ms-a | ms-b | ms-b2 | luacs | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_method` | 336.5 | 445.6 | 220.3 | 1514 | 860.2 | 336.4 |
| `read_property` | 215.1 | 247.1 | 181.9 | 657.5 | 419.6 | 214.6 |
| `write_property` | 236.5 | 246.8 | 197.0 | 866.8 | 325.0 | 232.6 |
| `call_string` | 296.6 | 380.9 | 216.6 | 1235 | 854.0 | 295.3 |
| `call_struct` | 482.5 | 584.8 | 426.6 | 1347 | 1116 | 479.5 |
| `csharp_calls_numbers` | 322.4 | 370.9 | 212.1 | 825.0 | 837.5 | 320.7 |
| `csharp_calls_object` | 358.1 | 402.6 | 321.8 | 762.0 | 887.7 | 354.7 |
| `csharp_calls_string` | 243.2 | 287.2 | 203.2 | 694.1 | 696.6 | 241.8 |
| `csharp_reads_field` | 33.49 | 36.46 | 31.85 | 189.4 | 65.65 | 33.98 |
| `csharp_calls_numbers(array)` | - | - | - | 1167 | - | - |
| **geometric mean of the ratio to the first** | 1.00 (9) | 1.17 (9) | 0.80 (9) | 3.34 (9) | 2.28 (9) | 1.00 (9) |

`lunil` in blocks of its own:

| Program | ms-a | lunil | the first again |
|---|---:|---:|---:|
| `call_method` | 347.4 | 19629 | 347.3 |
| `read_property` | 223.8 | 4854 | 219.8 |
| `write_property` | 248.6 | 4702 | 240.7 |
| `call_string` | 472.0 | 16825 | 305.4 |
| `call_struct` | 509.5 | 93156 | 484.7 |
| `csharp_calls_numbers` | 337.6 | 24072 | 413.8 |
| `csharp_calls_object` | 366.6 | 79037 | 382.6 |
| `csharp_calls_string` | 246.9 | 21081 | 246.3 |
| `csharp_reads_field` | 40.20 | 159.7 | 42.00 |
| `csharp_calls_numbers(executor)` | - | 3138 | - |
| **geometric mean of the ratio to the first** | 1.00 (9) | 45.20 (9) | 0.97 (9) |

IL2CPP, without the incremental collector:

| Program | ms-a | ms-b | ms-b2 | luacs | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_method` | 178.7 | 281.1 | 180.7 | 1310 | 655.0 | 179.9 |
| `read_property` | 145.9 | 175.6 | 147.1 | 495.0 | 321.4 | 144.6 |
| `write_property` | 160.3 | 187.6 | 155.0 | 732.8 | 256.0 | 160.4 |
| `call_string` | 147.0 | 226.4 | 145.8 | 1026 | 646.2 | 149.5 |
| `call_struct` | 327.3 | 420.1 | 338.9 | 1124 | 892.0 | 328.6 |
| `csharp_calls_numbers` | 173.0 | 183.8 | 174.6 | 546.2 | 617.6 | 174.1 |
| `csharp_calls_object` | 215.2 | 241.2 | 246.1 | 515.5 | 694.1 | 216.8 |
| `csharp_calls_string` | 128.4 | 141.4 | 133.7 | 447.7 | 533.0 | 127.9 |
| `csharp_reads_field` | 37.53 | 36.68 | 31.79 | 183.9 | 63.09 | 35.11 |
| `csharp_calls_numbers(array)` | - | - | - | 747.5 | - | - |
| **geometric mean of the ratio to the first** | 1.00 (9) | 1.21 (9) | 1.00 (9) | 4.13 (9) | 2.85 (9) | 1.00 (9) |

.NET 10, `DOTNET_TieredCompilation=0`, three rounds:

| Program | ms-a | ms-b | ms-b2 | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|---:|
| `call_method` | 151.1 | 137.6 | 144.5 | 209.9 | 5059 | 206.8 | 150.7 |
| `read_property` | 91.20 | 76.10 | 93.10 | 110.5 | 1195 | 71.00 | 89.80 |
| `write_property` | 104.4 | 242.6 | 262.6 | 115.3 | 968.2 | 73.70 | 106.9 |
| `call_string` | 135.8 | 129.8 | 137.0 | 197.5 | 4699 | 210.9 | 131.1 |
| `call_struct` | 234.5 | 233.3 | 245.6 | 242.3 | 17365 | 308.5 | 242.2 |
| `csharp_calls_numbers` | 109.6 | 146.4 | 111.2 | 122.0 | 7510 | 161.3 | 110.9 |
| `csharp_calls_object` | 204.3 | 168.7 | 156.1 | 123.8 | 19578 | 174.4 | 134.1 |
| `csharp_calls_string` | 92.10 | 129.1 | 101.2 | 113.6 | 6366 | 138.6 | 88.90 |
| `csharp_reads_field` | 19.00 | 19.50 | 23.40 | 17.90 | 71.00 | 16.70 | 19.20 |
| `csharp_calls_numbers(array)` | - | - | - | 190.8 | - | - | - |
| `csharp_calls_numbers(executor)` | - | - | - | - | 973.1 | - | - |
| **geometric mean of the ratio to the first** | 1.00 (9) | 1.12 (9) | 1.12 (9) | 1.09 (9) | 29.64 (9) | 1.11 (9) | 0.95 (9) |

.NET 10, default settings, three rounds:

| Program | ms-a | ms-b | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `call_method` | 91.80 | 93.80 | 174.4 | 2552 | 143.4 | 89.40 |
| `read_property` | 49.30 | 50.30 | 96.30 | 715.7 | 61.10 | 50.90 |
| `write_property` | 77.10 | 71.10 | 100.2 | 638.1 | 60.90 | 75.10 |
| `call_string` | 85.40 | 88.00 | 171.8 | 2372 | 168.6 | 82.60 |
| `call_struct` | 130.4 | 139.8 | 185.8 | 11985 | 212.2 | 127.9 |
| `csharp_calls_numbers` | 91.30 | 109.3 | 114.8 | 4174 | 155.1 | 90.20 |
| `csharp_calls_object` | 99.40 | 121.2 | 117.7 | 14334 | 155.6 | 96.20 |
| `csharp_calls_string` | 69.20 | 86.20 | 107.3 | 3454 | 142.2 | 67.70 |
| `csharp_reads_field` | 14.70 | 15.30 | 16.10 | 37.30 | 12.00 | 14.60 |
| `csharp_calls_numbers(array)` | - | - | 314.0 | - | - | - |
| `csharp_calls_numbers(executor)` | - | - | - | 689.5 | - | - |
| **geometric mean of the ratio to the first** | 1.00 (9) | 1.08 (9) | 1.48 (9) | 26.79 (9) | 1.41 (9) | 0.98 (9) |

`csharp_calls_numbers(array)` is the first form in Lua-CSharp's README, with an array of arguments. `csharp_calls_numbers(executor)` is
Lunil's `LuaExecutor` with `LuaValue`s, without its bridge.

What differs between the bindings: Lua-CSharp's `[LuaObject]` is only for classes, so `call_struct` passes an object of a class there.
Lunil and NovaSharp convert the values of a struct as a boxed copy, as MoonSharp does. Lunil 0.22.2's generator writes code that does not
compile for the public fields of a struct (CS0445), so its struct has properties.

## Garbage

Bytes per step on IL2CPP: how much the managed heap grows with the collector off. The collector hands out memory in blocks, so small numbers
are rough.

| Program | ms-a | ms-b | luacs | lunil | nova |
|---|---:|---:|---:|---:|---:|
| `game_entities` | 409.6 | 409.6 | 563.2 | 1434 | 614.4 |
| `game_vectors` | 1126 | 933.9 | 1446 | 2892 | 1388 |
| `game_particles` | 341.3 | 341.3 | 341.3 | 136.5 | 341.3 |
| `game_path` | 81920 | 119808 | 107520 | 256000 | 152576 |
| `game_events` | 0 | 0 | 0 | 0 | 389.1 |
| `game_inventory` | 12698 | 12971 | 11878 | 45670 | 18842 |
| `game_results` | 0 | 0 | 0 | 0 | 290.8 |
| `game_behaviour` | 0 | 0 | 0 | 10 | 0 |
| `game_parse` | 1843 | 1905 | 2806 | 3338 | 1556 |
| `load_5kb_new` | 481280 | 553643 | 47104 | 3866624 | 976213 |
| `load_tiny_new` | 6772 | 8219 | 1065 | 68294 | 5926 |

On .NET, exact:

| Program | ms-a | ms-b | luacs | lunil | nova |
|---|---:|---:|---:|---:|---:|
| `game_entities` | 434.5 | 374.5 | 493.0 | 15809 | 612.5 |
| `game_vectors` | 946.4 | 786.0 | 1267 | 2292 | 1219 |
| `game_particles` | 266.7 | 266.7 | 256.7 | 142.4 | 296.0 |
| `game_path` | 68756 | 100148 | 93830 | 166716 | 124764 |
| `game_events` | 2 | 2 | 3 | 11 | 290.7 |
| `game_inventory` | 10624 | 10912 | 10048 | 18849 | 15312 |
| `game_results` | 0 | 0 | 0 | 5 | 224.2 |
| `game_behaviour` | 5 | 6 | 6 | 24 | 7 |
| `game_parse` | 1368 | 1488 | 2392 | 2242 | 1264 |
| `load_5kb_new` | 384204 | 431260 | 35968 | 2787493 | 861473 |
| `load_tiny_new` | 6352 | 8696 | 864.0 | 51992 | 6496 |

Bytes per call on .NET, exact:

| Program | ms-a | ms-b | luacs | lunil | nova |
|---|---:|---:|---:|---:|---:|
| `call_method` | 0 | 0 | 0 | 3209 | 0 |
| `read_property` | 0 | 0 | 0 | 816.2 | 0 |
| `write_property` | 0 | 0 | 0 | 736.2 | 0 |
| `call_string` | 0 | 0 | 0 | 2616 | 0 |
| `call_struct` | 88 | 88 | 32 | 9279 | 112.0 |
| `csharp_calls_numbers` | 0 | 0 | 0 | 5307 | 0 |
| `csharp_calls_object` | 56 | 56 | 0 | 11652 | 80 |
| `csharp_calls_string` | 0 | 0 | 0 | 5000 | 0 |
| `csharp_reads_field` | 0 | 0 | 0 | 0 | 0 |
| `csharp_calls_numbers(array)` | - | - | 120.0 | - | - |
| `csharp_calls_numbers(executor)` | - | - | - | 472.0 | - |

## Loading and creating

Microseconds. `load_5kb_new` is `load` of a text of 4.9 KB that is new each time; NovaSharp keeps compiled scripts by their text, and a second
load of the same text takes it 6 µs on .NET, 12 on IL2CPP. A state is created with its standard library.

IL2CPP, incremental collector, nanoseconds per `load`:

| Program | ms-a | ms-b | ms-b2 | luacs | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `load_5kb_new` | 1088613 | 1227815 | 1177981 | 656410 | 1741574 | 1100502 |
| `load_tiny_new` | 17322 | 21726 | 19787 | 11721 | 31784 | 17398 |
| **geometric mean of the ratio to the first** | 1.00 | 1.19 | 1.11 | 0.64 | 1.71 | 1.01 |

`lunil` in blocks of its own: 8,763,650 for the first and 222,048 for the second row.

.NET 10, default settings:

| Program | ms-a | ms-b | luacs | lunil | nova | the first again |
|---|---:|---:|---:|---:|---:|---:|
| `load_5kb_new` | 294705 | 327890 | 178103 | 1753552 | 475890 | 302942 |
| `load_tiny_new` | 5166 | 6674 | 2974 | 29877 | 6154 | 5176 |
| **geometric mean of the ratio to the first** | 1.00 | 1.20 | 0.59 | 5.87 | 1.39 | 1.01 |

Garbage of one `load_5kb_new` on .NET: `ms-a` 384 KB, `ms-b` 431 KB, `luacs` 36 KB, `lunil` 2,787 KB, `nova` 861 KB.

A state, best of three processes (`lunil` on IL2CPP: one):

| | `ms-a` | `ms-b` | `luacs` | `lunil` | `nova` |
|---|---:|---:|---:|---:|---:|
| IL2CPP: the first of a process, ms | 11.3 | 12.4 | 4.2 | 56 | 18.5 |
| IL2CPP: the next ones, µs | 87 | 85 | 50 | 773 | 179 |
| IL2CPP: garbage and memory of one, KB | 52 | 53 | 37 | 253 | 80 |
| .NET 10: the first of a process, ms | 80 | 103 | 43 | 491 | 141 |
| .NET 10: the next ones, µs | 50 | 50 | 23 | 254 | 78 |
| .NET 10: garbage and memory of one, KB | 57 | 57 | 31 | 171 | 69 |

## Size

Bytes. *DLLs* is what a Unity project gets, with the packages that they need. *Native code* is the machine code of the engine's own C++ files
(object files, before the linker leaves out what nothing uses). *Program* is the stripped benchmark program with .NET's class library.

| | `ms-a` | `ms-b` | `luacs` | `lunil` | `nova` |
|---|---:|---:|---:|---:|---:|
| DLLs of the engine | 594,432 | 631,296 | 502,272 | 2,789,888 | 840,192 |
| DLLs that it needs from NuGet | 0 | 0 | 66,440 | 1,477,976 | 274,536 |
| Native code (with ZString for `nova`) | 1,316,615 | 1,407,224 | 1,362,733 | 5,298,515 | 2,628,295 |
| Program, stripped | 12,558,040 | 12,947,384 | 11,444,688 | 52,287,720 | 17,088,768 |
| `global-metadata.dat` | 2,218,500 | 2,229,376 | 1,751,664 | 4,806,288 | 2,455,892 |

MoonSharp's program also holds its VS Code debugger, because the build script of this repository adds it. `ms-b2`: not measured.

## Correctness

The cases of [Lua52Differential](../../../MoonSharp.Interpreter.Tests/Lua52Differential) against the output of Lua 5.2.4, on .NET. They come
from this repository, and MoonSharp was corrected with them; for the others they are new. 6,000 cases have a name of their own.

| Engine | Same as Lua 5.2.4 | Another error message | Another result | Process ended or over 20 s |
|---|---:|---:|---:|---:|
| `ms-a`, and `ms-b` with register code | 5,773 (96.2%) | 3 | 224 | 0 |
| `nova`, Lua 5.2 | 5,517 (92.0%) | 161 | 311 | 11 |
| `luacs` | 5,310 (88.5%) | 200 | 489 | 1 |
| `lunil`, Lua 5.2 | 168 (2.8%) | 851 | 4,980 | 0 |
| `lunil`, the count of results without `.0` | 3,492 (58.2%) | 851 | 1,656 | 0 |

- MoonSharp's 224 other results are listed in `known-differences.txt`; most are numbers as text (.NET's shortest text, not `%.14g`).
- NovaSharp ends the process in 7 cases with a .NET exception that `pcall` does not catch (`dofile("")`, `os.time` with month 13, `os.date` with
  NaN, `pcall()` without arguments) and in 4 with `string.rep` of 2^31 or more: without a limit it took 8 GB in ten seconds there.
- Lunil has 5.2 as an option, not as its default. Whole numbers are written as `3.0` there, which alone changes most lines. The second
  row leaves that text out where it is the count of the results.

## Where a rival is faster than `ms-b`

None of the nine programs on IL2CPP, and none of the calls there. From the tables above, and from one series of all 105 loops of `ops.lua` on IL2CPP
(`inc-all` in `results.tar.xz`). *Take* says whether MoonSharp could do the same.

| What | Rival | Rival against `ms-b` | Why | Take |
|---|---|---|---|---|
| `load` of 5 KB, IL2CPP | `luacs` | 656 against 1,228 µs | Its compiler writes the code in one pass, as the reference Lua does, with pooled buffers: 47 KB of garbage. `ms-b` builds a syntax tree, stack code and register code: 554 KB. 13% of its instructions are the collector marking, 10% clearing new memory | Partly: write one kind of code, keep the buffers. One pass is another compiler |
| The same small text again and again | `nova` | 1.5 against 24.8 µs | It keeps compiled scripts by their text | Yes, for `load` of equal text, at the price of memory |
| `tostring(x)` and `..` of a float, IL2CPP | `luacs`, `nova` | `luacs` 970 against 2,813 ns and 870 against 2,475, `nova` 1,486 and 1,443 | `ms-b` formats the number with 15 to 17 digits until it reads back as the same double, reads it back, and cuts and joins texts, so that every runtime prints the same. `luacs` calls .NET's `ToString` once, which gives 15 digits on IL2CPP and up to 17 on .NET | Yes, without giving up the text: digits of short floats by hand, as commit `e1130211` does for Lua 5.5 |
| A new state, IL2CPP | `luacs` | 50 against 85 µs, first 4.2 against 12.4 ms | Its library functions are objects made once for the process and only entered into the tables of a state | Partly |
| Passing a C# object, garbage | `luacs` | 0 against 56 bytes | The generated part of a `[LuaObject]` class is the userdata itself, so there is no wrapper | For partial classes with generated bindings |
| `assert_ok`, `tonumber_str`, IL2CPP | `luacs` | 403 against 444 ns; 414 against 446 | Not looked into; 7 to 9% | |
| `call_2_ret1`, `array_read`, .NET | `lunil` | 10.3 against 47.8 ns; 11.6 against 25.9 | It compiles such functions to IL with `DynamicMethod`. Functions with closures, methods or new tables stay in its interpreter or are slower (`game_*`) | Not on IL2CPP, which has no code generation at run time |
| `game_parse`, .NET | `luacs` | 2,248 against 2,481 ns by default, 2,938 against 3,132 fixed | Not looked into; 9 and 6%. On IL2CPP `ms-b` is ahead, 6,851 against 10,575 | |
| `game_particles`, `str_format_d`, `tsort_cmp100`, .NET fixed | `luacs` | 6,302 against 6,708 ns; 263 against 282; 121,604 against 131,392 | Not looked into; 6 to 7% | |
| `concat_num`, .NET | `nova` | 117 against 129 ns | Not looked into; 10% | |
| `read_property`, `write_property`, .NET fixed | `nova` | 71 against 76 ns; 74 against 243 | `write_property` takes 243 to 263 ns in `ms-b` and `ms-b2` only with `TieredCompilation=0`; by default it takes 71, `nova` 61. Not looked into | |
| `csharp_calls_*`, .NET fixed | `luacs` | 122 against 146 ns; 124 against 169; 114 against 129 | Calls into register code; `ms-b2` takes 111, 156 and 101 | Done in part in `ms-b2` |

### `ms-b` against `ms-a`: what is not the register engine

`ms-b` lacks 22 commits of `next` that touch the library. `ms-b2` has them.

- **Calls from Lua to C# take 25% more instructions in `ms-b` than in `ms-a`, with register code on or off**: 551 and 555 million against 442, for
  the five `call_*`, `read_*` and `write_*` loops, by callgrind. `next` has `9d0f5a70`, "look up no type during a call on IL2CPP". On IL2CPP
  `typeof` is a search in a hash table under a lock.
- **`game_path` makes 97,041 bytes of garbage a step in `ms-b` and 65,649 in `ms-a`** (.NET, 20 steps), again with register code on or off. `next` has `613a69af`,
  which keeps the state of a generic `for` in stack slots. `ms-b2` makes what `ms-a` makes.
- Calls from C# to Lua take 9% (two numbers), 12% (an object) and 17% (a string) more instructions with register code on than with it off, in
  `ms-b`. `ms-b2` has a change for that (`a70a3d40`). `ms-b2`'s garbage per step is that of `ms-a` or less.
- With the incremental collector `ms-b2` is faster than `ms-b` in the games, without it they are the same.

### Why Lua-CSharp's calls are slow on IL2CPP

`LuaValue.Read<T>` compares `typeof(T)` with each type that it knows. The JIT of .NET removes these comparisons. IL2CPP keeps them, and each
`typeof` goes through the hash table and the lock: at least 32% of the instructions of `csharp_calls_numbers` (callgrind, 59 of 183 million).

### Why Lunil is slow here

`LuaHeap.Step`, Lunil's own collector on top of .NET's, takes 75% of the instructions of `game_vectors` on IL2CPP, with the script of 105 loops. Most of it
visits the string constants of the script, once for each closure that is marked. With the nine programs alone the same program is 6 times
faster. This is why the table names both.

## Not run

- MoonSharp's Lua 5.5 (`perf/lua55-loops`).
- Lunil without the incremental collector: 400 MB of C++, half an hour of compiling for a ratio of 20.
- ARM64, phones, Unity's Mono, Windows, macOS.
- `ms-b2`: size, correctness, the small loops on .NET.
- Lunil's hot-reload and game-loop hosts, NovaSharp's sandbox, async functions of Lua-CSharp that wait.

## What stopped a build

- **Lunil, .NET SDK 10.0.402**: its build-time generator targets `net9.0` and references the SDK's Roslyn, which needs .NET 10. It was
  built with `net10.0` in three project files (`Lunil.Build`, `Lunil.Core`, `Lunil.IR`).
- **Lunil, Unity's C# compiler**: does not load its source generator (built for Roslyn 4.8). Its documentation says to generate the file outside
  Unity; that was done.
- **Lunil, clang**: `LuaHostJitStatistics.GetHashCode`, a record with many properties, becomes an expression nested deeper than clang's limit
  of 256 brackets. `-fbracket-depth=1024` was added for it. Unity's driver has no such option in 6000.0.85f1. A higher stripping level may
  remove the method.
- Lua-CSharp and NovaSharp needed nothing.

## Run

The scripts expect the folders below `/home/user/rivals` that [env.sh](env.sh) names: `src` with the three clones, `ms-a` and `ms-b` as
worktrees of this repository, `lib` with the DLLs. Everything that `il2cpp.sh` builds contains Unity's libil2cpp: keep it on your machine.

```sh
./collect.sh                                    # builds the rivals and copies the DLLs; written afterwards from the commands, not run as a whole
cp ../VmLoops/ops.lua ops.lua; python3 games-only.py ops.lua > games.lua
./bnetall.sh                                    # the program for each engine on .NET, into out/net
./queue.sh ms-a:inc ms-b:inc luacs:inc nova:inc # as IL2CPP code, into out/il2cpp; 2 to 3 minutes each with two compilers
./il2cpp-rounds.sh OUT 5 inc "ms-a ms-b,REGISTER_VM=1 luacs nova" games $PWD/ops.lua game_ 3 0.3
./il2cpp-rounds.sh OUT 5 inc "ms-a ms-b,REGISTER_VM=1 luacs nova" calls 7
KEEP=1 ./net-rounds.sh OUT 7 "ms-a ms-b,REGISTER_VM=1 luacs lunil nova" games $PWD/ops.lua game_ 9 0.3
python3 table.py OUT "ms-a ms-b luacs nova"     # add median, or bytes for runs with BYTES=1
./count.sh ms-b $PWD/more.lua load_5kb_new 0.3 REGISTER_VM=1   # instructions, by callgrind
./conformance.sh nova LUA=52
```

`results.tar.xz` has the output of every process that a table is made from: one folder per table, `<column>.<round><link order>`.
