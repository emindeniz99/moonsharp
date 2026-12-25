# A JavaScript engine in C#: which way, and its design

2026-12-25. A paper study: four code bases read, nothing built, nothing timed. Marks: [C] read in source or counted by a
command, [S] taken from a project's own documents or from another note of this repository, [U] an estimate or a judgement
of this note. Every number of time, size and work for an engine that does not exist is [U], also where the mark is not repeated.

The goal, as the owner set it: a JavaScript engine in C#, the best in speed and size, tested with test262, that runs in Unity on
phones (IL2CPP, no code made at run time), on .NET and in the browser. The numbers to beat, nine games on a Moto G Play
([2026-12-25-engines-on-a-phone.md](2026-12-25-engines-on-a-phone.md)) [S]: our Lua engine 1, QuickJS in PuerTS 1.7, Jint 9.2,
V8 without its compiler 0.48; downloads +1.27 to +1.38 MB, +1.26 MB, +4.89 MB, +6.95 MB.

## Sources

| What | Commit | Licence | How it was read |
|---|---|---|---|
| QuickJS-ng, `quickjs-ng/quickjs` | `d1593db5c1a9da7dd94911eaddfb91006b26fe42` (2026-12-25) | MIT | `quickjs.c` (68,844 lines), `quickjs.h`, `quickjs-opcode.h`, `libregexp.c`, `docs/`, `test262.conf` |
| Okojo, `akeit0/okojo` | `f4173296ba41df36a15cdd0d90e01ecead66b120` (2026-11-19) | MIT | `src/Okojo.JavaScript` and its four required projects, `docs/`, `TEST262_PROGRESS.md`, `git log` |
| Jint, `sebastienros/jint` | `7e3b7912fb5e4e7d24b149b5b17b0540d711d356` (2026-12-24) | BSD-2-Clause | the `Jint` project, `Jint.Tests.Test262`, `CREDITS.txt` |
| test262, `tc39/test262` | `3bdf15a6e251c469fea90cc613486b84272785a7` (2026-12-20) | BSD-3-Clause | counted with [2026-12-25-test262-count.py](2026-12-25-test262-count.py) |
| TypeScript, `microsoft/TypeScript` | `89f33179f4362995cc4a9d523e49493f52127b31` (2026-12-23) | Apache-2.0 | its test cases counted by folder (`tsc/testdata`); no file read |
| This repository | `fc746b07` (`batch/2026-12-25-g`) | | `src/MoonSharp.Interpreter`, the notes named below |

File and line numbers of the three engines are of those commits. No code of them is in this repository. Where the design below
takes a part of one, the part and its licence are named in "Parts of others".

## The answer first

1. **The way: a new core of ours (C), not a fork.** Okojo cannot be made safe and small without rewriting what makes it fast, Jint's
   value cannot be changed in steps, and QuickJS-ng's code is built around a memory model that C# does not have. What each of them
   is worth to us is a part, not a base: Okojo's regular expressions and parser, Jint's number-to-text code, QuickJS-ng's compiler
   passes and library as the text to follow, test262 as the judge.
2. **A new engine beside the Lua engine, not one engine for two languages.** The patterns that we proved carry over (value struct,
   struct instructions with registers, caches that check and never go stale, errors without exceptions, limits, the dump check, the
   binding generator). The loop, the compiler and the object model do not.
3. **One engine runs `.js` and `.ts` files, from the first day** (the owner's wish of 2026-12-25). The parser skips types as it
   reads them and compiles the five things of TypeScript that are code; there is no second pass, no JavaScript text in between and
   so no source map. The engine never checks a type: the editor does, with `.d.ts` files made from the C# types that a game binds
   ("[TypeScript from the first day](#typescript-from-the-first-day)").
4. **Two measurements decide before work starts,** both running in other sessions today: what Okojo does as IL2CPP code, and how far
   JavaScript gets on our register engine. This note says what result of each would change the advice
   ("[What would change this advice](#what-would-change-this-advice)").
5. **What it will not be.** Not the fastest JavaScript on a phone: V8 without its compiler is at 0.48 and with it at 0.06 [S]. It can be
   the fastest that is managed code, the only one where a fault is an exception and a script has limits, and one build for iOS,
   Android, consoles and the browser. And not 1 MB: the library of JavaScript is three times that of Lua. Expect +1.8 to +2.8 MB of
   download for 95% of the tests in scope, +1.2 to +1.5 MB with the library groups that a game names ("[Size](#size)").
6. **When to stop:** the first milestone has a number. If the nine games are not at 2.0 times our Lua or better as IL2CPP code, the
   engine is no better than QuickJS in PuerTS, which exists.

## The four ways

### A. Fork Okojo

What it is [C]: 122,106 lines of C# in the core assembly (`Execution/` 80,098, `Objects/` 15,844, `Compiler/` 11,473, `Parsing/`
8,462), which needs four more projects: regular expressions 46,072 lines (about 39,000 of them generated Unicode tables, the engine
about 7,000), `Globalization` 7,408 with 136 KB of data, `Unicode`, `Numerics`. A register machine with an accumulator, after V8's
Ignition (`Bytecode/JsOpCode.cs:3-10`), 162 opcodes in a byte stream, shapes with a transition table, caches per place of the
code, ropes and slices, an own parser with a flat tree, an own backtracking engine for regular expressions with a step limit, a
debugger with a DAP server, modules. One author, 567 commits on 39 days between April and November 2026; the README calls it
"experimental" and "prerelease". No CI job runs its unit tests or test262.

Read with a strict eye:

- **It is not safe C#, and its speed rests on that** [C]. No `unsafe` keyword, but 566 uses of `Unsafe.` in the core, 401 of them in
  the loop and the VM (`JsRealm.VmLoop.cs` 267, `JsRealm.Vm.cs` 134). The program counter is a `ref byte` moved with `Unsafe.Add`
  (`VmLoop.cs:1207, 1259`); a register is `Unsafe.Add(ref registerRef, operand)` with no bounds check (`:1477`); the header of a
  frame is read by reinterpreting slots of the value stack (`:1216`); objects are cast with `Unsafe.As` without a type check
  (`JsValue.cs:328`, `JsObject.cs:75`). A wrong operand from the compiler reads or writes outside the registers silently. Under
  our first design rule that is a rewrite of the loop, the frames and the objects with inline slots (`[InlineArray]`).
- **It is written for .NET 10 and its compiler** [C]. Every project is `net10.0` with `LangVersion 14`: about 152 primary
  constructors, `required`, collection expressions, `field`, `InlineArray`, `Rune`, `Half`, `Int128`, `SearchValues`,
  `FrozenDictionary`, `[GeneratedRegex]`. All tuning is against RyuJIT with profile data on x64
  (`docs/performance/OKOJO_VM_OPTIMIZATION_INSIGHTS.md:12`). Unity, IL2CPP and Mono are named nowhere; NativeAOT is "intended"
  (`README:30`), with no measurement.
- **A JavaScript `throw` is a .NET exception** [C] (`VmLoop.cs:3139`, caught at `:3244`). On IL2CPP an exception costs microseconds;
  we removed them from our loop for that reason ([2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md)).
- **Missing for our use** [C]: no memory limit; C# may re-enter the loop 16 deep (`JsRealm.Vm.cs:22`); no bytecode on disk
  (`TODO.md`); no `with` and no direct `eval` by decision (`tools/Test262Runner/SkipList.cs:197-277`); `Intl` is a hard part of
  the core.
- **Its own numbers** [S], all on .NET 10 with its compiler: in its screen of small programs it takes 1.95 times the time of
  the engine it compares with, where QuickJS takes 0.88 and V8 without its compiler 0.48
  (`docs/performance/OKOJO_QUICKJS_MICROBENCH.md`): about 2.2 times QuickJS's time, and 2.30 times in its later table (line 74 there), with every unchecked access in place. It is
  two to three times as fast as Jint in small programs (`benchmarks/README.md`); parsing and compiling is slower than Jint's on
  all twelve scripts of Jint's suite. Its test262 table is of
  2026-04-17, about 410 commits old: 42,910 of 53,432 files passed (80.3%), 10,054 skipped, all of `annexB` among them.

| | |
|---|---|
| On the first day | A working engine on .NET 10 only. In Unity: nothing; it does not compile for `netstandard2.1`. |
| To the nine games in Unity | Bring 180,000 lines down to what Unity has, then rewrite the loop, frames and objects without `Unsafe`: 6 to 10 weeks [U], and then it is no longer the engine that was measured. |
| To most of test262 | Short after that, if the library survives the port: this is its one real advantage. |
| Risk | High. One author, no release, no user known to us, tuned for a runtime that we do not ship on. We would own 180,000 lines that we did not write, from the first day. |
| Speed at the end | By its own tables 2.2 to 2.3 times QuickJS's time with a compiler at run time; as IL2CPP code unknown; another study measures the unchanged engine. Without `Unsafe` it is a different loop. |
| Size at the end | Large unless `Intl` and the Unicode tables are cut out of the core. |
| Lost by leaving its updates | Everything at once: a port to C# 9 and safe code cannot take a later commit of a C# 14 code base. |

### B. Fork Jint

What it is [C]: 358,812 lines in the `Jint` project. `Native/` (the library) 133,006, of which `Intl` 35,040 and `Temporal` 22,660;
`Runtime/Interpreter` 26,756 (a tree-walking interpreter over Acornima's tree); an own engine for regular expressions 25,423;
`WebApi` 88,244. It runs in Unity today and passes 99.9% of test262 by its README, with `Intl` and `Temporal` and two data
libraries. It already has shapes (`Native/Object/Shape.cs:27`) and caches in the nodes of the tree
(`JintMemberExpression.cs:48`): the 9.2 is not for lack of them.

The lead's question: what of the 133,000 lines of library survives when a value is no longer an object?

- A value is `abstract class JsValue` (`Native/JsValue.cs:24`) with 15 direct subclasses, among them things that are not values
  (`Environment`, `ModuleRecord`). In `Native/` alone: 4,172 uses of `JsValue`, 931 function signatures
  `(JsValue thisObject, JsValue[] arguments)`, 449 type tests, 203 `ReferenceEquals`, 1,131 null tests [C].
- 70 to 80% of the lines would survive a struct with the same member names, because the built-ins are declared with attributes
  and go through `TypeConverter` (907 `[JsFunction]`) [U]. **But the change cannot be made in steps**: a struct and a class of the
  same name cannot live side by side over 8,000 uses and a public API. It is one pass over 315,000 lines with no green state in
  between. "As happened in this repository" does not hold: our `DynValue` stayed a class at the border while `LuaValue` grew
  inside, and MoonSharp was a tenth of that size.
- The interpreter could be replaced in steps (a bytecode function beside the tree, per function), but generators and `async`
  re-run the tree with a resume state per node (185 uses of `IsResuming`), and a throw that crosses a call is a .NET exception
  (1,055 `Throw.*` sites in `Native/`) [C].
- It is not safe C# either: 145 `Unsafe.`, 97 `stackalloc`, 17 `unsafe` [C]. And `LangVersion latest`.

| | |
|---|---|
| On the first day | Everything, in Unity, at 9.2 and +4.89 MB. |
| To the nine games at a useful speed | The value change (4 to 8 weeks with nothing green [U]), then a new interpreter: the same work as a new core, done inside a larger house. |
| To most of test262 | It has it; keeping it through both changes is the work. |
| Risk | Medium for correctness, high for the goal: the library that survives is the part that makes it 4.89 MB. `Native/` without `Intl` and `Temporal` is still 75,306 lines, three times our whole trusted base. |
| Speed at the end | That of the new core, less what a library written for objects costs when it is called with structs. |
| Size at the end | +2.5 to +3.5 MB [U]. Never 1 MB. |
| Lost by leaving its updates | Upstream moves fast (5.0 in beta); after the value change no commit merges. |

### C. A new core of ours, with parts of others

| | |
|---|---|
| On the first day | No JavaScript runs. We have: the patterns and tools of the Lua engine, a test262 runner, the nine games in JavaScript (`src/DevTools/Research/VmLoops/games.js`), three engines to read. |
| To the nine games | 4 to 6 weeks [U]: values, objects with shapes, the compiler for the plain language, a loop, twenty library functions. |
| To most of test262 | 80% of the tests in scope 3 months after the games, 95% 3 more [U]. The library is the long part, whichever way is taken. |
| Risk | Schedule, not soundness. Every line is ours, safe, and written for IL2CPP from the first day. |
| Speed at the end | 1.3 to 2.0 times our Lua on the phone [U]: the loop is the one that we measured, JavaScript's semantics cost more per instruction (see "Speed"). |
| Size at the end | See "Size". |
| Lost | Nothing; there is no original. Parts taken from others are small and stable (number text, regular expressions), and each can be compared with its origin by a test. |

### D. Translate QuickJS-ng to C#

QuickJS-ng is the proof that a whole engine fits in 69,000 lines of C. What a translation would carry over, and what not:

- **Its memory model is in every function** [C]. Values are counted (`JS_VALUE_HAS_REF_COUNT`, `quickjs.h:400`), every path frees
  what it took, cycles are found by a pass of its own (`JS_RunGC`, `quickjs.c:7787-7918`). A string is appended in place when its
  count is 1 (`:5857-5873`). Weak references are records that the free of an object walks (`:64298-64345`). The memory limit is
  the allocator's (`:2096`). None of this exists under .NET's collector; a translation deletes it line by line and must find
  other answers for the last three.
- **Its machine is the kind that we left** [C]. A stack machine (`docs/docs/developer-guide/internals.md:9`), 252 opcodes of 1 to
  11 bytes, dispatch by computed goto (`quickjs.c:18545`), frames on the C stack with `alloca`, handlers of `try` as values on
  the operand stack (`JS_TAG_CATCH_OFFSET`, `:19735`), the return address of a `finally` as a plain integer on that stack, with
  the comment "XXX: should have a different tag to avoid security flaw" (`:19744`). On our engine registers take 0.59 to 0.72 of
  the stack code's time [S]. And it has **no caches at a place of the code**: its documents list "Polymorphic inline caching"
  (`docs/docs/diff.md:44`), the code has none; `OP_get_field` walks the shapes by hash every time (`:20031-20050`).
- **Its bytecode is not checked** [C]: "Loading untrusted bytecode ... is equivalent to executing untrusted native code"
  (`SECURITY.md:9`).
- A tool that translates C gives pointer code, which the first design rule forbids. By hand it is a rewrite that keeps the
  weakest parts of the design.

What it is worth without its memory model: the best text to follow. The parser that writes code without a tree and the two
passes after it (`resolve_variables`, `resolve_labels`), about 14,000 lines; the library as tables of functions
(`JSCFunctionListEntry`) made on first use (`JS_PROP_AUTOINIT`); the answers to every corner of the language, each findable by
its opcode. Read it, do not translate it.

| | |
|---|---|
| On the first day | Nothing. |
| To the nine games | 8 to 12 weeks [U], most of it the translation of parts that the games do not need. |
| To most of test262 | Soon after: QuickJS-ng's list of known failures has 42 files (`test262_errors.txt`) [C]. |
| Speed and size at the end | A stack machine without caches in safe C#: slower than C, by our own numbers. Size near C's. |
| Lost | Its updates would have to be translated by hand for ever. |

### The comparison

| | A. Okojo | B. Jint | C. New core | D. QuickJS-ng in C# |
|---|---|---|---|---|
| Safe C# on the first day | no (566 `Unsafe.`) | no (145) | yes | no, or by hand |
| Compiles for Unity 2021.3 | no (.NET 10, C# 14) | as a DLL | yes | yes |
| Loop of the kind that is fast on IL2CPP | registers, but pointer arithmetic | a tree | registers, struct code | a stack |
| Throw without a .NET exception | no | no | yes | yes |
| Limits, checked bytecode | time only; no bytecode | time, memory by the collector | by design | time, memory; unchecked |
| Lines that we would own | about 180,000 | about 210,000 after cuts | 60,000 to 80,000 at the end | about 75,000 |
| Nine games in Unity [U] | 6 to 10 weeks | 8 to 12 weeks | 4 to 6 weeks | 8 to 12 weeks |
| 95% of the tests in scope [U] | soonest, if the port keeps the library | has it; must keep it | 6 to 8 months | 4 to 6 months |

One question under A and B is the owner's and not answered here: the rule "code that Unity compiles stays within C# 9" binds
sources in the package. An engine shipped as a compiled DLL could be written in a newer C#; it would still be limited to the
library of `netstandard2.1`, and it would still have to be safe. That lifts part of A's port (the syntax), not the rest.

### What would change this advice

- **Okojo as IL2CPP code runs the nine games at 1.5 or better, unchanged**. Then its design is proven where we
  need it, and the question becomes whether the owner accepts 566 unchecked accesses in an engine for untrusted scripts. This
  note's answer stays no: the first design rule exists for exactly this, and the dump check of this week found two honest
  refusals and no escape only because every access is checked. But the time to a product would be half.
- **JavaScript on our register engine reaches the nine games within a week**. Then part 8 below is wrong in its
  favour: more of the Lua engine carries than this note expects, and C starts from there.
- **Neither.** Then C as written.

The first number of the second came while this note was written, reported by that study and not yet in a note of its own [S]:
the games in JavaScript on our register engine take 0.87 of our Lua's time on .NET 10 by the median, 0.83 under NativeAOT; as
IL2CPP code it is being measured. If the phone agrees, the second point holds, part 8's reservation becomes the plan, and the
speed expected under "Speed" was too careful.

## Corrected by the trial

The trial of JavaScript on a copy of the register engine (`src/DevTools/Research/JavaScriptOnRegisters` on the branch
`research/javascript-on-registers`, `856074e9`) measured what this note guessed. As IL2CPP code on x64 the nine games take 0.93 of
our Lua's time, QuickJS-ng 0.96, Jint 9.8 [S]. Two choices below are withdrawn for its measurements, and the text of the parts
is left as it was written so that the change can be seen:

- **No 32-bit integers beside doubles** (part 1). The trial has doubles alone and is as fast as or faster than QuickJS-ng, which
  has both, on loops, indexes and bit operations [S]. Every arithmetic instruction has one case less, and `-0` and overflow are
  right by themselves. Measured on x64 only; ARM64 is owed.
- **One counter per engine for caches of names found on a prototype** (part 2), in place of comparing each shape on the way. It
  goes up when an object that is a prototype gets a name; a hit is two comparisons at any depth, and a method of a class cost
  nothing against a direct field [S]. The price is that "nothing is ever invalidated" no longer holds: every place that can
  change what a lookup finds must raise the counter (a new name on a prototype, an object becoming one, `setPrototypeOf`, a
  delete, a slot turning into a getter), and one forgotten is a stale read.

Still open between the trial and this note, to be decided by a measurement as IL2CPP code for ARM64 before the library is
written: the value's size (the trial has 24 bytes, part 1 says 16). And one list of what stays out: the trial's README leaves
direct `eval` out for good, part 6 has it in.

What of the trial must not go into the engine: errors as C# exceptions out of the loop; a time limit that only back jumps and
calls count; a library function that returns a value struct; a function that is not an object; shapes whose keys are strings
without attributes. Each is cheap to change now and touches every library function later.

## A fifth way, found later: fork Jaunt (E)

Jaunt (`AIDotNet/Jaunt`, MIT, `bca5307d` of 2026-12-24) was read after the advice above was written: `JsValue.cs`,
`Runtime/Interpreter.cs` (the loop, 2,384 lines), `Compiler/BytecodeVerifier.cs`, the frame, the call, the limits, the notices
and the history. Nothing was built or run. OneEcma (way F) was not read. Counts are of `src/Jaunt` (63,036 lines of C#).

**It is the design of this note, finished** [C]. A 16-byte value of a reference and 64 bits with the number XORed into the
NaN space (`JsValue.cs:24-35`); shapes with slots; a cache at each access with a counter for prototypes
(`Interpreter.cs:183-222`, as the trial has it); register code; calls and returns inside one loop (`:1326`); `throw` to a
table of handlers without a .NET exception (`:1469`); limits for work, time, depth, tracked bytes, text length and jobs
(`JsEngineOptions.cs:21-47`), with 112 places in the library and runtime that charge; a check of every compiled function's
operands and jump targets (`BytecodeVerifier.cs`). Its own table says 100,167 of 100,169 test262 variants pass with nothing
skipped (`docs/test262-summary.md`) [S]; another session repeats that run.

**What our rules do not allow in it** [C]:

- **470 calls of `Unsafe`, 400 of them in the loop.** Every register and every operand is read by `Unsafe.Add` with no bounds
  check (644 in `Interpreter.cs`), and 37 casts are `Unsafe.As`. The bounds rest on the verifier, which checks every register
  operand against the function's count, and I found no way for a script to pass it a wrong index: there is no loading of
  bytecode from a file. The casts rest on more. Eleven of them take what a register holds for an internal object
  (`JsPrivateName` at `:1160`, `IteratorRecord` at `:2080`, `ForInIterator` at `:2092`, an object without a test of its tag
  at `:465` and `:515`) because the compiler put it there, and the verifier does not check types. A new frame clears only
  its parameters and declared variables; "every other register is written before it is read" (`:1355`). So a fault of the
  compiler's register allocation, the kind that the trial's random programs found four times in a day, is here a wrong cast
  and a read of another object's memory, where in safe code it is a wrong result or an exception.
- **.NET 10 and C# 14 only** (`Directory.Build.props`). Unity compiles C# 9 against `netstandard2.1`: 118 files with
  file-scoped namespaces, 52 `required`, 47 records, primary constructors, 252 uses of `Span<`, `Vector128`,
  `MemoryMarshal.GetArrayDataReference`. Mechanical for most, and it touches every file.
- **The library throws**: 290 `throw new` and 189 `catch` in the engine. An error of a built-in function is a .NET exception
  that the loop catches outside (`RunGuarded`, `:1515`).
- **Acornima is the parser** (374 KB), and TypeScript is erased to JavaScript text before it (`TypeScriptEraser.cs`, with a
  source map beside it): the second pass that part 5a rules out.
- **`Intl` asks the platform's ICU**, which a phone build of Unity does not offer in that way. `Temporal`, WebAssembly,
  `ShadowRealm` and shared memory are in the same DLL.
- Its second speed, a compiler to IL (`Jaunt.Jit`, `Reflection.Emit`), cannot run as IL2CPP code.

**Licence** [C]: `THIRD_PARTY_NOTICES.md` names Acornima with its notice, the platform ICU and the Unicode data behind the
two generated files, and says that no code of another engine was copied. A search for "ported from", "based on", "adapted
from" and "copyright" in the sources found nothing that contradicts it. A search does not prove it.

**How it is made** [C]: one author name in the history, up to 67 commits a day, merges of work trees named after agents,
"fixes from a fifth independent audit", a release a day in the last days. The messages say what was measured. 300 unit
tests in 10,004 lines beside the test262 runner with a list of known failures. Recent work is the IL compiler and `Intl`,
neither of which we would take.

**Verdict: C stays, and Jaunt becomes its first source of parts and its second judge.** The reasons:

1. What a fork must rewrite is what C writes anyway. The loop (to safe code), the parser (for size and for TypeScript in
   one pass), the binding to C# (ours is generated) and the language version are the core and the border; after that the
   fork shares no file with its upstream that still merges, so it is a copy taken once, not a fork that follows.
2. What a fork keeps can be taken into C as well: the compiler's knowledge of the language (`CodeGen*`, `Scopes`, about
   6,000 lines), the built-in functions (about 25,000 lines without `Intl`, `Temporal` and WebAssembly), the regular
   expression engine, modules and promises. Unlike Jint's, they are written against a struct value with our layout, so
   moving a file is a change of the calling convention (a result written in place and an error as a return value, where
   Jaunt returns and throws) and not a rewrite. That is the largest and least certain part of the estimate, the library and
   what test262 finds in it, made much cheaper. MIT allows it with the notice kept.
3. The trial is safe C# 9, measured as IL2CPP code, and takes 0.80 of Jaunt's time on .NET 10 where Jaunt has `Unsafe` [S].
   Jaunt made safe would be slower by a share that nobody has measured, and as IL2CPP code it has not run at all.

**What would change the verdict to E**, all three, from the sessions that measure them: Jaunt converted to safe C# 9 runs as
IL2CPP code within 1.1 of the trial over the nine games; its test262 result is repeated by us; and the DLL without `Intl`,
`Temporal` and WebAssembly, with its parser, stays under the size of part 6. Then the copy is taken whole and the trial's
loop goes into it, instead of its library coming into ours.

**Not done**: nothing built, run or attacked; `Jaunt.Jit`, the built-in functions, the regular expression engine and the
tests' content were counted, not read; the history was a shallow clone (159 commits from 2026-11-07).

## The design

For each part: what QuickJS-ng does, what fits C# under IL2CPP, the choice, the cost.

### 1. Values

**QuickJS-ng** [C]. On 64-bit a value is a 16-byte struct of a union and a tag; NaN boxing only on 32-bit (`quickjs.h:173-177`).
Integers of 32 bits live beside doubles (`JS_TAG_INT`); an add of two integers that overflows gives a double
(`quickjs.c:20589-20626`). Strings are 8-bit or 16-bit arrays with a hash (`:732-746`), with ropes above 512 characters
(`:5883-5915`) and slices. A property name is an atom, a 32-bit index into a table of the runtime; small integers are atoms
without an entry (`JS_ATOM_TAG_INT`, `:3408`); symbols are atoms of another kind. BigInt is its own arithmetic over 32-bit limbs,
about 1,400 lines, with a short form in the value.

**What C# allows.** A reference and a number cannot share bytes; the CLR refuses that struct
([2026-12-24-vm-designs.md](2026-12-24-vm-designs.md)) [S]. Two non-reference fields may share bytes, and that is safe: our
`LuaValue` does it with `double Number` and `long Integer` (`Execution/VM/LuaValue.cs:46-49`) [C]. Our value is 24 bytes because
its type is a third field; 16 bytes were judged 4 to 6 weeks of work in the finished engine and never tried
([2026-12-24-next-engine-verdict.md](2026-12-24-next-engine-verdict.md)) [S]. Okojo has 16: a `ulong` at offset 0 that is the
double or a tag in the space of NaNs, and the reference at offset 8 (`Values/JsValue.cs:8-42`) [C].

**The choice: 16 bytes, the type in the number's bits.**

```csharp
[StructLayout(LayoutKind.Explicit)]
internal struct JsValue
{
    [FieldOffset(0)] public double Number;   // every double but the tagged NaNs
    [FieldOffset(0)] public ulong Bits;      // tag in the top 16 bits, an int32 or a small code below
    [FieldOffset(8)] public object Object;   // string, rope, symbol, object, BigInt; null for the rest
}
```

- Tags are quiet NaNs that no arithmetic makes (x64 gives `0xFFF8…`, ARM64 `0x7FF8…`; the tags start at `0x7FFC…`). Doubles
  from outside (typed arrays, `DataView`, C#) pass one test that makes a tagged NaN the plain one.
- `undefined`, `null`, `true`, `false`, "no value yet" (the dead zone) and "hole" are codes without a reference.
- **Integers beside doubles**, as in QuickJS-ng and as in our Lua 5.5: array indexes, loop counters and bit operations stay in
  32 bits; overflow and `-0` go to double. The compiler emits integer forms of an instruction only where both operands are
  integer constants or loop counters, as ours does (`*I`, `*IK`).
- The write rules of `LuaValue` carry over: number over number writes 8 bytes and no reference; `Object` is stored only when it
  differs, because il2cpp's write barrier runs on every store of a reference, null included, and that was 40% of a script's
  time (`LuaValue.cs:75-83`) [C].

Cost. Speed: an add of two doubles tests two tags and writes 8 bytes; our note counted 30 to 33 machine instructions for a
16-byte value against 39 for 24 ([2026-12-24-next-engine-design.md](2026-12-24-next-engine-design.md)) [S]. Memory: a third less
for every register, slot and array element than our Lua has. Work: none extra in a new engine; this is the reason not to share
the value with Lua. Risk: the layout on 32-bit ARM (12 bytes, packing) needs the test that `MOONSHARP_COMPACT_VALUES` has.
Milestone 0 measures it before anything is built on it.

**Strings.** A .NET `string`: JavaScript's strings are UTF-16 units, exactly ours, so `length`, indexes and surrogates are right
without work and a string crosses into C# without a copy. A rope node (left, right, length) for `+` above a length, flattened at
the first read, as QuickJS-ng, Okojo and Jint all do; our own text programs asked for it
([2026-12-24-strings-registers.md](2026-12-24-strings-registers.md)) [S]. No 8-bit form: half the memory for ASCII is not worth
a second string type in every library function. No slices at first.

**Property names.** One .NET string per name per engine, from a table with a seeded hash, as our `NameTable` does
(`Tree/Lexer/NameTable.cs:7-12`) [C]; shapes and caches compare by reference. An index is never a name: `a[i]` with an integer
goes to the elements, as QuickJS-ng's integer atoms do. A symbol is an object of its own class with a description.

**BigInt.** `System.Numerics.BigInteger` behind one class, as Okojo and Jint do. It is in the last library group and in an
assembly of its own, because 1,516 tests (2.8%) need it and no game we know.

### 2. Objects

**QuickJS-ng** [C]. An object is a shape and an array of properties. A shape holds the prototype, the names in the order they were
added, with a hash table in front (`quickjs.c:1154-1171`); shapes are shared through one table of the runtime, found by hash of
(parent, name, flags), with no links between them (`:6466-6493`). An array without holes has its values in a plain array
(`fast_array`); a delete in the middle, a write past the end or an attribute turns it into an ordinary object for good
(`convert_fast_array_to_array`, `:10690`). A getter is a property of another kind (`JS_PROP_GETSET`). Exotic objects (proxies,
typed arrays, `arguments`) are a table of seven functions per class (`quickjs.h:678-705`). No cache at a place of the code.

**The choice.**

- **Shapes with links.** A shape has its prototype, its names in order and a small table "with this name added, go to that
  shape"; an object has a shape and a `JsValue[]` of slots. The order of keys that the language demands (integer keys rising,
  then names as added, then symbols) falls out: integer keys live in the elements, names in the slots in shape order.
- **Elements beside the slots**, for every object: a `JsValue[]` and a length, holes as the "hole" code. A write far past the end
  or a property with attributes on an index moves the elements into a dictionary, and the object stays slow for indexes, as in
  QuickJS-ng. A list of one kind of number as `double[]`, which our tables have (`DataTypes/Table.cs:113-117`), waits for a
  measurement.
- **Dictionary mode** for an object that deletes names or passes 64 of them (Jint's limit, `Shape.cs:38`): its own table, no
  sharing, no cache.
- **A getter or setter** is a slot that holds a pair object, marked in the shape, so a cache hit knows without looking.
- **The prototype is in the shape**, as in QuickJS-ng. A cache for a method found on the prototype then checks two references.
- **Caches as ours** [C] (`Execution/VM/FieldCache.cs:7-33`): one per place of the code with a constant name, in an array of the
  function, filled at the first run. A hit compares the object's shape with the cached one and reads the slot; for a name found
  up the chain it compares the shape of each object on the way, four deep at most. **Nothing is ever invalidated**: every check
  reads the objects themselves, so no change can leave a stale hit, and the cache keeps no object alive. One shape per place.
  A second and third were measured for Lua and not kept
  ([2026-12-22-constants-and-method-caches.md](2026-12-22-constants-and-method-caches.md)) [S]; for JavaScript, where one function
  serves objects of several classes more often, measure again at milestone 3.
- **Exotic objects are virtual methods of the object class** (get, set, define, delete, has, own keys), with the fast paths asking
  one flag first. Proxies come late, but the six methods are there from the first day; adding them later touches every
  instruction that reads a property.

Cost. Speed: `o.x` on a hit is a shape compare and an indexed read, what `t.x` costs in our Lua; that instruction was 105
machine instructions on ARM64 before the caches were tuned [S]. Memory: an object is two allocations (object, slots) and an
array three; `{x: 1, y: 2}` is about 24 + 16 header and 32 of slots, against 464 bytes for the same table in our Lua
([2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md)) [S][U]. Slots inside the object for small shapes, which Okojo has by
`[InlineArray]`, need either that attribute (.NET 8) or four classes with fields; left out until a game shows the garbage.
Work: shapes, elements and the attribute rules are about 6,000 lines [U]; QuickJS-ng's object code is about that.

### 3. The code

**QuickJS-ng** [C]: a stack machine, bytes of varying length, written by the parser without a tree, then two passes that turn
scope instructions into local, argument or closure accesses and resolve jumps (`quickjs.c:37699-37721`).

**The choice: registers and struct instructions, as our register engine.** `struct { byte Op; sbyte N; short A, B, C; }`, 8
bytes, constants as negative operands (`Execution/VM/RegisterProto.cs:6-10, 93-98`) [C]. Shi et al. measured 1.48 for registers
over a stack with a switch; we measured 0.59 to 0.72 of the stack engine's time on IL2CPP [S]. One loop, one `switch`, no `try`
around it, no state in C# locals between two instructions that a suspended function would lose, calls of script functions
without recursion in C# (`Processor_Registers.cs`, the `Call` cases) [C]. About 130 instructions [U]; Okojo has 162, QuickJS-ng
185 without its short forms, we have 104.

How the language maps onto it, each with what QuickJS-ng does:

- **Closures.** QuickJS-ng points a `JSVarRef` at the variable's place in the frame and moves the value out when the frame ends
  (`:505-523, 17992`), as our `Upvalue` does (`Execution/VM/Upvalue.cs`). JavaScript's compiler knows before it writes a function
  which variables an inner function uses, so: **a captured variable lives in a cell from its declaration; all others are
  registers.** No list of open cells, nothing to close at the end of a frame or a block, and a suspended generator needs no
  special case. Cost: a captured variable is one more read, as an upvalue is today.
- **`let` per iteration.** QuickJS-ng closes the variable at the end of each round (`OP_close_loc`, `:36021-36031`). With cells:
  a loop whose variable is captured makes a new cell per round and copies the value; a loop whose variable is not captured, which
  is nearly every loop, pays nothing.
- **The dead zone.** QuickJS-ng stores `JS_UNINITIALIZED` and uses checking forms of read and write
  (`OP_get_loc_check`, `:19537-19572`). The same: the code "no value yet", and a checking instruction only where the compiler
  cannot see that the declaration ran first (a use inside a closure, or before the declaration in the text).
- **`this`.** A register. In a constructor of a derived class it starts as "no value yet" and `super()` sets it once, which is
  QuickJS-ng's answer (`:19573-19581`). An arrow function captures `this`, `new.target` and the home object as cells, made only
  when used (`resolve_pseudo_var`, `:34415`).
- **Exceptions and `finally`.** QuickJS-ng keeps handlers and the return address of a `finally` as values on the operand stack.
  Here: **a table of ranges per function** (from, to, handler, register for the error), found by the instruction's position when
  an error is raised, so an untaken `try` costs nothing. A `finally` block is compiled once; what entered it (fall through,
  return, break, throw) is a small integer in a register of its own, and an instruction at its end jumps by it. Both are data
  that a dump check can follow. An error inside the loop is a state and a jump, never a .NET exception; a library function
  reports an error by its result. Our loop does this (`Processor_InstructionLoop.cs:72-75`) [C].
- **Destructuring and spread.** Instructions for the iterator protocol (start, next, close), with a fast path for a real array
  whose iterator nobody replaced: one flag of the engine, cleared when `Array.prototype[Symbol.iterator]` or the array
  iterator's `next` is written. A call with spread builds an array of arguments.
- **Generators and `async`, resumable without a thread.** QuickJS-ng gives such a function a frame on the heap from its start
  and leaves the loop with a code (`async_func_init`, `:21652`; `FUNC_RET_YIELD`). Here the same: **the registers of a generator
  or `async` function are an array of its own.** The loop's "registers" local points at that array while the function runs, so
  `yield` and `await` save a position and leave, and resume points the loop back. No copy, no second interpreter, no thread. Our
  coroutines are a `Processor` each and cost 3,426 bytes to create [S]; a JavaScript program makes one such function call per
  `await`, so that price is not acceptable here. A function called from C# that is in the middle of a C# frame cannot yield, as
  in our engine today ([2026-12-24-await.md](2026-12-24-await.md)).
- **Calls that the library makes back into script** (a getter, `valueOf` in an add, a comparison function of `sort`, a proxy's
  trap) recurse in C#, counted, with a limit as ours has (200). JavaScript has many more of these than Lua. The frequent ones
  (getter, setter, `for…of` over a generator, a constructor) stay in the loop by pushing a frame with a note of what to do with
  its result.

Cost. Speed: this is the part that we have measured, not guessed. Size: our loop is 31 KB of machine code for 104 instructions
[S]; expect 45 to 60 KB. Work: the compiler is the largest single piece, about 12,000 lines [U] (Okojo's is 11,473, QuickJS-ng's
parser and passes about 14,000).

### 4. Memory

.NET's collector does the work; there is no counting and no cycle pass.

- **WeakRef** is `System.WeakReference`. **WeakMap and WeakSet** are `ConditionalWeakTable`, which Jint uses and which Unity has.
  **FinalizationRegistry** holds weak references and looks at them when the host runs the job queue; no finalizer thread ever
  touches the engine. The language allows a callback to come late or never.
- **The memory limit** is ours: a count that every allocation charges, and a walk of what is reachable when the count runs out
  ([2026-12-23-memory-limit.md](2026-12-23-memory-limit.md)). It must be in every allocation from the first day; QuickJS-ng has
  it in its allocator, Okojo has none, Jint asks the collector for the thread's total.
- **What a frame of a game allocates.** Numbers and booleans nothing. A call of a script function nothing (registers on the
  stack of values). `{x, y}` two objects; a closure one object and a cell per captured variable; a string concatenation one
  string or one rope node; `await` nothing when the promise is settled and one job otherwise. A generator's frame once per call.
  Two thirds of a Lua frame's garbage were structs coming from C# ([2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md))
  [S]: the answer there (values of a struct written into fields in place) is the binding generator's and carries over.
- **The collector's own time** follows reference places: about 10 ns each in an array of structs
  ([2026-12-24-collection-length.md](2026-12-24-collection-length.md)) [S]. A 16-byte value has the same count of places as a
  24-byte one; arrays of numbers as `double[]` have none.

### 5. The parser

**QuickJS-ng** writes code while it parses, with no tree, and needs two passes over that code afterwards, because JavaScript
lets a name be used before its declaration and lets `(a, b)` turn out to be the parameters of an arrow function
(`js_parse_skip_parens_token`). **Acornima** (BSD-3-Clause, 1.9.4, the parser of Jint) builds a full tree of objects and is
correct against test262's syntax tests today, by Jint's result. **Okojo** has its own parser of 8,462 lines that builds a flat tree in an
arena [C].

**The choice: a parser of ours that builds a small tree per function and drops it after compiling that function.**

- A tree is what makes the three hard things plain: names used before their declaration (which variables need a cell), the cover
  grammars, and stripping types. Without one QuickJS-ng spends about 4,500 lines on the passes that repair its code.
- A tree per function, not per file, bounds memory, and it allows compiling an inner function at its first call later.
- **Acornima is the oracle, not the parser**: milestone 2 compares our tree with Acornima's on every test of test262 and on the
  games, in a test project, so nothing of it ships. As a shipped part it would cost its DLL in the download and a tree of
  objects per load; our Lua parser's garbage was 64 KB per KB of source after tuning
  ([2026-12-24-parser.md](2026-12-24-parser.md)) [S].
- **Okojo's parser is the candidate to start from** (MIT): it is the right kind. Its unchecked accesses were counted for the whole core, not for the
  parser alone. It needs its C# brought down and its recursion limit kept. Decide by reading it for a day at milestone 1; if it does
  not come down cleanly, write ours beside QuickJS-ng's.
- **TypeScript is read by the same parser**, see the next part. It is the second reason for a parser of ours: Acornima reads no
  TypeScript, and Okojo's reads none either [C].
- **Loading speed** matters less than for Lua because shipped scripts load as checked bytecode (part 7); for scripts that arrive
  at run time aim at Acornima's speed, measured at milestone 2.

### 5a. TypeScript from the first day

The owner's wish: one engine that runs `.js` and `.ts` files directly. What that means in each place.

**One parser, the language by the file's ending.** A `.ts` file is read with TypeScript's grammar, a `.js` file with JavaScript's;
the two differ in a handful of places where the same text means two things (`a < b > (c)`, `<T>(x) => x`, `x as any` where `as` is
a name). There is no stripping pass and no JavaScript text in between: types produce no node of the tree and no instruction.

**Types skipped while parsing.** For each place where a type can stand, the parser has a function that reads it and returns
nothing: after `:` in a parameter, variable, field or result; `<…>` after a name of a function, class or call; `as` and
`satisfies` with what follows; `!` after an expression; `interface`, `type` and `declare` statements whole; overloads (a function
or method without a body); `abstract`, `readonly`, `public`, `private`, `protected`, `override` and `?` on members; `implements`;
`import type` and `export type`; `this` as a first parameter. Three places need the parser to read ahead and come back, as
TypeScript's own parser does: an arrow function with a result type `(a, b): T => …`, type arguments of a call `f<T>(x)` against two
comparisons, and a generic arrow `<T>(x) => x`. Reading ahead is over tokens, bounded by the closing bracket, and builds nothing.

**Each file alone, and imports as written.** The engine has no types, so it compiles a file without knowing any other: the rules
of TypeScript's `isolatedModules` and `verbatimModuleSyntax`. An import is dropped only when it says `import type`; an import of a
name that is only a type and does not say so is an error at load, with that advice. This is the one rule that a script author
must know, and `tsc` reports it in the editor with those two options on.

**What is code, compiled straight to instructions.** No text is produced, so each has its instructions made from the tree, and
each mirrors what `tsc` writes, so that the two can be compared (see the tests):

| TypeScript | Compiled as | Notes |
|---|---|---|
| `enum E { A, B = 4, C }` | an object with the names and, for numbers, the reverse entries; constant members folded | `const enum` is compiled as `enum`: without other files nothing can be inlined, which is `tsc`'s rule for a file alone. A use inside the same file is folded to the constant. |
| `namespace N { export … }` | a function called at once on an object that later blocks of the same name share | Only a namespace with code in it; one with types alone leaves nothing. |
| Parameter properties, `constructor(private x: number)` | an assignment per property at the start of the constructor, after `super()` in a derived class | |
| Decorators | the decorators of the language (stage 3, in test262 as `decorators`, 31 files) | They are JavaScript, so `.js` files get them too. The older kind (`experimentalDecorators`, with `emitDecoratorMetadata`) needs types at run time and stays out; a game framework that depends on it is named under "Open" below. |
| `import x = require("m")`, `import A = N.B`, `export =` | the first as a default import through the host's loader, the second as a constant, the third as the default export | The first and third exist for CommonJS; they are in because old code has them, and they cost a page of the compiler. |
| Class fields | as the language defines them | TypeScript's older meaning (`useDefineForClassFields: false`) is not offered. |

JSX is out (210 of TypeScript's cases); it needs a library to mean anything.

**Line numbers without a source map.** The instructions are made from the `.ts` text itself, so the position of every instruction
is a line and column of the file that the author wrote, in errors, in stack traces and in the debugger. Code that the compiler
makes up (the object of an enum, the assignments of parameter properties) carries the position of the declaration that asked for
it. A source map is needed only by tools that turn TypeScript into JavaScript text; there is none here.

**The engine checks no type.** `let n: number = "x"` runs. Checking is the editor's and the build's work: `tsc --noEmit` with the
project's settings. The engine gives that check what it needs:

- **`.d.ts` files made from the C# types that a game binds.** The same description of types and members that the binding
  generator and the LuaCATS generator read ([docs/luacats.md](../luacats.md)) gets a third writer. A member that the policy hides
  from scripts is absent from the declarations, so the editor refuses what the engine would refuse. A trial of declarations
  exists on the unmerged branch `feat/typescript-definitions` ([ROADMAP.md](../ROADMAP.md)) [S]; it was made for TypeScript by way
  of Lua and is where this writer starts.
- **A declaration of the engine's own library** (`lib.engine.d.ts`), written from the same tables that make the built-ins, one per
  library group. The editor then knows that `Intl` and `Temporal` are not there, and that `RegExp` is there only if the game
  named its group.
- **A `tsconfig.json` in the package's sample** with `noEmit`, `isolatedModules`, `verbatimModuleSyntax`, `target: esnext` and
  that library.

**Which of TypeScript's own tests judge it.** TypeScript's repository has 5,948 cases under `tests/cases/conformance` and 7,361
under `tests/cases/compiler`, and for them 13,767 baselines of the JavaScript that `tsc` writes and 7,750 of the errors that it
reports [C]. Most of the cases are about the checker and judge nothing here. What judges this engine:

1. **Every case parses or is refused as `tsc` says.** A case whose error baseline has no syntax error (codes `TS1…`) must load; a
   case with one must be refused at the same line. This is the whole grammar, 13,309 cases, and needs nothing but the parser.
2. **The `.ts` case and `tsc`'s JavaScript for it compile to the same instructions.** For every case that loads, compile the case
   and compile its `.js` baseline with the same engine, and compare the two codes without their positions. For erasable syntax
   they must be equal; for enums, namespaces, parameter properties and `import =` they are equal if our compiler mirrors `tsc`'s
   output, which is why the table above says "mirrors". Cases written for other settings of `tsc` (an older `target`, a module
   format) are left out by their header line. This test needs no checker and no expected output of ours, and it fails on any
   place where skipping a type changed the code.
3. **The folders about code run and give `tsc`'s result:** `conformance/enums` (14 cases), `conformance/internalModules` (77),
   `conformance/classes/constructorDeclarations/constructorParameters` (12), `conformance/esDecorators` (111), and the 25
   `transpile` cases, which are `tsc` compiling a file alone. `conformance/decorators` (88, the older kind) are expected
   refusals.
4. **The nine games in TypeScript**, with types on every parameter and field: same results and the same instructions as their
   JavaScript.

TypeScript's cases are Apache-2.0 and are fetched by commit in CI, as test262 is; none is copied here. The count of cases that
pass is reported beside test262's, with its own known-failures file.

**Cost.** Parser: about 3,000 lines more than JavaScript alone [U], most of it the type grammar that is read and dropped (it has
conditional types, mapped types and template literal types, and all must be skipped correctly). Compiler: about 800 lines for
the five things that are code [U]. Loading: a `.ts` file costs the tokens of its types and nothing else. Size: about 25 to 35 KB
of DLL [U]. What it removes: a build step, a second file per script, and the source map.

**Types as hints for speed.** Static Hermes compiles a sound subset of typed JavaScript ahead of time and trusts its types,
because its compiler refuses a program that could break them (from its public description; not read for this note) [U]. That road is closed here twice: scripts arrive at run time, and
TypeScript's types are not sound (`as`, `any`, arrays, a `.d.ts` that lies), so a type can only be a hint that is checked when the
code runs, and a failed check must change nothing but the speed. What a checked hint could buy is small by our own count: of
the arithmetic of the nine games 14.9% had two operands of a certain kind, and those tests were at most 0.13% of the machine
instructions ([2026-12-24-known-numbers.md](2026-12-24-known-numbers.md)) [S]. Types would raise the first number, not the
second: a test of a tag is cheap beside the dispatch of an instruction. Where a hint could matter is the layout of data and not
arithmetic: a class whose fields are all `number` kept as `double[]`, an array declared `number[]` kept as `double[]` (a third of
the memory and nothing for the collector to visit), each with a check at every write that falls back to the general form. So:
do nothing with types now, and leave three doors open, none of which costs anything today.

1. The parser's functions that skip a type can return a small description (`number`, `string`, `boolean`, an array of one of
   them, a class name) for parameters, fields and array literals, behind a switch that is off.
2. An array's elements and an object's slots are reached through the object, never by a cast in the loop, so a second form of
   storage is a new case and not a new instruction set.
3. The dump check already knows registers that must hold numbers (our numeric `for`); an instruction that assumes a kind can be
   checked at load the same way.

**Open, for the owner.** Whether the older decorators are needed: one widely used game framework declares its components with
them. They can be compiled without types (the metadata is what needs them), at about 600 lines [U]; this note leaves them out
until a script asks.

### 6. The library

In the order in which a game needs it. Each group is a class that the host names, as `CoreModules` does for Lua, so the linker
drops a group that no host names.

| Group | Contents | Notes |
|---|---|---|
| 1. With the first games | `Object`, `Function`, `Array`, `String`, `Number`, `Boolean`, `Math`, the errors, `JSON`, `Symbol`, iterators, `Map`, `Set`, `globalThis`, `console` from the host | Tables of functions made at first use, as QuickJS-ng's `JS_PROP_AUTOINIT` (`quickjs.c:41509`): a new engine costs little time and garbage. |
| 2. With `async` | `Promise`, the job queue, generators, `async` iteration | 9,602 tests (17.8%) name these features. |
| 3. Text and time | `RegExp`, `Date`, `String` methods that take a pattern | An engine for regular expressions of ours over UTF-16 with a step limit; .NET's `Regex` has other rules and no budget. Okojo's is about 7,000 lines without `Unsafe` plus tables; Jint's 22,453 with 22 `Unsafe.` [C]. QuickJS-ng's is 3,523 lines of C and its Unicode tables 45 KiB (`internals.md:99, 113`) [S]: the size to aim at. `Date` with UTC and one offset that the host gives. |
| 4. Binary data | `ArrayBuffer`, typed arrays, `DataView` | 3,164 tests (5.9%). Over `byte[]`. |
| 5. Reflection | `Proxy`, `Reflect`, `WeakMap`, `WeakSet`, `WeakRef`, `FinalizationRegistry` | 1,603 + 82 tests. |
| 6. Late | `BigInt`, modules with top-level `await`, the newest library (iterator helpers, set methods, `Array.fromAsync`: 1,262 tests) | |

**What stays out,** with what it costs in test262 (53,992 test files, counted by folder and by the `features` line of each) [C]:

| Left out | Tests | Share | Why |
|---|---:|---:|---|
| `Temporal` | 6,781 | 12.6% | Jint needs 22,660 lines and calendar data for it. |
| `Intl` (`intl402` and features) | 3,446 | 6.4% | Jint: 35,040 lines and 2.93 MB of data. QuickJS-ng: "unlikely ... ever". `toLocaleString` answers as `toString`. |
| The `staging` folder | 1,487 | 2.8% | Not yet the language. QuickJS-ng leaves it out too. |
| Annex B (the folder) | 1,074 | 2.0% | `escape`, HTML methods of strings, `__proto__` as a key, functions in blocks the old way. Take single parts when a real script needs them; `__proto__` first. |
| `SharedArrayBuffer`, `Atomics` | 625 | 1.2% | One thread. |
| Import defer, source phase imports | 505 | 0.9% | Proposals. |
| More than one realm | 203 | 0.4% | A second engine is the answer. |
| `ShadowRealm`, tail calls, decorators, legacy `RegExp` statics, `IsHTMLDDA` | 198 | 0.4% | No engine in use has the first three. |
| **All of these together** | **12,057** | **22.3%** | **41,935 tests are in scope.** |

Two decisions inside the scope:

- **`with`**: 181 tests in its folder, 871 files that use it anywhere (1.6%). It costs a slow path in every read of a name inside
  it and nothing outside. Okojo refuses it. Leave it out at first, with a clear error; it can be added without touching the rest.
- **Direct `eval`**: 816 tests (1.5%). It makes every variable of the calling function reachable by name. Do it as QuickJS-ng
  does: a function that contains a direct `eval` keeps its variables in cells with a table of names; no other function pays.
  For untrusted scripts the host can turn `eval` and `Function` off.

Sloppy mode is in: 2,535 tests are for it alone, and scripts in the wild depend on it.

### 7. What must be right from the first day

Each of these cannot be added later without touching every instruction or every library function.

1. **A countdown in the loop** that serves the time limit, the interrupt and the debugger, as ours
   (`Processor_Registers.cs:1251`) [C]; library loops and the regular expression engine count work too. QuickJS-ng polls at
   every call and every jump (`:19640-19731`); one counter per instruction is cheaper on IL2CPP
   ([2026-12-25-il2cpp-inlining.md](2026-12-25-il2cpp-inlining.md)) [S]. The interrupt cannot be caught by `try`.
2. **Every allocation charges the memory limit.**
3. **Depth.** Script calls script in the loop; the value stack has a limit; recursion through C# is counted; the parser and
   `JSON.parse` have a depth limit. On IL2CPP nothing else protects the native stack
   ([2026-12-23-hostile-scripts.md](2026-12-23-hostile-scripts.md)) [S].
4. **No .NET exception for an error of the script.**
5. **A function can be left and entered again at any instruction**: generators, `await`, a debugger's stop. So no state in C#
   locals across instructions.
6. **Calls into C# with bindings made in the build.** The source generator that Lua has
   ([docs/source-generator.md](../source-generator.md)), with a second back end: one policy for which members a script sees,
   arguments read where they lie, no reflection and no boxes. On the phone a C# method costs our Lua 413 ns, QuickJS in PuerTS
   246 and Jint 3,180 [S]. A game that has both languages must not pay for two sets of bindings: share the description of a
   type, generate one accessor per member and two thin tables.
7. **Promises beside the game's loop.** The job queue runs only when the host says so, with a budget (`engine.RunJobs()` once
   per frame). No thread, no `SynchronizationContext`. A C# `Task` becomes a promise by the route that
   [2026-12-24-await.md](2026-12-24-await.md) built.
8. **Modules** through a loader that the host gives, which may answer at once or later; no file system in the engine.
9. **Bytecode that is checked at every load.** The instruction set is designed with its check: every operand a register, a
   constant or a position inside the function; handlers and `finally` as tables; no address ever a value. The check is the one
   that we wrote and attacked this week ([2026-12-24-checked-register-code.md](2026-12-24-checked-register-code.md)), which on
   6 million changed dumps let nothing through, and whose budget needs the compiler's cooperation from the start.
10. **Positions.** Line and column per instruction and a table of statements, so that errors and a debugger have them; our
    debugger server and the plan for traps ([2026-12-24-debugger-traps.md](2026-12-24-debugger-traps.md)) are then a matter of
    the countdown. Okojo has a DAP server; QuickJS-ng has no debugger at all (`:30752`).
11. **Nothing static.** Many engines in one process, each with its names, shapes and limits. Statics also cost a check per
    access on IL2CPP (9% of a script once, `LuaValue.cs:61-67`) [C].
12. **The library in groups that the host names** (part 6), or the size cannot be brought down later.
13. **The public value is not the inner struct.** A handle type at the border, as `DynValue` is, so the struct can change.

### 8. One engine for two languages, or a new one with our proven parts

The lead leans to the second. So does this note, with one reservation.

Against one engine: nearly every instruction's slow path differs. `a + b` is concatenation or addition after `ToPrimitive`,
which may call script; a missing property is `undefined` and not an error; objects have attributes, getters and a prototype
where a table has a metatable; `try`/`finally`, the dead zone, generators and promises have no counterpart; numbers print
differently. A loop that serves both carries both in every case and in its machine code, and a game ships one language. The
value differs too (16 bytes with the type in the bits, against 24): sharing it would mean changing Lua's, which was refused as
4 to 6 weeks of risk for a finished engine.

What carries over, as code or as a pattern:

| Carries as code | Carries as a pattern, written again |
|---|---|
| The source generator's front (which types and members, the policy) | The value's write rules, the struct instruction, registers |
| The debugger servers and the hosting contract (`src/Hosting`) | The loop without `try`, errors as state, the countdown |
| The test runners, the fixtures runner, size and benchmark tools | Caches that check and are never invalidated |
| `GrowingArray<T>` and the rules against generic collections of structs ([2026-12-25-il2cpp-generics.md](2026-12-25-il2cpp-generics.md)) | The memory meter, the limits, the dump check |
| The attack tools for dumps and hosts | The table of names with a seeded hash |

The reservation: another study tries JavaScript on our register engine now. If the plain language runs there with few new
instructions, start from a copy of that engine, not from an empty file; a copy, so that Lua's loop stays as it is.

## Speed

What to expect, and why not better [U]. The loop is ours, so the fixed cost of an instruction is known: about 21 machine
instructions before a case starts on ARM64 [S]. JavaScript adds: a second number type in every arithmetic case (Lua 5.5 has it
too, and runs the games at 0.59 against 0.63 for 5.2 [S]); a property read that may meet a getter; calls that must build
`arguments` or `this` in some functions; strings with ropes. It saves: a 16-byte value, cells in place of open upvalues. QuickJS
in PuerTS, C with a stack machine and no caches, is at 1.7; QuickJS-ng alone is at 0.97 of our Lua on Linux x64
([docs/choosing.md](../choosing.md)) [S]. A fair aim is 1.3 to 2.0 on the phone, the parity of a C interpreter without caches,
and 4 to 7 times as fast as Jint.

## Size

Our Lua engine is 896,512 bytes of DLL (`tools/size/interpreter-dll.baseline`) and +1.27 to +1.38 MB of download [S]. By lines:
QuickJS-ng holds the whole language and library without `Intl` in 68,844 lines of C plus 7,200 for regular expressions, Unicode
and number text; Jint's library without `Intl` and `Temporal` is 75,306 lines; our Lua's trusted base is about 26,000 [S].
JavaScript is about three times Lua. IL2CPP code of C# is larger than C for the same work (null and bounds checks, write
barriers), and il2cpp compiles a generic over a struct once per struct (25 to 29 KB for a `List` of one) [S].

So: the engine with groups 1 and 2 at about +1.2 to +1.5 MB; with all six groups +1.8 to +2.8 MB [U]. To stay near the first
number a game names its groups, the Unicode tables for regular expressions are compact as QuickJS-ng's and not 39,000 lines of
source as Okojo's, and the rule against framework collections of structs holds from the first commit. Size is measured per
group from milestone 1 with `tools/size`.

## Parts of others

| Part | From | Licence | Use |
|---|---|---|---|
| Number to shortest text | Jint `Native/Number/Dtoa` (2,734 lines, no use of its values), a port of V8's | BSD-3-Clause (V8), with the notice in the files | Take, with the notice. Needed because `double.ToString("R")` is not the shortest form on Mono and older Unity [U]; test against QuickJS-ng's `dtoa.c` results. |
| Regular expressions | Okojo `Okojo.Text.RegularExpressions` (engine about 7,000 lines, no `Unsafe`) | MIT | Candidate; bring down to C# 9, replace `SearchValues` and `stackalloc`, make the tables compact. Else write after `libregexp.c`. |
| Parser | Okojo `Parsing/` (8,462 lines) | MIT | Candidate, see part 5. |
| Compiler passes, library semantics | QuickJS-ng | MIT | Read as the text to follow. Any function translated line by line carries its notice. |
| Syntax oracle | Acornima | BSD-3-Clause | Tests only; not shipped. |
| Tests | test262 | BSD-3-Clause | Fetched by commit and hash in CI, not copied into the repository. |
| Tests | TypeScript's cases and baselines | Apache-2.0 | Fetched by commit and hash in CI, not copied. |
| Algorithms of built-ins | Jint `Native/` | BSD-2-Clause | Read; a function taken over carries its notice. |

`THIRD_PARTY_NOTICES` gets an entry with the first line taken, in the same commit.

## Milestones

Each has a test that says it is reached. Weeks are of one careful worker; several sessions shorten the library, not the core.

| | What | The test |
|---|---|---|
| 0 | The value and three loops by hand (add, field read with a cache, call), no parser | As IL2CPP code for ARM64 the three take no more machine instructions than the same in our Lua, and the 16-byte value's test passes on 32-bit ARM. The two sibling results are in. **Decide here.** |
| 1 | The plain language: functions, closures, objects with shapes, arrays, `try`, group 1 of the library as far as the games use it. **The parser reads `.ts` from this milestone on**: types skipped, parameter properties and enums compiled | `games.js` gives the right results, and the same games as `.ts` with types on every parameter and field give the same instructions; the nine games as IL2CPP code on x64 at **2.0 times our Lua or better**; DLL at most 450 KB. If not: stop. |
| 2 | The parser whole for both languages, namespaces and `import =`; limits; the test262 runner and the runner of TypeScript's cases in CI, each with a known-failures file that fails on a new, changed or fixed result | Our tree equals Acornima's for every syntax test; every case of TypeScript loads or is refused as `tsc` says, and a case and `tsc`'s JavaScript for it compile to the same instructions (tests 1 and 2 of part 5a); an error in a `.ts` file names its own line and column; 90% of `language/` without classes, generators, `async` and modules; the hostile scripts of our Lua suite, translated, end no process. |
| 3 | Classes, generators, `async`, promises with the job queue, destructuring whole, decorators, groups 2 and 3, bindings from the generator with their `.d.ts` and the library's declaration | 80% of the 41,935 tests in scope; the folders of TypeScript about code give `tsc`'s results (test 3); `tsc --noEmit` accepts the sample game against the generated declarations and refuses a hidden member; a game loop sample with `await`; a C# method from script within 1.2 of Lua's time. |
| 4 | Bytecode with its check, modules, the debugger, groups 4 and 5 | A million changed dumps, none outside the rules, with planted faults that the tool finds; a DAP session steps through a generator; 95% in scope. |
| 5 | The phone and the hosts | The nine games on the Moto G Play at **1.5 or better**; the download for groups 1 and 2 at most +1.5 MB; the suite green in Unity 2021.3, 2022.3 and 6, in the browser build and under NativeAOT; a million frames of the soak without growth. |
| 6 | Group 6, `with` if asked for | 98% in scope. |

## What would make this note advise against the whole thing

- **Milestone 1 misses its number.** Then the loop does not carry JavaScript at Lua's cost, and QuickJS in PuerTS at 1.7 is the
  better answer for a game today.
- **The need is npm.** Packages want Node's modules, `Intl`, `fetch`. That is V8 or Jint with its 88,000 lines of web API, not a
  small engine.
- **"The best in speed" means against V8.** Android allows a compiler at run time; V8 with it is 18 times our Lua. No interpreter
  in C# comes near. The case for this engine is iOS, consoles and the browser build, untrusted scripts, and one binding system.
- **The size must be 1 MB with regular expressions, dates and typed arrays.** It will not be.
- **The owner wants it in weeks.** The honest scale is that of QuickJS-ng: one engine, 69,000 lines, years of corners. test262
  makes the corners visible; it does not make them few.

## Not done

Nothing was built or timed for this note. No file of TypeScript's repository was read: its cases were counted by folder, and what
is said of its grammar and of `tsc`'s output is from knowledge of the language, to be confirmed by the tests of part 5a.
Okojo's and Jint's sizes are lines, not bytes. The counts of test262 are of files, not
of runs (a file runs in strict and sloppy mode unless it says otherwise). Acornima was not read; what is said of it is from
Jint's use of it. The estimates of weeks have no measurement behind them but the history of the register engine in this
repository.
