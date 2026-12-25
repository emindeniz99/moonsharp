# Our engines and the originals on a phone

Measured on 2026-12-25 on one phone, a Moto G Play (2024, Snapdragon 680, Android 14), with apps from Unity 6000.3.27f2: ARM64 only, IL2CPP,
release, stripping level High, incremental collector on. An AI agent built and ran them; another wrote this page from its report. "X" is
[xLua-NG](https://github.com/emindeniz99/xlua-ng), the native sibling.

| Name here | Version | Lua |
|---|---|---|
| MoonSharp | this repository at `3f8e8c10`, register engine | 5.5 |
| MoonSharp 2.0.0 | the DLL of the NuGet package, kept whole by a `link.xml` | 5.2 |
| xLua-NG, default and minimal | `b75ae0e1`; "minimal" is its smallest preset | 5.5.1 |
| Tencent xLua | the commit `59bf426` that xLua-NG started from, with the library that Tencent ships and its generated code | 5.3 |
| Lua-CSharp | 0.5.8 from NuGet, with the packages it needs | 5.2 |

## Speed

Nanoseconds for one operation, lower is faster. The nine programs are the `game_*` of
[VmLoops/ops.lua](../../src/DevTools/Research/VmLoops/ops.lua), the same text for every engine, and every engine gave the right results. A cell is
the mean of the medians of two runs, the second in the reverse order; the two were mostly within 10%, 19% apart at worst.

| | MoonSharp | MoonSharp 2.0.0 | xLua-NG default | xLua-NG minimal | Tencent xLua | Lua-CSharp |
|---|---:|---:|---:|---:|---:|---:|
| `game_entities` | 26,696 | 678,490 | 11,214 | 10,336 | 40,487 | 94,219 |
| `game_vectors` | 4,834 | 45,554 | 2,279 | 2,211 | 5,705 | 17,047 |
| `game_particles` | 16,299 | 572,255 | 7,602 | 7,439 | 30,291 | 46,477 |
| `game_path` | 634,794 | 14,259,900 | 254,257 | 254,586 | 766,766 | 2,351,730 |
| `game_events` | 2,537 | 41,387 | 781 | 669 | 2,031 | 6,335 |
| `game_inventory` | 62,057 | 412,254 | 30,146 | 28,959 | 69,595 | 154,540 |
| `game_results` | 879 | 21,161 | 349 | 342 | 1,026 | 3,596 |
| `game_behaviour` | 1,811 | 36,281 | 678 | 651 | 2,385 | 7,356 |
| `game_parse` | 11,055 | 178,970 | 5,484 | 4,977 | 12,509 | 50,623 |
| **Geometric mean, MoonSharp = 1** | **1** | **17.6** | **0.42** | **0.40** | **1.23** | **3.4** |
| Lua calls a C# method | 454 | 15,980 | 283 | 313 | 634 | 4,859 |
| Lua reads a C# property | 194 | 6,798 | 302 | 325 | 756 | 2,336 |

What the table does not say:

- **MoonSharp 2.0.0** reached C# by reflection, its default. Its documentation advises generated ("hardwired") descriptors, which may be faster.
- **Tencent xLua** ran with the library in its repository. The agent on the Mac found it built without optimization; we did not check that again,
  and an optimized build would be closer to xLua-NG.
- **Lua-CSharp** has a Unity package beside the DLL, which was not used.

The same programs as IL2CPP code on Linux x64 give the original 24 times and Lua-CSharp 4.6 times the time of this repository
([Rivals](../../src/DevTools/Research/Rivals/README.md)).

### JavaScript, and compilers at run time

Measured later that day in the same project: MoonSharp at `6238c3fb`, Jint 4.18.2, and PuerTS 3.0.5 with each of its two engines. The nine programs
are the same ones [written in JavaScript](../../src/DevTools/Research/VmLoops/games.js), and all gave the right results. Median of two or more
runs; most agree within 9%, MoonSharp's within 18%.

These work the same way on an iPhone:

| | MoonSharp | xLua-NG default | Jint | PuerTS, QuickJS |
|---|---:|---:|---:|---:|
| `game_entities` | 26,001 | 10,869 | 221,585 | 17,911 |
| `game_vectors` | 4,678 | 2,159 | 23,159 | 3,782 |
| `game_particles` | 15,521 | 7,591 | 247,841 | 28,325 |
| `game_path` | 615,342 | 240,335 | 4,103,069 | 664,153 |
| `game_events` | 2,442 | 751 | 56,366 | 18,092 |
| `game_inventory` | 53,217 | 28,671 | 120,319 | 85,898 |
| `game_results` | 822 | 331 | 12,152 | 3,473 |
| `game_behaviour` | 1,748 | 642 | 23,971 | 1,143 |
| `game_parse` | 10,368 | 5,093 | 103,349 | 30,984 |
| **Geometric mean, MoonSharp = 1** | **1** | **0.42** | **9.2** | **1.7** |
| a script calls a C# method | 413 | 272 | 3,180 | 246 |
| a script reads a C# property | 162 | 287 | 2,325 | 231 |

These use a compiler that iOS forbids, or are the same engine without it. What an iPhone would run are the columns "with `--jitless`"
and "compiler off":

| | V8 (PuerTS) | V8 with `--jitless` | LuaJIT (xLua-NG) | LuaJIT, compiler off |
|---|---:|---:|---:|---:|
| `game_entities` | 2,456 | 15,091 | 927 | 8,243 |
| `game_vectors` | 34 | 985 | 6.3 | 890 |
| `game_particles` | 559 | 23,058 | 578 | 5,658 |
| `game_path` | 23,366 | 291,394 | 68,108 | 126,397 |
| `game_events` | 203 | 1,311 | 38 | 362 |
| `game_inventory` | 1,667 | 8,770 | 5,967 | 9,375 |
| `game_results` | 95 | 656 | 18 | 175 |
| `game_behaviour` | 133 | 919 | 171 | 410 |
| `game_parse` | 2,251 | 4,591 | 2,016 | 2,137 |
| **Geometric mean, MoonSharp = 1** | **0.055** | **0.48** | **0.037** | **0.22** |
| a script calls a C# method | 127 | 248 | 353 | 362 |
| a script reads a C# property | 96 | 180 | 386 | 395 |

V8's runs differ up to 1.8 times. The program collects all garbage before each measurement, which seems to slow V8:
`game_entities` took 370 ns in one run without that.

## Size

Bytes that each engine adds to an empty app, as an arm64 phone downloads it (bundletool, from the AAB). Unity has two settings for the
C++ code, and nobody can make a game choose the second, so both are here.

| | "Faster runtime", the default | "Faster (smaller) builds" |
|---|---:|---:|
| Empty app, the whole download | 11,193,645 | 10,877,335 |
| MoonSharp | +1,336,493 | +1,221,564 |
| MoonSharp 2.0.0 | +1,202,511 | +1,037,225 |
| xLua-NG default | +800,405 | +665,729 |
| xLua-NG minimal | +595,812 | +525,135 |
| Tencent xLua | +1,277,801 | +1,182,106 |
| Lua-CSharp | +1,019,393 | +788,165 |

Later that day, in the same project:

| | "Faster runtime", the default | "Faster (smaller) builds" |
|---|---:|---:|
| MoonSharp at `6238c3fb` (bytecode for the register engine, with its check) | +1,382,550 | +1,266,203 |
| xLua-NG with LuaJIT | +971,695 | +836,834 |
| Jint 4.18.2, JavaScript in C# | +4,889,630 | +3,961,991 |
| PuerTS 3.0.5 with QuickJS | +1,256,199 | +1,237,411 |
| PuerTS 3.0.5 with V8 | +6,946,617 | +6,927,327 |

PuerTS brings a WebSocket library of 0.52 MB, which its Android package holds by default. After that MoonSharp lost 228 KB
([what went](2026-12-25-binding-size.md#what-went)); that was measured with Unity's compiler on Linux, not in an app yet.

The APK adds 2 to 3% more than the download. Each app has one script and one C# type that Lua uses. Bindings for more types come on top: 50
types with 1,150 members take 72 KB with this repository's generator ([binding size](2026-12-25-binding-size.md)). Without its `link.xml` the APK of
MoonSharp 2.0.0 is 367 KB smaller, and the programs ran.

With the smaller build the games of this repository and of xLua-NG get 1 to 8% slower, those of Tencent's xLua 12%, and those of MoonSharp 2.0.0 and
Lua-CSharp about 40%.

## The register engine against the stack engine

From the [phone test](../../src/Unity/PhoneTest/PHONE.md) of the same day, with all 41 checks passed in both apps (collector on with stripping High, collector
off with Medium). The register engine takes 0.59 of the stack engine's time for the nine programs as Lua 5.5, and 0.63 as Lua 5.2. In an app with
a script of 1.74 ms per frame (median) the longest frame of the script had 23.3 ms; written as most people write, it made 33.9 KB of garbage
per frame ([how to make less](../frame-garbage.md)).

## Not measured

An iPhone or iPad, a 32-bit phone, a second Android phone, heat over a long time, and a game with many scripts.
