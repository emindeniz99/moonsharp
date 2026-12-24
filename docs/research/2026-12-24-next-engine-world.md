# What the best interpreters do today, and what of it can work here

An AI agent researched and wrote this on 2026-12-24. All pages were read on that day. It adds to
[vm-designs](2026-12-24-vm-designs.md), [unity-scripting-scan](2026-12-24-unity-scripting-scan.md), [luau](luau.md), [jint](jint.md),
[puerts-quickjs](puerts-quickjs.md) and `2026-12-24-register-vm-2.md`, and does not repeat them.

Marks: **[P]** primary source that I opened and read. **[S]** second-hand, or a search result only. **[U]** not confirmed, or my own estimate.
**[M]** I looked at it here, on this machine. "Claim" is a number of the project itself. Lower is better for ratios of time.

## The answer

1. **The register engine is where the good interpreters are.** What they did after that step is mostly not dispatch. They let the
   compiler prove more, so that the loop checks less and runs fewer instructions.
2. Two things that Hermes and Luau have are missing here, and both work without a JIT: **instructions for operands that are known to be
   numbers**, and **inlining of Lua functions into Lua functions**. I would start there.
3. **Dispatch is not settled for Apple chips.** On an M2 Pro, Wasmi's plain switch loop reaches 0.41 of the score of the same interpreter with
   tail calls [P]. For CPython on an M1 the switch costs about 2% [P]. The difference is how much work one instruction does. We probably sit between the two [U] and have
   no phone number. C# cannot write tail calls, so our answer is fewer and larger instructions.
4. **IL2CPP keeps the Boehm collector "for the foreseeable future"** (Unity staff, 2026-10-06 [P]). So less for the collector to look at is a lasting gain, not a stopgap.
5. Compiling scripts to C# for a build brings 1.1 to 2 times without types and up to about 10 times on numeric code with checked types. It costs 9 to 39 times the size of the
   bytecode. A second line, as the earlier note says.
6. Nobody has shipped the typed ahead-of-time path that we would like to copy: typed Hermes is still "not ready for use" [P].

## The ten most useful ideas

Best first. Gains for us are my estimates [U]. "Small" is days, "medium" one to three weeks, "large" more.

| # | Idea | Source, date | Claimed gain and how measured | Does it carry over? | First experiment |
|---|---|---|---|---|---|
| 1 | **Known numbers.** The compiler tracks which registers hold a number for certain (loop counters, constants, results of arithmetic on such). It then uses instructions without checks | Hermes [opcode list](https://github.com/facebook/hermes/blob/static_h/include/hermes/BCGen/HBC/BytecodeList.def): `AddN`, "skips number check"; 2026 [P]. Godot, [typed instructions](https://godotengine.org/article/gdscript-progress-report-typed-instructions), 2020-10 [P] | Godot: operations 25 to 50% faster, synthetic loops, debug build. Hermes gives no number for `AddN` alone; its whole newer line is 1.09 to 1.72 times the old one in the interpreter ([2024-12](https://github.com/facebook/hermes/blob/static_h/doc/blog/2024-12-19-static-hermes-update-dec-2024.md), Octane) [P] | **Yes, and it is worth more here than in C.** We save two type checks, and also the check "was there an object that the collector must hear about?" before a number is stored. Pure compiler work | Small. `x*x + y*y` and the numeric `for`: mark temporaries only, five new instructions, count and time `float_math`, `nbody`, `game_particles` |
| 2 | **Inline Lua into Lua**, first at compile time for a `local function` that nobody assigns again, later at run time for hot call sites | [Luau 2026 recap](https://luau.org/news/2026-12-18-luau-recap-runtime-2026/), 2026-12-18, and the source, [JitInliner.cpp](https://github.com/luau-lang/luau/blob/master/Inliner/src/JitInliner.cpp) [P] | None given for the run-time inliner ("basic optimizations are performed today") | **Yes.** It is called "just-in-time" but makes bytecode, no machine code. It needs a record of the called function per call site, a graph of the code and a budget | Medium. Compile-time form only, functions without upvalues, `...` and loops, behind an option. Measure `function_call`, `game_entities`, `game_vectors` |
| 3 | **Lists of numbers as `double[]`** | PyPy, [Storage strategies](https://tratt.net/laurie/research/pubs/html/bolz_diekmann_tratt__storage_strategies_for_collections_in_dynamically_typed_languages/), 2013 [P]. Lua 5.5 [readme](https://www.lua.org/manual/5.5/readme.html): large arrays take about 60% less memory [P] | PyPy 18% faster on real programs (with a JIT); only 10% of such collections ever get another type, usually when they hold one element | **Yes.** Our prototype already showed 4,224 to 1,493 bytes for 100 numbers and 126 to 6 ms of marking ([collection-length](2026-12-24-collection-length.md)). New: the outside evidence that lists rarely change type. Lua 5.5 has two kinds of number, so decide first what a mixed list does | Medium. Finish that prototype for floats; then try what integer lists need |
| 4 | **Fewer, larger instructions, chosen by counting.** Pairs that really occur, a loop that tests at the bottom, and a guess of the next instruction with `goto case` | [Static Types, Fast Bytecode](https://arxiv.org/abs/2612.35530), 2026-12-19 [P]. [Wasmi 2.0](https://wasmi-labs.github.io/blog/posts/wasmi-v2.0/), 2026-09-01 [P] | Paper: 780 million executed pairs counted, only four fusions kept, each measured alone. Wasmi: fused add-and-store and load-and-store | **Yes.** The way to each case takes about 25 machine instructions in the ARM64 code of our loop [M]; on x64 it was 28 of the 72 to 104 that one instruction takes (register-vm-2). `goto case` is plain C# and gives the processor a branch of its own for that pair. Nobody published a number for `goto case` in C# | Small. Count pairs over the nine games, fuse the top four, try `goto case` for two pairs. Keep only what gains |
| 5 | **Optimise before the phone.** A server or the build does the costly passes and ships checked, signed register code | Hermes [README](https://github.com/facebook/hermes/blob/static_h/README.md), 2026: bytecode is "the path that gets all the optimizations" [P] | React Native 0.82 with the newer Hermes, one app, low-end Android: bundle load 3.2%, time to use 7.6% faster ([post](https://reactnative.dev/blog/2025/10/08/react-native-0.82), 2025-10) [P] | **Yes**, once dumps hold register code and a checker exists (the safe-modern note asks for the same checker). Then ideas 1, 2 and 4 cost no load time on the phone | Medium, after the dump work. First step: an option for the slower passes, on in the build step only |
| 6 | **Types from LuaLS comments, checked at the door.** `---@param x number` becomes one check at function entry; inside, x is a known number | Hermes README: a checked cast wherever an unknown value meets a typed one [P]. [Static Python](https://arxiv.org/abs/2206.13831), 2022 [P]. Roblox [native code](https://create.roblox.com/docs/luau/native-code-gen) checks annotated arguments [P] | Static Python: 20% faster with shallow types, 70% with tuned ones, **with its JIT**; 3.7% more requests at Instagram | **Yes, as an extension of idea 1.** Fits the owner's lean to plain Lua with LuaLS types. A wrong type becomes an error or a fall back to unchecked code: that is a decision about the language | Small once 1 exists. Numbers only, off by default |
| 7 | **Objects that share their field names** (hidden classes): a table keeps its values, the names live once | Deegen, [arXiv 2411.11469](https://arxiv.org/abs/2411.11469), 2024-11: LuaJIT Remake is a Lua built this way [P]. Hermes `PutOwnBySlotIdx` [P] | LuaJIT Remake's interpreter is 179% faster than PUC Lua over 44 programs; its author says "a lot" of the lead over LuaJIT comes from field caches on hidden classes ([post](https://sillycross.github.io/2022/11/22/2022-11-22/), 2022-11), not measured alone [P] | **Partly.** Our field caches already give most of the speed. What is left is the collector: our own model took 5.5 instead of 10.5 ms for 100,000 objects. That note did not propose it; Unity's answer on Boehm makes it worth a second look | Large. First only measure: share of heap and of collection time that field names take in the nine games and one real script |
| 8 | **Shipped scripts as C#, function by function**, the interpreter for everything downloaded | [LuaAOT](https://hugomg.github.io/publications/2022-LuaAOT-ext.pdf), 2022 [P]. [weval](https://cfallin.org/pubs/pldi2025_weval.pdf), PLDI 2025 [P]. [Shorebird](https://docs.shorebird.dev/code-push/performance/), 2026 [P] | See the table "Ahead of time" below | **Yes, for files in the build only.** Shorebird shows the honest form: a patch runs changed functions in the interpreter and leaves the rest native; it warns below 90% native code | Large. First: two functions translated by hand from register code to C#, as IL2CPP code, against the loop |
| 9 | **One table that describes each instruction**, from which the loop, the disassembler, the checker and a debug loop are made | CPython's bytecode language, [PEP 836](https://peps.python.org/pep-0836/), 2026 [P]. Deegen [P] | No speed. PEP 836: it "should remain in CPython even if the current JIT is unsuccessful" | **Yes.** We have 103 instructions and will add variants with ideas 1 and 4. Each must be right in the compiler, loop, checker and debugger | Medium. Start with a table of what each instruction reads and writes; use it for the checker of idea 5 |
| 10 | **A guard on the machine code of the loop.** Compile the generated C++ for ARM64 in CI and look for a conditional select that computes the next address | Wasmi 2.0 [P]; Static Types, Fast Bytecode [P] | Wasmi: about 50% more CoreMark on an M2 Pro from this one fix. Paper: one loop 2.3 times faster. The instruction count did not change | **We do not have the problem today** [M, below]. But clang makes it from code of our shape, only for ARM64, so x64 runs would never show it | Small. One script, half a day |

**What I looked at for ideas 4 and 10 [M].** A 70-line C++ model of our loop, clang 18.1.3: `if (!(l < r)) pc = ins.C;` becomes `csel` on ARM64 (3 places) and a normal branch on x64
(0 places). When the taken path also counts the budget, the `csel` is gone. Then the real thing: C++ that IL2CPP made of `RegisterLoop` on this machine on
2026-12-24, five builds, compiled for ARM64 with clang 18 and 20, `-O3` (one also with `-Os` and `-Oz`): 5 to 7 `csel`, **none of them chooses the next address**. In four builds
the address lives in memory, which rules it out; in the newest (`feat/register-vm-default-2`, evening of 2026-12-24) it lives in a register, and it is still a branch. Apple's and the NDK's
clang were not tried. No time was measured.

## Ideas that look good and would not work for us

| Idea | Who says it is good | Why not here |
|---|---|---|
| **Tail calls between handlers** | CPython 3.15 on Windows 15 to 20% over a switch [P]; about 5% on macOS ARM64 [P]; PHP 8.5 with Clang [P]; Wasmi 2.0 [P] | C# cannot demand a tail call. IL2CPP writes C++ without `musttail`. The state would leave the registers. A tail call that the compiler does not make would grow the native stack until the game ends |
| **A loop that calls each handler** (delegates or `delegate*`) | It looks like the C# form of the above | Wasmi measured exactly this shape on an M2 Pro: 1,135 points, its switch 1,765, tail calls 4,286 [P]. The slowest of the four |
| **8-byte values (NaN boxing)** | LuaJIT; Hermes' 32-bit mode | C# refuses a reference that shares bytes with a number. And it is no loss: they "turn out no faster once instructions are typed" and save up to 40% of memory [P, 2612.35530]. The speed argument for smaller values than our 16 bytes is gone |
| **Copy-and-patch, any baseline JIT** | Deegen 360% over PUC Lua [P]; CPython 3.15 JIT 7 to 8% on x64 Linux, 11 to 12% on macOS [P] | Needs memory that can be written and run: not on iOS. Even where it is allowed, CPython needed four versions and two designs for about 10%, and now plans to leave traces for whole functions |
| **Running the optimiser's small steps in an interpreter** (CPython's tier 2 without its JIT) | It sounds like a free second tier | More dispatches for less work each. PEP 836: tracing gave "no speedups initially in 3.13 and 3.14" even with machine code [P] |
| **Partial evaluation of our loop** (weval, Futamura, Truffle) | weval: 1.84 times for PUC Lua, 2.17 for SpiderMonkey [P] | It works on WebAssembly, before the program ships. For downloaded scripts it needs a compiler on the phone. For shipped scripts, writing C# directly is simpler (idea 8). SpiderMonkey with the Octane scripts grew from 8 to 52 MiB |
| **Reading the original code in place** (Wizard, WebKit's IPInt) | Fast start, little memory [P] | Solves a WebAssembly problem: megabytes of ready, compact code. We compile from source, so there is nothing to read in place |
| **Accumulator registers** (Wasmi 2.0, V8) | Part of Wasmi's 2.2 times [P] | It pays because an `i64` stays in a machine register between handlers. Our loop has too few registers left (spilled `pc` and arrays on the stack [M]) and a value with an object must be seen by the collector. The useful half, a number that lives in a C# `double` inside one fused instruction, is idea 4 |
| **Trusting annotations without a check** | Many ask why types do not make Lua fast | Hermes says it plainly: type checkers of TypeScript and Flow accept programs whose types are wrong at run time [P]. LuaLS promises less [U]. Without a check a wrong comment would give wrong results without an error |
| **Encoding the script in C# generic types** (`static abstract` handlers) | A [Brainf**k compiler](https://dev.to/hez2010/build-a-high-performance-brainfk-jit-and-aot-compiler-on-top-of-c-type-system-42i7) as fast as C on NativeAOT [P] | A script that comes later needs new generic types at run time. IL2CPP has only the slow shared form for them, and Unity has no `static abstract` before C# 14 |
| **Waiting for Unity's CoreCLR or .NET 11** | New JIT, new collector | Desktop and editor only. Phones stay on IL2CPP and Boehm (dates below) |
| **An own collector for script objects** | Lua 5.5 marks its major collections in steps [P]; Luau | Every Lua object is a C# object here. The earlier scan says the same of Lunil |

## 1. Interpreters without a JIT

**CPython 3.13 to 3.15.** The tail-calling interpreter: each instruction is a C function that jumps to the next.
[Announced as 10 to 15%](https://blog.nelhage.com/post/cpython-tail-call/) in 2025, really 1 to 5%: the comparison ran into a fault of Clang 19 [P]. A second
[post](https://fidget-spinner.github.io/posts/no-longer-sorry.html) (2025-12-24) gives 5% on macOS ARM64 and about 15% on Windows, where the old loop
was a switch [P]. Its author's best guess at the reason: **a loop of 12,000 lines breaks the compiler's rules of thumb, above all for inlining**; small functions repair that.
That is our own finding with .NET's inlining budget, from outside. *For us:* the method no, the lesson yes: keep slow paths out of the loop's method.
Tier 2 lives on as the JIT's front end only. [What's new in 3.15](https://docs.python.org/3.15/whatsnew/3.15.html): 7 to 8% on x64 Linux, 11 to 12% on macOS, geometric mean of pyperformance, single
programs from 15% slower to over 100% faster [P]. PEP 836 asks for 20% by the first beta of 3.17, or the JIT may go [P].

**Luau.** Native code needs a JIT, so not on iOS. The interpreter's news is the bytecode inliner (idea 2). Read in the source [P]: a call instruction remembers
its target; when it is hot, both functions become a graph, the callee is pasted in, constants are folded, registers are assigned anew and a new function is written. It refuses functions
with upvalues, recursion, a changed environment and code under a debugger. Hand-made native marks are giving way to automatic ones, specialised by observed types. New
[classes](https://luau.org/news/2026-12-18-luau-recap-language-2026/) are experimental and aim "for performance parity with tables" [P]: even with a language of their own they do not promise more.

**LuaJIT Remake and Deegen.** A tool that makes the interpreter from a description of each instruction. Interpreter 179% faster than PUC Lua and 31% faster than LuaJIT's
hand-written one, 44 programs on one x64 machine (2024-11) [P]. Reasons: pinned registers, tail calls, instructions specialised by operand type, inline caches, slow paths cut out.
*For us:* the first two are out of reach of C#. The other three we have or can have.

**WebAssembly interpreters.** The sharpest numbers of 2026, in [Wasmi 2.0](https://wasmi-labs.github.io/blog/posts/wasmi-v2.0/) (claims, Apple M2 Pro, its own suite, reproducible) [P]:

| Runs all programs, geometric mean | Time |
|---|---:|
| Wasmi 2.0 (threaded code, tail calls, accumulators) | 1.00 |
| Stitch | 1.40 |
| wasm3 | 1.46 |
| WAMR, fast interpreter | 1.69 |
| Wasmi 1.0 (register code, switch) | 2.24 |
| Wasmtime Pulley | 3.34 |

The same Wasmi 2.0 with four kinds of dispatch, CoreMark, higher is better: direct 4,286, indirect 3,960, switch 1,765, call in a loop 1,135. [Wizard](https://arxiv.org/abs/2205.01183) (2022) on x64: threaded dispatch 14% better on average, at most 29%; leaving out the
type tags of values 8% on average [P]. WebKit turned its own in-place interpreter on in early 2025 [S, bug tracker]. *For us:* WebAssembly's instructions are tiny (one `add`), ours are not.

**.NET's own interpreter.** Since .NET 11 it runs what was not compiled ahead of time on iOS [S, our earlier notes]. I read its
[instruction list](https://github.com/dotnet/runtime/blob/main/src/coreclr/interpreter/inc/intops.def) [P]: about 370 typed instructions over variable
slots, 32 bits for each operand "for simplicity", and next to no fused ones (`add.i4.imm`, `add.i8.imm`). So a register design by a large team, before tuning. I found no published speed.
Unity's phone players do not use it.

**Hermes.** The closest relative: a register interpreter for phones, no JIT on iOS. The chart of [2025-07](https://github.com/facebook/hermes/blob/static_h/doc/blog/2025-07-15-static-h-performance-june-2025.md) shows the newer
interpreter at 1.6 to 4.5 times QuickJS and about 1.4 to 2.6 times the old Hermes (read off a picture; the machine is not named) [P]. What the posts and the opcode list show: an optimiser at build time that infers types, instructions without
checks, and field access by slot number [P]. Which of them gave how much is not said. Hermes V1 is the default of React Native 0.84 (2026-02) [P]; the 0.82 post says that V1 came without native compilation and without the JIT [P], the 0.84 post does not repeat it. **A mature phone interpreter that got
about 1.7 times as fast (by eye) while staying an interpreter is the best news in this report.**

**QuickJS.** The [release of 2026-06-04](https://bellard.org/quickjs/) is "42% faster" on bench-v8 [P]. Its [change log](https://github.com/bellard/quickjs/blob/master/Changelog) splits it: 11% from an own allocator for
small blocks, 30% from "micro optimizations", no list [P]. *For us:* allocation is a tenth there too. quickjs-ng 0.16 (2026-07) put mixed integer/float arithmetic and array reads into the loop; no numbers [P].

**PUC Lua 5.5** (5.5.0 on 2025-12-22 [S]): major collections in steps, large arrays about 60% smaller, fewer copies of strings when loading [P]. Nothing new in dispatch. No independent speed comparison with 5.4 found.

**Ruby and PHP.** Ruby 4.0 (2025-12-25) brings a third JIT, ZJIT, still behind YJIT [P]; nothing for the interpreter beyond faster `Class#new`. [PHP 8.5](https://github.com/php/php-src/pull/18720) added tail-call dispatch: 44% less
time on `bench.php`, 2.8% on a Symfony page, against the older Clang build [P]. **The real page is the number to remember.**

**HHVM.** Its [JIT paper](https://research.facebook.com/file/529018501538081/hhvm-jit-a-profile-guided-region-based-compiler-for-php-and-hack.pdf) (2018) puts the interpreter at 12.8% of the JIT's speed on Facebook's site [P]. Repo mode analyses the whole program before it ships. I found no number for what that gives the interpreter alone.

## 2. Papers

**Static facts instead of run-time feedback** ([2612.35530](https://arxiv.org/abs/2612.35530), five days old, not reviewed yet as far as I can see; a small typed language, a stack machine in C, x64) [P]. 2.81 times faster than its own
start and 3.63 times CPython 3.14, eleven programs, with confidence intervals. Three results matter here:
- The gain came from **fewer instructions and moves**, not from removed type checks: its baseline had typed arithmetic already. So idea 1 alone will not give 2.8 times.
- **The biggest win was one case:** appending to a string in place made one program 7 times faster.
- **What did not pay:** computed goto (one program 3.5% better, one 20% worse), NaN boxing, the stack pointer in a register. Its own estimate for full register code is 3 to 11%. Ours was about 30%; C# pays more for each stack slot than C does [U].

**Which optimisation counts?** Larose, Vollmer and Marr built syntax-tree and bytecode interpreters in Rust ([ICOOOLPS 2025](https://kar.kent.ac.uk/110374/)) and earlier on GraalVM and RPython. The [thesis](https://kar.kent.ac.uk/id/document/3489756) (2026-04)
switches each off in turn, for the GraalVM and RPython pair, without their JITs. Without inlined control structures the median program takes 3.74 or 1.66 times as long, without inline caches up to 3.13 times. Direct code for basic operations comes next, fused instructions well behind [P].
*For us:* we have the first three (in Lua, `if` and `while` were never calls). What is left is the smaller kind of gain, so each one has to be measured.

**Dispatch and branch prediction.**
- [Don't Trust Folklore](https://inria.hal.science/hal-01100647/document) (2015): mispredictions in interpreters fell from 12 to 20 per 1,000 instructions to 0.5 to 2 in three Intel generations [P].
- [arXiv 2609.34263](https://arxiv.org/abs/2609.34263) (2026-09) takes some of it back. On an Intel Core i7-13700H, CPython server programs still mispredict 15 to 25 times as often as SPEC 2026, and 81% of that is dispatch in their simulation. A four times larger
  predictor gives 5.1% [P]. The limit is the number of different places, not the history.
- [Nelhage](https://blog.nelhage.com/post/cpython-tail-call/) (2025): a CPython with one switch is about 2% slower. Clang 18 copies the dispatch into each case by itself; Clang 19 stopped for large loops, a fault that has been fixed since [P].
- **Our ARM64 loop has exactly one indirect jump**, with clang 18 and 20 [M]. So nothing copies it for us.
- Apple's and Arm's predictors: one [2025 study](https://www.mdpi.com/2079-9292/14/23/4686) says about 2,000 entries for the M2 [S, abstract in a search]. **For Cortex-A55 and A78 I found no measurement with an interpreter.**

*My reading:* prediction is no longer the problem on large cores with small scripts. The fetch itself is: load, bounds check, table, jump, and a dependence that
stops the processor from running ahead. That costs little when an instruction does much and half the time when it does one addition. On an A55, which runs in order, each fetch counts in full [U].

**Values.** [Float self-tagging](https://arxiv.org/abs/2411.16544) (2024, for Scheme and JavaScript) keeps most floats in a tagged 64-bit word [P, not its timings]. It needs raw bits of pointers: not C#. Wasmi found that going from 128 to 64 bits per slot saves 5 to 10%. For numbers in arrays, half the bytes did
count: LuaJIT beat Pallene by 1.9 times on large matrices for that reason alone ([thesis](https://eklausmeier.lima-city.de/pdf/2020-HugoGualandi-phd-thesis.pdf), 2020) [P]. That is an argument for idea 3 and against more work on the register value.

**Collectors for script heaps.** I found no paper from 2022 to 2026 about a scripting language on a host's conservative collector, and none that measures write barriers on phone cores. Our own IL2CPP measurements go further than anything I could read.

## 3. Ahead of time, with an interpreter for the rest

| Project | Without types | With types | Size | State |
|---|---|---|---|---|
| LuaAOT, Lua 5.4 to C, 2022 [P] | time 0.47 to 0.82 on small programs, 0.64 to 0.93 on larger ones | | module 9 to 39 times the bytecode (JSON 49 to 435 KB, CD 26 to 495 KB) | research |
| weval on PUC Lua, 2025 [P] | 1.84 times faster on "trivial interpreter-heavy" programs | | SpiderMonkey 8 to 52 MiB for 337,000 lines | research |
| [Static Hermes](https://speakerdeck.com/tmikov2023/static-hermes-react-native-eu-2023-announcement), 2023 slides [P] | "size explosion or interpreter-like performance" | n-body 5,511 to 565 ms, 9.8 times over the interpreter | not given | native untyped code works; types "not ready for use" (2026) |
| [Pallene](https://eklausmeier.lima-city.de/pdf/2020-HugoGualandi-phd-thesis.pdf), typed Lua, 2018 to 2020 [P] | | about LuaJIT's speed, 10 times Lua on sieve and queens; checks of values from Lua cost little | not given | research, not finished |
| [mypyc](https://mypyc.readthedocs.io/en/latest/introduction.html), 2026 [P] | | annotated code 1.5 to 5 times, tuned 5 to 10; mypy itself 4 | not given | in use |
| Static Python [P] | | 1.2 times, 1.7 tuned, with the JIT | not given | in use at Meta |
| [Sorbet compiler](https://sorbet.org/blog/2021/07/30/open-sourcing-sorbet-compiler) for Ruby, 2021 [P] | | 22 to 170% faster on Stripe's traffic | not given | stopped |
| Porffor, JavaScript [S] | no `eval`; "not intended for serious use" | | under 100 KB | one person's research |
| [Dart dynamic modules](https://dart.googlesource.com/sdk/+/refs/heads/main/pkg/dynamic_modules/README.md), 2026 [P] | native app, interpreter for new code only | | "implicit code-size cost" of the interpreter | experiment |
| Luau native code [P] | specialised by observed types since 2026 | annotated arguments are checked at entry | a fixed limit per game | in use, needs a JIT |

**What made them fail or stall.**
- *Sorbet:* no official reason found. Its author [wrote](https://blog.jez.io/old-compiler-notes) (2022-12) that work had stopped for most of a year "as we've focused on improvements to Sorbet itself" [P]; the folder is no longer
  in the listing of the repository [P]. That Ruby's own YJIT made it pointless is likely, and I have no source for it [U].
- *Without types,* the code still asks for each type and each metamethod. Dispatch goes, the work stays. Real programs gain 10 to 30%.
- *With types,* the types must be made true. Hermes changes the language for typed code: reading past the end of an array throws. In Lua, `t[i]` may be nil at any time.
- *Whole-program compilers fight patches.* Shorebird: one changed call can push unchanged functions into the interpreter, because the compiler had relied on the old caller [P].

*For us:* only per function, with a hash of the source, no inlining between functions that a patch may split, and only for scripts that a profile shows hot.

## 4. Script engines in games

- **Unity.** Dates below. What developers praise about the plan: one modern .NET. What they argue about in the [August thread](https://discussions.unity.com/t/the-path-to-coreclr-1-the-problem/1733018): whether a moving collector suits games; some want Boehm's behaviour back [P, single users].
- **HybridCLR** (C# interpreted inside IL2CPP): register code typed at translation, offsets worked out in advance. Its [own page](https://www.hybridclr.cn/en/docs/basic/performance) (10.x, OnePlus 9R): native code is 4.1 to 90 times faster than the free version and 1.3 to 12.9 times faster than the paid
  one; the paid one computes 6.5 to 7.2 times as fast as xLua [P, claims of a seller]. Praised: normal C#, same editor and debugger. The gap between its two versions, 2.9 to 7.4 times, is probably what more specialised and fused instructions give on typed code [U].
- **Unreal.** Blueprints and the Actor framework do not come to UE6; Verse does [S, press]. Epic marked a [new Verse virtual machine](https://forums.unrealengine.com/t/new-virtual-machine-vm/2762580) "complete" on 2026-09-04: "5x faster on the benchmark suite" [P]. No design published that I found.
- **Godot.** Typed GDScript runs optimised instructions, as in idea 1 [P]. The official post of 2020 is still the only first-hand table I could open.
- **Roblox** works on what scripts cost without the author's help: automatic native code, run-time inlining [P]. I read it as: people do not annotate [U].
- **s&box** uses C# with hot reload; complaints after launch are about performance in general [S]. Nothing for us.
- **Updates on phones:** HybridCLR, Lua (xLua) and JavaScript (PuerTS) are still the three ways. I found **no independent comparison and no survey from 2026**, only sellers' numbers and tutorials [S].

## 5. What C# itself offers

- Unity 6.7's compiler is **C# 9**; not supported are, among others, `SkipLocalsInit`, covariant returns and init-only setters ([manual](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/overview-of-dot-net-in-unity/csharp-compiler)) [P].
  So no `ref` fields and no `static abstract`. `delegate*` compiles, needs `unsafe`, and a call per instruction is the slowest shape in Wasmi's table.
- `ref` locals, `ref` returns and `goto case` exist today. Generic structs as compile-time switches (`Loop<TDebug>` with `where TDebug : struct`) work in C# 9 and on IL2CPP, which writes each version out in full: twice the loop, twice the size [U for our loop].
- [.NET 11](https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-11/) (2026-09-15) drops more bounds checks, up to an ordinary loop over part of an array, and copies loops for that [P]. Good for our library code on servers. I searched the text for interpreters, big switches and tail calls and found nothing for us.
- **I found no published measurement of a C# interpreter that gained from `static abstract`, `ref` fields or function pointers.** Jint, the most measured one, gained in 2026 from caches per call site, from strings that grow in place and from fewer allocations ([its notes](https://github.com/sebastienros/jint/blob/main/Jint.Benchmark/README.md)) [P]. WACS' result (earlier scan) agrees: instruction format 5 times, tail calls 17%.

## What I would do with this [U]

1. Get one phone number for the new engine before anything else: an Apple core and a Cortex-A55. Wasmi's M2 result says our x64 numbers can mislead on dispatch.
2. Idea 1 on temporaries, then loop variables and locals that no closure changes. Keep it if `nbody` and `game_particles` gain 10%.
3. Idea 2 at compile time. Keep it if call-heavy games gain 10% and load time stays within 5%.
4. Idea 3, from the prototype that exists. Ideas 4 and 10 fit between larger work.
5. Then decide with numbers whether 5 and 6 are worth a format and a language rule.

I expect ideas 1 to 4 together to take 10 to 25% off the time of game programs, more on numeric loops. No source gives that number for an engine like ours.

## Facts with dates that will age

| Fact | Date | Source |
|---|---|---|
| Unity 7.0 alpha available; the alpha 22 editor has .NET 10 and C# 14; aims at the speed of 6.7 LTS, faster in a later 7.x LTS | 2026-10-05 and later replies | [Unity forum](https://discussions.unity.com/t/coreclr-scripting-and-net-update-october-2026/1738338) [P] |
| Unity 7 preview in December 2026, full release "targeted for Q1" 2027 | 2026 | [Unite Seoul recap](https://unity.com/blog/unite-seoul-keynote-2026-recap) [P] |
| IL2CPP moves to a .NET 10 library and C# 14 platform by platform, "as each is ready"; no date. An experimental iOS player is in the 6.7 alphas, still C# 9 | 2026-10-05 | the forum thread [P] |
| IL2CPP keeps Boehm "for the foreseeable future" | 2026-10-06, a Unity developer | the forum thread [P] |
| CoreCLR players in 6.7: desktop only, experimental, "not suitable for production use" | read 2026-12-24 | [manual](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr) [P] |
| CoreCLR is the only runtime of .NET MAUI on phones since .NET 11 Preview 6; Blazor WebAssembly stays on Mono in .NET 11 | 2026-07-14 | [.NET blog](https://devblogs.microsoft.com/dotnet/coreclr-progress-and-mono-timeline-dotnet-maui/) [P] |
| CPython 3.15 JIT still experimental; target 20% by the first beta of 3.17, else removal is on the table | 2026 | PEP 836 [P] |
| Hermes V1 default in React Native 0.84; newest stable announced as 260318099.0.0 | 2026-02-11, 2026-06-05 | [React Native](https://reactnative.dev/blog/2026/02/11/react-native-0.84), [Hermes](https://github.com/facebook/hermes/blob/static_h/doc/blog/2026-06-05-new-hermes-stable-release.md) [P] |
| Wasmi 2.0; its sponsorship ended in October 2026 | 2026-09-01 | Wasmi [P] |
| Luau: run-time bytecode inliner, off unless the host turns it on | 2026-12-18 | Luau [P] |
| QuickJS 2026-06-04; quickjs-ng 0.19.0 | 2026-06-04, 2026-12-23 | projects [P] |
| HybridCLR 10.x documentation; support for Unity 2021.3 ended with 9.0 | read 2026-12-24 | [change log](https://www.hybridclr.cn/en/docs/other/changelog) [P] |
| Verse VM marked complete | 2026-09-04 | Epic forum [P] |
| Ruby 4.0 with ZJIT; PHP 8.5 with tail-call dispatch | 2025-12-25; merged 2025-08-22 | projects [P] |

## What I could not open or find

- `beep.blog` (typed GDScript measurements; the host does not resolve from here), the Twente thesis on the same (only its title), Epic's "Road to UE6" (403), the commit list of QuickJS before
  November 2026, so what its "micro optimizations" were stays unknown.
- Charts: Wasmi's I read as rendered pictures with printed values. Hermes' bars have no values; the ranges are by eye.
- `discussions.unity.com` and some GitHub pages came through a tool that reads the page and answers questions. The quotes are what it returned; I did not see the raw page. The Unity forum refuses plain downloads ("Crawler is not allowed!").
- No numbers found for: interpreters on Cortex-A55 or A78, the .NET interpreter's speed, HHVM's repo mode without the JIT, Luau's inliner, Hermes' `AddN` alone, Hermes V1 on iOS by itself, why Stripe stopped the Sorbet compiler.
- Not covered in depth: Codon, Cython, Teal's own compiler, V8's jitless mode (see [js-family](landscape/js-family.md)), JavaScriptCore's LLInt.

To repeat [M]: the flags of `src/DevTools/Research/UnityLocal/il2cpp/build.py` for `arm64` with `-S`, on the generated file that holds `Processor_RegisterLoop`; then look for `csel` whose result is loaded
as the next `ins`.
