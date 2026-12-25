# What a loaded script keeps

**Done since, on `perf/kept-by-a-load`:** the shared empty array (5) and the text as bytes (the second way of 3). Bytes for each KB of
source: 22,713 to 21,452 on .NET, 30,067 to 28,587 as IL2CPP code, both measured on the heap [C]. Smaller positions and fewer symbols came after
it: 25,361 as IL2CPP code ([load time](2026-12-25-load-time.md)). The tables below are from before.

A load pays for it. Loading the 45 files and keeping them, IL2CPP x64, 16 runs in turns, two series: 1.009 and 1.007 of the time [C]. A
text of 5 KB that is loaded again and again and dropped: 1.04 of the time with 1.008 of the instructions outside the collector, four link
orders, two series [C]; so most of that is the collector, which gets one more array of whole pages. One line: 0.98 and 1.00. Instructions for each KB: Mono 1.009,
.NET 1.001 to 1.002. Two things were too slow before: `Encoding.ASCII`, which takes a character at a time on Mono (a load 1.027), and one pass
to see whether all are ASCII before the pass that copies (1.014).

Measured on 2026-12-25 on `batch/2026-12-25-e` (464abe64), x86-64 Linux: .NET 10.0, and IL2CPP code of Unity 6000.0 with its
incremental collector. Sources: the 45 files of `src/DevTools/Research/Parser/sources.txt` that load as Lua 5.5, 232 KB, most of them
tests. Read the code at the same commit. Marks as in the [README](README.md). No engine code was changed.

## The answer

A script holds **22.6 KB for each KB of source on .NET and about 29 KB on IL2CPP** [C]. Lua 5.2 holds 3.0 KB for the same files [C]. So 1 MB of
scripts takes about 29 MB on a phone [U: the IL2CPP number is from x64].

The number known before, 20.5 KB, left out the text of the source: the harness held those strings itself.

Ranked by what they save:

| | .NET, of 22.6 | IL2CPP, of 27.1 (model) | Work [U] | Who notices |
|---|---:|---:|---|---|
| 1. No stack code | 10.0 | 11.1 | Large, begun: [the list of its readers](2026-12-25-stack-code-readers.md) | Debugger and dumps, until they use register code |
| 2. Positions as numbers | 2.4 | 3.3 | Medium: 3 to 5 hours of an agent with the tests | Nobody, if a debugger gets its `SourceRef` objects when it attaches |
| 3. No text after a load | 2.1 | 2.4 | Small: 1 to 2 hours | A debugger that attaches later, and a host that reads `SourceCode.Code` |
| 4. Symbols as numbers | 1.4 | 2.0 | Medium: 3 to 5 hours, easier after 1 | A host that uses `SymbolRef`, which is not a promised type |
| 5. One shared empty array | 0.3 | 0.5 | 15 minutes | Nobody |

All five leave about 6.4 KB on .NET and 7.8 KB on IL2CPP, a third of today and about twice Lua.

**Proposal:** 5 at once. 3 next, because it is small and does not touch the arrays that other branches move. 2 when
`feat/register-code-batch` is in. 1 stays the goal, and is worth more than all others together.

## What the bytes are

Bytes for each KB of source. The walk goes from the loaded functions through every object and weighs each; it finds 22,556 where the heap
grew by 22,577 [C]. The IL2CPP column is a model: 16 bytes more for an array, sizes in steps of 16, whole pages from 2 KB on. The
real program holds more, 27,371 without the text where the model says 24,690, because of blocks that are partly full [C].

| Part | .NET | IL2CPP, model | When stack code leaves | Otherwise |
|---|---:|---:|---|---|
| **Stack code** | **9,299** | **10,197** | | |
| Instructions, 223 of 36 bytes | 7,131 | 7,543 | Goes | A third, 2,377, is for fused copies, which run only in a function without register code |
| Number of the position, 4 bytes an instruction | 895 | 1,042 | Goes | |
| Field sites with their keys | 637 | 789 | Goes | |
| Constants | 611 | 793 | Goes | |
| Names | 25 | 30 | Goes | |
| **Register code** | **5,184** | **6,651** | | |
| Instructions, 117 of 8 bytes | 1,066 | 1,341 | | Stays |
| The function objects | 650 | 743 | | Stays |
| Constants | 618 | 814 | | Stays |
| `Stack`: address of the stack instruction | 608 | 764 | Goes | |
| `Sources`: number of the position | 608 | 764 | | 2 bytes instead of 4 save 230 |
| `Statements` | 536 | 647 | 134 of it, the address | Read by a debugger and by a measurement of memory. 4 bytes instead of 12 would do |
| `Caches`, empty until an instruction runs | 337 | 468 | | See below |
| `Scopes` | 293 | 421 | | For names in errors, and a debugger |
| `Keys` | 278 | 349 | | For names in errors |
| `Names`, almost always empty | 190 | 340 | | Mostly the 24 bytes of an empty array |
| **Positions** | **2,767** | **3,674** | | |
| `SourceRef` objects, 40 of 48 bytes | 1,924 | 2,565 | | As numbers 344 |
| The list for a debugger | 487 | 702 | | Only when a debugger asks |
| The array of them | 356 | 407 | | Not needed |
| **The text of the source** | **2,053** | **2,430** | | Only when a debugger or a host asks |
| **Symbols** | **1,829** | **2,485** | | |
| `SymbolRef` objects, 22 of 48 bytes | 1,080 | 1,440 | Those of upvalues and local names are needed | As numbers 180 |
| Arrays of them | 749 | 1,045 | Part of it | As numbers 230 |
| **Texts** of names and constants | 970 | 1,082 | | Stay |
| **The rest**: closures, `SourceCode`, the chunk, lists of names | 454 | 599 | | Stays |

The parts of `src/Unity/Samples` (9 files, 10 KB, a fifth to a half of it comments) come out the same way at 19.4 KB: stack
code 36%, the text 11%, symbols 11%, positions 11%.

**After the scripts ran** there are caches: 1,225 bytes more for each KB after one run of each file, when 53% of the sites had one; 2.3 KB if
all had [C]. They are the price of fast field reads.

**From bytecode** a load holds 15.6 KB: no text and no register code [C]. With register code in dumps it gains about 5.

## The five, in detail

**1. No stack code.** What goes: the instructions, their positions, sites, constants and names, `RegisterProto.Stack` and an address in each
`RStatement`. `feat/registers-own-frames` adds 0.3 KB for what register code then has to know itself, so 9.7 KB net.

**2. Positions as numbers.** A position is a line and a column, twice, and all of these 10,000 fit into four 16-bit numbers [C]. That is 8 bytes instead of 48
for the object, 8 for its place in an array and 12 in the list; as differences to the one before, as Lua keeps its lines, 4.2 bytes. An error makes one
`SourceRef` when it asks. A longer line needs a second, wider table or a cut at 65,535. What makes it more than small: `SourceRef` is a promised public type
with a settable `Breakpoint`, and the debugger marks breakpoints in the object that the instruction shares. The objects have to be made
when a debugger attaches, once, and then be the ones that every later question gets. The branch of 2026-12-24 that ignored this failed
59 debugger tests ([proposal 3](2026-12-24-collection-length.md#three-proposals)). It also takes 40 objects for each KB from a full collection.

**3. No text.** After a load nothing in the engine reads the text. Errors take the chunk's name from `SourceCode` and the line from the
position; the readers are `SourceCode.Code`, `Lines` and `GetCodeSnippet`, for debuggers and hosts [C]. `SourceCode` already answers "" for a text that is gone. Two ways:

- *An option of the script*, on by default in the Unity editor and with a debugger, off in a release player. All 2.1 KB go. A host that shows a line
  of code beside an error turns it on.
- *One byte for a character* when all are ASCII, as they were in these files: 1.0 KB (1.2 on IL2CPP), and nobody notices anything. The
  string is made again when somebody asks.

**4. Symbols as numbers.** 57 references to 22 objects. What a run needs of an upvalue is its kind and index; the name is for errors and `debug`.

**5. Empty arrays.** 11 of the 43 arrays that the functions in a KB have are empty and take 24 bytes each (48 on IL2CPP): `GrowingArray.ToArray` makes a new
one of length 0 each time.

**Not proposed: making the debugger's tables again from the text** when somebody attaches. It needs the text, 2 KB, and what it
would save, positions, statements and scopes as numbers, takes 0.8 KB.

## Commands

```sh
export WORK=/tmp/parser; p=src/DevTools/Research/Parser
mise exec -- $p/build.sh new
mise exec -- dotnet $WORK/new/core/loads.dll census . $p/sources.txt               # the table
BYTECODE=1 mise exec -- dotnet $WORK/new/core/loads.dll census . $p/sources.txt    # from a dump
mise exec -- dotnet $WORK/new/core/loads.dll kept . $p/sources.txt                 # the heap alone, also as IL2CPP code
lua5.2 $p/kept.lua $(ls $(grep -v '^#' $p/sources.txt))                            # Lua
```

The numbers are the same in each run, but for 0.6% of the heap's. On a machine without .NET 8, set `DOTNET_ROLL_FORWARD=Major`.
