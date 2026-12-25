# What il2cpp makes of generic classes

Measured on 2026-12-25 on x86-64 Linux with the il2cpp, linker and libil2cpp of Unity 6000.0
(`src/DevTools/Research/UnityLocal`), on 6afd9fb1 and on the branch `perf/registers-il2cpp`. The program is
`src/DevTools/Research/WhichOne/Bench.cs` with the interpreter and the VS Code debugger, stripping level Minimal,
incremental collector; x64 with `-O3` and ARM64 with `-Os`, which is what Unity uses for Android. The sizes come from a
deterministic build, so there is no noise. Marks as in the [README](README.md).

## The question

The register engine added 51 KB to the DLL and 482 KB of machine code to an IL2CPP program. About half of that was the
engine.

## The answer

il2cpp compiles a generic class once for all classes (`List<string>` and `List<Table>` are one code), once for enums over
`int`, and once more for each struct, always with **all** its methods, also those that nobody calls [C]:

| Collection | Code of its own, x64 |
|---|---:|
| `List<struct>` | 25 to 29 KB: the list 10 to 12, sorting and comparing 7, the rest enumerators and `Array` |
| `Dictionary<K, V>` where `K` or `V` is a struct | 17 to 18 KB |
| `Stack<struct>` | 9 KB |
| an array of a struct | 3 KB |

299 KB of the program were such code for types of MoonSharp, and another 69 KB for `Dictionary` with `double`, `long`, `char`
or `bool` [C]. `tools/size/il2cpp-generics.py` prints this table for a program: the ten largest generic families, and the
cost of each type.

A second and larger part was not generic: `System.Linq.Expressions`, with which .NET and Mono compile the access to C#
members. An IL2CPP player never runs it, because interop uses reflection there, but Unity's linker cannot know that,
and at the level Minimal it keeps every method of a package and all that they name [C].

## What was done

| Step | x64 text | ARM64 text |
|---|---:|---:|
| 6afd9fb1 | 13,802,536 | 13,102,859 |
| `GrowingArray<T>` for the lists of structs, one small hash table for the constants of a function instead of three dictionaries, a `switch` instead of `Dictionary<char, string>`, a class instead of a struct as a value | 13,213,464 | 12,548,623 |
| `int` instead of `bool` as the value of two dictionaries | 13,166,092 | 12,503,803 |
| Two `List<Expression>` instead of a list of pairs; bits instead of `HashSet<TypeCode>` | 13,140,436 | 12,478,291 |
| No expression trees in an IL2CPP build (`CompiledAccess.IsOff`) | 11,794,696 | 11,157,015 |

Together 2.0 MB or 15% of the machine code. In what a player downloads, that is the stripped program and
`global-metadata.dat`, each with `gzip -9`:

| | Before | After |
|---|---:|---:|
| x64 | 5,631,682 | 4,985,213 |
| ARM64 | 5,020,910 | 4,429,636 |

A game that uses `System.Linq.Expressions` itself, or another library that does, keeps that part. [U] How many do was not
looked at.

`GrowingArray<T>` costs 0.4 to 0.5 KB for each struct. Loading did not get slower. Instructions, callgrind, register code,
Lua 5.5, against 6afd9fb1 (`src/DevTools/Research/VmLoops`):

| | a file of 5 KB | one line |
|---|---:|---:|
| IL2CPP | 0.971 | 1.033 |
| Mono | 0.992 | 1.006 |
| .NET 10 | 1.002 | 1.002 |

The 1.033 is the collector, which marked more objects during these 500 loads (3,559 of the 4,394 instructions more are
`GC_mark_from`); a build before the last two steps gave 1.000.
The DLL for `netstandard2.0` has the same 786,944 bytes.

## So that it stays

`src/TestRunners/Il2cppInstructions`, which CI runs without Unity, fails when the interpreter uses a collection class of
the framework with a struct other than `int`. On 6afd9fb1 it finds 17. `Dictionary<long, DynValue>`, the names of enum
values, is accepted: an enum can need 64 bits.

## What is left

64.7 KB are generic code with a type of MoonSharp, 3 KB for each of 17 structs, all of it the interface methods of arrays. The largest
families in the program are the framework's: `Vector<T>` 174 KB, `ValueTuple` with eight fields 91 KB. The VS Code
debugger is the only user of `Regex`: 117 KB in its namespace, plus its collections. A release build has no debugger.
