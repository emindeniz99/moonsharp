# The garbage of a load: tree, scopes, lists and the lexer's reads

Date: 2026-12-24. Branch: `perf/load-speed`, made from `batch/2026-12-24-s` at `2618b34e`. Harness:
[src/DevTools/Research/Parser](../../src/DevTools/Research/Parser/README.md) (the modes `reload` and `texts`,
`allocs.py`, `reads.py`). Earlier work on the same path: [2026-12-24-parser.md](2026-12-24-parser.md).

Every statement below was measured here unless it says otherwise. Marks: [C] confirmed by a measurement or a
test of this branch, [S] from another note or a message of another branch's author, [U] not confirmed.

Machine: 4 cores of an Intel Xeon at 2.1 GHz (a shared virtual machine), 15 GB, Linux 6.18. .NET 8.0.32 and
.NET 10 (NativeAOT), Mono 6.8.0.105, valgrind 3.22.0. Instructions are counted by callgrind and repeat to
0.1%. Bytes repeat to 0.01%. Times are thread CPU time, best of a run, and other work ran on the machine: the
spread is said with each.

## The question

[S] As IL2CPP code a load of 4.9 KB of source takes 1,089 us and makes 481 KB of garbage, where another
engine takes 656 us and makes 47 KB; 13% of the instructions are the collector marking and 10% the clearing
of new memory (`src/DevTools/Research/Rivals` of batch r). Games load at their start and at each hot reload,
on phones. The aim was half the garbage and 25% less time on Mono and as NativeAOT code, with the same
bytecode, and without a new compiler.

**Neither aim is reached.** A load makes 23% less garbage and takes 10 to 14% less time on Mono, 4 to 6% as
NativeAOT code. A third of what a load allocated outside its code arrays is gone; the arrays themselves, 38%
of what is left, belong to the branch that gives each chunk its own (below).

## Two bases

[C] On `batch/2026-12-24-s` every chunk appends to one array of instructions that the Script owns and that
grows by half: 274 KB of the 698 KB of a load on Mono are that growth, and 138 KB stay with the Script after
each load. `perf/chunk-code` (`a733c397`) gives each chunk its own array and ends both. The code of this
branch stays out of `ByteCode`'s arrays; the numbers are given on both bases, and "with chunk code" means
`2618b34e` with `a733c397` merged in a scratch copy, then with this branch merged into that. The two merge
without a conflict.

## Bytes per kind, before anything changed

`loads reload` is what a hot reload does: one Script loads the same 4.9 KB text again with `load()`, and the
function of the last load is dropped. Mono's allocation profile of 200 such loads, by type and call site
(`allocs.py`), with chunk code [C]:

| Kind | Bytes per load | Objects | What |
|---|---:|---:|---|
| Code arrays | 170,212 | 195 | The chunk's instructions and lines, reserved and then copied to their exact size; the `int` lists of jumps |
| Lists and arrays of the tree | 106,576 | 1,678 | `List<Expression>` and its array per call, return and assignment; `List<Statement>`; a linked `Node` per operand of a chain; a `Stack<Pending>` per chain; `HashSet<string>` per function |
| Tree nodes | 84,783 | 1,475 | 40 to 104 bytes each, 16 of them a `Script` and a loading context that no node reads after its constructor |
| Scopes | 79,868 | 1,103 | A `Dictionary<string, SymbolRef>` with its entries per block that has a local (12.8 KB), its `ValueCollection`, `List<BuildTimeScopeBlock>` per block, a delegate and a closure per function |
| Source references | 43,412 | 382 | A `SourceRef` per statement and call, and the arrays that hold them |
| Strings | 40,873 | 255 | 29,624 of them are the text that the script itself concatenates for `load` |
| Values and guards | 19,977 | 620 | A boxed `DynValue` per field name and literal; an object per `ByteCode.EnterSource` |
| Other | 2,050 | 54 | |
| **All** | **547,751** | **5,763** | |

On batch s the code arrays are 318,443 bytes and all is 698,182; the other rows are the same to 2%.

## What was done

One commit each; the dumps and errors of all sources were compared after each (below).

| Commit | What | .NET 8, bytes per reload (batch s) |
|---|---|---:|
| | before | 600,453 |
| `19650d12` | The locals of a block wait in an array of name and symbol; a dictionary only from the 17th local | 582,824 |
| `6436b8f8` | An operator chain is parsed into one shared array of items and compiled over one shared stack, not a linked list and a `Stack` per chain | 557,221 |
| `0bf44074` | No `Script` and no loading context in a node | 534,081 |
| `82c8ad99` | Lists of expressions, targets and statements are arrays of their exact length | 512,934 |
| `e07f768d` | One array of fields for a table constructor, not a list of pairs and a list of positions | 506,925 |
| `e2ed1603` | A function defines its parameters without a `HashSet` (up to 8 names are compared one by one) and stores itself without a delegate | 497,340 |
| `2d620a80` | An `if` keeps one jump per block and a loop makes its list of breaks at the first `break` | 493,008 |
| `196383f8` | `ByteCode.EnterSource` returns a struct | 485,763 |
| `6e632499` | The items of a list wait on one typed stack per kind until their array is made; no `List` per list | 486,520 |
| `f752fa92` | The lexer reads each character once or twice (below) | 486,531 |
| `7923345b` | One or two items are stored without `Array.Copy`; a local is found by reference and length first; a location is concatenated, not formatted | 486,508 |
| `7507abea` | Fix of `6e632499`: `a, b += 1` is an error again | 486,506 |

Which of the buffers a load uses again [C]: the chain of operands and operators, the stack of the chain's
compiler, and the three stacks of waiting expressions, statements and names. All belong to the load
(`ScriptLoadingContext`, `LoopTracker`) and are garbage with it; none is kept by the Script, so nothing has
to be bounded or cleared for the next load. What need not exist at all [C]: the dictionary of a block, the
linked node per operand, the lists and their second arrays, the set of parameter names, the delegate and the
guard object.

## Result

Bytes and objects of a reload on Mono, by kind, with chunk code [C]:

| Kind | Before | | After | |
|---|---:|---:|---:|---:|
| Code arrays (not this branch) | 170,212 | 195 | 161,284 | 13 |
| Lists and arrays of the tree | 106,576 | 1,678 | 43,389 | 537 |
| Tree nodes | 84,783 | 1,475 | 63,100 | 1,475 |
| Scopes | 79,868 | 1,103 | 62,235 | 802 |
| Source references | 43,412 | 382 | 43,412 | 382 |
| Strings (29,624 the script's own) | 40,873 | 255 | 35,537 | 197 |
| Values and guards | 19,977 | 620 | 12,728 | 318 |
| Other | 2,050 | 54 | 2,199 | 55 |
| **All** | **547,751** | **5,763** | **423,884** | **3,780** |

| | Batch s | | With chunk code | |
|---|---:|---:|---:|---:|
| | before | after | before | after |
| Bytes per reload, Mono | 698,182 | 573,888 (-17.8%) | 547,751 | 423,884 (-22.6%) |
| Objects per reload, Mono | 5,700 | 3,716 | 5,763 | 3,780 (-34%) |
| Bytes per reload, .NET 8 | 600,444 | 486,506 (-19.0%) | 523,740 | 410,220 (-21.7%) |
| Bytes per KB of the 46 sources, .NET 8 | 67,744 | 56,807 (-16.1%) | | |
| Instructions per KB, Mono 6.8 | 730,557 | 661,414 (-9.5%) | 751,410 | 683,016 (-9.1%) |
| Instructions per KB, .NET 8 | 731,685 | 666,204 (-8.9%) | 705,237 | 629,086 (-10.8%) |
| Bytes kept per reload | 137,807 | 137,807 | 177 | 177 |

Without the code arrays and the script's own text, a reload with chunk code allocated 347,915 bytes and
allocates 232,976 (-33%).

Time of a load of the 46 sources, ns per KB, best of each run, the two builds in turns under the benchmark
lock, with chunk code [C]:

| Runtime | Before | After | |
|---|---|---|---|
| Mono 6.8 (30 loads a run, 4 and 3 runs) | 107,904 to 110,001 | 93,248 to 98,722 | -10 to -14% |
| Mono 6.8 (5 runs with other work on the machine) | 112,953 to 175,977 | 94,924 to 123,205 | spread too wide to add to it |
| NativeAOT, .NET 10 (200 loads a run, 5 runs) | 59,597 to 65,016 | 55,923 to 59,155, one run 67,396 | -4 to -6%; three runs of the same build: 59,844 to 61,086 |
| .NET 8 (200 loads a run, 3 runs) | 52,967 to 54,147 | 48,347 to 48,869, one run 65,781 | -9% |

The medians of these runs differ by up to 40% between two runs of one build, so only the best is used.

## The lexer's reads

[C] Counted on Mono with the string indexer as a call, as it is in il2cpp's C++
(`MONO_ENV_OPTIONS="-O=-intrins,-inline"`, `reads.py`): 2.76 reads for each character of source, now 1.39.

| Reads per character, by the function that reads | Before | After | |
|---|---:|---:|---|
| `Lexer.ReadNameToken`: the end of a name | 0.41 | 0.41 | takes the hash of the name in the same loop now |
| `NameTable.Hash` and `NameTable.Get`: the hash, then two reads per character to compare | 0.95 | 0 | the comparison is one call of `string.CompareOrdinal`, whose loop inside the core library is not in this count |
| `Lexer.SkipWhiteSpace` | 0.40 | 0.40 | returns the character after the white space, which the token read again |
| `Lexer.CursorChar`: the first character of a token, and the character and the one after it for each step | 0.71 | 0.30 | tokens of one character move the cursor only; long strings and comments still go step by step |
| Strings, numbers and the rest | 0.29 | 0.29 | |

The source stays a `string`. A `char[]` of it would make the 1.39 reads inline for il2cpp, where an array
read is a bounds check and a load and a string's character is a call. It costs 2 bytes of garbage per
character for every load and every `json.parse`: 9.8 KB for the 4.9 KB text, against 5.3 KB of strings that
this branch saved. By the condition set for it (no more memory during a load than is saved elsewhere) it is
not taken. [U] What the call costs il2cpp per character was not measured here.

## A chunk's own array: exact at the end, with a reserve that is garbage

[C] With `a733c397` a chunk's array ends at its exact size and keeps no slack: `ByteCode.Seal` copies it
(`Trim`). The array that is filled before that is reserved once from the number of tokens
(`Loader_Fast.cs:64`, tokens times 1.125), so it does not grow either. For the 4.9 KB text that is 77,920
bytes of instructions and 9,768 of lines reserved, then 64,768 and 8,120 copied: the reserve, 87.7 KB, is
garbage at each load, 21% of what a reload still allocates. A Script that kept the reserve for its next load
would bring a reload to about 336 KB (-39% from the 548 KB before); it would then keep 16 times the largest
source it has loaded, 1.4 MB for 88 KB of source, unless a bound drops it. That choice belongs to that
branch.

## The same bytecode

[C] `loads texts` prints the length and a hash of the dump of each source, or its error, for the source as it
is, with CRLF and CR line ends, with Luau's syntax on, and for damaged forms of each. Before (`2618b34e`) and
after (`7507abea`), as Lua 5.5 and as Lua 5.2 (`LOADS_LUA=5.2`):

| Sources | Lines compared | Of them dumps | |
|---|---:|---:|---|
| The 46 of `sources.txt`, 300 damaged forms each, Lua 5.5 | 24,334 | 12,571 | the same |
| The same, Lua 5.2 | 24,334 | 12,764 | the same |
| Every script of the conformance corpus (387 texts of the suites, the 5 scripts, the 18 Lua 5.2 cases), 40 damaged forms each, Lua 5.5 | 30,340 | 9,254 | the same |
| The same, Lua 5.2 | 30,340 | 8,963 | the same |

With chunk code, the 46 sources before and after this branch: the same.

[C] The comparison did not see the one fault of this branch. `6e632499` accepted `a, b += 1`; no source and
no damaged form has a compound operator after two targets. Two unit tests
(`CompoundAssignment_WithMultipleTargets_IsSyntaxError`, `FloorDivAssign_WithMultipleTargets_IsSyntaxError`)
failed and `7507abea` fixes it. The damaged forms change one character; they do not make a statement of
another shape.

## Memory kept after a load

[C] Nothing that was not kept before. With chunk code a reload keeps 177 bytes before and after (the
script's counter). On batch s it keeps 137,807 bytes before and after, the growth of the shared code array.
The stack of the chain compiler lives in the `LoopTracker`: on batch s that belongs to the Script and holds
at most 256 entries of 24 bytes (6 KB, and no reference into the tree); with chunk code it goes with the
chunk's compiler.

## Tests

`LoadBuffersTests.cs`: seven programs for the paths that changed (locals by name and in order, operator
chains, lists of values and targets, table constructors, parameters and function statements, jumps of `if`
and `break`, names and single characters in the lexer), each with the output of Lua 5.2.4 and of Lua 5.5.1.

On the machine above, x64 Linux, at `7507abea`: the unit suite on .NET 8 and .NET 10, as Lua 5.5 and as Lua
5.2, 2456 of 2456 with 2 skipped each; the embedded runner 2373 of 2374 with 3 skipped and none failed; Mono
(`net45`) 2260 with 116 skipped and none failed; the corpus 454 of 454 from source, under tr-TR and from
bytecode; HostCheck passed. The size of the `netstandard2.0` DLL is 702,464 bytes before and after. Not run:
Unity and IL2CPP, a phone, ARM64, macOS, Windows, the browser and Java hosts.

## With register code

Added 2026-12-25, after the join with `batch/2026-12-25-a` (`9fd8bc97`), which has the register engine on by default:
`091b2e12`. Same machine, the 239 KB of `src/DevTools/Research/Parser` (45 sources load, 232 KB, 1,246 functions with the
chunks; all of them get register code, none falls back). `REGISTER_VM=0` before the harness loads without register code.

Instructions per KB of source (`count.sh`, callgrind) and bytes per KB (`bytes`, .NET 8) [C]:

| | Batch, register code | Batch, without | Joined, register code | Joined, without |
|---|---:|---:|---:|---:|
| Mono 6.8, instructions | 724,921 | 734,683 | 649,506 | 665,267 |
| .NET 8, instructions | 771,966 | 731,295 | 702,076 | 665,404 |
| .NET 8, bytes | 75,511 | | 64,484 | 58,141 |

So this branch takes 10.4% of the instructions of a load with register code on Mono and 9.1% on .NET, and 14.6% of the
bytes. Times on this machine vary too much to cite (best of 40 loads of all sources on Mono: 37.2 ms for the batch, 24.2
joined). IL2CPP and NativeAOT were not measured [U].

Where a load with register code goes on Mono, joined (`phases.py`, which has a phase for the register compiler now) [C]:

| Step | Share | In it |
|---|---:|---|
| Lexer and tokens | 29.9% | `NameTable.Get` 3.4%, the token struct 6.8% |
| Syntax tree | 15.2% | plus the lists that wait for their arrays (`WaitingList`), 3.9% |
| Scopes | 7.5% | `BuildTimeScopeBlock.IndexOf` 1.7% |
| Stack code | 21.1% | plus the growth of its arrays, 2.9%; `AddField` and `AddConstant`, which look a name up in a dictionary, 4.1% of it |
| Register code | 10.7% | plus what it calls in the class library: four `List.ToArray` 2.1%, its dictionaries of constants 0.5%, clearing them 0.3% |
| The name of each function | 2.0% | `SourceRef.FormatLocation` and a join for `<file:(line,from-to)>`, made at load for a name that only an error or a debugger reads |
| Other | 11% | the stack probe of the recursive descent 1.2%, `DynValue.NewString` 0.8% |

Without register code the stack code is fused, 18.5% of that load on Mono (11.9% on .NET); with it fusing does not run, which
is why the two loads cost nearly the same on Mono.

What the register compiler allocates: 6,343 bytes per KB of source, 1,183 bytes for a function [C]. Per KB: `RInstr[]` 1,612,
`int[]` (the stack address of each instruction) 1,077, `LuaValue[]` (constants) 977, `RStatement[]` 709, `RegisterProto` 451,
`SourceRef[]` 384, `RegisterCandidate` 322, `RScope[]` 322, dictionary entries 322, `FieldCache[]` 258.

**Does the stack code have to be made at load?** For none of the 1,246 functions is it run. What making it costs: 21% of
the instructions of a load on Mono (17% on .NET) and `CodeInstruction[]`, 22.4 KB of the 64.5 KB per KB of source, 35% of
the bytes of a load. What stands in the way, by reading `RegisterCompiler.cs`, `RegisterProto.cs` and
`Processor_Registers.cs` [C]:

1. The register compiler runs after the stack compiler and takes addresses from it: each tree node keeps the address of its
   stack instruction (`Address`, `EndAddress`, the `Address` of a table field), and `RegisterProto.Stack` has one for
   each register instruction. A function is known by the address of its entry in the stack code (`AddRegisterCode(c.Address)`,
   the closure instruction).
2. An error reads stack code: its position (`SourceOf(StackAddress(..))`), the name of the variable in "attempt to index
   local 'x'" (`Processor_VariableNames` decodes the instructions before the address) and the name of the called function
   (`CalleeName`). A script that uses `pcall` as control flow would need it at once.
3. The caches of names are shared with the stack instruction.
4. A debugger that attaches goes on in stack code at the statement (`RegisterProto.Statements`), and breakpoints are addresses.
5. A dump is stack code.
6. The shapes that still leave register code for stack code at run time (asked of the session that lists them).
7. Making it later needs the tree, which is the larger part of the garbage of a load, or the source and a second parse that
   gives the same addresses: the work and the memory of a load would then be counted in the middle of an error, under the
   limits of that moment.

A step between: a pass that only counts addresses, so that the tree gets them and no instruction is stored, keeps the walk
(most of the 21%) and saves the arrays (the 35% of bytes); the stack code of a chunk would then be made from the source on
the first error, dump or debugger. Not built; the lead decides.

## Left

0. [C] With register code (above): four `ToArray` per function (2.1%), an allocation and a copy each that only one array
   per chunk instead of one per function would end. Tried and not kept: the constants of a function found by a scan
   instead of the register compiler's three dictionaries, 635,927 to 632,993 instructions per KB on Mono (0.5%) and
   694,827 to 695,574 on .NET 8, for 60 lines. The `Dictionary<string, int>` that a profile shows at 2.1% is mostly
   `ByteCode.AddField` of the stack compiler (2.5% with what it calls), which ends with the stack code.
   The name of a function without one of its own is made when it is asked for since
   `perf/load-speed` (`Emit_FunctionEntry`, `ByteCode.NameOf`): 649,506 to 635,927 instructions per KB on Mono (2.1%),
   702,076 to 694,827 on .NET 8, 64,484 to 63,278 bytes; the dumps and the errors of every source in 40 damaged forms each
   are the same bytes (`loads texts`).

1. [C] The reserve of a chunk's arrays (above): 87.7 KB of the 424 KB.
2. [C] Source references: 361 objects of 56 bytes and 23 KB of arrays per reload, a tenth of what is left. A
   chunk keeps them for error messages and debuggers; a struct in the chunk's array would end the objects and
   change `SourceRef`, a public class.
3. [C] A boxed `DynValue` per field name and literal (318 objects, 12.7 KB). `IndexExpression`,
   `TableConstructor` and `LiteralExpression` make it to hand it to `ByteCode`, which takes a `LuaValue` out
   of it; emitters that take the string end it. They are in `ByteCode`, so after chunk code.
4. [C] Scopes: a `BuildTimeScopeBlock` is 136 bytes, most of them for `goto`, labels and `<close>` that few
   blocks have; a `SymbolRefExpression` (391, 40 bytes) per use of a name; 167 arrays of `SymbolRef`.
5. [C] The lexer on Mono was 30% of a load. Two attributes took a tenth of it (2026-12-25, after the merge of
   `batch/2026-12-25-c`): `AggressiveInlining` on the constructor of `Token` and on `Lexer.Current`, which every question
   of the parser about the current token calls. Per KB of source: 657,588 to 639,857 instructions on Mono (2.7%), 642,456
   to 635,738 on .NET 8 (1.0%); the lexer is 26.9% of a load on Mono now. Whether il2cpp inlines them is not measured [U].
   Tried first and not possible: the token written in place, which needs a struct that is not readonly, and then every
   method called through `ref readonly` copies its 40 bytes unless it is a readonly member, which C# 7.3, the language
   version of the library, does not have. Each number and each string still makes its text with `Substring` (2.7%).
6. [C] Fusing is 18% of a load on Mono (`InstructionFusion.OpAt` alone 4.7%) and emitting 20%.
7. [U] IL2CPP and a phone: nothing here was measured there.
