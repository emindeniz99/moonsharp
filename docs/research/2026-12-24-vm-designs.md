# Which VM design fits this fork

An AI agent researched and wrote this note on 2026-12-24; nothing in it was measured for this note, and opinions are marked.

1. Priority is iOS and Android: IL2CPP on ARM64, scripts loaded at run time, no JIT. In that box only interpreter designs survive. Every JIT-like tier is out. Translating Lua to C# ahead of time is a second line, for shipped scripts only.
2. The best known design in that box is: small struct instructions without object references, operands addressed as registers, small values, inline caches with quickening, one switch loop with its state in locals. PUC Lua, Hermes and HybridCLR are built this way. QuickJS shows that a stack VM with fused instructions also works.
3. The fork is most of the way there through fusion. By ratio arithmetic, today's stack VM is close to the October register prototype on loops, arithmetic and calls. Nobody has measured the two head to head.
4. So the stack VM is not bad. A register form is still the cleaner end state. Its extra gain over today's code is unknown. My estimate is 1.0 to 1.3 times (opinion, confidence low to medium).
5. Do first, whatever the register result: a struct instruction array (16 bytes, no references). Both designs need it. It cuts code memory about four to five times and takes the code out of the collector's mark work. I expect 5 to 20% speed (opinion, confidence medium).
6. Then calls (the worst ratios today), then a 16-byte value on trial, then the register form through a translator at load time, only if the measurement asks for it.
7. Size: the prototype added 19 KB to the DLL and 58 KB of native code (+1.8%). A full register VM beside the stack VM: about +60 to 100 KB of DLL, +0.2 to 0.3 MB native before compression (estimate). Step 5 costs almost nothing.
8. Ceiling: safe C# on IL2CPP can reach about 2 to 3 times the run time of PUC Lua 5.4/5.5 on code bound by the VM. The phone measured 4.8 times in October; today maybe 3.4 (not measured). On CoreCLR 1.3 to 2 times.
9. xlua-ng is the honest answer when Lua itself costs more than 1 to 2 ms per frame on a low-end phone, or the game needs Lua 5.4+ or C modules. The managed VM wins on safety, no native plugin, sandboxing and chatty C# calls.
10. What proves me wrong: the ported register prototype beats a struct-instruction stack VM by 20% or more on the game programs, on ARM64, weighted by how much of the program it covers.

# VM designs for a Lua interpreter in safe C#

Marks: [C] confirmed in a primary source or in the code, [S] secondary or from memory, [U] unconfirmed, [O] my opinion.

## What the code is today

Read on the batch branch of 2026-12-24.

- A stack VM. One `switch` over 126 opcodes. The loop method is 3,664 bytes of IL with about 50 locals [C, read from the built DLL]. That is far below the size at which RyuJIT gives up optimising (60,000 bytes of IL, from memory [S]).
- An instruction is a class with 13 fields. On 64-bit it takes about 96 bytes plus the 8-byte slot in the code array [C for the fields, S for the bytes]. Six fields are references.
- Fused instructions carry local indexes and constants as operands. A fused arithmetic instruction reads `local op local`, `local op constant` or `stack op stack` and can store into a local. That is register code with a stack for temporaries.
- The operand mode is decoded at run time from flag bits, inside the case. A numeric constant is read through the instruction and then through a `DynValue`.
- Values are 24 bytes: object, double, type. Numbers and booleans write a null object.
- The loop runs outside a `try` block, errors travel without exceptions, one countdown serves debugger and limits.

Where the fork stands against Lua 5.2.4, computed from two notes (ratio before the last branch times that branch's gain; not measured together):

| Operation | Mono | .NET 8 |
|---|---:|---:|
| empty `for` | 2.0 | 1.3 |
| arithmetic on locals | 3.7 | 2.0 |
| `if` with a comparison | 2.0 | 1.1 |
| call, no arguments | 4.8 | 2.6 |
| call, two arguments, one result | 4.1 | 2.6 |
| field read | 2.6 | 1.5 |
| field write | 3.4 | 1.8 |
| array read | 3.1 | 2.2 |
| method lookup | 3.3 | 2.1 |
| object creation | 3.5 | 2.5 |
| closure iterator | 5.3 | 4.0 |
| metamethod call | 9.9 | 7.2 |
| geometric mean of 18 rows | 3.5 | 2.2 |

Two cautions. Lua 5.4 runs about 1.5 times faster than 5.3 on x86-64 (arXiv 2601.16670, January 2026 [C]), so ratios against 5.2.4 flatter us. And the only phone number is from October: 4.8 times xlua-ng with Lua 5.5.1, geometric mean of 18 workloads [C, the native-side note].

The largest remaining ratios are calls, closures, metamethods and allocation. Arithmetic and branches are no longer the worst rows.

## The register prototype against today's code

The October prototype ran in 0.38 to 0.66 of the stack VM's time on .NET 8, NativeAOT and Unity Mono [C]. The baseline has moved since. Two later branches took 0.91 and 0.70 of the time over all loops, and about 0.5 to 0.6 on the rows the prototype covers (empty loop 0.50, arithmetic 0.56, call 0.54 to 0.60, fib 0.59) [C].

So the prototype's lead over today's code is roughly the old ratio divided by 0.5 to 0.6. That gives about 0.7 to 1.2 [O, from ratios across two harnesses; confidence low to medium]. The prototype would also gain from some of the later work (errors without exceptions, the loop outside `try`), so the truth may sit lower. Only the port decides.

The prototype's note itself says that the fused stack code runs as many instructions as register code on loops and arithmetic, and that the rest came from "cheaper instructions": struct instructions, integer operands, constants in a value array, no stack-count traffic. It did not measure which of those mattered [C]. That split is the open question.

## Table of designs, ranked for phones

Gains are for today's code. "Phone" means IL2CPP on ARM64 with scripts loaded at run time.

| Design | What it is | Phone | Mono | CoreCLR | Evidence and strength | What breaks | Effort | Verdict for phones |
|---|---|---|---|---|---|---|---|---|
| Struct instruction array | 16-byte struct, opcode plus integer operands; constants, names, caches, source positions in side arrays | 5-20% time [O]; code memory about -75%; code array leaves the collector's mark work | 5-20% [O] | 5-15% [O] | Prototype: cheaper instructions gave 1.5-2.6x, but mixed with other factors [C, weak for this part alone]. Memory: 96+8 bytes to 16-24 [C by arithmetic] | Debugger listing reads another shape. Dump format can stay | 1-2 weeks | In. First step |
| Register operands, full | Every operand is a frame slot or a constant. No stack count in hot paths | 1.0-1.3x over the row above [O, low confidence] | same | same | Shi and others 2008: 1.48x with switch dispatch over a plain stack VM, 1.15x with threaded code [C]. Against a fused stack VM the gap is smaller [S]. HybridCLR translates stack IL to typed register code at load time [C, its documentation] | Compiler, debugger meaning of an address, dump format if the stack code goes, instruction counts | 6-10 weeks | In, but only after measurement |
| Register form by translation at load | Keep stack bytecode as the dumped and debugged format. A pass at load turns it into register struct code, function by function, with fallback | as above | as above | as above | Fusion already works this way here [C]. HybridCLR and Dalvik's dx do it [S] | Little: the stack code stays the contract | 3-5 weeks for common code | In. The way I would build registers |
| Opcodes specialised by operand mode | `AddLL`, `AddLK` instead of flag tests inside the case | 3-10% on arithmetic [O] | same | less | Lua's own RK and K opcodes in 5.4 [C]; the prototype's RR/RK/KR cases [C] | Loop grows | days, with the struct array | In, small |
| Quickening | Rewrite an opcode in place after seeing its operands: call of a Lua function, call of a C# function, array index, string key | 5-15% on calls and indexing [O] | same | same | CPython 3.11: 10-60% faster, 25% average, largely from this, on a slower baseline [S, from memory]. Inline caches here already do part | Debugger must show original opcodes. Easy with a struct array | 1-2 weeks | In |
| Inlining of local functions and direct builtins | The compiler inlines a `local function` that is never reassigned; `math.floor(x)` runs without a frame | large on call-heavy code: a 40-70 ns call disappears [O] | same | same | Luau does both at its higher optimisation level [S, luau.org]. No number for our code | Tracebacks lose frames; `debug` functions see less; needs an option | 2 weeks | In |
| 16-byte value | Object plus double. Type comes from the object (null means number), or non-reference types live in the double as NaN patterns | table and stack memory -33%; 5-15% on value traffic [O, low confidence] | maybe more: Mono copies structs badly [C, earlier note] | less | PUC Lua and Lua 5.4 use 16 bytes [C]. Nothing measured here | 482 type tests in the interpreter [C, counted]; `default` may stop being nil; nil stores may need a write barrier | 2-week trial, 4-6 weeks to land | In, as a timed trial |
| True NaN boxing | Reference and double share 8 bytes | none | none | none | The CLR refuses a struct whose object field overlaps a non-object field [C, Microsoft's documentation and the load error] | Does not load | - | Out. Impossible in C# |
| Direct threading, computed goto | Jump from one handler to the next | none | none | none | C# has no computed goto. Modern branch predictors make a switch nearly as good (Rohou and others, 2015 [S]) | - | - | Out |
| Tail-call dispatch | Each handler tail-calls the next | none | none | none | CPython 3.14: 3-5% over computed goto after the compiler bug was corrected [C]. Needs `musttail` and a special calling convention. C# cannot write `tail.`; function pointers need `unsafe`; IL2CPP gives no guarantee [S]. LuaAOT: moving interpreter state from locals into a struct cost up to 66% [C] | Stack overflow where the tail call is not made | - | Out |
| Closure compilation | Each node becomes a delegate | slower [O] | slower | about equal at best | Rust benchmark: closure tree 273 µs against bytecode 133 µs [S]. One indirect call per node; state leaves the registers | Coroutines (the C# stack holds Lua frames), deep recursion, many small objects for Boehm | 6+ weeks | Out |
| Copy-and-patch or baseline JIT | Stitch machine code at run time | none | none | none | Deegen's baseline JIT: 360% faster than PUC Lua [C, arXiv 2411.11469]. Needs executable memory and unsafe code | iOS forbids it | - | Out |
| Reflection.Emit or expression trees | Compile Lua functions to IL | none: IL2CPP has no Emit [C, Unity manual] | Unity 6.7 LTS is the last Mono release [C, Unity, June 2026] | 2-4x on numeric code, 1.2-1.5x on tables and calls [O] | Unity 7 desktop gets CoreCLR with a JIT and .NET 10 [C]. LuaAOT bounds what removing dispatch gives: 20-60% on small programs, 5-10% on large ones [C] | Second engine to keep equal; debugger; coroutines | 4-8 weeks | Out for phones. A server and desktop option |
| Lua to C# ahead of time | A generator or editor step writes C# for scripts in the build | 1.3-2x on tables and calls, far more on typed numeric loops [O] | same | same | LuaAOT as above [C]. Works on IL2CPP | Downloaded and modded scripts get nothing. Coroutines across compiled frames. Debugger. Size: LuaAOT's binaries were much larger than bytecode [C]. Two engines must agree | 6-10 weeks | Second line. Only for shipped scripts |
| Unchecked loop on IL2CPP | `Il2CppSetOption` turns off null and bounds checks for chosen methods | 5-20% [O, nobody measured] | none | none | Unity documents the attribute and its danger [C] | A bug becomes memory corruption. Against the standing decision | days to measure | Measure once to know the price of safety. Do not ship |
| Luau-style native code | Typed IR to machine code | none | none | none | Roblox: helps numeric server scripts; reports of 1.3-2x [S] | JIT | - | Out |

## What interpreters built for phones do

- PUC Lua 5.4/5.5: register VM, 32-bit instructions, 16-byte values, opcodes with constant operands, its own incremental collector [C].
- LuaJIT on iOS: the JIT is off; what runs is an interpreter in hand-written assembly over register bytecode with NaN tagging [S]. Deegen's generated interpreter is 31% faster than it and 179% faster than PUC Lua [C]. Both rely on assembly-level control that C# does not have.
- Hermes: register bytecode compiled at build time, no JIT on iOS [S, from memory].
- QuickJS: stack bytecode with many short specialised opcodes [S, from memory]. Proof that stack plus fusion is a respectable design.
- wasm3: threaded code through tail calls, on statically typed code [S]. Needs C tail calls.
- HybridCLR, inside IL2CPP: turns stack IL into register instructions with typed variants when a method is first run. Its community version is 4.1 to 90 times slower than AOT code [C, its documentation, version 10].

The common part is register code, compact instructions and small values. None of them has a JIT on iOS. The part we cannot copy is hand-tuned dispatch.

## Phone-specific points that change the ranking

- Unity's Boehm collector does not move objects and has no generations. Every collection marks the whole heap. So bytes that hold references cost pause time, and allocation rate costs collections. An instruction array without references is not scanned [S, how libil2cpp allocates arrays without references; check]. A 1,000-line script is some thousands of instructions, so today about 0.5 to 1 MB of small objects with six references each [O, estimate].
- With incremental collection on, IL2CPP adds a write barrier to reference stores [S]. Whether a store of null pays it must be read in the generated C++ [U].
- Low-end Android cores (Cortex-A53/A55) run in order with small caches. Instruction count and data locality matter more there than on Apple silicon or a server [S]. A result from an M-series Mac will look better than a cheap phone.
- NativeAOT is compiled by RyuJIT. IL2CPP is compiled by clang. NativeAOT on ARM64 is a fair stand-in for the CPU, not for the compiler. One IL2CPP run on the same machine calibrates it.
- What to read in IL2CPP's C++ for the loop: whether the switch becomes one jump table; null checks and bounds checks per array access; class-initialisation checks on static fields (`LuaValue.Nil` and friends appear 26 times in the loop file [C]); how a 24-byte value is copied; write barriers.
- Battery follows CPU time and collections. No separate design.

## Recommendation [O]

Each step is one to two weeks, pays by itself, and can be the last.

0. **Measure the target (2 to 4 days).** Today's code on an ARM64 IL2CPP player, the common loops and the nine game programs, against xlua-ng. Read the generated C++ for five hot cases. Decide from it: is the time in dispatch and operands, in calls, in tables, or in the collector?
1. **Struct instruction array, stack opcodes unchanged.** Operands inline, constants in a value array, caches and positions in side arrays, opcodes split by operand mode where hot. Measure: time, bytes per loaded chunk, collection time with many scripts loaded, DLL and native size. Keep if code memory falls by half or time by 5%.
2. **Calls.** Quicken call sites by callee kind. Inline never-reassigned local functions and common builtins behind an option. Measure calls, method calls, the entity and behaviour-tree programs. Keep if those rows gain 15%.
3. **16-byte value, as a timed trial** on stack and tables. Keep if the game programs gain 8% on ARM64 or table memory falls 25%.
4. **Register form by translation at load**, starting from the prototype's subset. Only if step 0 or the other session shows operand addressing and stack-count traffic still cost 20% on the game programs after step 1.
5. **Later, as separate packages:** Lua to C# for shipped scripts; an IL tier for servers and Unity 7 desktop.

The experiment that would prove me wrong is line 10 at the top. A second one: if step 0 shows the phone ratio is already under 2.5, the best VM investment may be none, and the bridge (C# to Lua 2 to 13 times slower than xlua-ng in October) deserves the time.

## The ceiling

- Safe C# pays for things C does not: a bounds check on every stack and table access, a type check on every cast, 24-byte or 16-byte values that hold a managed reference, write barriers, UTF-16 strings compared by content, a switch instead of threaded code.
- Lua-CSharp, with unsafe code, ran 1.0 to 6.3 times slower than Lua 5.5.1 on .NET in October [C]. The prototype beat it on five of seven rows [C]. So about 1.3 to 2 times PUC Lua is the realistic floor on CoreCLR for VM-bound code [O].
- On IL2CPP phones I expect 2 to 3 times after steps 1 to 4 [O, low confidence]. No number exists for today's code.
- Library-bound work (formatting, patterns, concat, sort) is already at 0.8 to 3.6 times [C].
- One place a managed VM beats a native one: C# touching Lua data. A table field read from C# cost 93 ns here against 254 ns through the native bridge [C].
- xlua-ng is the honest answer when scripts do heavy per-frame computation on low-end phones, when Lua 5.4+ semantics or C modules are needed, or when the last factor of two matters more than safety and a single managed DLL.

## Three arguments against this recommendation

1. **The prototype has hard numbers on three runtimes; my "fusion closed the gap" is arithmetic across two harnesses.** Fusion only covers the patterns someone wrote. Real scripts are full of shapes it misses: upvalue operands, long expressions, method chains. A register form makes every construct cheap at once. If the share of executed instructions that are fused is low in real game code, registers win by more than 1.3 times.
2. **A struct array on the stack VM may be work done twice.** If registers come anyway, the debugger listing, the loop and the fusion pass are rewritten twice. The fused stack loop with flag-decoded operands is also getting hard to maintain; a register VM is the known end state that Lua, Luau, Hermes and Lua-CSharp all chose. Going straight there could be cheaper in total.
3. **The whole VM question may be the wrong one for phones.** The gap that users feel may be the bridge and collections, not dispatch. And for shipped scripts, translation to C# offers several times on numeric code, more than every interpreter step together. A hybrid (compiled when the script's hash matches the build, interpreted otherwise) keeps downloads working.

## What the register session must measure

Builds, all from one commit of today's code:

- A: today's stack VM, twice, for the A/A noise.
- B: struct instruction array only, same opcodes and stack. This is the missing control.
- C: the register prototype ported, with its fallback.
- C-off: build C with register code turned off, to see what it costs the stack path.
- D, if cheap: B with operands addressed from the frame base where the stack depth is known at compile time.

Report:

1. Time per workload as a ratio to A, median of per-round ratios, with the A/A range. Workloads: the seven of the October note, the class-A rows of the common loops, and the nine game programs.
2. C against B, not only C against A. That is the number that decides.
3. Coverage: the share of functions and the share of executed instructions that ran as register code, per game program. Also the share of executed instructions that are fused in A.
4. Lua instructions per iteration and machine instructions per iteration.
5. Runtimes: NativeAOT on ARM64 Linux and on Apple silicon; .NET 8 or 10; Mono. One IL2CPP run on any machine, to calibrate NativeAOT against clang. If possible one in-order ARM core.
6. Size: DLL bytes and native bytes (as built and compressed) for B, C and C with the stack loop kept.
7. Memory: bytes per loaded chunk for a fixed script; time of a full collection with 200 such chunks loaded.
8. Load time of a small chunk and of the compile benchmark.
9. The differential tests and error positions pass; the debugger attach test result.

How to read it:

- C/B at or below 0.85 on the game programs, weighted by coverage, or below 0.80 on kernels with a credible path to full coverage: build the register form next.
- B within 10% of C: do not build registers now. Ship B and go to calls.
- C faster than A only where coverage is high, and coverage of the game programs under half: the kernel numbers do not decide; say so.
- B no faster than A but code memory down by more than half: still ship B for phones.

## Sources

- Fork notes read: register prototype (2026-10-28), instruction work (2026-12-24), values in place (2026-12-23), profile, Lua-CSharp review and measurements, Luau, Jint, other managed engines, PuerTS and QuickJS, IL2CPP without the engine, the roadmap. Native side: phone benchmark (2026-10-29), call cost (2026-12-24).
- Gualandi and Ierusalimschy, "A Surprisingly Simple Lua Compiler, extended version", 2022: https://hugomg.github.io/publications/2022-LuaAOT-ext.pdf
- Xu and Kjolstad, "Deegen", arXiv 2411.11469: https://arxiv.org/abs/2411.11469
- CPython tail-call interpreter, corrected numbers: https://github.com/python/cpython/issues/128563 and https://blog.nelhage.com/post/cpython-tail-call/ (2025)
- Shi, Casey, Ertl, Gregg, "Virtual machine showdown", ACM TACO 2008: https://mural.maynoothuniversity.ie/10185/1/KC-Virtual-2008.pdf
- "The Green Side of the Lua", arXiv 2601.16670 (January 2026): https://arxiv.org/abs/2601.16670
- HybridCLR performance page (version 10): https://www.hybridclr.cn/en/docs/basic/performance
- Unity, CoreCLR update, June 2026: https://discussions.unity.com/t/coreclr-scripting-and-serialization-update-june-2026/1723299
- Unity manual, IL2CPP runtime checks and scripting restrictions: https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/scripting-backends/il2cpp/il2cpp-runtime-checks
- .NET 10 runtime notes and .NET 11 performance post (2025-09, 2026-09): https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/runtime and https://devblogs.microsoft.com/dotnet/performance-improvements-in-net-11/ . Nothing in them changes the picture for a switch loop: no tail calls for C#, no new dispatch form; gains are escape analysis, struct promotion and bounds checks.
- Roblox, Luau native code generation: https://create.roblox.com/docs/luau/native-code-gen

Not verified for this note, taken from memory: Hermes and QuickJS internals, LuaJIT's interpreter speed against PUC Lua, RyuJIT's size limit, CPython 3.11's numbers, Rohou's branch prediction result, how libil2cpp allocates arrays without references.
