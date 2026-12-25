# What a phone pays when a game starts

Date: 2026-12-24. Interpreter: `batch/2026-12-24-e` 8f153d10. A survey: the improvements were tried in a prototype
([patch](2026-12-24-game-start.patch)). Since then 1, 3 and the search for Unity are done (branch `perf/game-start`, last section).

Marks: [C] read in the code, [S] measured here, [U] an estimate or an assumption. **No phone was measured.** IL2CPP means
Unity 6000.0.85f1's own linker, il2cpp and libil2cpp in a console program on Linux x64, without the engine
([UnityLocal](../../src/DevTools/Research/UnityLocal/README.md)). How much slower a phone is, is unknown [U]; the order of the
costs should hold.

## Answer

**Loading the Lua source costs the most, in time, in garbage and in memory.** On IL2CPP, 200 KB of source take 49 ms and 21 MB of
heap. The same code as bytecode takes 16 ms and 10 MB.

| Step, first time in the process, IL2CPP | Time, ms | Allocated, KB | Kept, KB | Heap grown by, KB |
|---|---:|---:|---:|---:|
| `new Script`, hard sandbox | 6.9 | 544 | 468 | 516 |
| `new Script`, soft sandbox | 8.1 | 636 | 544 | 516 |
| `new Script`, default | 8.1 | 660 | 572 | 516 |
| `new Script`, complete | 7.1 | 688 | 596 | 516 |
| 50 types registered by reflection | 14.5 | 3,352 | 1,620 | 2,248 |
| 50 types registered by the source generator | 3.7 | 1,204 | 916 | 804 |
| first use of 50 types, reflection | 2.7 | 24 | 48 | 780 |
| first use of 50 types, generated | 2.9 | 140 | 260 | 612 |
| 204 KB of source loaded | 49.4 | 25,776 | 14,940 | 20,648 |
| the same from bytecode | 15.7 | 9,776 | 9,052 | 10,432 |
| the same from bytecode without locations | 14.1 | 9,216 | 8,576 | 8,016 |
| the chunk run (it defines classes and tables), after source | 1.4 | 1,044 | 1,012 | 0 |

All [S]. Medians of 9 processes; "allocated" of 9 others with the collector off. The presets differ by less than the noise.

- A game with the soft sandbox, 50 types and this text spends 76 ms and 24 MB of heap when it registers by reflection and
  ships source, 31 ms and 12 MB when it uses the source generator and ships bytecode [S, the sums of the rows].
- "Heap grown by" is the memory that the process takes right after the step. libil2cpp gives a block back that stayed free for
  several collections (`USE_MUNMAP`) [C]. After ten more collections the source still holds 13.9 MB of its 20.6, the
  bytecode 8.4 of 10.4 [S].
- The collector is about 30% of a load: without it the source takes 35 ms, the bytecode 10 ms [S].
- After source, 6 MB more stay than after bytecode, where the objects that the `Script` holds differ by only 1 MB [S, .NET], and
  ten more collections do not change it [S]. The collector counts partly free blocks as used [C] and the syntax tree lies
  between the instructions; that this is the reason is a guess [U].
- Every later `new Script` costs 0.02 to 0.04 ms, and 26 to 58 KB counted on NativeAOT [S].
- `Reflection`, `LazyOptimized` and `Preoptimized` are the same on IL2CPP: 14.5 to 14.9 ms [S]. Under a JIT
  `Preoptimized` takes 0.87 s for these 50 types on .NET 8 and 0.38 s on Mono, in the editor a visible stop [S].

## What the load keeps

By type, `gamestart census source` on .NET 8 (56,429 instructions, 8,197 KB; bytecode 7,192 KB) [S]:

| What | KB | |
|---|---:|---|
| `Instruction` objects | 4,849 | 88 bytes each |
| Text and names | 1,052 | the text once as a string, once as an array of lines, which only the debugger and `GetCodeSnippet` read [C] |
| Arrays of instructions | 953 | the same list twice: `ByteCode.Code` and the array that the loop reads [C] |
| Constants | 748 | 19,151 objects for 1,807 different values |
| Source locations | 320 | |
| Symbols and lists of them | 228 | |

So a KB of source keeps 40 KB. Of the 20.7 MB that a load allocates, 23% are instructions, 19% `Token` objects of the lexer,
11% strings, 7% the two arrays while they grow [S, sampled].

## The three cheapest improvements

Each was built into IL2CPP and run 9 times in turn with the others and with a copy of the unchanged program [S]:

| Change | Lines | Before | After |
|---|---:|---|---|
| **1. Do not ask reflection what a generated descriptor overrides** | about 10 | first use of 50 generated types: 2.9 to 3.1 ms, 260 KB kept, 612 KB of heap | 0.9 ms, 36 KB, 0 KB |
| **2. One array of instructions instead of two** | about 30 | bytecode: 15.2 to 15.5 ms, 9,052 KB kept, 10,432 KB of heap | 13.2 ms, 8,536 KB, 8,656 KB |
| **3. Split the text into lines when somebody asks** | about 5 | source: 14,940 KB kept, 20,648 KB of heap | 14,220 KB, 20,304 KB. No time gained |

1. `DispatchingUserDataDescriptor.FindPlain` calls `GetMethod` up to eight times per type on the first index, 37 of the 42 million
   instructions of that step on NativeAOT and about as many on IL2CPP. Generated classes override nothing
   (`Emitter.cs`), so the generator can derive them from a class of the interpreter that says so. The same question about
   `StandardUserDataDescriptor` has one answer for all types and can be asked once: on IL2CPP it is 33 million instructions for
   50 types there too. That part was not tried.
2. An undump knows the number of instructions, so its array has the right size at once. For source the gain in time is
   within the noise. It touches the same class as the plan for
   [code arrays per chunk](2026-12-24-chunk-code-plan.md) and the register engine: whoever comes first should do it.
3. A `SourceCode` of a script that never meets a debugger then keeps its text once.

The prototype of all three (the patch) passes the unit suite on .NET 8, 2,113 of 2,113. It recognises generated descriptors
by the name of their outer class, which is not how it should be done. The DLL grows by 1,024 bytes with it.

**Cheaper than all three, without a change:** ship bytecode, and use the source generator. [hosting.md](../hosting.md),
"Precompiled scripts", shows how for the hosts; the README names dumps in one line and does not say what they save a game.
Bytecode has two costs: it must come from the same version of MoonSharp, and it is not verified, so a game that downloads it
must know that nobody changed it on the way.

## Looked at and not recommended first

- **One object per constant.** Kept -972 KB after source, -396 KB after bytecode, but bytecode loads 3 ms (19%) slower, because
  each constant is looked up [S]. A table of constants in the dump would give the memory without the lookup, with a new dump version.
- **Smaller instructions.** 88 bytes are the largest part. A third of them use `NumVal`, 16% `Symbol`, 3% `SymbolList` [S].
  The register engine replaces them; not worth it on today's loop.
- **No `Token` objects.** 4 MB of garbage per load of source. A larger change in the parser, which bytecode makes unnecessary.
- **`new Script`.** On IL2CPP 30 of its 50 million instructions are one sort of all generic methods inside libil2cpp, at the first
  use of one that needs it [S]. Every game pays that somewhere, with or without Lua [U].

## Found on the way: programs that use the DLL

Outside Unity's own compilation, the first `Script` asks every type of every loaded assembly whether its name starts with
`UnityEngine.` (`PlatformAutoDetector.AutoDetectPlatformFlags`) [C]. In a NativeAOT program that is 76 of 123 million
instructions; when only the names of the assemblies are asked, the first `new Script` takes 3.6 ms instead of 13.1 (medians of
9) [S]. The Unity package is compiled from source and does not do this [C], so no phone pays it. .NET servers, workers and the CLI do.
It would change the answer for a program that defines a type `UnityEngine.X` in an assembly of another name.

## Other runtimes

First run, ms (NativeAOT, .NET 8, Mono 6.8; medians of 5) [S]. .NET and Mono compile the interpreter meanwhile.

| Step | NativeAOT | .NET 8 | Mono |
|---|---:|---:|---:|
| `new Script`, soft sandbox | 13.7 | 70 | 88 |
| 50 types, `Reflection` | 15.1 | 13.7 | 22 |
| 50 types, generated | 1.2 | 31 | 35 |
| first use, `Reflection` | 1.5 | 24 | 31 |
| first use, generated | 4.7 | 58 | 76 |
| source | 24.7 | 123 | 86 |
| bytecode | 9.1 | 78 | 26 |

NativeAOT, our usual stand-in, misleads about IL2CPP here: a load of source takes half the time, registering generated types
a third, their first use half as long again.

## Machine and noise

Intel Xeon 2.1 GHz, 4 cores, a shared virtual machine that runs at two speeds. Two copies of the same IL2CPP program differ by up to
7% in the time of a step, their kept memory by less than 0.1%, their heap growth not at all. The Lua text and the types are
made up (`inputs.py`): functions, tables of settings, method calls. Another text has another ratio.

**Not measured:** a phone, ARM, Unity itself, its incremental collector, 2021.3 and 2022.3, stripping above Minimal, reading the
files, `require`, and a load in parts over several frames.

Commands: [GameStart](../../src/DevTools/Research/GameStart/README.md).

## After the change

`perf/game-start` against its base 80ca9662 and a copy of the base, as IL2CPP code, 9 rounds in turn, medians [S]:

| Step | Base | Copy | Changed |
|---|---:|---:|---:|
| first use of 50 types, generated: ms, KB kept, KB of heap | 2.84, 268, 612 | 2.88, 268, 612 | 0.84, 24, 0 |
| first use of 50 types, reflection: the same | 2.58, 32, 768 | 2.53, 32, 768 | 1.20, 16, 24 |
| 204 KB of source: ms, KB kept | 51.6, 14,924 | 53.5, 14,936 | 54.3, 14,228 |
| bytecode: ms, KB kept | 15.3, 9,060 | 15.3, 9,060 | 15.8, 9,056 |

The other steps differ by less than the noise, up to 9% here.

What a game can do without a change of the library, on the changed build [S]:

| | Time, ms |
|---|---:|
| bytecode as base64 text through `LoadString` | 15.5 |
| ten chunks of 20 KB, bytecode: the longest, all | 4.5, 18.4 |
| ten chunks of 20 KB, source: the longest, all | 7.9, 47.4 |
| bytecode on another thread: the longest pause of a thread that only reads the clock, all | 3.1, 20.2 |
| source on another thread: the same | 5.4, 57.2 |

The pauses are the collector's [U]. Unity's incremental collector was not there.

## Again, with the new parser

`batch/2026-12-24-g` 26538255 against 80ca9662 and a copy of it, as IL2CPP code. It adds the parser without token objects
([2026-12-24-parser.md](2026-12-24-parser.md)) and new generated members to the changes above. 25 rounds in turn on one core;
medians, in brackets the fastest [S]:

| Step, first time | 80ca9662, ms | Copy | 26538255 | KB kept, old, new | Heap grown by, KB, old, new |
|---|---:|---:|---:|---:|---:|
| `new Script`, soft sandbox | 7.6 (6.5) | 8.0 (6.8) | 8.5 (6.6) | 544, 544 | 516, 516 |
| 50 types registered, generated | 3.8 (3.4) | 4.1 (3.4) | 4.9 (3.4) | 912, 912 | 804, 804 |
| first use, generated | 2.9 (2.8) | 2.9 (2.7) | 1.0 (0.7) | 268, 28 | 612, 0 |
| 50 types registered, reflection | 15.0 (12.7) | 15.9 (13.0) | 15.8 (13.2) | 1,624, 1,624 | 2,248, 2,248 |
| first use, reflection | 2.7 (2.5) | 2.8 (2.5) | 1.2 (1.1) | 32, 20 | 768, 32 |
| 204 KB of source | 52.1 (46.5) | 53.7 (47.4) | 45.2 (36.9) | 14,924, 12,632 | 20,648, 15,176 |
| the same from bytecode | 16.1 (13.8) | 16.8 (14.3) | 18.0 (14.7) | 9,060, 9,056 | 10,432, 10,432 |

- A load of source is 13% faster in the medians, 21% in the fastest runs, allocates a third less (25,780 KB to 17,168) and takes 26%
  less heap. The parser's own numbers, 36% of the instructions on Mono, are not the time of a whole load as IL2CPP code.
- The other steps show no gain. Bytecode is 7 to 12% slower in the medians and 3 to 6% in the fastest runs, where the two copies differ
  by 5 and 3%: at the edge of the noise, not explained.
- Source is still the largest cost, 2.5 to 2.8 times the time of bytecode and 1.5 times its heap (3.2 and 2 times before).
- Ten chunks of 20 KB, the longest: source 10.5 to 5.7 ms, bytecode 4.6 and 4.8 (9 rounds, a noisy hour).

## The first Script

[C] From `7c7e5774`, Linux x64, .NET 8 and Mono 6.8, a process for each run, medians of 21 (NativeAOT) and 7 (Mono). Two thirds of the first
`new Script` read the attributes of the 19 modules of the library and their 161 functions by reflection. Microseconds of one NativeAOT
run by part, of 3,676:

| | us |
|---|---:|
| Reflection over the modules | 2,420 |
| The type of a file, for `io` | 458 |
| `UserData` and the types it registers, for the random numbers of `math` | 381 |
| Which platform is this | 163 |
| The type of a prepared expression, for `dynamic` | 110 |
| Everything else | 144 |

What changed:

- The functions of the library are a list in the code (`ModuleRegister_Library.cs`). A test compares it with the attributes. Modules of a
  host are read by reflection as before.
- The seven types that the library registers for itself (events, iterators, JSON's null and empty array, files, prepared expressions,
  `AnonWrapper`) get their descriptors when something looks for them, or before a host lists the types or sets a policy of its own. So a
  host sees no difference (`TypeDescriptorRegistry.RegisterLater`). The standard files are made on first use.
- The random numbers are a field of the `Script` and not a userdata in its registry.
- The shared values of small numbers are made one by one, and the empty converter tables are one.

[C] A process for each run, in turn, medians of 21 (NativeAOT) and 9 (Mono), against `aaae08b4`. "Half" is the first version, which still
registered five of the types with the first C# type of the game.

| Microseconds | NativeAOT before | half | now | Mono before | half | now |
|---|---:|---:|---:|---:|---:|---:|
| the first `new Script`, default modules | 4,456 | 463 | 472 | 50,200 | 30,700 | 24,300 |
| the second one | 91 | 49 | 53 | 195 | 125 | 142 |
| then the first type with a descriptor of its own, as generated bindings have | 34 | 654 | 207 | 116 | 20,500 | 4,600 |
| then the first type by reflection | 1,959 | 1,931 | 2,256 | 2,600 | 4,700 | 15,900 |
| the sum of the first `Script` and both types | 6,449 | 3,048 | 2,935 | 52,900 | 55,900 | 44,800 |
| KB allocated by the first `Script` | 2,028 | 331 | 200 | | | |

**On Mono the first type by reflection is the JIT.** With no type of the library at all it cost the same 20 to 25 ms on the first version,
because 180 methods are compiled for it. A third of them were LINQ, the collections beneath it and lambdas. The registration uses plain
arrays now: 123 methods and 41 KB of machine code instead of 58. The first type by reflection takes 13.6 ms instead of 19.2, the one with
its own descriptor before it 3.2 instead of 5.4 (medians of 15 in turn; the fastest runs 11.0 for 14.9 and 2.5 for 3.9). The other 123 are
the breadth of the code. NativeAOT is unchanged: 22.6 million instructions in both.

The shared small numbers have one more null check. In loops as NativeAOT code (`Table.Get`, `Script.Call` with ints, callbacks that return
numbers, both versions of Lua; 10 rounds in turn, fastest runs) the 14 cases take 0.92 to 1.04 of the time before, 10 of them within 3%.

[S] IL2CPP, the first version, Unity 6000.0, x64, least of 21: the first `Script` 7.1 -> 3.3 ms, and 2.7 to 3.0 ms of it moved to the
first C# type, which is why the types are registered later now. With that, all three states in turn, microseconds, least of 21 (scripts)
and of 15 (types), on the same machine later the same evening:

| | Before (aaae08b4) | First version (7eeb0128) | Now (46b496e0) |
|---|---:|---:|---:|
| first `Script`, default modules | 6,809 | 3,027 | 2,893 |
| first `Script`, hard sandbox | 6,454 | 3,039 | 2,497 |
| later ones, default modules, median | 50.0 | 44.7 | 41.7 |
| then the types of a game, generated bindings | 3,188 | 5,943 | 4,065 |
| then the types of a game, `LazyOptimized` | 13,888 | 16,784 | 16,260 |
| first `Script` and generated types | 9,997 | 8,970 | 6,958 |
| first `Script` and `LazyOptimized` types | 20,697 | 19,811 | 19,153 |

Half of what the first `Script` still costs is IL2CPP setting up classes at their first use. The sort of all generic methods is not in it
any more.

The library is 7 KB larger (710,656 bytes).

## Registering fifty types by reflection

[C] The same 50 types as above, `InteropAccessMode.LazyOptimized`, Linux x64. 99% of the 119 million instructions on NativeAOT are in
`StandardUserDataDescriptor.FillMemberList`: 42% in the questions for `[MoonSharpVisible]` and `[MoonSharpHidden]`, 25% in the check that
a method has no pointers and no open generic types, 7% in the question for metamethods. Much of it was asked again and again: each
attribute twice, with and without the inherited ones, and the check three times for a method. Now a member that overrides nothing is
asked once, a method is checked once, and the type of a parameter or a result is read once.

| 50 types, before -> after | |
|---|---:|
| instructions, NativeAOT | 119.0 -> 89.8 million |
| NativeAOT, medians of 15 in turn | 11.0 -> 8.3 ms |
| Mono | 23.4 -> 20.1 ms |
| KB allocated, NativeAOT | 7,951 -> 6,040 |

**What members that wait would bring** [C counted, not built]: of the 90 million that are left, about 70 are questions about single
members (the check 28, visibility 26, metamethods 6, the descriptors 12), and 20 are the lists of members and their names. A script that
uses a third of the members would save about half, 4 of the 8 ms here. What it costs:

- A hidden member, or two attributes that contradict each other, would show at the first use and not at the registration.
- The public `Members`, `MemberNames`, `HasMember` and the other spellings of a name have to settle the members first.
- Metamethods are found by attributes, so the first `==` or `tostring` of a type would ask all its methods.

## With register code in the dump, 2026-12-25

`feat/register-vm-dumps` (`b2f9119a`) writes both codes into a dump and checks both when it loads one. The same 200 KB of Lua as IL2CPP
code (Unity 6000.0, Linux x64, incremental collector), each load in a new `Script`. First: the first load of a process, the least of 7
processes. Best and middle: of 30 more loads.

| ms | First | Best | Middle |
|---|---:|---:|---:|
| Source, register engine | 38.5 | 29.4 | 32.9 |
| Source, stack engine | 35.2 | 26.1 | 32.8 |
| Dump, register engine | 26.5 | 20.9 | 25.8 |
| Dump, stack engine | 22.1 | 17.0 | 18.8 |

- A dump takes 0.7 of the time of its source. As NativeAOT code it was 0.93, because the parser costs less there.
- The dump has 440 KB, the source 209.
- A dump that holds register code alone is planned: half the file and one check. No sample for users before that.
