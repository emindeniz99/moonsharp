# What a JavaScript engine adds to a game's download

Date: 2026-12-25. The question: could a JavaScript engine in C# be small enough for a phone game, and is Jint a way to it? Marks as in
the [README](README.md).

**Short answer.** Jint 4.18.2 adds 5.1 MB, and 2.0 MB of that can go with next to nothing of ES2020 lost: `Intl`, `Temporal` and
newer things are 1.0 MB, and .NET code that a few lines bring in is another 1.0. A fork of Jint would then stand at about 3 MB. A new engine in
the design of this repository would be 1.2 to 2.1 MB by these numbers, 1.6 as my guess [U]. QuickJS as native code is 1.26 [S], so a small
engine in C# can come near it, and hardly below.

How: the same way as [for this library](2026-12-25-binding-size.md#beside-other-libraries). Unity 6000.0.85f1's linker and il2cpp, ARM64, `-Os`,
stripping level High, Unity's default for generic code, no engine; the compressed bytes of the stripped file and the metadata, less
those of an empty program (1,940,081). Each program evaluates one line of script. [C] where nothing else is said.

## The engines

| | adds |
|---|---:|
| Jint 4.18.2 with Acornima 1.9.1, the `netstandard2.1` DLLs of NuGet, no `link.xml` | 5,105,341 |
| the same, full generic sharing | 4,077,704 |
| the same, stripping level Minimal | 5,229,222 |
| Jint on Android, by a Mac [S] | 4.89 MB |
| PuerTS with QuickJS on Android, by a Mac [S] | 1.26 MB |
| MoonSharp, perf/library-size | 1,161,754 |
| [JavaScript on registers](https://github.com/emindeniz99/moonsharp/tree/research/javascript-on-registers), the trial of today: a core without most of the library, with Acornima | 1,086,899 |
| Acornima alone, one call of its parser | 827,605 |

The empty program of level Minimal is 2,696,207. Our Jint is 4% above the Mac's.

## What Jint is made of

Machine code, 9.2 MB, by where it is from:

| | bytes |
|---|---:|
| Jint's own classes | 3,947,856 |
| generic classes and methods, il2cpp's copies for structs too | 3,255,100 |
| .NET's base library | 550,976 |
| `System.Core`: expression trees and their interpreter, LINQ | 455,260 |
| Acornima, the parser | 385,284 |
| tables to call by reflection | 266,308 |
| `System`: regular expressions and `Uri` | 184,340 |
| `System.Numerics` | 57,264 |

- **Generics are a third.** Jint has 215 structs and Acornima 40, and uses the collections of .NET with many of them:
  `List` 339 KB, `ArraySortHelper` 281, `Dictionary` 264, `EqualityComparer` 241, `ConcurrentDictionary` 222, `Vector` 128.
  Each struct in a `List` brings the sorting of that list too, 14 KB for the two, used or not. MoonSharp keeps its structs in
  `GrowingArray` for that reason ([generics](2026-12-25-il2cpp-generics.md)).
- By IL, Jint is 992 KB: `Temporal` 170, `Intl` 141 and its data 68, expressions 54, interop 39, arrays 35, iterators 31, statements 25,
  regular expressions 26 and 21. MoonSharp is 391 KB.

## Without a part

Each row is a program of its own. A [tool](../../src/DevTools/Research/PartSize/README.md) empties the methods of the part in the DLLs
([jint.txt](../../src/DevTools/Research/PartSize/jint.txt)), and the linker drops what only they needed. The rows overlap.

| Without | download saved | what is lost |
|---|---:|---|
| access to C# objects (`Runtime.Interop`) | 712,839 | a host needs some way in; generated bindings can be it |
| `Intl` | 513,073 | not in ES2020 itself |
| expression trees (`System.Linq.Expressions`) | 446,904 | C# delegates from script functions, in Jint's way of making them |
| `Temporal` | 394,866 | newer than ES2020 |
| regular expressions, all | 361,704 | part of the language |
| `BigInteger` | 243,792 | `BigInt`, which ES2020 has, and exact digits of numbers |
| .NET's reader of resources | 232,903 | the error texts of the parser, kept as `.resx` |
| .NET's `Regex` | 177,188 | Jint has an interpreter of its own for expressions; `Temporal` reads dates with `Regex` |
| typed arrays, buffers, `Atomics` | 146,771 | part of the language |
| modules | 93,003 | part of the language |
| `Date` | 73,925 | part of the language |
| `System.Uri` | 66,352 | nothing: one call of `Uri.IsHexDigit` |
| `ShadowRealm`, `using`, `WeakRef` and the like | 60,063 | newer than ES2020, but `Symbol.dispose` and `WeakRef` have users |
| `Convert.ChangeType`, `Enum.TryParse`, `DateTime.TryParse` | 60,019 | conversions for C# members; dates in odd formats |
| `Promise`, `async` | 53,328 | part of the language |
| LINQ | 41,383 | nothing, once loops take its place |
| `JSON` | 38,200 | part of the language |
| `Math` | 29,411 | part of the language |
| the debugger's interface | 10,230 | a debugger |

| Together | saved | Jint adds then |
|---|---:|---:|
| `Intl`, `Temporal`, the newer things | 1,020,107 | 4,085,234 |
| and the .NET parts: expression trees, `Regex`, resources, `Uri`, conversions, LINQ, the debugger | 2,033,709 | 3,071,632 |
| and interop, modules, typed arrays, `BigInteger`: less than ES2020 | 2,607,945 | 2,497,396 |

These are limits: something small has to take the place of most of what was emptied. Programs without a part that the start of an
engine needs stop with an error; their size counts all the same.

## Which of our cuts work for Jint

| Ours | For Jint |
|---|---|
| no `Enum.Parse` and `Convert.ChangeType` (71 KB) | the same chain, through `DefaultTypeConverter` and `InteropHelper`; 60 KB |
| no LINQ, no `HashSet` (71 KB) | as it is; LINQ 41 KB |
| no expression trees in a player, reflection or generated bindings instead | the largest: 447 KB. On IL2CPP the trees are interpreted, so they are not fast either |
| `GrowingArray` for structs, enums and classes as keys | as an idea; hundreds of places in Jint. Up to a part of the 3.2 MB of generics [U] |
| `BigNatural` for digits (30 KB) | not enough: `BigInt` is a type of the language. A small one of our own would do [U] |
| no process code (42 KB) | not needed |
| **new, for Jint:** error texts as constants, not `.resx` | 233 KB, in Acornima. `ResourceReader` brings `BinaryFormatter` |
| **new, for Jint:** own `IsHexDigit` | 66 KB for one line. `Uri` brings its parsers, IPv6 and international names |

The last two are changes of a few lines that the two projects might take. Nobody has asked them.

## How small could one be

What is measured:

- The parser: 827,605 bytes for Acornima as it is. Without the reader of resources the trial saves 278,769 with nothing lost.
- The trial, core and parser, without resources, `Regex`, `BigInteger`, LINQ, `Uri` and conversions: **474,512**. That
  is the floor for an engine that takes Acornima's parser: 33 KB of IL of its own, and it has no generators, `async`, modules, proxies
  or typed arrays, and few functions of the library.
- MoonSharp adds 2.98 bytes for each byte of its IL, everything counted. Jint adds 4.6.
- Jint's own code for the library of ES2020 without `Intl` is about 395 KB of IL (counted by namespace).

From that, all of it an estimate [U]:

| | MB |
|---|---:|
| parser and core, measured | 0.47 |
| what the trial leaves out of the language | 0.1 to 0.2 |
| the library: between half of Jint's IL and all of it, at 2.5 to 3 bytes for each | 0.5 to 1.2 |
| a way in for C#, generated; `BigInt` | 0.1 to 0.25 |
| **together** | **1.2 to 2.1** |

The guess of 1.6 takes the middle. For less, `BigInt`, typed arrays and `Atomics` would have to be left out, and then it is not ES2020.

## Not done

- **Okojo**, the other candidate, was not measured. This session was not allowed to read its repository, and the notes here say only that it
  needs .NET 10. The same tools take it as soon as there is a DLL for .NET Standard 2.1: `LIBRARY` of
  [size.sh](../../src/DevTools/Research/UnityLocal/size.sh), and a list of its namespaces like `jint.txt`.
- No engine was changed. Whether Jint runs as fast without .NET's `Regex` and expression trees was not measured.
- No Unity player and no phone. A game that uses the same parts of .NET itself saves less by leaving them out.
- il2cpp and the linker crashed in 2 of about 70 runs of the day and passed when repeated.
