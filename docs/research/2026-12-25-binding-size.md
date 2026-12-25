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

### Beside other libraries

What each adds to the same empty program, ARM64, `-Os`, High, compressed bytes of the stripped file and the metadata. [C] The first
column is the default of a Unity project, "Faster runtime". The second is "Faster (smaller) builds" (full generic sharing), which a
project turns on for itself; it makes generic code slower. The default is what to make smaller first.

| | Unity's default | full generic sharing |
|---|---:|---:|
| an empty program, all of it | 1,940,081 | 1,777,082 |
| MoonSharp at 6dfd86d1 | +1,344,195 | +1,227,586 |
| MoonSharp after [the cuts below](#what-went) | +1,161,754 | +1,066,689 |
| MoonSharp 2.0.0 | +1,252,466 | +1,083,657 |
| Lua-CSharp 0.5.8 | +1,153,465 | +887,150 |
| xLua-NG 5ea10074, Lua 5.5.1 | +760,419 | +637,495 |

- **MoonSharp added 91,729 bytes more than 2.0.0** in the default build, and 143,929 with full sharing. After the cuts it adds
  90,712 and 16,968 less.
- Each runs the same one-line script with its standard library. Nothing binds a C# type.
- MoonSharp 2.0.0 is `lib/net40-client` of the NuGet package. Its documentation says to add entries to `link.xml` and not which, so
  the whole assembly is kept: it finds its own library by reflection.
- Lua-CSharp is the `netstandard2.1` DLLs of the NuGet packages without a `link.xml`, and what they need: `Lua.Annotations`,
  `Microsoft.Bcl.TimeProvider` 8.0.0, `Microsoft.Bcl.AsyncInterfaces` 8.0.0 and `System.Runtime.CompilerServices.Unsafe` 6.0.0.
  A project that has those anyway pays less.
- xLua-NG is its C# code (`XLUA_GENERAL`, without bridge checks and without `Reflection.Emit`), and 179,955 bytes of `libxlua.so`,
  built with its CMake defaults by clang 18 for Linux. The engine's side of it is left out.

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

High instead of Minimal takes 125 KB of code out of the library itself, but only 34 KB of download from its share: the empty program
shrinks too, and what the library needs of .NET counts for the library then.

### What each part costs a download

Each row is a program of its own, built without that part, ARM64, `-Os`, High, at 6dfd86d1. [C] A tool
([PartSize](../../src/DevTools/Research/PartSize/README.md)) empties the methods of the part in the DLL, and Unity's linker drops what
only they needed. The library adds 1,344,195 bytes here. Parts share code, so the rows do not add up; the second table has sums. A
shorter compressed number can come from the order of code too: below 2 KB a row says nothing.

"Saved" is what a phone downloads less. The first column is Unity's default build. An empty cell was not measured. No row makes
the interpreter slower: code goes, and none of the rest is compiled in another way.

| Without | download saved, default | with full sharing | machine code, default | what stops working |
|---|---:|---:|---:|---|
| LINQ in the library | 61,882 | 45,666 | 109,320 | nothing, once loops take its place. An upper limit: the calls are gone here, and loops add some code again; a game that uses LINQ keeps a part |
| access to C# types by reflection | 60,645 | 56,444 | 94,576 | types without generated bindings, `io` files, callbacks from a `MethodInfo` |
| `os`, all of it | 58,432 | 56,136 | 87,740 | `os.time`, `os.clock`, `os.date`, `os.execute` and the others |
| the stack engine's loop and its fused instructions, and the compiler's output for it | 45,852 | 43,420 | 66,612 | not a choice for a game: register code calls into it and is made from it today. The number says what the engine without it saves at least |
| of it `os.execute` alone | 40,068 | 41,230 | 54,312 | it starts `cmd.exe`, on Windows only. In Unity it starts nothing today either ([safe-scripts.md](../safe-scripts.md)); it drags in `System.Diagnostics.Process` |
| exact digits of numbers, by `BigInteger` | 34,104 | 36,656 | 51,396 | the last digits of some floats as text |
| `io` | 25,471 | 24,391 | 37,936 | files |
| the stack engine's loop and its fused instructions | 23,172 |  | 38,080 | see above; part of it |
| Lua functions as C# delegates (`Action`, `Func`) | 21,278 | 18,256 | 49,420 | a script that gives a function to C#, `Closure.ToDelegate` |
| what a debugger needs in the engine | 20,553 | 19,161 | 31,076 | VS Code debugger, in the player |
| bytecode: `string.dump`, `Script.Dump`, loading a dump | 19,962 |  | 24,620 | scripts that are compiled in the build |
| exact 64-bit integers of Lua 5.2 scripts | 15,919 |  | 23,164 | `int64`, `uint64`, and C# `long` as such values |
| what only Lua 5.2 scripts run | 15,625 |  | 24,744 | Lua 5.2 scripts. Only what is a method of its own: `bit32`, the quick calls, the 27 functions that 5.5 replaces. The rest is mixed with 5.5 |
| `debug` | 14,203 |  | 18,176 | `debug.traceback` and the others |
| `json` | 10,985 |  | 16,940 | `json.parse`, `json.serialize` |
| C# extension methods | 8,912 |  | 11,772 | `UserData.RegisterExtensionType` |
| syntax of Luau | 8,820 |  | 13,024 | `LuauFeatures`, which are off by default |
| `dynamic` | 8,558 |  | 12,004 | `dynamic.eval`, `dynamic.prepare` |
| the profiler | 4,253 |  | 5,572 | `ScriptProfiler` |
| waiting for C# tasks | 1,219 |  | 2,132 | a script that calls a method with a `Task` |

| Together | compressed bytes saved | of the library |
|---|---:|---:|
| `json`, `io`, `os`, `debug`, 64-bit integers and `dynamic` | 131,942 | 10% |
| debugger, profiler, bytecode | 41,795 | 3% |
| `os.execute`, LINQ, profiler, waiting for tasks | 106,639 | 8% |
| the first two rows, Lua 5.2, Luau, waiting for tasks, LINQ | 254,465 | 19% |
| all of the first table but `BigInteger` and delegates | 357,508 | 27% |

- **`System.Linq.Expressions` and `System.Text.RegularExpressions` are not in the program** at High: the linker leaves 30 KB of
  `System.Core.dll`, which is LINQ, and no function of the program is one for regular expressions.
- **`link.xml` is not what keeps the modules.** Without its lines for `io`, `os`, `json` and `debug` the program loses 572 bytes of
  code: `ModuleRegister` names each function in code, for a fast first `Script`. A module needs a symbol that takes it out
  when the package is compiled.

What I would do for the default build, in this order [an opinion; 1, 2 and more of its kind are done, see the next section]:

1. `os.execute`: no `Process` when `ENABLE_IL2CPP` is defined. 40 KB, one method, no cost in speed. In Unity the default platform
   class starts nothing already. Only a Windows game that sets `StandardPlatformAccessor` itself would notice, if `Process` works
   in its player at all [U].
2. LINQ out of the code that a player runs. Up to 62 KB and no change of behaviour, but many small edits in about 50 files. A loop
   is not slower than LINQ.
   With the first and the two smallest parts it was 106,639 bytes together.
3. The end of the stack engine, which is planned for other reasons: 46 KB and more. Speed as today, which is that of the
   register engine, once nothing calls into the other.
4. Symbols for the modules and the hooks (`MOONSHARP_NO_...`), for a game that wants the last 170 KB. Each is one more
   build to test. No cost in speed.

What would buy size with speed is not in this list: `-Oz`, full sharing by an attribute, one method for several fast paths.

With all of it the library would still add about 1 MB. The large rest is the engine, the compiler, the library of Lua and the bindings.

### What went

Branch `perf/library-size`, from 91789895 (batch/2026-12-25-g), the same way: ARM64, `-Os`, High, Unity's default for generic
code. The program without the library is 1,940,081 bytes. [C] No script sees a difference, and no row was bought with speed.

| Step | file and metadata, compressed | the library adds | saved by the step |
|---|---:|---:|---:|
| before | 3,329,474 | 1,389,393 | |
| `os.execute` without `Process` in an IL2CPP player | 3,287,404 | 1,347,323 | 42,070 |
| the values of an enum without `Enum.Parse` | 3,216,019 | 1,275,938 | 71,385 |
| the name of the core library without `AssemblyName` | 3,202,404 | 1,262,323 | 13,615 |
| no LINQ | 3,149,205 | 1,209,124 | 53,199 |
| exact digits without `BigInteger` | 3,119,439 | 1,179,358 | 29,766 |
| no `HashSet` | 3,101,835 | 1,161,754 | 17,604 |
| **together** | | | **227,639**, 16% |

| Other settings, the library adds | before | after | saved |
|---|---:|---:|---:|
| Minimal, Unity's default for generic code | 1,427,124 | 1,268,187 | 158,937 |
| High, full generic sharing | 1,266,519 | 1,066,689 | 199,830 |

- **A game that uses the same parts of .NET itself saves less**: its own `Enum.Parse`, `Convert.ChangeType`, LINQ or `HashSet`
  brings them back, and they are the game's then. A project with packages often has some of them [U]. The code for `Process` is of no
  use to any game.
- **`Enum.Parse` was the largest and the least visible.** It is `Convert.ChangeType` inside, which calls every method of
  `IConvertible`: `string` to `DateTime` is one, so the parser of dates and the calendars stayed, for one line that asked for the
  value of an enum's name.
- **`os.execute` had nothing to lose.** `Process.cpp` of il2cpp 6000.0.85f1 has "not implemented" in every method, `Start`'s too.
- **`BigNatural` in place of `BigInteger`** gave the same text for 1.6 million numbers in five formats, in Lua 5.2 and 5.5, in
  about 80% of the time (two runs of each, other work on the machine).
- `System.Core.dll` and `System.Numerics.dll` are not in the program any more.
- `Il2cppInstructions` fails when one of these calls comes back into the interpreter.
- The library had grown by 45,198 bytes between 6dfd86d1 and 91789895, by other work of the day.

**What batch 30 added.** From 3f8e8c10 to 6238c3fb the program grew by 42,977 bytes compressed here, and by 46,057 on Android [S].
Nothing of .NET came in by accident: 56,848 of the 68,052 bytes of machine code are the library's own. Without a part, at 6238c3fb:

| Without | saves |
|---|---:|
| the check of a dump before it runs (`DumpCheck`, 36 KB of machine code) | 28,914 |
| reading and writing register code in dumps | 23,772 |
| all of the bytecode: both, `string.dump`, `Script.Dump`, loading | 53,614 |

The rest is small and spread over the engine, the parser and the readers. The linker cannot
take the check out by itself, because `load` and `Script.LoadString` look for a dump in any text. A game that never loads bytecode
would need a define for the package, which makes the loader refuse a dump; it would save the last row. Not built: the check stays.

What is left of this kind is small. In IL, of .NET: `decimal` 4 KB, for C# members of that type; streams and readers 6 KB, for `io`
and dumps; `Convert` 2 KB. The checks of a dump before it runs (`DumpCheck`) are 36 KB of machine code, and safety. An array of a
struct costs 2.3 KB of machine code for each struct, 72 KB for 31 of them: fewer structs would make scripts slower.

## The bindings, at their first step

This section to [Checks](#checks) are the first step of the day, at c3ce612a. The [second step](#the-second-step) halved the code once more.

### The game, as IL2CPP code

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

### The game, as NativeAOT code

| | before | now | |
|---|---:|---:|---:|
| x64, code and data | 737,164 | 362,818 | 0.49 |
| ARM64, code and data | 776,181 | 389,370 | 0.50 |
| x64, the stripped program with `gzip -9` | 176,608 | 78,182 | 0.44 |
| the DLL of the game (il2cpp makes its metadata from it) | 246,272 | 138,240 | 0.56 |

The DLL of the library grows by 2,560 bytes, once.

### Each kind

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

### Where it went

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

### What it costs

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

### Checks

The new bindings give what reflection gives for 6,136 calls in each version of Lua (`BindingMatrix`). Bindings of an older generator
run unchanged, and the new generator with an older library stops the build with MSUD004 (`GeneratorCheck`).

**Not measured:** an Android or iOS player, a phone.

## The second step

Branch `perf/generated-size`, from 7b00a12c. A game has 50 to 300 bound classes, so what each class adds counts more than what
a member does.

One more class with eight members (an `int`, a `float`, a `string`, a struct and another class as properties, and three
methods), ARM64, `-Os`, stripping level High. Each number is a hundredth of 100 classes, and without the class itself, which both
programs have. [C]

| bytes for a class | before | now | |
|---|---:|---:|---:|
| machine code | 3,493 | 1,580 | 0.45 |
| metadata | 563 | 799 | 1.42 |
| download: file and metadata, compressed | 852 | 517 | 0.61 |

With 20 classes in place of 100 the download is no measurement: the same code gave 724 one time and 1,018 another time. The
JavaScript border of `research/javascript-interop`, the reason for this work, takes 2,297 and 919 for the same class the same way.

The game of 50 types with 23 members, Minimal, as [above](#the-game-as-il2cpp-code): [C]

| what generated bindings add | before | now | |
|---|---:|---:|---:|
| machine code | 297,012 | 141,004 | 0.47 |
| metadata | 51,876 | 50,716 | 0.98 |
| compressed | 76,852 | 50,884 | 0.66 |

### What was written again for each class

Machine code of the class above, by method: [C]

| | before | now |
|---|---:|---:|
| the constructor | 712 | 100 |
| calls | 1,180 | 592 |
| reads | 720 | 384 |
| writes | 724 | 432 |
| `CreateDescriptor` | 117 | 1 |
| `RegisterAll`, now also `Create` | 53 | 49 |
| the table of types | in the constructor | 51 |

1. **The check that the object has the type**, 50 bytes, stood in each member: 13 times. It is once in each of the three methods.
2. **The types of the members.** Each class made its own array, and as IL2CPP code a `typeof` in an array is 80 bytes: the check of the
   array's type, of its length and a write barrier. `int`, `string` and `object` are in nearly every class. There is one table for the
   assembly now, and a class is one entry of it. The lists have the number of a type, the most frequent first.
3. **`Equals`, `GetHashCode`, `GetType` and `ToString`**: 270 bytes of the same code in each class. They are virtual calls on any object, so one
   class of the library does all.
4. **The names of parameters**: a literal of 24 bytes for each argument, for an error that hardly ever comes. The descriptor
   of the method goes there instead, and has the name when somebody asks.
5. **The call of the base class for a number that does not exist**, 70 bytes in each of the three methods. The last member is the default case.
6. **`CreateDescriptor`** compared the type with each class, 117 bytes for each. It looks in the table.

The metadata of a class grows by what the calls of the type's methods need: the parameters of three methods that take the context.

**Tried, and left out:**

- One method for reads, writes and calls: 170 bytes of code less for a class, but reads and writes ran 3 to 6% more instructions.
- A method of its own for reads that gets the object with its type: 55 bytes of code less, 45 bytes of download more.
- A struct as a result without a helper for its type: 72 bytes of code and 17 of download more.

### What a use costs

Instructions of a use with `ClrCalls/steps.sh`, IL2CPP code for x64, `-O3`: 40 kinds of use, the mean is 0.996. [C]

| | before | now |
|---|---:|---:|
| `x = o.Int` | 715 | 714 |
| `o.Int = i` | 706 | 703 |
| `x = o.Text` | 787 | 786 |
| `x = o.Vec`, a struct | 1,689 | 1,707 |
| `v.X = i`, a partial struct | 894 | 876 |
| `o:Get()` | 1,481 | 1,489 |
| `o:Int2(i, 2)` | 1,782 | 1,787 |
| `o:Nothing()`, the worst | 1,373 | 1,384 |

On .NET 10, where the JIT compiles it, a call is at 1.00, a read at 1.01 (four instructions) and a write at 1.015 (eight).

### What to know

- Bindings that the generator wrote between c3ce612a and this change do not run with the library after it: the three methods they
  override are gone. No release has them. Those of older generators run unchanged.
- The object is checked for static members too. That shows only in a host that gives an object the descriptor of
  another class by hand and then uses a static member through it: `InvalidCastException`, as every other member always gave.
