# Verdict on the three next-engine reports

An AI agent wrote this on 2026-12-24 as the judge of [design](2026-12-24-next-engine-design.md), [world](2026-12-24-next-engine-world.md) and
[safe-modern](2026-12-24-next-engine-safe-modern.md). It attacks them and repeats none of their tables.

Marks: [C] read in the code at `3d8ec4d0`, [N] counted here, [S] from a report or a doc, [L] measured this evening and given by the lead
session, [U] a guess. My probe [N]: four loops of a million rounds, .NET 10 x64 JIT, one core, best of 7, against the DLL of `bf63ab97`
(18:28, register code the default; three hours older than `3d8ec4d0`). It is not IL2CPP and not a game.

**The owner's decision, 2026-12-24, after this verdict:** the goal is to run scripts that arrive at run time, for example from a server, as
source or as compiled bytecode. So item 7 below, C# ahead of time, is not done, its one-day trial included. Item 3, register code in dumps,
comes first: until then every script that arrives as bytecode runs on the stack engine.

## 1. Contradictions, and who is right

| # | Question | The reports | What the code or a count says | Verdict |
|---|---|---|---|---|
| A | Size of a value | design 24 bytes; world "our 16 bytes"; safe-modern 24 | Explicit layout 0, 8, 16 [C]; `Unsafe.SizeOf` gives 24, a frame 72, an instruction 8 [N] | Design is right. World's line "the speed argument for smaller values than our 16 bytes is gone" stands on a wrong size. The 16-byte form still saves a third of table memory and still costs 4 to 6 weeks: later |
| B | What a limit counts | design: per block, weighted, same totals; safe-modern: calls and backward jumps only | Both loops count every instruction [C]. A field loop is 10 units a round on stack code and 9 on register code [N] | Design is right on the unit, safe-modern on the final stop and the clock. Both are wrong that their number is stable: design's moves with each fusion, safe-modern's with inlining and tail calls. Unweighted, that loop counts 1 where it counts 9, so every budget lets nine times the work through |
| C | The cost of one add | design: 60 instructions, 2 type tests, from a build with 73 opcodes | 106 cases in the loop [N]. A Lua 5.5 chunk, the default, uses `AddI`: it tests two integers first, then two floats [C] | Design counted the Lua 5.2 instruction. Float arithmetic in the default language costs more than its tables say, so its step 5 (known numbers) ranks too low and world's idea 1 is right to lead the compiler work |
| D | Dispatch | design: no superinstructions (0.97 for 38 KB); world idea 4: fuse counted pairs, `goto case` | Compare-and-jump is fused already, 12 forms [C] | Design is right. No one published a number for `goto case` in C#, and the house number is 0.97 |
| E | Calls, numbers or tables first | design: Lua calls, then tables; world: numbers, inlining, lists | Calls into C# gained nothing from registers, and xLua-NG is 2.0 times as fast there [L]. A C# call from register code goes through the stack engine's `Internal_ExecCall` [C]. A Lua call and return take the time of about six plain instructions [N] | Calls first, and the call into C# before the Lua call. No report names it. Tables last: the measured gain is on 100,000 number lists, a shape none of the nine games has |
| F | Phone first | world and safe-modern: before anything else; design: no phone needed | The owner said no for now [L]. `arm64.yml` runs on a Linux ARM server and an Apple machine, by hand [C] | Neither. A run on the Apple machine costs the owner nothing (plan item 1). It is not a phone and the README must say so |
| G | Types and marks | safe-modern: "a type never changes what a script does"; world idea 6: a check at the door; design: `---@native` makes a yield an error | | Safe-modern's rule is right. World's form fits it if a wrong type falls back and raises nothing. Design's mark breaks it by construction |
| H | Dumps | design: plain instructions, one version, checked; world idea 5: ship optimised code | A dump holds stack code only, so a chunk from bytecode runs on the stack engine [C, `docs/register-code.md`] | Design is right, and both miss the consequence: a game that follows `game-start.md` and compiles its scripts in the build gets none of the 0.72 |
| I | Gain of C# ahead of time | design: 0.4 on field code, 0.1 on arithmetic; world: 0.47 to 0.93 without types (LuaAOT) | Not checked | World's number is the prior. Design's is a sum of instruction counts of an older build on the 5.2 path |
| J | `LuaValue` public | design section 4: keep it internal; design section 3: generated code needs it as a public hidden member | It is internal [C] | Design contradicts itself. Ahead-of-time code publishes the layout to every game that ships it |
| K | "After the stack engine is gone" | design and safe-modern make work wait for it | Bytecode, the debugger and nine function shapes still need stack code [C, `docs/register-code.md`] | Nobody costed the removal. It is weeks, and item 3 below is its first third |
| L | Weak tables | design: document that `__mode` does nothing, "adding them later breaks nobody"; safe-modern: a script changes later | Not checked on the branch | Safe-modern is right: a table that was strong by accident starts losing entries |

Probe [N], register time over stack time: field loop 0.48, float arithmetic 0.49, Lua call 0.33, `math.floor` 0.61. The nine games as IL2CPP
code give 0.72 [L]. Small loops on a JIT overstate the engine, and every instruction count in design is a small loop.

## 2. The five weakest claims

| Claim | Why it is weak | What would refute it |
|---|---|---|
| Design: ahead-of-time C# brings field code "near the speed of C Lua" (0.4) | Never timed. The count leaves out the shadow frame, `Tick`, the guards and the calls of `GetField`. `game_parse` and calls into C# did not move with registers [L], and this would not move them | Its own one-day experiment, timed and not counted: three functions written by hand in the IL2CPP harness. Under 1.5 times on the field one ends it |
| Design: step 1 brings games to "about 0.9" | The mix of a game is a guess, and 5 to 7 of 60 instructions are not 10% of time | The session that tries it now: over 0.96 in time on the nine games |
| World: "the register engine is where the good interpreters are" | In games xLua-NG is 2.8 times as fast [L]. Among C# engines it leads [L]. The sentence is true of the design and false of the speed | Refuted tonight as a claim about speed |
| Safe-modern point 7: calls and backward jumps give "the same number in both engines and in later versions" | Inlining removes calls, a tail call is a jump, and "as far as I know Luau" is from memory. It also loosens every budget (row B) | Count the nine games under both rules, with and without one inlined function |
| World: ideas 1 to 4 take "10 to 25%" off games | No source, as the report says itself. Known numbers pay in numeric loops; the house precedent for specialised instructions is 0.97 | Three known-number instructions by hand: under 3% on the nine games |

Also weak: safe-modern's 75% for point 4 against three documents of this project that promise the opposite (part 4), and world's reading of
Wasmi's M2 number, whose instructions do one addition where ours do 60 to 105 [S].

## 3. One plan

In flight and not counted here: the three repairs of safe-modern (members that call C# by name, the final stop, the clock after a slow host
call), the manifest, `BinaryChunks.FromScriptLoader`. The trial of step 1 is item 2.

| # | Item | What a player or developer gets | Days | Risk | The cheapest experiment that could stop it | Must not break |
|---|---|---|---:|---|---|---|
| 1 | Register against stack on real ARM64: `arm64.yml` on the Apple machine and the Linux server, nine games, both engines | The developer gets an ARM64 number in the README that was measured, not carried over from x64 | 0.5 | None | It is the experiment. A ratio over 0.85 where x64 gives 0.72 changes the order below | Test workflows only, a few a day (the owner's rule, from memory) |
| 2 | Step 1 of design, with the unit of limits settled: counted per block, weighted by length, called work units | Each script a few percent faster; a host gets one meaning of a budget | 3 to 5 | Low | Running now. Under 4% in time on the nine games: keep only the unit | Budgets within 20% of today's counts on the nine games; `AutoYieldCounter` resumes; the debugger's count |
| 3 | Register code in dumps, checked at load by tonight's checker; the checker also runs over every function of the test suites in CI, and with new seeds each night | Scripts compiled in the build run on the fast engine; a compiler fault is caught before a game sees it. It found two on its first run [L] | 5 to 10 | Medium: the checker is hours old | One day of mutated register code against the loop. One accepted mutation that ends in an exception that is no script error: keep the checker for the compiler and leave dumps as they are | Dumps of formats 0x151, 0x152 and 0x156 load; the `BinaryChunks` default |
| 4 | The call from register code into C# without the stack engine's path | Glue code: each script line that touches a Unity object. The one place where registers gave 0.99 and the rival is 2.0 times as fast [L] | 1 + 5 | Medium | One day with a profile of the C# call bench. Under 15% of a call on the loop's side: stop, and the work belongs in the generated bindings | Exceptions of C# reaching the host unchanged; the depth count of 200; yields from callbacks; the clock after a host call |
| 5 | Lua calls: a quick case for a fixed number of arguments, a frame without reference stores. No inlining | Call-heavy scripts about 0.9 [U] | 10 | Medium | Design's: the quick case alone. Under 10% on `function_call` and the call-heavy games: stop | Tracebacks keep each frame; coroutines; `pcall` frames; `debug.getinfo` |
| 6 | Known floats and integers for Lua 5.5: instructions without the double test, proven from literals, loop counters and `/` | Arithmetic in the default language stops paying for two kinds of number | 5 to 8 | Low to medium: size of the loop method | Three instructions by hand. Under 3% on the nine games: stop, numeric benchmarks are no reason | Integer wrap and `math.type`; the 256 cases of item 2; .NET's inlining budget |
| 7 | Ahead-of-time C#: the one-day experiment, timed, and nothing else | A decision with a number in it | 1 | None | See below | Nothing is built |

**Ahead-of-time C#.** It is the only item that promises a factor, and I do not build it in these weeks. Five reasons. (1) It serves only
functions that are in the build and unchanged since. Games take Lua on phones to change scripts after the build, and `script-updates.md`
tells them to send source [C]; each update moves functions back to the interpreter, and nothing shows the loss. (2) It does not touch calls
into C#, the library or allocation, which is where registers gave nothing [L]. (3) It is a third engine that must agree with two others on
every operation, when the second is hours old and no phone has run it. (4) It publishes `LuaValue` (row J) and makes a comment change what a
script does (row G). (5) Its gain is a sum of counts (part 2). The gate after item 7: at least 2 times in time on the field function, a rule
for yields that falls back and raises nothing, the stack engine gone, and one game that asks. Below 1.5 times it is closed, in writing.

**Not done, and why.** The 16-byte value: weeks, 482 type tests, no user sees it. An own heap: design's refusal stands. Number lists as
`double[]`: row E. Fused pairs and `goto case`: row D. Lua inlined into Lua: it removes frames from tracebacks and calls from the count,
so it waits for items 2 and 5. Shared field names: a second look only if a game's heap asks. Saving a script, the workbench, repeatable
runs: safe-modern says "stop adding to what must be proven", and I hold it to that. Speed from annotations: after item 6, as a guard with
a fallback. The phone run: the owner's call; item 1 is the substitute, and the README keeps saying that no phone ran this.

## 4. The twelve points of safe-modern

| # | Point | Verdict | Reason |
|---|---|---|---|
| 1 | Members of engine base classes | Now, in the narrow form that is in repair | Members that find C# by a name are the hole. Option (c) as written also hides `hero.transform`, `hero.name` and `hero.enabled` from every game that registers a `MonoBehaviour` |
| 2 | Modules of `new Script()` | Before the first release; `Script.CreateSandboxed` first, it is additive | `Preset_Default` holds `IO` and `OS_System` [C]. Unity filters them already, so the main market sees nothing. A .NET host from 2.0.0 that uses `io` gets nil: it needs an error text that names the remedy and a row in `upgrading.md`, whose "What stayed" lists the presets |
| 3 | Is a text ever bytecode | Now | Decided, in work |
| 4 | A C# exception as a script error | No as the default; an option later | `upgrading.md` promises "An exception of C# still passes through `pcall` to the host". MIGRATING says the original is rethrown on every path, that no Lua code and no Lua `__close` runs after it, and that a debugger treats it as uncaught [C]. The change breaks `catch (MyException)` around `script.Call` and lets a script hide a bug of the game. The difference to `async` is real: document it |
| 5 | The manifest | Now | Decided, in work |
| 6 | The version belongs to the script | Before the first release | The manifest line is in work; the promise that the default stays for a major version is one sentence. `--!lua` later |
| 7 | Count calls and backward jumps | No to the count; now for the final stop and the clock | Row B. `AutoYieldCounter` from C# is under "What stayed" in `upgrading.md`: its yields would come after nine times the work in a field loop [N]. Item 2 gives the unit |
| 8 | Strings are UTF-16 | Now | One sentence, nothing to build |
| 9 | Names | Before the first release | The paragraph on the collision. The name is the owner's decision (kept for now, from memory) |
| 10 | Which API is promised | Before the first release, by a list and `ApiCheck` only | Hide or remove nothing that 2.0.0 had: a DLL compiled against 2.0.0 runs today [S, `upgrading.md`]. `const` to `static readonly` keeps such DLLs working. `InstructionPtr` stays and is documented as without meaning on register code |
| 11 | Errors as data | Before the first release | Fields are additive; texts changed already and `upgrading.md` lists them |
| 12 | Weak tables, `__gc`, object numbers | Before the first release: a warning for `__mode`, a sentence for `__gc` | Merging a new branch now adds to what must be proven. Object numbers per `Script`: later |

## 5. The sentence for the README

Today: "Of the four Lua engines in pure C# that we measured on 2026-12-24 this one was the fastest; in a Unity player (IL2CPP, x64) nine
small games take about 2.8 times as long as on xLua-NG, which runs Lua in C, a call between C# and Lua about twice as long, and C# reads
a field of a Lua table faster here (33 against 80 ns); no phone has run this version."

After the plan: the same sentence with the new numbers and "on x64 and on ARM64 server and Apple cores". My guess for games is 2.1 to 2.4
times [U: 0.75 to 0.85 of today]. It must not say "as fast as native Lua", and nothing in the three reports makes that true.

## What I could not check

- Any ARM64 or x64 instruction count of design, and its claim about il2cpp's inlining: I compiled no C++.
- The outside sources of world (Wasmi, Hermes, LuaAOT, Unity's statements): no web was used.
- Safe-modern's probes (`SendMessage` through a stand-in, 1,072 ms under a limit of 100 ms), the weak-tables branch, the 482 type tests.
- The lead's measurements [L], the new checker's code, and whether my DLL behaves as `3d8ec4d0` does.
- The share of a game's time in calls, fields, arithmetic and the library. Items 4 to 6 each start with the count that gives it.

To repeat the probe: a console project that references the interpreter DLL, loads four one-line loops (`p.x = p.x + p.vx * dt` with a
comparison, `s = s + a * b - i / 3`, `s = f(s, i)`, `s = s + floor(i / 3)`), runs each with `Options.RegisterVm` false and true, and reads
the last count that `InterruptHandler` got.
