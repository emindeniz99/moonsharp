An AI agent researched and wrote this report.

# Scripting engines for Unity: what is new in December 2026

Written 2026-12-24. All pages were read on that day. "Claim" marks a number or
statement of the project itself that nobody here checked. "Source" marks what
I read in the project's code at the named commit. "Opinion" marks judgement.
"The fork" is the MoonSharp fork, "xlua-ng" the xLua fork. Strategy, Unity's
roadmap and marketing are not part of it.

## The answer

**What is new since the last survey (October 2026)**

- **Two more managed Lua engines.** Lunil (first release July 2026, 0.22.2 on
  2026-12-16) runs Lua 5.1 to 5.5, has limits, a debugger, a language server and
  signed patches. NovaSharp, another MoonSharp fork, landed about a dozen
  speed changes in the last week alone. Both have under 10 stars.
- **WebAssembly inside C# became fast.** WaaS 0.5.0 (2026-11-03) and the
  register interpreter of WACS (0.18.1, 2026-12-12) turn WebAssembly into
  register code. WaaS runs its loop through Burst. On its own page it beats
  xLua's Lua 5.3 on `fib` and `mandelbrot` in an IL2CPP player and loses the
  other four workloads and all calls to and from C# (claim).
- **Lua-CSharp got a debugger** (merged 2026-11-02 to 11-12, not released yet).
  An attached, idle debugger costs nothing per instruction.
- **C# as the script language moved.** HybridCLR 10.0.0 (2026-12-14) supports
  Unity 6000.7. VRChat's Soba, a C#-to-IL interpreter, entered closed beta on
  2026-12-03. .NET 11 ships a CoreCLR interpreter for iOS.
- **Limits are no longer rare.** Lunil, WaaS, Luau-Unity, NovaSharp and Lunette
  all have instruction and memory limits.

**Who is ahead, and where**

| | The fork is behind | xlua-ng is behind |
|---|---|---|
| Speed of pure script code | Lua-CSharp (measured in October: 1.2 to 2.4 times on 8 of 11 cases; the fork's loops need 0.70 of the time since then, so measure again). WaaS with Burst for typed code (claim). | PuerTS with V8, Luau with native code. Both need a JIT, so not on iOS. |
| Calls between script and C# | xlua-ng and everything native | zlua on instance members and structs (measured in October) |
| Limits | Lunil, WaaS, Luau-Unity: memory. The fork has none. | Nobody found with more than `LuaScript` has |
| Debugger | Lua-CSharp: free when idle, and the game keeps running at a stop | Not compared |
| async and await | Lua-CSharp, ChibiRuby, Luau-Unity | Has `RunAsync` and `RunAwaitable` |

I found no managed engine that has the fork's field caches that survive
different objects of one shape, its access to C# types the user does not own,
and its IL2CPP test suite together.

**The five ideas most worth taking**

1. **Fork: a memory budget counted where memory is allocated**, strings
   included (from Lunil, WaaS, Luau-Unity). Closes the one gap in "safe
   scripts" that every new rival has closed.
2. **Fork: debugger traps in a private copy of the code** (from Lua-CSharp), so
   a script with an attached debugger runs at full speed until a stop.
3. **Fork: count instructions once per basic block** (from WaaS). It removes a
   counter update from every instruction and keeps the count exact.
4. **Fork: finish the register-code step in WaaS's form.** Translate the stack
   code function by function, keep the old loop as the fallback. Three
   projects report large gains from the same recipe, none of them for Lua in
   an IL2CPP player, so the measurement on IL2CPP comes first.
5. **Both: limits on by default, and removing them has to be spelled out**
   (from Luau-Unity). For `ScriptHost` and `LuaScript`, not for `Script` and
   `LuaEnv`.

MEASURED_SUMMARY

## All projects

Dates are 2026 unless the year is given. "Release" is the newest tag or
package I could read, "commit" the newest on the default branch. Stars are
from the repository pages. `?` means not found. "I2" is IL2CPP support as the
project states it.

### Lua and Luau

| Project | Release | Commit | Licence | Stars | Unity, I2 | Limits and sandbox | Speed claim, checkable? |
|---|---|---|---|---:|---|---|---|
| [MoonSharp](https://github.com/moonsharp-devs/moonsharp) | 3.0.0-beta.1, 07-04 | 10-14 | BSD-3 | 1.6k | yes, yes | module choice | none |
| [Lua-CSharp](https://github.com/nuskey8/Lua-CSharp) (Lua 5.2) | 0.5.8, 10-25 | 11-12, 115 commits after the release | MIT | 894 | 2021.3+, yes | count hook only; README says no strict memory limit | yes: harness in the repository; measured here in October |
| [Lunil](https://github.com/dlqw/Lunil) (5.1 to 5.5) | 0.22.2, 12-16 | 12-16 | MIT | 7 | 2022.3 and 6, yes | memory (counted, 256 MB default), instructions, exact list of C# members | harness in the repository; its interpreter was 0.73 of MoonSharp 2.0.0's speed at 0.8.0 (07-18), "about 1.4 to 2x" faster since 0.21 |
| [NovaSharp](https://github.com/wallstop/NovaSharp) (MoonSharp fork, 5.1 to 5.5) | none on NuGet | 12-23 | BSD-3 | 3 | 2021.3+, yes; C# binding needs Unity 6 | instructions, memory (not strings, see below), call depth, coroutines | harness in the repository; string work 1.2 to 3.0 times real Lua's time |
| [MoonFlat](https://github.com/Belodera/MoonFlat) (MoonSharp fork) | none | 11-16 | BSD-3 | 0 | not stated | as MoonSharp | none |
| [WattleScript](https://github.com/WattleScript/wattlescript) | none new | 11-02 | BSD-3 | 77 | as MoonSharp | as MoonSharp | measured here in October |
| [Lunette](https://github.com/jcannon98188/Lunette) (5.4) | none | 11-20 | MIT | 0 | no: .NET 11 only | instructions, memory, interrupt | "1.2 to 3x" real Lua's time; harness in the repository |
| [NuLua](https://github.com/nuskey8/NuLua) (native 5.1 to 5.5, LuaJIT, Luau) | 0.2.0, 10-30 | 10-30 | MIT | 66 | desktop only | ? | none |
| [NLua](https://github.com/NLua/NLua) and KeraLua | 1.7.9, 05-01; 1.4.11, 10-18 | 09-13; 11-09 | MIT | 2.2k | not a target | none | none |
| [Luau-Unity](https://github.com/Quantum-Lion-Labs/Luau-Unity) | 0.3.1, 09-05 | 11-10 | MIT | 1 | 6000.3+, yes; Windows, Linux, Android, no iOS | memory, time, sizes, all on by default | none |
| [Luau](https://github.com/luau-lang/luau) itself | 0.751, 12-18 | 12-18 | MIT | ? | library only | interrupt, memory callback | none in the 2026 recap |
| [xLua](https://github.com/Tencent/xLua) | 2.1.16 line, 2025 | 2025-11-21 | BSD-3 | 10.3k | yes, yes | none | none |
| [zlua](https://github.com/focus-creative-games/zlua) | 1.2.0, 11-09 | 12-19 | MIT | 266 | 2022.3 to 6000.3, patches libil2cpp | none stated | yes: public benchmark, 07-28; measured here in October |

### JavaScript, Python, Ruby and other languages

| Project | Release | Commit | Licence | Stars | Unity, I2 | Limits and sandbox | Speed claim, checkable? |
|---|---|---|---|---:|---|---|---|
| [PuerTS](https://github.com/Tencent/puerts) (V8, QuickJS, Node, Lua, Python 3.14) | 3.0.5, 12-03 | 12-22 | BSD-3 | 6.3k | yes, yes | can end a running script | Lua backend measured here in October |
| [OneJS](https://github.com/Singtaa/OneJS) (QuickJS, React) | 3.9.22, 12-21 | 12-23 | MIT | 367 | 6000.3+, yes | ? | "zero-alloc" fast paths, not checked |
| [Jint](https://github.com/sebastienros/jint) | 4.18.2, 11-29 | 12-24 | BSD-2 | 4.8k | not a target; netstandard2.1 builds | time, statements, memory, recursion | "fastest on 12 of 12 scripts among interpreters"; harness in the repository |
| [Okojo](https://github.com/akeit0/okojo) | 0.2.0-preview.2, 09-21 | 11-19 | MIT | 165 | no: .NET 10 | ? | harness in the repository |
| [ClearScript](https://github.com/microsoft/ClearScript) (V8) | 7.5.1.1, 09-04 | 11-10 | MIT | 2.0k | desktop with a JIT | V8 heap and interrupt | none |
| [QuickJS](https://bellard.org/quickjs/) and [quickjs-ng](https://github.com/quickjs-ng/quickjs) | 06-04; 0.19.0, 12-23 | 12-23 (ng) | MIT | ? | through PuerTS, OneJS | memory, interrupt | QuickJS: "42% faster" on bench-v8 than its last release |
| [ChibiRuby](https://github.com/hadashiA/ChibiRuby) (was MRubyCS) | 1.7.0, 09-05 | 09-05 | MIT | 242 | yes, yes | ? | "equal to or faster than" native mruby on .NET |
| [pocketpy](https://github.com/pocketpy/pocketpy) | 2.2.1, 12-12 | 12-21 | MIT | 2.1k | page names no Unity binding | ? | none |
| [MiniScript 2](https://github.com/JoeStrout/miniscript2) | 2.0.0, 10-23 | 12-10 | MIT | 55 | C# version | ? | not checked |
| [BHL](https://github.com/bitdotgames/BHL) (typed, for game logic) | 3.0.0-beta63, 12-23 | 12-23 | MIT | 42 | yes, used in BIT.GAMES's own titles | ? | none |
| [GameScript](https://github.com/Juiix/GameScript) | NuGet | 10-02 | Apache-2 | 2 | netstandard2.1 VM | commands only | none |
| [WrenSharp](https://github.com/stevewoolcock/WrenSharp) | none | 2025-07-25 | MIT | ? | native plugin | ? | none |
| [Yarn Spinner](https://github.com/YarnSpinnerTool/YarnSpinner-Unity) | 3.3.2, 11-17 | 12-17 | MIT | 864 | yes, yes | dialogue only | none; 3.3 has a rewritten VM and async functions |
| [ink](https://github.com/inkle/ink) | 1.2.1, 05-05 | 11-16 | MIT | 733 (Unity package) | yes, yes | dialogue only | none |

### C# or IL as the script

| Project | Release | Commit | Licence | Stars | Unity, I2 | Limits and sandbox | Speed claim, checkable? |
|---|---|---|---|---:|---|---|---|
| [HybridCLR](https://github.com/focus-creative-games/hybridclr) | 10.0.0, 12-14 | 12-14 | MIT | 8.0k | 2022.3 to 6000.7, patches libil2cpp | none | own numbers |
| [LeanCLR](https://github.com/focus-creative-games/leanclr) | none | 12-19 | MIT | 703 | own runtime; Unity adapter in another repository | ? | none |
| [ILRuntime](https://github.com/Ourpalm/ILRuntime) | 2.1.0, 2022-10-07 | 12-14 | MIT | 3.1k | yes, yes | none | none |
| [dotnow](https://github.com/scottyboy805/dotnow-interpreter) | none new | 2025-11-15 | MIT | 187 | yes, yes | ? | none |
| [ManagedILInterpreter](https://github.com/YingFengTingYu/ManagedILInterpreter) | none | 12-12 | MIT | 1 | not checked | instructions, time, depth; on by default | none |
| [RuneCLR](https://github.com/ReneeGA2020/RuneCLR) | none | 12-24 | MIT | 0 | no Unity dependency; experimental | budgets planned | none |
| VRChat Soba (closed source) | closed beta, 12-03 | | | | VRChat only | exposes a fixed list | 2024: "over 7x" Udon on arithmetic; nothing newer |
| [UdonSharp](https://github.com/vrchat-community/UdonSharp) | part of the SDK | 10-20 | MIT | ? | VRChat only | as Udon | none |

### WebAssembly

| Project | Release | Commit | Licence | Stars | Unity, I2 | Limits and sandbox | Speed claim, checkable? |
|---|---|---|---|---:|---|---|---|
| [WaaS](https://github.com/ruccho/WaaS) | 0.5.0, 11-03 | 11-05 | MIT | 95 | yes, yes, Burst | fuel, fuel per resume, memory pages, cancellation | yes: `WaaS.Benchmarks`, needs Unity on Windows |
| [WACS](https://github.com/kelnishi/WACS) | 0.18.1, 12-12 | 12-12 | Apache-2 | 145 | yes, stated | call depth and others | yes: CoreMark, within 20% of wasm3 on a Mac |
| [wasmtime-dotnet](https://github.com/bytecodealliance/wasmtime-dotnet) | 51.0.2, 12-19 | 12-22 | Apache-2 | 524 | not stated | fuel, epochs, memory | none |

I found no maintained Lua or script VM that itself runs under Burst with
Entities. WaaS is the only interpreter found whose loop Burst compiles. I found
no Unity package for WAMR, wasm3 or wasm2c with activity this year.

## What the interesting ones do differently

All "source" statements are from the commits named here: Lua-CSharp `0fb05ff`
(11-12), Lunil `4d22577` (12-16), NovaSharp `884ed42` (12-23), WaaS `e26a319`
(11-05), WACS `373260d` (12-12).

### WaaS: an interpreter loop that Burst compiles

- It keeps the normal stack code and translates each function once more into
  register code when the module loads. An operand on the stack is tracked as
  "that local", "that constant" or "its own slot", so most moves vanish. At the
  end of every basic block each value is back in its own slot. That makes every
  block start a safe place to change to the slow loop (source,
  `RegisterCompiler.cs`).
- The fast loop works on pointers only and returns a reason code (call into C#,
  out of fuel, bounds error, grow memory). The C# side handles it and enters
  again. That is the trick that lets Burst compile it (source,
  `NativeInterpreter.g.cs`). WebAssembly makes it possible: its values are plain
  numbers. A Lua value holds a C# object reference, which Burst cannot touch.
- Fuel is charged once per basic block, on its first instruction (source,
  field `Cost`). A debugger is built on the same check: while it is attached
  the fuel stays empty, so every step takes the slow path.
- Costs of the design: loading takes about 25% longer, and without Burst the
  gain on IL2CPP is "small, and some workloads can be slower than before"
  (its changelog). First load 15.5 ms against 7.5 for xLua and 2.9 for
  Lua-CSharp (claim).

Its published numbers, IL2CPP player on Windows, i7-13700F, no date on the
page (claim, <https://ruccho.com/WaaS/performance>, milliseconds):

| | WaaS Burst (Rust) | wasm3 | xLua 5.3 | Lua-CSharp 0.5.8 | Lua-CSharp / xLua |
|---|---:|---:|---:|---:|---:|
| fib(30) | 19.7 | 17.9 | 49.3 | 393.3 | 8.0 |
| sieve 1M | 42.0 | 19.0 | 33.4 | 230.4 | 6.9 |
| mandelbrot 200x200 | 16.4 | 7.3 | 32.6 | 182.0 | 5.6 |
| strings | 60.9 | 16.3 | 24.8 | 181.3 | 7.3 |
| sort 200k | 56.4 | 23.9 | 50.2 | 154.5 | 3.1 |
| map 500k | 79.4 | 36.7 | 8.8 | 70.1 | 8.0 |
| empty call to C#, ns | 58 | | 27 | 207 | 7.7 |

The last column is the useful one for us. It is the only public IL2CPP number
I found for a managed Lua beside a native one: about 6 times slower on script
code. The fork's own phone measurement from October says 4.8 times
(`docs/comparison-xlua-ng.md`). Different devices and scripts, so this only
says that both are in the same range.

### WACS: the same recipe, measured in steps

- Its register code took CoreMark from 399 to 2,040 iterations per second on
  .NET with a plain `switch`, and to 2,393 with tail calls between handlers
  (claim, Mac, `docs/register-interpreter.md`). So the instruction format gives
  the gain, not the dispatch. Tail calls need code that C# cannot write.
- The `netstandard2.1` build gets the same 5 times on .NET. The page says that
  it was not measured under IL2CPP.
- One template per instruction generates both loops, and a small verifier
  checks the produced code before it runs.
- Its transpiler turns WebAssembly into a normal .NET DLL. Built into a game it
  runs at 64% of native code (claim). IL2CPP can compile such a DLL.

### Lua-CSharp: a debugger that is free until it stops

- Each debugged function gets a private copy of its code. Break instructions
  are patched into the copy only while breakpoints, steps or a pause need them.
  A copy without them is identical to the original, so the loop has nothing to
  check (source, `LuaDebugCode.cs`; pull request #400).
- At a stop the host chooses: block the thread, or hand back a pending task so
  that the game keeps drawing (its `docs/debugger.md`). The second works because
  its whole VM is written as `async` methods.
- The fork runs every instruction unfused and through the slow path while a
  debugger is attached (`2026-12-24-vm-instructions.md`), and blocks the thread.
- Not on NuGet yet: 0.5.8 is from 10-25, the debugger came after it.

### Lunil: limits by its own heap

- Every Lua object is registered in a heap written in C#, with its own marking,
  weak tables and finalizers. That gives an exact memory quota that includes
  strings and gives memory back (source, `LuaHeap.cs`). It also means a second
  garbage collector on top of the first, with several hash sets per state. I
  would not copy that.
- Values are 16 bytes: an object field that is either the reference or a tag
  object, and a 64-bit payload (source, `LuaValue.cs`). The fork uses 24.
- Its interpreter re-encodes functions into a byte stream with one-byte
  registers and falls back per instruction. It still checks the instruction
  budget and the heap on every instruction (source, `RunLoop`), so I expect it
  behind the fork and Lua-CSharp. Not measured.
- Its JIT exists only for .NET 10, so not in Unity players on IL2CPP.
- Worth reading: bundles of script patches with a signature, version rules, a
  replay guard and roll-back, applied between two frames. The fork's roadmap
  has the same feature as an open item ("Signed script bundles").

### NovaSharp: the same starting point as the fork

- It dropped reflection. C# types need `[LuaObject]` on a type the user owns,
  and that generator needs Unity 6. So it gave up what the fork is good at.
- Its `MaxMemoryBytes` counts tables, closures and coroutines. I found no place
  that counts a string (source, all callers of `RecordAllocation`). A script
  that only grows strings would pass its limit. The fork should not repeat this.
- Useful negative result: instructions as 48-byte values in pages instead of
  objects cut compile memory by 18% and changed run time by less than 0.6%
  (its `docs/Performance.md`, session 279). For the fork this would help the
  open item "a `Script` keeps every chunk", not speed.
- It gates speed in CI by instruction counts under callgrind, as the fork's
  `count.sh` does by hand.

### Luau-Unity: hostile script is the default

- Memory, time, source size, result count, handle count and log rate all have
  limits from the start. Turning them off needs a profile with the name
  `UnboundedResources`. Bytecode is refused unless the host opts in.
- One VM per group of scripts that trust each other. Scripts get objects only
  when the host hands them over.
- It is small (1 star, no iOS, no macOS), but its defaults are the best I read.

### ChibiRuby: await inside a script

- A C# method can suspend the script with `FiberScheduler.Await(async ...)`.
  The script reads like normal code, and the fiber goes on when the task ends.
  Cancelling uses a normal `CancellationToken` and arrives as a script error.

### Others

- **Luau 2026** (recap of 12-18): functions become native code by themselves
  after enough calls, the VM inlines at run time, `const`, `if local`,
  experimental classes, `coroutine.finally`. No performance figures given.
- **Soba:** compiles C# to IL and runs it in an interpreter beside Udon. VRChat
  dropped its WebAssembly version in December 2024 because copying data over
  the border ate the gain. It checks Soba with 29,845 tests against both Udon
  and Mono. The lesson for WebAssembly plans: the border costs more than the
  loop saves when scripts mostly call the engine.
- **.NET 11** always includes the CoreCLR interpreter in iOS apps. Unity's
  mobile players stay on IL2CPP, so this does not reach Unity games yet.
  RuneCLR tries to use it for hot update; its device test is still open.

## Ideas worth taking, ranked

Size: S is days, M is one to three weeks, L is longer. Gains without
"measured" are estimates.

| # | Idea | From | For | Expected gain | Size | Risk | First step |
|---|---|---|---|---|---|---|---|
| 1 | Memory budget: add up the bytes of strings, tables, closures and coroutines where the interpreter creates them. End the call with an error that `pcall` cannot catch. | Lunil, Luau-Unity, WaaS | fork | Closes the last gap in "safe scripts" | M | Memory that a script gives back is hard to credit without an own collector. A budget "allocated per call" avoids that and stops the hostile cases. | Count strings and table growth only, behind an option. Measure with `count.sh`. |
| 2 | Debugger traps in a private copy of the instructions | Lua-CSharp #400 | fork | IDLE_GAIN | M | Stepping and conditional breakpoints share the slow path today. | Make a breakpoint a special opcode and fall back to the old way for steps. |
| 3 | Count instructions once per basic block | WaaS | fork | BLOCK_GAIN | S to M | The count at which a script stops moves by up to one block, so `MIGRATING.md` needs a line. Auto-yield needs the exact step. | Write the block length on its first instruction in the fusion pass. |
| 4 | Register code as a second form, per function, with the stack loop as the fallback | WaaS, WACS | fork | 0.38 to 0.64 of the time on NativeAOT and Mono in the fork's October prototype; the base got faster since | L | Two loops to keep equal. Unknown on IL2CPP. | Repeat the prototype's measurement on today's `next`, on IL2CPP through `unity-il2cpp.sh`, before writing anything. |
| 5 | Limits on by default for hosts of foreign scripts | Luau-Unity (250 ms, 10 million checks, 64 MB) | both: `ScriptHost`, `LuaScript` | Safe without reading the docs | S | Breaks hosts with long calls. Nothing is released yet for xlua-ng, so now is the cheap time. | Owner decides the numbers and the name of the "no limits" option. |
| 6 | `await` a C# task from a script | ChibiRuby, Lua-CSharp; xlua-ng has it | fork | Web requests and `Awaitable` without hand-written coroutines | S to M | Reentry while the script waits. The fork's notes say "not planned". | A driver class on `Coroutine`, no change in the VM. Copy the rules of xlua-ng's `RunAsync`. |
| 7 | Signed script bundles applied between frames, with roll-back | Lunil | fork first, then xlua-ng | Already on the fork's roadmap; here is a working design to read | M | Key handling is easy to get wrong | Read `Lunil.Hosting/HotUpdate` and write the manifest format. |
| 8 | Break in the debugger while the game keeps running | Lua-CSharp | fork | Unity does not freeze at a breakpoint | L | Needs a VM that can leave the C# stack at any instruction | Try it only for scripts that run inside a coroutine. |
| 9 | Check code before it runs, against damaged or hostile dumps | WACS (`RegVerifier`) | fork | Scripts could load dumps again; today a damaged dump can end the process | M | A verifier with a hole is worse than none | List what each opcode reads and writes in one table. |
| 10 | One template per instruction that generates every loop | WACS, WaaS | fork, only with idea 4 | Two loops cannot drift apart | M | Generated code is harder to read | Decide together with idea 4. |

For xlua-ng the harvest is small. What it lacks against zlua (generated C++
inside libil2cpp) is ruled out by its own rules, and the October notes cover it.

## Popular, and not worth it now

- **Making the fork's loop run under Burst.** Burst cannot hold C# references,
  and nearly every Lua value can be one. WaaS can do it because WebAssembly has
  only numbers.
- **16-byte values for their own sake.** Lunil has them and tests the type
  through a tag object. The fork's notes already say that arrays would shrink
  by a third at the price of a type test per read. Try it only with idea 4.
- **Instructions as structs, for speed.** NovaSharp did it: under 0.6% change in
  run time, 18% less compile memory.
- **An own garbage collector in C#**, as in Lunil. Exact limits, but two
  collectors for every object.
- **WebAssembly as the script format for mods.** Good for teams that write Rust.
  Players would need a compiler, and every string and struct is copied. On
  WaaS's own page xLua is faster in all eight kinds of calls to and from C#.
- **Tail calls between handlers.** 17% on .NET (claim), impossible in plain C#,
  absent from `netstandard2.1`.
- **A JIT.** Lunil and WACS have one. Unity players on phones cannot use it.
- **Python and Ruby.** PuerTS added Python 3.14 for desktop, ChibiRuby is good
  work. I found no demand from Unity teams that would justify a move.

## Engines worth measuring next to ours

1. **Lua-CSharp `main` (0fb05ff).** Both sides changed since October: it got
   about 115 commits after 0.5.8, the fork's loops need 0.70 of the time. The
   old comparison is out of date in both directions. The harness exists
   (`src/DevTools/Research/LuaCSharp`).
2. **Lunil 0.22.2.** The only other managed Lua with real limits. The question:
   what does an exact memory quota cost?
3. **NovaSharp `main` (884ed42).** Same origin as the fork, other choices. It
   would show whether pages of struct instructions pay on Mono and IL2CPP.
4. **WaaS 0.5.0 on IL2CPP without Burst**, against the fork on the same machine.
   It says how much register code gives on IL2CPP, which is idea 4's question.

**Not done.** The owner allowed it, and I downloaded the sources of these
projects, but the permission check of this session refused the step that builds
them ("Undermining Oversight"). I did not look for a way around it. No other
project's code was built or run. To allow it, the owner can add a permission
rule for these builds, or run the builds in his own terminal. The harness, the
six workloads and the script for the rounds are ready.
MEASURED
