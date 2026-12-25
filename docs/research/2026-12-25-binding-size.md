# What the library and a bound C# type add to a game

Date: 2026-12-25. Branch `perf/binding-size`, "before" is batch/2026-12-25-e at 565d6b33. Marks as in the [README](README.md).

Two ways to measure. **IL2CPP** [C]: Unity 6000.0.85f1's own linker, il2cpp and libil2cpp with clang, incremental collector,
stripped, `src/DevTools/Research/UnityLocal/size.sh`. It is Linux and has no engine, so it is no APK and no player; ARM64 has the
optimization level of Android and ran under qemu. **NativeAOT** [C], for the table of all kinds, which takes minutes and not hours:
.NET 8's compiler, optimized for size, `src/DevTools/Research/BindingSize`. Both take a program less the same one without the part.

## The library

At fc6cb8a7: an empty program, and one with the library and one script (`tools/size/probe`). Bytes added:

| | machine code | native file | metadata | file and metadata, compressed |
|---|---:|---:|---:|---:|
| ARM64, `-Os`, Minimal | 2,131,564 | 3,734,424 | 655,912 | 1,378,560 |
| ARM64, `-Os`, High | 2,092,504 | 3,618,848 | 618,764 | 1,344,311 |
| x64, `-O3`, Minimal | 2,342,720 | 3,812,888 | 655,912 | 1,519,913 |
| x64, `-O3`, High | 2,327,714 | 3,722,496 | 618,764 | 1,496,726 |

In a game the engine and the game's own code use a part of the .NET library too, so the library can add less there [U]. The debugger
package is not in these numbers.

A first measurement gave 1,455,836 for the first row. 77 KB of it were not the library's: the stand-in for UnityEngine reads files in
`Resources.LoadAll`, which in Unity is a method of the engine. `size.sh` builds it without that body.

**A real Android app**, measured the same day on a Mac by another session: Unity 6000.3.27f2, an empty project, ARM64 only, IL2CPP,
release, incremental collector, one script and one bound type, at 242a5913. The download is bundletool's size for an arm64 phone. [S]

| Added to the empty app | download | APK |
|---|---:|---:|
| High | 1,336,375 | 1,363,376 |
| Medium | 1,210,286 | 1,232,740 |

At High that is 0.6% from the ARM64 row above, so the way without a Mac and an engine is good enough to compare changes.

### Its parts

Machine code on ARM64, Minimal, from the symbols of the two programs, by the folder of a class. [C] Add tables and metadata, and
compress, and a byte of code is about 0.65 bytes of download on average.

| Of the library's own 1,380,660 bytes | |
|---|---:|
| the two engines | 336,840 |
| access to C# types | 242,156 |
| the standard library, without the four below | 187,708 |
| parser and compiler | 162,368 |
| values and tables | 111,288 |
| the direct list of all library functions (`ModuleRegister`) | 34,548 |
| `io` | 29,648 |
| exact 64-bit integers | 20,472 |
| `os` | 18,856 |
| `json` | 13,144 |
| `debug` | 10,420 |
| interface for debuggers, profiler | 15,540 |
| the rest: hosts, options, errors, closures and helpers | 197,672 |

| Of the 750,904 bytes outside of it | |
|---|---:|
| generic classes and methods, il2cpp's copies for structs | 524,204 |
| of them LINQ | 111,292 |
| of them `Array` and its enumerators, for each array of a struct | 96,760 |
| .NET's base library | 73,024 |
| tables to call by reflection (`Il2CppInvokerTable`) | 59,724 |
| big integers, for exact digits of numbers | 43,452 |
| `System.Diagnostics.Process`, for `os.execute` | 32,672 |

- **A game without `io`, `os`, `json` and `debug`** would save their 72,068 bytes and most of `Process`: about 100 KB of code, 4 to 5%
  of it, and by the average above 65 KB of download [U]. There is no way to leave them out today. `link.xml` is not it: without the lines
  for a module the program was the same but for 0.6 KB, at High, because `ModuleRegister` names each function in code, for a fast first
  `Script`. It needs a symbol that takes them out when the package is compiled.
- **Nothing in `link.xml` keeps more than it should**: without those for all four modules, 572 bytes of code less.
- **LINQ** is imported in 48 files of the library. Loops instead would change no behaviour. How much goes then is not measured, and a
  game that uses LINQ itself keeps a part of it.
- High instead of Minimal takes 125 KB of code out of the library itself, but only 34 KB of download from its share: the empty program
  shrinks too, and what the library needs of .NET counts for the library then.

Nothing of this is changed here.

## The game, as IL2CPP code

50 types with 23 members each: properties and fields of five types, methods with zero to two parameters, one overload. Stripping
level Minimal, "before" at fc6cb8a7. What generated bindings add:

| | before | now | |
|---|---:|---:|---:|
| ARM64, `-Os`, machine code | 726,756 | 297,028 | 0.41 |
| ARM64, `-Os`, metadata | 80,540 | 51,884 | 0.64 |
| ARM64, `-Os`, native file and metadata, compressed | 205,339 | 72,078 | 0.35 |
| x64, `-O3`, machine code | 726,320 | 299,920 | 0.41 |
| x64, `-O3`, metadata | 80,540 | 51,884 | 0.64 |
| x64, `-O3`, native file and metadata, compressed | 228,737 | 87,819 | 0.38 |

One more of each, ARM64, bytes; compressed is that of 500 such members, or 50 types, which resemble each other:

| | code before | now | metadata before | now | compressed before | now |
|---|---:|---:|---:|---:|---:|---:|
| a type with four fields | 4,172 | 2,583 | 1,081 | 574 | 1,357 | 737 |
| `int` property | 882 | 189 | 43 | 35 | 216 | 35 |
| `int(int,int)` | 485 | 146 | 12 | 22 | 113 | 27 |

## The game, as NativeAOT code

| | before | now | |
|---|---:|---:|---:|
| x64, code and data | 737,164 | 362,818 | 0.49 |
| ARM64, code and data | 776,181 | 389,370 | 0.50 |
| x64, the stripped program with `gzip -9` | 176,608 | 78,182 | 0.44 |
| the DLL of the game (il2cpp makes its metadata from it) | 246,272 | 138,240 | 0.56 |

The DLL of the library grows by 2,560 bytes, once.

## Each kind

Bytes on x64 for one more type or member, code and data.

| | before | now | of it code |
|---|---:|---:|---:|
| a type with four fields | 4118 | 2618 | 1462 |
| `void()` | 188 | 112 | 56 |
| `int(int,int)` | 483 | 250 | 170 |
| `float(float)` | 318 | 177 | 92 |
| `string(string)` | 311 | 173 | 88 |
| `void(object)` | 311 | 174 | 87 |
| `Vec(Vec)` | 428 | 263 | 194 |
| optional | 609 | 376 | 285 |
| overload of 2 | 590 | 276 | 169 |
| `static int(int)` | 289 | 119 | 62 |
| int property | 876 | 308 | 153 |
| float field | 301 | 197 | 124 |
| bool property | 857 | 294 | 142 |
| string property | 842 | 284 | 131 |
| Vec property | 1084 | 378 | 204 |
| read-only int | 429 | 166 | 60 |

On ARM64 a type takes 2,789 (4,361 before), an `int` property 332 (939), `int(int,int)` 262 (485).

## Where it went

Of the 524 KB of code in the bindings of the game, 260 were constructors that register members: 5.2 KB for a type. [C]

1. **A text instead of code.** The constructor has one text with all members and an array of the types they use.
   `GeneratedUserDataDescriptor.AddMembers` reads it. Before, each member and each parameter was a call with up to seven
   arguments.
2. **`get_Hp` and `set_Hp` are members too**, as with reflection. Each had its own code and entry; now they use the code of `Hp`.
   That is why a property lost most.
3. **One class for a type instead of three.** The classes for methods and values are in the library once.
4. **The throw for a number that does not exist** was in each of three methods of each type.

What is left for a member is its case in the `switch`: the cast, the reads of the arguments, the call and the result. The reads are
partly inlined on purpose: a shared method there would cost each call time.

## What it costs

Instructions, NativeAOT with callgrind, register code:

| | before | now |
|---|---:|---:|
| `u:Add(i, 2)` | 1,476 | 1,462 |
| `s = u.Hp` | 553 | 510 |
| `u.Hp = i` | 542 | 502 |
| `u:Say('hello world')` | 1,453 | 1,429 |
| `U.Twice(i)` | 1,455 | 1,444 |
| `RegisterAll` of the game | 5,926,574 | 5,401,519 |

A call has one virtual method more on its way (32 instructions). The check whether the member may be used read the same class through
an interface and reads its fields now, which saves more. The text that orders overloads is made only for a function that has some, which
paid for reading the list.

## Checks

The new bindings give what reflection gives for 6,136 calls in each version of Lua (`BindingMatrix`). Bindings of an older generator
run unchanged, and the new generator with an older library stops the build with MSUD004 (`GeneratorCheck`).

**Not measured:** an Android or iOS player, a phone.
