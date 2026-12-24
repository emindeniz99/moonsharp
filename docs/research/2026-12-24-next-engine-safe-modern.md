# Safe, lasting, modern: what to decide before the first release

Date: 2026-12-24. A design study on paper; no code was changed. It builds on [safe-scripts.md](../safe-scripts.md),
[the independent review](2026-12-24-independent-review.md), [the host attack](2026-12-24-host-attack.md), the note on checked
bytecode (branch `feat/checked-bytecode`) and those on the register VM (`2026-12-24-register-vm-2.md` and `register-engine-plan.md`, branch
`feat/register-vm-lua55`), and does not repeat them.

Marks: [C] read in the code or run today, [S] from a source outside, [U] a guess or an estimate. "Probe" means a program of a few
lines that I ran on .NET 10, x64, against the Release DLL of `batch/2026-12-24-v` (089aad24, stack engine). Times of work are guesses for
one developer.

## The answer

1. The core is in better shape than its edges. Most of what can go wrong for a game sits where the host's C# meets the script: which members a type
   shows, what an exception does, what `new Script()` contains. Those are also the parts that cannot change later without breaking games.
2. Six defaults should change before the release: modules, bytecode, C# exceptions, inherited engine members, what a "stop" means, what is counted.
3. Nothing in the code bets against Unity 7, .NET 11 or WebAssembly in a way that breaks. Two bets cost speed only.
4. Lua 5.5, UTF-16 strings and types as comments are right. Say so in writing, and let the version travel with the script.
5. Three later features would set this engine apart: saving a running script, runs that can be repeated exactly, and a place outside Unity
   where people and AI agents check and test scripts. They need six small rules in the engine now, and no public API.

## 1. Safety as a property

### What has to be right today

No line of the interpreter uses `unsafe`, `Unsafe`, `stackalloc` or `MemoryMarshal` [C, grep]. So a hostile script cannot corrupt memory through our
code; that part rests on the .NET runtime or on IL2CPP. The other promises rest on us:

| Promise | What must be right | Size [C] | How it is held today |
|---|---|---|---|
| The process lives | A count of 200 at the six places where C# runs script code or itself again; the parser's depth | six calls of `EnterNative` | Tests, and the runtime's own stack check. **On IL2CPP the count is the only guard**, and it assumes a thread with 1 MB |
| It stops in time | The check in the loop, and one in each library loop over script data | 166 loop statements in `CoreLib`, about 70 mentions of `LibraryWork` or `CheckBuffer` in 17 files | By care. No tool says which loop lacks one |
| It stays within its memory | A charge at each place that allocates | 28 mentions of `Charge` in 8 files | Tests, a walk after each few KB, planted faults |
| It reads only its own values | The compiler, the fusion pass and the loop | `Execution` and `Tree`, about 11,400 lines | Random programs against `lua5.2`; for dumps a checker of 1,127 lines |
| It reaches only what the host gave | Descriptors, converters, and **every type a host registers** | `Interop`, about 5,200 lines, plus the game | Explicit registration |

All together about 26,000 lines without comments, blank lines and lone braces, before the register engine. That is the trusted base: a fault anywhere in it can break one of the
five promises. It cannot be made small. It can be made *checked*, which is the better aim.

### How to let a machine check it

In order of gain for the work:

1. **A report of what a script can reach.** Walk from the globals over functions, types and members, and write one sorted text file, as `ApiCheck` does
   for our API. The LuaCATS generator already has the walk. Mark members that take a `Type`, take a name of a method as text, are static, come from a
   class of the engine, or return `object`. A game keeps the file in version control, and a new line in it is a review. 2 to 3 days [U].
2. **A check of register code, used first on our own compiler.** The dump checker proves for each instruction what is on the stack. The register engine becomes the default tonight
   and has no such check; its block in a dump is skipped for that reason [C, register-engine-plan, point 5]. Write the check, run it over
   every function that the test suites compile, and only then let dumps use it. One piece of code then guards the compiler and the dumps. 1 to 2 weeks [U].
3. **A test that reads the library's loops.** A Roslyn test lists each loop in `CoreLib` whose end depends on script data and fails unless it reports
   work or stands on a list with a reason. The same for `new T[n]` and `StringBuilder`. 2 days [U].
4. **Fuzzing that runs by itself.** The programs that found the real faults (`Hostile`, `HostFuzz`, `CheckedBytecode`, the random Lua programs) are run by hand; no
   workflow names them and none has a schedule [C, grep of `.github/workflows`]. One job a night with new seeds is worth more than eight million tries once.

### What others have that we should have

| Who | What | Here |
|---|---|---|
| Luau | Removes what is dangerous instead of guarding it: no `io`, no `package`, no access to bytecode; "bytecode is hard to validate"; asks the host to sign it ([luau.org/sandbox](https://luau.org/sandbox), no date) [S] | We guard and remove; the default removes too little (points 2 and 3 below) |
| Luau | Library tables are read-only, and each script has its own globals over them [S] | Both exist here, off by default, and the JSON hosts lack the first |
| WebAssembly runtimes | Code is checked before it runs. A module has no access but its imports [S, from memory] | Source: by construction. The list of imports is report 1 above |
| Deno | Nothing is allowed until the user names it [S, from memory] | Registration works so for types, not for the *members* of a type |
| V8 isolates on servers | The process is a second wall, since the first one has had holes [S, from memory] | The worker process does this. Say in the docs: strangers' scripts on a server run in the worker |
| Roblox | A script can have fewer rights than its neighbour [S, from memory] | Missing: the type registry is one for the whole process. See section 2 |

### What happens when the host makes an ordinary mistake

All rows are probes [C].

| Mistake | What happens | Verdict |
|---|---|---|
| Registers a type that derives from an engine class | The script gets **every public member of the base classes, static ones too**. With stand-ins for Unity's classes, `hero.Destroy(hero)` and `hero:SendMessage("name")` were reachable. Unity's `SendMessage` and `Invoke` find a method by its name, private ones too [S], so a script then calls C# that nobody meant to show. Real Unity classes not tried | The worst default we have. Point 1 |
| A `Type` property on a registered type | Gives the static side of that type, its constructor and its public nested types included. A type that is not registered stays refused | Acceptable, belongs in the report |
| Returns an object of a type that is not registered | Refused with a clear message | Good |
| A C# method throws | Passes `pcall` and reaches the host as itself | Inconsistent with `await`. Point 4 |
| A callback catches all exceptions, the stop included | With a handler that keeps saying stop (a count, a clock) the script is stopped again. With one that says it once, **the script went on for a million turns** | Point 7 |
| A script calls slow host functions in a loop | 50 calls of 20 ms under a limit of 100 ms ended *normally* after 1,072 ms: the clock is asked every 10,000 instructions only. The host attack found it for the worker; it holds for a plain `Script` | Point 7 |
| Swallows "not enough memory" | The script stays usable, the limit holds | Good |
| Hands out a settings table | The script can write to it. `MakeLibrariesReadOnly` covers functions only | Say it where tables are explained; `Table.ReadOnly` exists |
| Gives a table of one `Script` to another | Refused. A table without an owner is shared, and both can write to it | Good; the second is by design |

## 2. The next platforms

| Platform | What is known | What our code assumes | Judgement |
|---|---|---|---|
| Unity 7 editor and desktop (CoreCLR) | .NET 10, a compacting collector, code reload by load contexts, statics not reset (staff, [August 4, 2026](https://discussions.unity.com/t/the-path-to-coreclr-1-the-problem/1733018)) [S] | Process-wide registries of types and converters, `Script.DefaultOptions`, `GlobalOptions` [C] | Reload is tested ([unity7.md](../unity7.md)). The statics are the weak part: a type registered in one play session is visible in the next |
| The same collector | Objects of 85 KB and more go to the large heap (staff, [March 27, 2026](https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279)) [S] | One flat array per table: 24 bytes a slot passes that size at 3,541 elements [C, computed] | A cost and no fault. Growing lists make garbage that only a full collection frees [U] |
| IL2CPP (phones, consoles) | "There are no changes to behavior of the Boehm GC used by IL2CPP" (reply in the same guide, March 27, 2026). Staff said that the collector there will be upgraded, without a date ([November 25, 2025](https://discussions.unity.com/t/the-unity-engine-roadmap-unite-2025/1696495/65)) [S] | `StoreObject` and `WriteBarrier.IsFree` avoid stores because a barrier is dear there [C] | A bet on speed only, kept behind a few methods. Right for the next years |
| .NET 11 on phones | CoreCLR is the only runtime for MAUI apps ([July 14, 2026](https://devblogs.microsoft.com/dotnet/coreclr-progress-and-mono-timeline-dotnet-maui/)); on iOS it interprets what was not compiled ahead [S, secondary] | We choose compiled expressions by `IsDynamicCodeSupported` and never ask `IsDynamicCodeCompiled` [C] | A runtime that supports but interprets them gets the slow way [U]. Ask both. One line |
| Runtime async | A project turns it on; the runtime's libraries use it ([December 10, 2026](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/runtime)) [S] | We need `GetAwaiter()` of the returned value [C] | No conflict: such a method still returns a `Task` |
| Browsers | .NET 11 keeps Mono for Blazor; CoreCLR for WebAssembly is a preview, and stability is a theme for .NET 12 ([issue 121511](https://github.com/dotnet/runtime/issues/121511)) [S, secondary]. I found no plan of Unity's for wasm GC | One thread, no compiled expressions there [C] | No bet. wasm GC would change the runtime below us and nothing in our code [U] |
| Consoles | Under agreements; nothing public to read | No native code, no code made at run time [C] | The best position there is. The thread's stack size is the open point |

**The one structural bet is the process-wide type registry.** Two scripts in one process cannot see different members of one type. For a game with its own scripts that
does not matter. For a game with its own scripts *and* mods it does, and each mod loader will ask for it. A registry object that a `Script` can take, with today's static one as the
default, adds an API and breaks none, so it can wait [U]. Until then a proxy type for mods is the way (`ProxyUserDataDescriptor` exists [C]), and
the docs should show it.

## 3. The language

| Question | Position |
|---|---|
| Lua 5.5 or something else | 5.5 is right. lua.org lists no work version after 5.5.1 (page of [October 7, 2026](https://lua.org/work)) [S]. 5.4 came in 2020 and 5.5 in December 2025, so a 5.6 before 2029 would surprise me [U] |
| When 5.6 comes | Add it as `Lua56`, opt-in, about a year after its release. **The default never moves inside a major version**, and there is no "latest" |
| Two versions without two engines | This already works: the version is asked in 32 lines of `Execution` and 50 of `Tree` on the register branch [C], most of them on slow paths. Two rules keep it so: a difference is decided by the compiler, which picks an instruction, or by the library, never by a test in a hot path; and at most two versions live at once, so 5.2 leaves when 5.6 enters |
| Luau | Keep its *syntax* as an option and never call it compatible. The two languages part: Luau's 64-bit integers are to be a type of their own ([RFC](https://rfcs.luau.org/type-long-integer.html); first version in 0.715, April 2026) [S], Lua's are a kind of number. The library functions can come later without breaking anything |
| Types for the editor | Done well: LuaCATS from the registered C# types, checked in CI |
| Types for speed | No. Annotations are not checked, so an engine that believed them would give wrong results or need a test anyway. The register engine can later pick an instruction for integers from what it sees at run time (its plan leaves room). Promise in writing: **a type never changes what a script does.** That keeps a checker possible later |
| Integers | Settled by 5.5. A C# `int` refuses 2.5 there; that is the right way |
| Strings | Keep UTF-16. A .NET string goes in and out without a copy, and a player's name has the length that C# says. The price: `#"é"` is 1, `#"😀"` is 2, and `("naïve"):upper()` leaves the ï [C]. Scripts that do binary work use one char per byte, which `string.pack` does already. If games need fast bytes later, add a buffer type as Luau has, not another kind of string |

Real scripts from a mod site will be written for 5.1 or for Roblox. `LanguageVersion` cannot help them. A page "your script is for Lua 5.1" and good error texts for
`setfenv`, `unpack`, `loadstring` and `table.getn` are cheaper than a third version.

## 4. What nobody gives a Unity developer today

I judged each by three questions: do many games need it, does nobody else have it (a short search found nothing for Unity [U]; the other note looks wider), and must the engine
know about it now?

| Feature | Need | Engine must prepare | My order |
|---|---|---|---|
| Check, run and test scripts outside Unity, for people and AI agents | High, and rising | No | **1**, cheap: most parts exist |
| Save and restore a running script, coroutines included | High for story, strategy and mod games | **Yes** | **2** |
| Repeatable runs, and recording a run to play it again | Medium; high for bug reports from phones | Partly | **3** |
| Hot reload that keeps state | High while developing | The same as for saving | With 2 |
| Names of Lua functions in Unity's profiler | High | No: a marker at function entry in development builds | Small, do it early |

**1. The workbench.** One command, `moonsharp check`, takes the definitions that a game generates and a folder of scripts. It compiles, runs the types check, runs the tests against
stubs made from the definitions, under limits, and prints one JSON line per problem: chunk, line, column, kind, message, and the nearest known name. An agent can then write a
script, run it and repair it without Unity and without rights. Missing today: the column and the kind on the exception (`ChunkName`, `Line` and `ErrorValue` are there [C]),
stubs from the definitions, and a small test library. 1 to 2 weeks [U].

**2. Saving a script.** A good fact first: a coroutine that is suspended has no C# frame under it, because a yield across C# is refused [C, await.md]. So its state is
data: frames, registers, open variables. The parts:

- Stage A saves the graph of values: tables with cycles, shared tables, metatables, functions as names with their captured variables. No engine change, 1 to 2 weeks [U].
- Stage B adds coroutines. The reader must refuse a frame that does not fit its function, and the check of register code above gives exactly that:
  what each register may hold at each stop. 2 to 3 weeks after that check exists [U].
- A save belongs to the source it was made with. After an update the game takes the data of stage A and starts its coroutines new. Promise no more than that.
- It should wait until the stack engine is gone. Before that a frame is one of two kinds.

**3. Repeatable runs.** Much is done: `pairs` in insertion order, our own number texts, our own `math.random`, `table.sort` of our own. What a script can still see of the process, all
probes [C]: `tostring({})` counts objects of the whole process (two equal scripts got `00000389` and `00000432`), `math.random` without a seed, the clock, `collectgarbage("count")`. And the
mathematics of the platform: over 200,000 inputs two common libraries (glibc through Python, V8's in Node) differ in the last bit for 3.4% of `sin`, 9.8% of `exp`, 2.9% of `log` and 10% of `x^1.37`
[C]. Our targets use other pairs, not measured. The decision of October 28 ("a problem nobody has seen") is right for most games and wrong for lockstep, where one bit ends the
match. An option `Deterministic` with our own seven functions adds code only for who asks for it and can come after the release. Recording is then a layer at
the border: write down what C# returns, and give it back in the replay. A descriptor that wraps another one can do that without touching the engine.

**Rules for the engine now.** All internal, none visible:

1. Each function has a stable name: the hash of its chunk and its path in it. `RegisterProto` has neither a parent nor an index [C].
2. A suspended frame holds no C# closure without a name. The library's own continuations (`pcall`, `xpcall`) are static methods today [C]; keep it so.
3. A library function that keeps state between calls (`gmatch`, `coroutine.wrap`) keeps it in an object of a known class.
4. One walker over everything a script holds. `MemoryMeter` is that walker. Saving, reloading and a list of what fills the memory should extend it, not copy it.
5. A closure's code can be replaced from outside the loop. Reloading then walks the graph and swaps, and calls stay as fast as they are.
6. Numbers that a script can see (`tostring` of a table, `%p`) count per `Script`.

## 5. Decide before the first release

"Too late" differs by who holds the old copy. A game's own developer can follow a change. These cannot: apps in the store that talk to your server, saved games, mods by other people, and
compiled plug-ins. The points are in the order of what a wrong choice costs.

**1. Which members a registered type shows.**
Options: (a) all public ones, bases included, as today; (b) none until marked; (c) all, but a member that an engine class declares (`UnityEngine.*`, as `System.Object` is treated for statics
already) only when the game registers that class itself.
Take **(c)**, in reflection, generator and LuaCATS alike. It keeps `hero:Heal(5)` as short as today and closes `Destroy`, `SendMessage`, `Invoke` and `StartCoroutine`, of which three run C# methods
by a name in text. Unity's own example calls a private method with [`Invoke`](https://docs.unity.com/en-us/engine/current/script-reference/unityengine/monobehaviour/invoke) [S].
Later: breaks each script that uses `hero.name` or `hero.enabled`, and until then games ship with the hole. 1 to 2 days now [U]. Sure: 85%.

**2. What `new Script()` contains.**
Options: (a) as today, on .NET with `io`, `os.exit`, `os.remove`; (b) the same everywhere as it is in Unity, where those are filtered out already [C, `LimitedPlatformAccessor`]; (c) the soft sandbox.
Take **(b)**, plus one call for strangers' scripts, such as `Script.CreateSandboxed(limits)`, that sets modules, bytecode, read-only libraries, time and memory. The docs need eight lines for that today, and
each forgotten line is a hole. `Preset_Complete` gives the rest.
Later: breaks server hosts that use `io` without naming it. Unity games notice nothing at any time. Half a day, and two for the call [U]. Sure: 90%.

**3. Is a text ever bytecode?**
Options for `BinaryChunks`: `Allowed` as today, `FromScriptLoader`, `Refused`.
Take **`FromScriptLoader`**. The game's own build may ship bytecode, a text never is. The new checker is good work and changes nothing here: it has seen millions of tries and one day, and its author writes "tested, not proved".
Why offer an attacker a path that few games use?
Later: breaks `load(string.dump(f))`, which hardly any game has, and leaves games open until then. One hour. Sure: 95%.

**4. What an exception of a C# method is.**
Today a method that fails in an `async` body, or returns a failed task, gives a script error that `pcall` catches. The same method without `async` throws through `pcall` into the host [C, probe]. So adding a word in C# changes what
scripts do.
Options: (a) leave it; (b) both pass to the host; (c) both are script errors with the original as `InnerException`, except a stop, a cancel and the end of memory or stack.
Take **(c)**, with one event on `Script` that sees each such exception, so that `pcall` in a script cannot hide a bug of the game from its log. It is what users of other Lua bindings expect, and one mod can then not end the frame of the others.
Later: breaks hosts that catch their own exception types around `DoString`, and scripts that rely on either way. 2 days, more in the tests [U]. Sure: 75%; `errors-and-hosts` should be read against it.

**5. The manifest that store apps read.**
The sample's reader wants `api N`, then `version N`, then only files; any other line makes the manifest invalid [C]. It has one key and no room for a second. Such a reader lives in store apps for years.
Take: a first line `format 1`; a line `lua 5.5` that the app compares with its own; lines that begin with `x-` are ignored; two public keys, either of which may sign, so that a lost or stolen key can be replaced.
Later: a new folder per `Api` number is a way out, so it is painful and not fatal; a stolen key has no way out. 1 day [U]. Sure: 90%.

**6. The language version belongs to the script.**
Today the version is a choice of the host, and the default lives in our library. An update of the library that moved the default would change all scripts of a game at once.
Take: promise that the default stays for a whole major version; write the version, and the Luau options, into the manifest, the definitions and the dumps (the last has it); refuse a script that names another one. A first line such as
`--!lua 5.5` for loose files is optional.
Later: mods without a stated version can never be told apart. 1 day [U]. Sure: 85%.

**7. What is counted, and what a stop is.**
Today the handler gets the number of instructions. The register engine runs fewer of them, functions that fall back count as before, and an attached debugger brings the old count back [C, register-code.md]. So one budget
means three things in one version, and something else in the next.
Options: (a) leave it and say that the number means nothing across versions; (b) count **calls and backward jumps** only. (b) gives the same number in both engines, under a debugger and in later versions. A piece of code without either is
bounded by its length. As far as I know Luau asks its handler at such places too [S, from memory].
Take **(b)**. With it: a stop is final until the host's outermost call returns, whatever a callback catches; and the clock is asked after a C# call that took long.
Later: every tuned budget changes its meaning. 3 to 5 days, best on the register engine alone [U]. Sure: 75% of (b), 95% of the final stop.

**8. Strings are text in UTF-16.**
Options: (a) as today; (b) bytes in UTF-8; (c) a setting. Take **(a)**, for good, on the first page of the language docs.
Later: impossible. Every saved length, every index and every C# method with a `string` depends on it. Nothing to build. Sure: 90%.

**9. Names, and living beside the original.**
Own ids for UPM and NuGet are advised already, and I agree. The open half: assembly and namespace stay `MoonSharp.Interpreter`, so a game cannot hold this library and an asset that brings the original DLL. Unity then reports two assemblies of one name [U, not tried].
Options: (a) keep both names, a drop-in; (b) new names, both can live side by side, every `using` changes.
Take **(a)** for the first release, since games that upgrade are the likeliest first users, and write a paragraph for the collision. If the project gets a name of its own, change ids, assembly and namespace *once*, on that day or before it, not in two steps.
Later: the package id is stored in each project and the assembly name in each plug-in. Hours now. Sure: 70%.

**10. How much of the API we promise.**
165 public types with about 1,800 members [C]. Among them are the module classes, symbols, the instruction address in `IDebugger.GetAction` and in `InterpreterException.InstructionPtr`, which changes its meaning with register code.
Take: a list of about 40 types that hosts use (`Script`, `Table`, `DynValue`, `Closure`, `Coroutine`, `UserData`, the options, the exceptions, the attributes) as the promise; the rest marked as "may change". `ApiCheck` can fail for the
first list and only report the second. Make `Script.LUA_VERSION` and `VERSION` no longer `const`: the compiler copies a constant into the caller's DLL [C].
Later: each public member is a promise by default. 2 days [U]. Sure: 85%.

**11. Errors are data, their texts are not a promise.**
Hosts, tests and now agents read messages. Many texts changed here in the last weeks for good reasons ([upgrading.md](../upgrading.md) lists some), and that should stay possible.
Take: chunk, line, column, kind (`syntax`, `runtime`, `host`, `interrupted`, `memory`) and the value as fields of the exception, the same words as in the JSON contract; a sentence that texts and the form `main.lua:(3,5-9):` may change in any version.
Later: somebody will have a regular expression for the old text. 1 to 2 days [U]. Sure: 85%.

**12. What a script may see of the collector and of the process.**
The branch `feat/weak-tables` clears a weak table only when the script or the host asks, which is right: a collector's timing must not decide what a script does. `__gc` never runs, also right, and `<close>` is the answer to it.
Take: merge weak tables *before* the release or refuse `__mode` with a warning until they exist, because a script that works with a strong table by accident changes later; say that `__gc` will not come; count object numbers per `Script`.
Later: behaviour of running scripts changes in a way that shows after hours. The branch exists; 1 day for the rest [U]. Sure: 80%.

Not on the list, since they can be added without breaking anything: per-script registries, `Deterministic`, saving, a buffer type, Luau's library, profiler markers.

## 6. The weakest point tonight, seen from outside

**Nobody who does not belong to this project has ever used it, and the thing it is made for has hardly been seen running.** No Unity editor has opened the package. No iPhone has run it. One Android phone did in October 2026, before Lua 5.5, `await`,
the new tables and the register engine [C, README]. The answer to "does it work in my game?" is therefore a long list of substitutes: IL2CPP without the engine, NativeAOT, an emulated ARM64 processor, stubs of Unity. They are good
substitutes, and the reports say plainly what they are. But all of them were chosen, built and judged by the same hands that wrote the code, while the default language, the engine and the dump format changed. 1,247 commits of this
branch carry today's date [C, `git log`]. Nobody outside can review that.

The review said the same as its first point. The gap has since become wider, because the code has moved faster than the proof. From outside it looks like this: a very well tested library whose newest and most central part is hours old.

What follows from it:

- Give the phone run the next free hour of the owner, before any further engine work. Half a day answers more open questions than the next hundred commits.
- The owner decided that the register engine becomes the default when all checks pass, and that stands. Keep its off switch for at least two releases, and show in the docs how a game reads it from its own server settings. A fault that only an iPhone shows can then be turned off without a store review.
- Stop adding to what must be proven. Points 1 to 4 and the final stop of point 7 are small and belong in the release. Of the features in section 4 none does.
- Look for one game that is not ours, and let it use a `0.1` before anything is called stable.

## What I did not check

The register engine was read, not run. Unity and its classes were stand-ins. The checker's code was not read, only its note and its size. The numbers of lines come from `grep` and are right to a few percent. Of Deno, V8, WebAssembly and Roblox
I read nothing today. The search for save systems in other Unity engines was one query.
