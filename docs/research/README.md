# Research notes

Research behind the decisions in [ROADMAP.md](../ROADMAP.md), written on 2026-10-28. Claims carry
evidence marks: [C] confirmed by reading source or docs, [S] secondary, [U] unconfirmed.

The harnesses and scripts behind the measurements are in
[src/DevTools/Research](../../src/DevTools/Research/README.md), one folder per study, each with the
commands to run it again. A note says "not kept" where a session's file was a one-off; third-party
clones are named by repository and commit, not by a local path.

| Note | What it covers |
|---|---|
| [PLAN.md](PLAN.md) | Ranked optimisation plan (Group A done, Group B in progress) |
| [lua-csharp.md](lua-csharp.md), [lua-csharp-measured.md](lua-csharp-measured.md) | Lua-CSharp's design, unsafe inventory, measured comparison |
| [lua-csharp-own-bench.md](lua-csharp-own-bench.md) | Lua-CSharp's own benchmark suite with the fork added (patch: [lua-csharp-own-bench.patch](lua-csharp-own-bench.patch)), the control-flow compile result, Lua-CSharp main against 0.5.8 |
| [Rivals](../../src/DevTools/Research/Rivals/README.md) | Four Lua engines in C#, one program, 2026-12-24: MoonSharp, Lua-CSharp, Lunil and NovaSharp as IL2CPP code and on .NET 10: speed, garbage, size, correctness, and where a rival is faster |
| [luau.md](luau.md), [jint.md](jint.md), [xlua.md](xlua.md) | Techniques from Luau, Jint, xLua and xlua-ng |
| [other-managed.md](other-managed.md), [unityenhanced.md](unityenhanced.md) | WattleScript, SolarSharp, UniLua, NeoLua, moonsharp-unityenhanced |
| [wattlescript-measured.md](wattlescript-measured.md) | WattleScript measured against the fork and Lua-CSharp, plus its history checkpoints |
| [puerts-quickjs.md](puerts-quickjs.md) | Binding and interpreter techniques from PuerTS and QuickJS |
| [moonsharp-profile.md](moonsharp-profile.md) | Where MoonSharp spends time and allocations |
| [UpgradeFrom2](../../src/DevTools/Research/UpgradeFrom2/README.md) | A host and the tutorials of 2016 on MoonSharp 2.0.0 from NuGet and on this library, 2026-12-24: what [upgrading.md](../upgrading.md) lists |
| [2026-12-24-debugger-traps.md](2026-12-24-debugger-traps.md) | What an attached debugger costs on both engines (6 to 12 times), where the time goes, breakpoints as traps, and a stop that suspends a script in place of freezing the game: what each takes |
| [table-order.md](table-order.md) | Table array part and `pairs` order, measured |
| [register-vm-spike.md](register-vm-spike.md) | Register VM prototype (branch `spike/register-vm`): gain over fusion and Lua-CSharp, coverage, what a rewrite needs |
| [lua52-conformance.md](lua52-conformance.md) | Where the fork differs from Lua 5.2.4: the official test suite and 5,710 differential cases, with causes, fix sizes and a top 10 |
| [2026-12-23-lua52-random-programs.md](2026-12-23-lua52-random-programs.md) | Random programs compared with Lua 5.2.4: the bugs found, two owner questions (patch: [2026-12-23-single-assignment.patch](2026-12-23-single-assignment.patch)) and what stays different |
| [2026-12-24-lua52-library-calls.md](2026-12-24-lua52-library-calls.md) | Random calls of the standard library compared with Lua 5.2.4: the bugs found, four owner questions and what stays different |
| [2026-12-23-hostile-scripts.md](2026-12-23-hostile-scripts.md) | Scripts that try to end or hang the host: what did, what is fixed, stack per level on .NET and Mono, what is left (dumps, IL2CPP, memory) |
| [2026-12-24-stack-net10.md](2026-12-24-stack-net10.md) | On .NET 10 a catch block that throws keeps 15 KB of stack: five places that ended the process, and whether the reserve of 128 KB is enough on x64 and ARM64 |
| [2026-12-24-debuggers.md](2026-12-24-debuggers.md) | The debug servers and the VM's debugger hooks under odd use: what was wrong, what held, scripts with and without a debugger |
| [2026-12-23-clr-interop-hunt.md](2026-12-23-clr-interop-hunt.md) | Reflection, compiled expressions, the source generator and Hardwire compared with each other and with C#: the bugs found in three hunts, fifteen owner questions and limits and what stays different |
| [2026-12-24-il2cpp-older-unity.md](2026-12-24-il2cpp-older-unity.md) | The test suite, the samples and the soak as IL2CPP code of Unity 2021.3 and 2022.3 at Low and High stripping: three faults of ours on the older versions, and functions of no size in libil2cpp |
| [2026-12-24-incremental-collector.md](2026-12-24-incremental-collector.md) | The suite, the samples and the soak with Unity's incremental collector on three versions, and a search of the heap for missing write barriers: none; a quarter more memory |
| [2026-12-24-public-api.md](2026-12-24-public-api.md) | Every public member that is new since MoonSharp 2.0.0, judged before the first release: what went, what stays and why |
| [2026-12-24-promised-api-regrets.md](2026-12-24-promised-api-regrets.md) | Twenty of the promised names that we would regret in two years, with a reason and an advice each: six are done, fourteen wait for the owner |
| [2026-12-24-soak.md](2026-12-24-soak.md) | A made-up game for 1,000,000 frames on .NET and Mono: what grows, why the table behind event handlers did on Mono and IL2CPP, and its fix |
| [2026-12-23-chunk-memory.md](2026-12-23-chunk-memory.md) | A `Script` keeps every chunk: 50 KB for a 1.4 KB module, by part, and a design to free them with its cost |
| [2026-12-22-constants-and-method-caches.md](2026-12-22-constants-and-method-caches.md) | Constant folding, and one call or field site over objects of several classes: measurements, what was kept and a polymorphic cache that was not |
| [2026-12-22-userdata-identity-cache.md](2026-12-22-userdata-identity-cache.md) | One userdata per C# object: a prototype, its cost and why it was not adopted |
| [2026-12-23-values-in-place.md](2026-12-23-values-in-place.md) | 82 common operations against Lua 5.2.4, ranked; numbers, booleans and table values written in place; the instruction loop without a try block, which was not kept |
| [2026-12-23-memory-limit.md](2026-12-23-memory-limit.md) | A memory limit per `Script`: the designs compared, what the chosen one costs and misses |
| [2026-12-24-arm64-frame.md](2026-12-24-arm64-frame.md) | Which loops and games will be relatively slower on ARM64 phones than our x64 tables say: instructions counted, cycles modelled for a big and a small core, and three changes, one of them made |
| [2026-12-24-il2cpp-arm64.md](2026-12-24-il2cpp-arm64.md) | The test suite as IL2CPP code for ARM64 under an emulator: 2,001 tests passed, 6 failed, and why each of them did; what that does not say about a phone |
| [2026-12-23-il2cpp-without-unity.md](2026-12-23-il2cpp-without-unity.md) | The package through Unity's own linker and il2cpp, without the engine: what stripping removes, the test suite, the debug server and the native stack as IL2CPP code, and the five faults this found |
| [2026-12-24-clr-calls.md](2026-12-24-clr-calls.md) | What 85 kinds of call between Lua and C# cost per binding mode, in instructions and bytes, and what was removed: callbacks per indexer and operator, boxes, `DynValue`s |
| [2026-12-24-string-scan.md](2026-12-24-string-scan.md) | Characters that IL2CPP code reads with one call each: where they were (the pattern of a match, numerals, the hash of a key that `next`, a metamethod or `math.random` asks for), what was cut, what is left and why `fixed` is not proposed |
| [2026-12-25-library-calls.md](2026-12-25-library-calls.md) | What the call of a library function costs beside its work: a table by part, what a result straight into its register saves, what is left |
| [2026-12-24-strings-registers.md](2026-12-24-strings-registers.md) | Eight programs that parse and build text, as register code against real Lua: where the instructions went (the call into the library, the pattern read again, garbage), what was changed, what is left |
| [2026-12-24-host-calls.md](2026-12-24-host-calls.md) | What a call from C# into Lua costs, part by part, on IL2CPP, .NET and Mono: `typeof` is a lookup under a lock on IL2CPP, and why callgrind's counts for .NET were wrong |
| [2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md) | Fewer and shorter VM instructions: the loop without a try block, errors without exceptions, fused table accesses and loops, several results without a tuple |
| [2026-12-24-load-and-results.md](2026-12-24-load-and-results.md) | A cheaper stack check in `load` on Mono, constructor fields in one instruction, library functions with several results without a tuple |
| [2026-12-24-chunk-code-plan.md](2026-12-24-chunk-code-plan.md) | A plan for code arrays per chunk, so that a chunk nobody uses is freed: a prototype on today's loop takes 0.982 (Mono) and 0.991 (.NET 8) of the instructions, the steps, the tests, what the owner decides |
| [2026-12-24-chunk-code-structs.md](2026-12-24-chunk-code-structs.md) | Code per chunk on struct code, planned and built: a chunk nobody uses keeps 0.1 KB instead of 1.5 to 268; games 1.00 to 1.006 of the instructions, a call into another chunk 1.01 to 1.06, a call from C# 1.01 to 1.04; what dumps, breakpoints and stack traces become, and the error that the prototype hid |
| [2026-12-24-game-start.md](2026-12-24-game-start.md) | What a game pays at its start, on Unity's IL2CPP without the engine: `new Script`, 50 types, 200 KB of Lua from source and bytecode, in time, garbage and memory, and three cheap improvements (tried, [patch](2026-12-24-game-start.patch)) |
| [2026-12-24-collection-length.md](2026-12-24-collection-length.md) | What a collection walks through in a game, by class and kind of object, what the incremental collector cannot split, and what its write barriers cost Lua code (1.75 times the time); three proposals (tried, patches for the [barriers](2026-12-24-collection-length-barriers.patch) and the [heap](2026-12-24-collection-length-heap.patch)) |
| [2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md) | What a small game in Lua allocates in a frame, by part and by line, and the pauses it makes, on Unity's IL2CPP without the engine; the same game written with care; three proposals (tried, [patch](2026-12-24-frame-garbage.patch)) |
| [2026-12-24-vm-designs.md](2026-12-24-vm-designs.md) | Which VM design fits phones with scripts loaded at run time: an opinion with evidence, a path in steps, and what to measure; nothing measured for it |
| [2026-12-24-unity-scripting-scan.md](2026-12-24-unity-scripting-scan.md) | Every scripting engine for Unity that changed since October 2026: versions, limits, platforms, their own numbers marked as claims; six programs measured on our two engines and real Lua |
| [2026-12-24-independent-review.md](2026-12-24-independent-review.md) | A review of the batch of 2026-12-24 by reviewers new to the code: 15 reproduced bugs with cause and smallest fix (programs in [2026-12-24-independent-review/](2026-12-24-independent-review/)), design, test gaps, misleading documents, five next steps and what to stop |
| [2026-12-24-vm-random-programs.md](2026-12-24-vm-random-programs.md) | 80,000 random programs in ten ways to run them, against Lua 5.2.4 and each other: no wrong result in the fused instructions, five bugs next to them, and planted bugs to check the tools |
| [2026-12-24-first-hour.md](2026-12-24-first-hour.md) | Seven walks of a new user from an empty HOME, ten mistakes of a beginner and what each error says, and what is left, by how many users it stops |
| [2026-12-24-first-phone-build.md](2026-12-24-first-phone-build.md) | From nothing to a phone build in Unity by the README: what stopped a newcomer, what Unity blocks, and what only an editor can show |
| [2026-12-24-planted-faults.md](2026-12-24-planted-faults.md) | 545 faults planted in the engine one at a time: what the tests noticed, the 78 holes and the tests that close them, three bugs, dead code |
| [2026-12-24-algorithms.md](2026-12-24-algorithms.md) | The cost of each operation as its input doubles, against Lua 5.2: what was quadratic or one long instruction (holes in tables, keys built to collide, plain find and reverse on Mono), what was fixed, and the table designs that were tried |
| [2026-12-24-register-vm-2.md](2026-12-24-register-vm-2.md) | All of Lua as register code against the stack VM (branch `spike/register-vm-2`): time, size, memory, and what a full move takes |
| [2026-12-24-register-engine-plan.md](2026-12-24-register-engine-plan.md) | The plan for the register VM as the engine: six steps on top of struct code, what a host notices in each, where there is no way back |
| [2026-12-24-known-numbers.md](2026-12-24-known-numbers.md) | Instructions without type tests for numbers that the compiler can prove: counted on nine games and not built (at most 1% of their instructions); and what was built instead, a float that meets an integer without the stack engine (0.92 of the time) |
| [2026-12-24-struct-code.md](2026-12-24-struct-code.md) | Instructions as structs without references: half the memory per chunk, short collections, what each loop pays for it, and what the memory limit counts |
| [2026-12-24-parser.md](2026-12-24-parser.md) | What a load costs per KB of source, by phase, in instructions and bytes, on .NET 8 and Mono against Lua 5.2; the lexer's share cut (a load on Mono: 5.5 to 3.6 times Lua's time), with the same dumps and errors for 53,934 whole and damaged sources |
| [2026-12-24-lua-5.5.md](2026-12-24-lua-5.5.md) | Lua 5.5 as a choice per script: every difference from 5.2 with how and how large, integers in the eight bytes of the double, what a 5.2 script pays (measured), what the 5.5 mode costs today, NovaSharp and Lunil compared |
| [2026-12-24-arm64-publication.md](2026-12-24-arm64-publication.md) | What scripts on several threads share, place by place, on a processor that reorders stores: what .NET, IL2CPP and Mono promise, what was wrong, the test and what only a phone can show |
| [2026-12-24-host-attack.md](2026-12-24-host-attack.md) | What a stranger's script and request can do to the worker, the native library, a `ScriptHost` with host functions and the browser host: eight things fixed, fourteen listed, what held |
| [2026-12-24-nativeaot-arm64-doubles.md](2026-12-24-nativeaot-arm64-doubles.md) | .NET loses doubles after a caught exception in NativeAOT code for ARM64: 8 and 9 on Linux, 8 and 10 on macOS; .NET 10 on Linux and IL2CPP do not |
| [2026-12-24-nativeaot-arm64-report.md](2026-12-24-nativeaot-arm64-report.md) | The text of a report of that to dotnet/runtime, not sent |
| [landscape/LANDSCAPE.md](landscape/LANDSCAPE.md) | Every way to run server-delivered logic on Unity, browsers and the JVM, compared |
| [2026-12-24-load-garbage.md](2026-12-24-load-garbage.md) | The garbage of a load by kind (tree, lists, scopes, source references, code arrays) and what was cut: a reload of 4.9 KB allocates 23% less and 34% fewer objects, 9 to 11% fewer instructions, the lexer reads a character 1.39 times instead of 2.76; neither aim (half, 25%) reached, and what is left |
| [2026-12-24-loops-without-tuples.md](2026-12-24-loops-without-tuples.md) | A generic `for` with its three values on the stack: 248 to 288 bytes a loop to 0, the instructions of seven loops on .NET 8 and Mono, what is left |
| [2026-12-24-await.md](2026-12-24-await.md) | A script that waits for a C# task: the design (a wait is a forced yield that carries the work), where a script cannot wait, limits and cancellation, IL2CPP and threads, and what was built and measured |
| [2026-12-24-next-engine-verdict.md](2026-12-24-next-engine-verdict.md) | The plan after the register engine: seven steps with the experiment that stops each, what is not done, and which of the three studies below is right where they differ. Read this one first |
| [2026-12-24-next-engine-design.md](2026-12-24-next-engine-design.md) | The engine from first principles: what one instruction, one call and one table cost as IL2CPP code, and seven steps ranked by gain against risk |
| [2026-12-24-next-engine-world.md](2026-12-24-next-engine-world.md) | What the fastest interpreters do today, ten ideas from them, and what no source could answer |
| [2026-12-24-next-engine-safe-modern.md](2026-12-24-next-engine-safe-modern.md) | Twelve choices that cannot change after the first release without breaking games |
| [2026-12-25-stack-code-readers.md](2026-12-25-stack-code-readers.md) | Every place that reads stack code when all functions have register code, with file and line: what must get its answer from register code before a load can skip the stack compiler |
| [2026-12-24-number-text.md](2026-12-24-number-text.md) | Numbers as text: `%.14g` in a Lua 5.2 script, digits from the exact value on every runtime (Mono wrote other digits for one number in a hundred), one string and no other garbage for `..`, `tostring` and `%f`, 20 million doubles compared with Lua 5.2.4 and 5.5.1 themselves, instructions on .NET 8, Mono and as NativeAOT code |
