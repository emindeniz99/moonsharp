# Roadmap

This fork is a Lua engine in pure C#: Lua 5.5 by default, Lua 5.2 by choice. It keeps MoonSharp's API, its access to C# types and its
debugger. It runs in Unity (Mono and IL2CPP, the main market is phones), on .NET, in browsers and on the JVM.

This page has the decisions with their reasons, what is open, and ideas. What is done is in [CHANGELOG.md](../CHANGELOG.md), what a script
or a host notices of it in [MIGRATING.md](MIGRATING.md), and what was measured in [research/](research/README.md). What is planned or put
off is written here, so that nothing lives only in a chat or a pull request.

1. [Decisions](#decisions)
2. [Where it runs](#where-it-runs)
3. [Size tracking](#size-tracking)
4. [Not merged, and kept](#not-merged-and-kept)
5. [Next: the engine](#next-the-engine)
6. [Open: correctness and safety](#open-correctness-and-safety)
7. [Open: C# types and calls](#open-c-types-and-calls)
8. [Open: Unity and phones](#open-unity-and-phones)
9. [Open: hosts, browser and tools](#open-hosts-browser-and-tools)
10. [Later: scripts that a backend delivers](#later-scripts-that-a-backend-delivers)
11. [Needs the owner](#needs-the-owner)

## Decisions

Newest first in each part. "Standing" rules are also in [AGENTS.md](../AGENTS.md#design-rules).

### The engine

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | The goal is to run scripts that arrive at run time, as source or as bytecode, for example from a server. Lua is not translated to C# in the build, not even as a trial. | Code that is made in the build cannot do that ([verdict](research/2026-12-24-next-engine-verdict.md)). |
| 2026-12-24 | The register engine is the default. `ScriptOptions.RegisterVm = false` turns it off, and CI keeps running the stack engine. This replaces "not now" of 2026-10-29. | It passes every suite in both versions of Lua, and nine game programs take 0.65 to 0.72 of the stack engine's time as IL2CPP code ([plan](research/2026-12-24-register-engine-plan.md#the-way-to-the-default)). |
| 2026-12-24 | A debugger runs stack code. Debugging on register code itself (decided on 2026-10-29) waits until the stack code is to go. | While the stack code exists it brings the user nothing ([plan](research/2026-12-24-register-engine-plan.md#the-way-to-the-default)). |
| 2026-12-25 | A debugger debugs register code where it is: breakpoints are traps, and a step or a pause stops where a statement starts. This replaces the row above. | The owner wants the stack engine deleted once everything runs on register code, and the debugger was what still needed it ([design](research/2026-12-24-debugger-registers.md)). The coarser stops are those of Lua's line hook. |
| 2026-12-24 | Lua 5.5 is the default, Lua 5.2 is one setting. This replaces "64-bit integers are a library type" of 2026-10-28; that type stays for Lua 5.2 scripts ([int64.md](int64.md)). | A 5.2 script pays almost nothing for it, and a new script gets integers ([lua-5.5](research/2026-12-24-lua-5.5.md)). |
| 2026-10-29 | A value takes 24 bytes in a table. A 16-byte value brings the JavaScript core nothing over one of 24 ([measured](research/2026-12-25-what-the-javascript-core-does-better.md#numbers)). | Tables of fractions, strings and tables shrank by a third, tables of small integers grew to 1.9 times. The smaller value costs a type test at every read ([row A](research/2026-12-24-next-engine-verdict.md)). |
| 2026-10-28 | Modernise MoonSharp in place, one measured step at a time, and do not start again from Lua-CSharp. | Lua-CSharp cannot call C# types that you do not own, and had no debugger and no synchronous coroutines. |
| standing | Safe C# only, no `unsafe` and no `Unsafe`. Public Unity mechanisms only. | A bug must stay an exception and not become memory corruption. The `Unsafe` package also fails to load in some Unity 6 setups ([Lua-CSharp#337](https://github.com/nuskey8/Lua-CSharp/issues/337)). |

### The language and its library

| Date | Decision | Reason |
|---|---|---|
| 2026-12-22 | Error positions keep MoonSharp's format, `script:(3,5-9): message`. `ScriptOptions.UseLuaErrorLocations` gives Lua's, `script:3: message`. | Hosts read the format, and the columns help. |
| 2026-12-22 | A number prints enough digits to read it back, also in Lua 5.2, which prints 14. `string.char` takes codes above 255. `string.byte` gives them back in a Lua 5.5 script; in a Lua 5.2 script it stays at 63, for the hashes in saved data. | Lua 5.5 and Luau print them too; strings are UTF-16. |
| 2026-10-28 | Where MoonSharp differed from Lua without a reason, it follows Lua, also when that breaks a script. Each change is in MIGRATING.md. | Breaking changes are allowed when they buy speed or correctness. |
| 2026-10-28 | `pairs` goes in the order in which keys were added. | It costs 0.7% ([measured](research/table-order.md)), and JSON keeps its order from run to run. |
| 2026-10-28 | `sin`, `cos`, `exp`, `log`, `pow` and `^` use the platform's maths library, so their last bit may differ between platforms. | `+ - * /`, `sqrt` and `floor` are exact everywhere. Nobody has met a problem that a library of our own would solve. |
| 2026-10-28 | Functions that the VM calls without a frame may be missing in a traceback while they run, and closures without captured variables may be one object. | Each buys speed and changes no result. |

### C# and scripts

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | `new Script()` has no files and no system functions on .NET either; `new Script(CoreModules.Preset_Default)` has them ([MIGRATING](MIGRATING.md#new-script-has-no-files-and-no-system-functions-on-net-as-in-unity)). One commit, so that the owner can take it back. | One line gives the same script everywhere, and after a release the change would break more hosts. A plugin compiled against 2.0.0 that needs files needs a new build. |
| 2026-12-24 | A type that derives from a class of Unity or Godot does not show scripts the inherited members that reach C# by a name in text, nor the static ones ([MIGRATING](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)). | `hero:SendMessage("Secret")` ran private methods. |
| 2026-12-22 | No cache that gives the same C# object the same userdata, not even as an option. | It saves 56 bytes for a known object, and a new one takes 1.7 to 2.1 times as long ([measured](research/2026-12-22-userdata-identity-cache.md)). A host that passes one object often keeps its `DynValue`. |
| 2026-10-29 | A callback that the host wrote gets a new `ScriptExecutionContext` for each call. `CallbackFunction.UsesArgumentsOnlyDuringCall` is off until the host sets it. | A host that keeps its context must never see another call's data. The price is 48 bytes a call. |
| 2026-10-28 | Hosts register the types that scripts may use; nothing registers itself. Generated bindings register when the host calls `RegisterAll()`. | A downloaded script must not reach other native APIs. |
| 2026-10-28 | The source generator references Microsoft.CodeAnalysis 3.8 and is an `ISourceGenerator`. | One build has to load in every supported editor ([source-generator.md](source-generator.md#roslyn-version)). |
| 2026-10-28 | Scripts see static members of base classes, but not those of `object`, `ValueType` and `Enum` ([#175](https://github.com/moonsharp-devs/moonsharp/issues/175)). | As in C#, without `Equals` and `ReferenceEquals` in every list. |
| 2026-10-28 | Per-script type registries ([#181](https://github.com/moonsharp-devs/moonsharp/issues/181)) are put off. | A large change of the static `UserData` API that nobody needs today. |

### Hosts and the browser

| Date | Decision | Reason |
|---|---|---|
| 2026-12-24 | What we ship and run is on .NET 10. The library stays `netstandard2.0` and `net45`, and the unit suite also runs on .NET 8. | .NET 8 and 9 get no security fixes since 2026-11-10. Game servers will run .NET 8 for a while. |
| 2026-10-29 | The browser package has two builds: interpreted (the default) and AOT, for pages that run heavy scripts. | The first load matters most; the AOT build runs Lua 2.6 to 6 times faster and is twice as large ([hosting.md](hosting.md#two-browser-builds)). |
| 2026-10-29 | The first load of the browser build is accepted as it is. `InvariantTimezone` stays off. This replaces the target of 2026-10-28, under 5 s on a mid-range phone with slow 4G. | No .NET WebAssembly build reaches 5 s there ([hosting.md](hosting.md#the-5-s-target)). `os.date` has to give the user's local time. |
| 2026-10-28 | JSON for JavaScript carries 64-bit integers as text; hosts that ask for it get all digits. | JavaScript numbers are exact up to 2^53. |

### How we work

| Date | Decision | Reason |
|---|---|---|
| 2026-10-29 | Size and load time are reported and warned about. They never fail CI. | The owner follows the size and does not want it to hold work up. |
| 2026-10-28 | No unnecessary code: nothing speculative, no unused helpers. A change reports the size of the DLL before and after. | The size of an APK or IPA matters to mobile games. |
| 2026-10-28 | Work collects on `next` and lands on `master` in batches with `git merge --no-ff`. | Fewer CI runs. |
| 2026-10-28 | Tools are pinned in `mise.toml`; clang and zlib come from the distribution. | Local and CI builds use the same versions. mise has clang only through conda, whose files fail the NativeAOT link. |
| 2026-10-28 | No pull requests to the original project without the owner's approval. | The owner's call. |
| standing | A performance change carries numbers from before and after. A fix carries a test that fails without it. | [upstream.md](upstream.md#rules-for-changes) |

## Where it runs

| Target | State |
|---|---|
| Unity 2021.3, 2022.3 and 6, IL2CPP | A benchmark ran in an Android player in October 2026 ([comparison](comparison-xlua-ng.md)). **Neither the tests nor today's engine have run in a player or an editor.** Without the engine the suite runs as IL2CPP code. On 2022.3 with today's engine, stripping High, the incremental collector and both versions of Lua, all 2,739 tests that can run there pass on x64 and on emulated ARM64 ([2022.3](research/2026-12-24-il2cpp-older-unity.md#unity-20223-again-with-todays-engine-2026-12-25)); it is as fast as 6000.0. On 2021.3 and 6000.0 2 to 4 of about 2,260 failed before, for reasons outside the library ([numbers](research/2026-12-24-incremental-collector.md#result), [reasons](research/2026-12-24-il2cpp-older-unity.md#result)) |
| Unity 7 (CoreCLR, .NET 10, C# 14) | Not run in an editor. Code reload and play mode without a reset of static fields are checked on plain .NET 10 in CI ([unity7.md](unity7.md)) |
| .NET 8, 10 and 11; Mono (`net45`) | The unit suite runs on each in CI |
| NativeAOT on .NET 10 | The unit suite runs in CI on Linux x64. On ARM64 Linux it passes; on ARM64 macOS .NET itself loses numbers after a caught error ([note](research/2026-12-24-nativeaot-arm64-doubles.md)) |
| ARM64: Linux server, Apple silicon | The suites and speed tests of [tools/arm64](../tools/arm64/README.md), started by hand |
| Browser (.NET WebAssembly) | Both builds run the corpus in CI in Chromium, Firefox and WebKit. No real phone and no Safari |
| Java 17 and later | The worker process, and in process on Linux x64, both in CI ([hosting.md](hosting.md)) |

## Size tracking

| What | Where |
|---|---|
| `MoonSharp.Interpreter.dll`, `netstandard2.0` Release, as `tools/size/size.sh` builds it | Job `size` of `ci.yml`. It warns when the size is more than 512 bytes away from `tools/size/interpreter-dll.baseline` |
| What MoonSharp adds to a NativeAOT program: `tools/size/probe` against `tools/size/hello` | The same job, a report without a baseline |
| What MoonSharp adds to a Linux IL2CPP player, for each Unity version: `src/Unity/SizeProbe` | `unity.yml`. **Not run yet**, it needs the Unity secrets |
| What the library, or a binding, adds to an IL2CPP program for x64 or ARM64: `src/DevTools/Research/UnityLocal/size.sh` | By hand, with Unity's il2cpp on the machine ([1.27 MB compressed on ARM64](research/2026-12-25-binding-size.md#the-library)) |
| The generic code in an IL2CPP program, by class and by type: `tools/size/il2cpp-generics.py` | By hand, with Unity's il2cpp on the machine ([what it found](research/2026-12-25-il2cpp-generics.md)). `src/TestRunners/Il2cppInstructions` looks for new collections of structs in CI |

The sections of a DLL are padded to 512 bytes, so the size moves in such steps. Two builds of one source are the same byte for byte.
`size.sh` turns off the version stamp and maps the paths of the sources, because both change the bytes.

The DLL had 371,712 bytes at the fork point, 452,608 when the phone was measured in October 2026, and has 828,928 on 2026-12-25.

Open:

- An Android ARM64 build of the size probe, and an iOS one. Android needs a second editor image of 7 GB, so a workflow that is started by
  hand for one Unity version is the cheap way; iOS needs a Mac with Xcode.
- A baseline for the NativeAOT number, once CI gives the same number as a local build.

## Not merged, and kept

As of 2026-12-25. The commits of branches that are gone are in the history of `next`, and [OLD-WORK.md](OLD-WORK.md) says what each of them was. A name
like `perf/register-paths` in these documents is such a branch. What somebody can still take from there:

| Commit | What it brings |
|---|---|
| `b92084f7` (`feat/typescript-definitions`, with the trial `ca1eee3e`) | `moonsharp-luacats --typescript`: declarations for TypeScriptToLua, with a page for users. It answers the trial that was planned on 2026-10-28. The LuaCATS generator has changed since, so it is a day of work and not a merge |

## Next: the engine

The plan is [the verdict](research/2026-12-24-next-engine-verdict.md#3-one-plan) on three studies. It has for each item what a player gets,
the days, the risk, and the cheapest experiment that could stop it.

**One engine** (branch `refactor/one-engine`): every function has register code, and a load makes no stack code any more. The stack engine runs only a
script that asks for it, and is deleted when a phone has run this and the lead says so. The delete is prepared:
[which lines and tests go, what a player saves and what a host sees](research/2026-12-25-one-engine.md).

**Calls from C# into Lua** (`gsub` with a function, `table.sort`, events): 1,100 instructions to enter and leave, spread over a dozen methods
([where they are](research/2026-12-25-start-and-text.md#left)). It belongs to a smaller call frame, after the branch above.

1. **Register code in dumps, checked at load:** done ([rules and attack](research/2026-12-24-checked-register-code.md)). A chunk from a dump runs as fast as one
   from source. The load is 0.7 of the one from source as IL2CPP code (209 KB of source: 20.9 ms of 29.4, the best of 30) before the reader took the dump in
   blocks; on NativeAOT that made it 0.81 instead of 0.93 (164 KB: 6.9 ms of 8.5), and 3.6 ms with `Script.LoadVerifiedDump`, which checks nothing.
   The check of the stack code takes 1.3 ms there and the one of the register code 1.9. Since then a dump holds
   register code alone, 0.56 of the file, with one check. A game keeps the dump of a downloaded script
   ([script-updates.md](script-updates.md)) when that is there and measured.
2. **Register against stack engine on real ARM64 processors**: measured on 2026-12-25 with `arm64.yml`
   ([results](../tools/arm64/results/2026-12-25-games.md)). The nine games take 0.61 to 0.64 of the stack engine's time on a Neoverse N2 and
   0.65 to 0.67 on an Apple M1. A phone is still to run.
3. **One unit for limits**: counted for each block and weighted, so that a budget means the same in both engines and in later versions.
   In speed it gives an IL2CPP game 3.5% fewer instructions at most (x64; [measured](research/2026-12-25-il2cpp-inlining.md#tried-and-not-kept)),
   and debugger stops, `AutoYieldCounter` and a debugger that attaches need another way than the count in front of every instruction.
4. **The call from register code into C#** without the way through the stack engine: done (`RegisterClrFunction`).
5. **No stack code at load**: done; a load takes half the time and its code holds half the memory
   ([numbers](MIGRATING.md#a-load-makes-register-code-alone-and-a-dump-holds-nothing-else)). Other changes take another fifth of what a script holds of
   its source ([ranked](research/2026-12-25-kept-by-a-load.md)): positions as numbers first, then symbols as numbers. An option that drops the
   text of a source after its load would save 1 KB for each KB of ASCII; it is not built, because then a debugger that attaches later, or a host
   that shows the line of an error, has no text.
6. **Reading again on a phone**: `self.pos.x` as one instruction (`perf/register-paths`, `6c2e5c09`) takes 119 of the 405 write barriers out of
   `game_entities` and gains less than 3% on x64, and a shorter Lua call (`perf/register-calls`, `283195fc`) 2.6% over the nine games, which is what
   the layout of the code moves by itself. Neither is built. A phone on which a barrier or a call costs more would change that.

Not done, with the reasons there: C# from Lua in the build, a value of 16 bytes, a heap of our own, lists of numbers as `double[]`, fused
pairs, Lua functions inlined into Lua functions.

### Smaller costs that are known

Measured before the register engine unless a line says otherwise. Bytes are for 64-bit .NET.

- A name that is found through `__index` keeps 152 bytes more for its cache (`FieldCache.m_Levels`, always four levels), and the memory limit does
  not count them: the heap of a script that does nothing else is 1.37 times its measure. An array as long as the lookup is deep would be 48 bytes for
  one level, and `Level` 24 bytes, not 32, with its two longs first.
- **A call from C#**: a function that ends without `return` takes the general way out, 70 instructions on IL2CPP, and `Update` and `OnClick`
  end like that ([what is left](research/2026-12-24-host-calls.md#what-is-left)).
- **Several results** into globals, fields, upvalues or C# make a tuple: 160 bytes for two.
- **Library functions throw for a wrong argument**, and an exception of .NET is 81% of that error on IL2CPP; a C# method called through reflection
  raises it four times ([measured](research/2026-12-25-caught-errors.md#where-the-rest-goes)). `error`, `assert` and the errors of the VM do not throw.
- **`pcall` of a value with `__call`, and `xpcall` without a function as its handler** take the long way through the library.
- **Library functions** make a `DynValue` for each string, table or large number that they take: 40 of the 72 bytes of
  `string.upper('abc')`. `gsub` with a C# function, or with more than four captures, makes one for each capture.
- **A new closure** takes 160 bytes.
- **`pairs` and `ipairs` of a table with a metatable** make 176 and 416 bytes a loop as IL2CPP code, as does a host function that returns the three values
  of a loop as a tuple.
- **`rawget` and `rawset`** take 1.2% more instructions since they count their key for the time limit; most of it is not explained.
- **`a .. b .. c`** is one string in register code, up to eight values at a time.
- **The general call of a library function** costs about 490 instructions of NativeAOT code beside those of the loop, 830 in `return f(x)` and
  `g(f(x))`. `rawequal` and `tostring` make a `DynValue` ([library-calls](research/2026-12-25-library-calls.md#what-is-left)).
- **Inline caches**: a site that once met an `__index` function stops caching for good. Members of C# objects have no cache. Two to four
  entries for each site were measured and dropped ([note](research/2026-12-22-constants-and-method-caches.md)).
- **Lua 5.5 against 5.2**: `string.format("%02d:%02d")` takes 1.14 of the instructions; `string.rep`, `table.unpack`, `assert` and
  `table.remove` 1.06 to 1.07.
- **Loading**: each name is hashed again for every block around it, 5% of a load on Mono ([parser](research/2026-12-24-parser.md#left)). More than half
  of a load is memory. Of a load from bytecode the check is nearly half, 5.9 ms of 12.5 for 500 KB
  ([measured](research/2026-12-24-checked-register-code.md#since-2026-12-25-a-dump-of-register-code-alone)); nobody has looked for a shorter way yet.
- **Collections**: positions as numbers take a quarter off the scripts' part of a collection, but the debugger must keep breakpoints by
  position
  ([note](research/2026-12-24-collection-length.md#three-proposals)).

### Tables

- **Tables with a shape** and an array of values, as the JavaScript core has: about 5% of a program that makes many small objects, for a second form of
  `Table` and 2 to 4 days ([what is left for it](research/2026-12-25-what-the-javascript-core-does-better.md#what-was-built)).
- The array part never shrinks: an array of a million elements that is emptied keeps 28 MB until the script takes a new table. Shrinking
  where Lua does was tried, and a table with one named field then grew and shrank in every cycle.
- An array with a named field allocates when it is emptied and filled again: 61 KB in a cycle of 1,000 elements.
- Integer keys that arrive from high to low, or in any order, stay in the hash part. Moving them would keep an entry of 56 bytes for the
  order.
- **Weak tables** ([note](research/2026-12-24-weak-tables.md)): a script near its memory limit gets "not enough memory" although its weak tables could
  let go; trying them once before the error would cost a full collection. A host with many Scripts that have weak tables pays one collection for each;
  one call for several could share it.

## Open: correctness and safety

- **A `Script` keeps about 120 bytes for each load**, the name of the chunk, for the errors that name it. The code goes with its last function
  ([MIGRATING](MIGRATING.md#a-chunk-goes-with-its-last-function)). Without a memory limit the names wait until they are twice what the last
  clean-up left, so 300 loads with names of 100,000 characters held up to 40 MB.
- **Small stacks on IL2CPP.** Only the count of 200 levels protects a thread there. 200 levels need up to 637 KB on x64 and 705 KB on ARM64
  ([measured](research/2026-12-24-il2cpp-arm64.md#native-stack), before the register engine). Lower the count there, or tell hosts the size
  that a thread needs.
- **Memory limit:** `dynamic.prepare` counts about three times what it takes. A `table.move` whose target has to grow on the way can be refused with a
  part of the values written, as can `table.remove` of Lua 5.5 when `__len` says more than there is. Lua promises nothing for either.
- **Time limit:** the time in a function of the host is seen only at the next check after it returns. One token is one step for the compiler: a text that
  is a single string of 50 MB takes 0.1 to 0.2 s. (The 16 MB of `Script.CreateSandboxed` refuse it first.) The length of a table without an owner
  (`new Table(null)`) is searched without asking the interrupt handler: 3.9 s for a million keys and a script that wants it so. The VM and
  the library could pass their script to the search. A lookup through a chain of `__index` tables counts a long key once and hashes it in
  each table.
- **Threads:** reading `Table.Length` writes the length that it
  found, so two readers on an ARM64 processor could get a shorter one once; finding it when `ReadOnly` is set would end that.
  `Script.WarmUp` cannot reach the generic conversions of a game's own types
  ([left](research/2026-12-24-arm64-publication.md#what-is-left)).
- **Libraries:** 28 from LuaRocks ran against real Lua ([libraries.md](libraries.md)). Not tried: those with C parts, and four without a
  source rock (lume, moses, luafun, tween). The run is not in CI, because it downloads from luarocks.org and lua.org.
- **Tests:** `official-suite.py` of Lua 5.5 runs in `tools/quick-check.sh` and in no workflow: a step in the `developer-tools` job
  of `ci.yml` would be one line, and a download from lua.org in each run.
- **Tests:** run the official suite of Lua 5.2 in CI, with `suite/workarounds.txt` shrinking. Nothing measures that a coroutine with
  `AutoYieldCounter` gives the fast path back. After one failed assertion, `TestRunner` repeats its message in every later failure.
  `QueueOverGrowingIntegerKeysStaysSmall` failed twice as NativeAOT code on ARM64 macOS (2.4 MB); since then it asks the collector for its
  live bytes, because `GC.GetTotalMemory` counts too much there. Whether that was all, the next run there shows. Dead code in the
  loop is listed in [planted faults](research/2026-12-24-planted-faults.md); remove it with the next measured change there.
- **Suites that say Lua 5.2:** ten of the seventeen corpus suites and 158 `[Lua52]` labels in the tests. Read the suites case by case for
  what holds in Lua 5.5 too. The benchmarks create scripts with the default version and cannot be told another.
- **Count calls and backward jumps in place of instructions?** `InterruptHandler` gets a number that is another one in register code and in stack code, so
  a budget does not mean the same after an update. Calls and turns of loops would be the same in both and in later versions. A long straight piece of
  code has neither, so each start of a function would add its length as the source gives it (statements), and steps of the library stay apart as
  now. It changes what every budget means, so it belongs in the release that makes register code the default, or nowhere.

### What Lua 5.5 mode still lacks

Each line was run against Lua 5.5.1 on 2026-12-24. Of the 32 files of [the official test
suite](../src/DevTools/Research/Lua55/official-suite.md) 15 pass, and most of the others stop at one of these. What is different on purpose
is in [lua-differences.md](lua-differences.md#lua-55-mode).

- **`<close>`:** a `__close` handler cannot yield, and a coroutine cannot close itself.
- **The debug library:** no hooks; `getinfo` without `activelines` (option `L`) and without `extraargs`: the lines of our instructions are
  not those of Lua's (`else`, `end`, an expression over several lines), and the count of a chain of `__call` would need a field in
  every frame; `getlocal` and `setlocal` list the named locals only, without Lua's `(for state)`, `(temporary)` and the varargs at negative
  numbers; level 0 of a suspended coroutine is its function, where Lua has `yield`; numbers take
  no metatable.
- **Test frameworks** ([libraries](libraries.md#lua-libraries-from-luarocks)): luaunit 3.4 and busted's core print what they print in
  Lua. Open, each a decision more than work: the words of `debug.traceback` in a Lua 5.5 script (`in upvalue 'f'` in Lua 5.4 and
  later, `in function 'f'` here; three lines of code, five tests that have the old text, and every host's log changes); `_VERSION`
  in a Lua 5.2 script (`MoonSharp 3.0.0.0`: seven tests of luaunit and one of luassert take the branch of a later Lua); the name of
  a metamethod's frame in `debug.getinfo` (`index` in Lua 5.5, nil here). busted's command line was not run: it needs
  LuaFileSystem, luasystem and lua-term, which a host would have to give as C# modules.
- **The rest:** no `io.popen`; `pairs(io)` does not list the standard streams; a file has no metatable that a script can see;
  `collectgarbage` takes the options of 5.5, but the collector is .NET's, so `"param"`, `"step"` and the generational mode change nothing; a
  code point above `10FFFF` is a syntax error.
- **Small, from the official tests**, each with its price in [the list of the
  stops](../src/DevTools/Research/Lua55/official-suite.md#what-is-behind-each-stop-and-what-a-repair-would-cost): `global _ENV = 1` is a syntax
  error ("_ENV is global when accessing variable '_ENV'") where Lua compiles it; a chain of more than 15 `__call` is not "too long" (100 are
  followed); `coroutine.resume(t)` says "coroutine expected" where Lua 5.5 says "thread expected", and a method of a file called with
  another value (`io.stdout.write(t)`) says what the method takes and not "FILE* expected"; a call follows a chain of `__call` in a Lua 5.2 script too, where
  Lua 5.2 looks once (`pcall` does as 5.2 does);
  `debug.getinfo` inside a `__close` handler after an error still sees the function that failed.
- **From the official tests, by price:** [what each of the 14 files that stop would
  need](../src/DevTools/Research/Lua55/official-suite.md#for-the-owner-what-it-would-cost), every failed check of each and not only the first.
  In the order proposed there: a metatable for files that scripts see; `string.dump` of a function with upvalues; hooks, with a plan of
  their own; then the small ones (an error in a message handler calls it again, "bad self", the `source` of a chunk of `load`).
- **Players for ARMv7:** `MOONSHARP_COMPACT_VALUES` has run on no device.

## Open: C# types and calls

- **What still allocates**, each a budget in `InteropAllocationTests`: an object from C# 56 bytes, a struct 88; by reflection a box of 24
  for each number; `x = array[i]` 24, `grid[x, y]` 80; `obj.Method` without a call 296; `params` its array. Methods with `params`, `ref`, a
  `Script` or a context, and extension methods, take the older way in the optimized modes.
- **Classes with their own `Equals`** share one hash for each type, so many of them as keys of one table are searched one by one. Their `Equals`
  may follow state that changes ([MIGRATING](MIGRATING.md#userdata-and-coroutines-no-longer-share-one-hash-code)). Structs do not any more.
- **NativeAOT:** 23 trim warnings remain ([hosting.md](hosting.md#nativeaot-and-trimming)).
- **Hardwire:** a script's write to a struct does nothing, and members that are not public are left out. It warns about both.
- **Source generator:** a `link.xml` for the members that it binds by reflection; `void` delegates that drop the result without a `DynValue`
  ([follow-ups](source-generator.md#follow-ups)). A store into a generated member takes 4 to 8% more time on .NET than it did, for 40 bytes
  less, because generated code cannot see the VM's own value type.
- **Public API before the first release** ([note](research/2026-12-24-public-api.md)): `IoModule.CloseFiles(script)` is where nobody looks for it.
- **Numbers as text** ([what is left](research/2026-12-24-number-text.md#left)): `string.format` builds in a `StringBuilder`, whose calls are 30%
  of `format('%d', i)` on Mono; `tostring(x)` is two thirds call and one third digits; `print` of one number leaves 273 bytes.

**Scripts that wait** ([await.md](await.md)): the debuggers do not show "waiting". A host function of the JSON hosts cannot return a task; a
browser's `fetch` is the obvious use. A wait makes 80 bytes, and one request kept for each coroutine would make it none. A scheduler in Lua
stands still while one of its coroutines waits; a third kind of result of `coroutine.resume` would need a decision. When a script closes a
coroutine that waits, nobody takes the result of its work.

**Scripts over many frames** ([frames.md](frames.md)): the scheduler looks at every function in every frame, and a list sorted by time can
come when a profile asks for it.

## Open: Unity and phones

What nobody has run. [PHONE.md](../src/Unity/PhoneTest/PHONE.md) has one command for each phone and eight things to try in the editor; it
answers most of this list.

- The package in an editor: import, samples, the `.lua` importer, **Compile Scripts at Build** (does the refresh inside `OnPreprocessBuild`
  reach the player of the same build, and is the source back after a build that failed), **Generate LuaCATS Definitions**, the debugger.
- Any speed on a phone since October 2026: the register engine, Lua 5.5, both settings of the incremental collector, a measurement of the
  memory limit, `routines.lua`.
- The checks for threads, which only a phone's processor can fail.
- The sample for script updates with a real server, `UnityWebRequest` and two devices.
- `Awaitable` and UniTask through the generator and by reflection, in a player. Whether IL2CPP needs the typed delegate factories from
  2022.3 on.
- Unity 7: the list in [unity7.md](unity7.md#what-only-an-editor-can-show).
- `unity.yml`: a player at High stripping, which would show that the `link.xml` of the package arrives; Unity 6000.3; bindings made by
  Hardwire; Android and iOS players; the corpus through `ScriptHost`. Its IL2CPP legs will report [the known
  failures](research/2026-12-24-il2cpp-older-unity.md#result) as failed.

## Open: hosts, browser and tools

- **JSON hosts:** no option for read-only libraries; cancelling a call from another thread; an int64 value of a Lua 5.2 context is an
  `output` error as a result; in-process builds for macOS and Windows; the bytecode run of the corpus on the browser and Java hosts; results
  per host over time.
- **Browser:** which assumption replaces the 5 s target; budgets for the desktop start from CI's own numbers; measure the download again,
  since it is from October 2026; `WasmEnableSIMD=false` when the Lua workloads change; a cached runtime for repeat visits; whether the exact
  rounding of `string.format` is worth the 25 KB of `System.Runtime.Numerics`.
- **What a debugger that looks costs**, 6 times the time ([measured](research/2026-12-24-debugger-traps.md)); at rest it costs nothing since `perf/debugger-idle`, and a breakpoint only its function since `feat/debugger-traps`. During a step and from a pause to its stop it is asked at each statement of register code since `feat/debugger-register-steps`, 3 times the time. In this order ([design](research/2026-12-24-debugger-registers.md)):
  1. Done on `feat/debugger-no-way-out`: no way out of register code for a debugger. What it leaves: stack code still differs in four kinds of stops ([research](research/2026-12-24-debugger-registers.md#step-3-as-built)), so the debugger tests run register code. With the stack engine, `ListenDebugger` for stack code, the traps of stack code (`OpCode.Trap`, `ByteCode.Traps`) and the `ByteCodeStep` actions go too.
  2. While a debugger looks, every instruction of register code goes through the checkpoint to find the next statement: a flag per instruction, or a countdown to the next statement, would take most of the 3 times away.
  3. The condition of a breakpoint costs a microsecond each time: compile it once instead of walking its tree, when somebody has a conditional breakpoint in a hot loop.
  4. A stop that suspends a script that can wait and lets the game go on, 2 to 3 weeks, after a release.
- **Debugger** ([limits](debugging.md#limits)): source maps ([#244](https://github.com/moonsharp-devs/moonsharp/issues/244)); parameters in
  their order; the frames below a coroutine; watches that call functions and read C# objects.
- **LuaCATS:** `List<string?>` with its mark inside, if somebody needs it; lua-language-server 3.19.2 once its digests have been read.
- **Luau's syntax:** an error in `a.b.c(if x then 1 else 2)` does not name `c`.
- **Idea:** save and restore the state of a `Script`. No user has asked.

## Later: scripts that a backend delivers

For app or game logic that a server sends and every client runs. The owner wanted these written down and judged none of them urgent
(2026-10-29).

1. **The same results on every host**, byte for byte. In place: number text, the order of `pairs`, `string.format`, the numbers of
   `math.random`, no culture. Left: the maths functions of each runtime, whose last bit may differ [U]. Done when a CI job runs the corpus
   and a set of maths calls on every host and compares the output.
2. **Limits and a sandbox.** In place: [safe-scripts.md](safe-scripts.md), with a test for each attack and the suite `hostile` on every
   host. Left: read-only libraries in the JSON hosts.
3. **Compiled once on the device.** In place: [`ScriptCache`](script-updates.md#compile-a-script-once-on-each-device). Left: a phone, whose flash and processor decide
   from which size it pays; the browser; and a load without the check of the code (6.5 ms of 17 for 200 KB), which needs a key made on each device
   and kept where no other app reads it ([note](research/2026-12-25-script-cache.md#decisions)).
4. **Signed bundles.** In place for Unity: the sample of [script-updates.md](script-updates.md), source with a signed manifest that names
   the app, the language and the API. Left: the same for the other hosts, and for bytecode, once it is checked. Which signature algorithms
   Unity, the browser and Java all have is not looked up [U].
5. **Finding faults on players' devices.** In place: errors that name the variable, tracebacks as in Lua. Left: the frames of a coroutine
   that died of an error (`perf/chunk-code` keeps them); the profiler ([profiling.md](profiling.md)) on IL2CPP and on a phone, where neither its
   cost nor its result is measured.
6. **Memory against Lua-CSharp.** `coroutines` and `strings` of its own suite took 4 to 15 times its bytes in October 2026
   ([numbers](research/lua-csharp-own-bench.md)). Run that suite again before choosing what to cut.

## Needs the owner

**A first release** has a page of its own with the steps: [release-readiness.md](release-readiness.md). It covers the repository settings
(private vulnerability reporting among them), the names, the phone run and NuGet.

**To do, without a decision:**

- **The phone run and the editor**, on a Mac: [PHONE.md](../src/Unity/PhoneTest/PHONE.md). `phone.py doctor` says what is missing. The delete of the
  stack engine waits for one with `refactor/one-engine` in it ([one engine](research/2026-12-25-one-engine.md#6-order)).
- **Unity secrets** for `.github/workflows/unity.yml`:
  1. Turn on two-factor sign-in of the Unity account (a Personal licence is enough) with an authenticator app, not email. Keep the setup
     key, the base32 text behind the QR code: that is `UNITY_TOTP_KEY`, not a six-digit code.
  2. Add the repository secrets `UNITY_EMAIL`, `UNITY_PASSWORD` and `UNITY_TOTP_KEY` (Settings, Secrets and variables, Actions).
  3. Start the Unity workflow by hand, or uncomment its push trigger. The three versions run one after another, about 30 to 45 minutes each.
  4. If "Activate Unity" fails with "did not return a licence": Unity's website no longer converts Personal activation files for every
     account ([game-ci#408](https://github.com/game-ci/documentation/issues/408)). Activate in Unity Hub on any machine, read the serial
     from its licence file (Linux `~/.local/share/unity3d/Unity/Unity_lic.ulf`, macOS `/Library/Application Support/Unity/Unity_lic.ulf`,
     Windows `C:\ProgramData\Unity\Unity_lic.ulf`) with this line, and add it as `UNITY_SERIAL`:

     ```text
     sed -n 's/.*DeveloperData Value="\([^"]*\)".*/\1/p' Unity_lic.ulf | base64 -d | tail -c +5
     ```
  5. Each job uploads `unity-<version>-results`, one line for each test. A red job lists the tests that failed. The input `bench` also times
     the Lua programs.
- **Renovate:** install the [GitHub app](https://github.com/apps/renovate) for this repository. It reads `.github/renovate.json`. Until then
  nothing updates the pinned actions.
- **Unity 7:** one session in its editor, for the list in [unity7.md](unity7.md#what-only-an-editor-can-show).

**To decide:**

- **A first line that says the version of a loose file**, `--!lua 5.2`? The design, not built:
  1. The line is the first of the file, after a byte order mark and a `#` line: exactly `--!lua 5.2` or `--!lua 5.5`. For any other Lua it is a comment.
  2. It refuses, it does not switch: the numbers of a `Script` belong to one version, so one file in it cannot have another.
  3. The error is a `SyntaxErrorException` (kind `syntax`) at that line: "this file is for Lua 5.2 and the script runs Lua 5.5".
  4. The check is where text becomes a chunk, so `DoString`, `require`, `load` and the JSON hosts all have it; it compares a few characters of each chunk.
  5. A file without the line loads as today. `--!lua 5.6` and `--!lua x` are errors too. `--!strict` and other `--!` lines stay comments.
  6. `Script.TryReadLanguageVersion(source, out version)` tells a host which `Script` to create for a mod.
  7. A dump keeps its own mark, and the manifest its line: a file in a download that says something else is refused by 2.
  8. Cost: half a day with tests and the LuaCATS and Luau sides [U].
  9. Can it wait? Yes: until then the line is a comment, so a later version adds a refusal only for files that carry it. What cannot be repaired later is a mod of today without a line.
  10. Until it does something, the documentation for users does not name it.
- **Fourteen names to take out of the promise or to change now** ([list](research/2026-12-24-promised-api-regrets.md), the most urgent first).
  The first four are new since MoonSharp 2.0.0 and are free to change only until the first release.
- **Bytecode from scripts:** `BinaryChunks` starts as `FromScriptLoader`: a text is source, and `load(string.dump(f))` returns nil unless the
  host sets `Allowed` ([MIGRATING](MIGRATING.md#a-text-is-never-bytecode-unless-the-host-says-so)). Keep that, or `Allowed` as in Lua? It is the one
  commit `3592a800`, and it cannot change after a release.
- **Decisions on Lua 5.5 that were taken without the owner**, to confirm or change
  ([list](research/2026-12-24-lua-5.5.md#decisions-taken-without-the-owner)): 5.5 and not 5.4; no `|x| expr`; a `ulong` above
  `long.MaxValue` becomes a float; `ToObject()` of an integer gives a `long`; no `int64` module; after a stop by the host no `__close`
  written in Lua runs.
- **Overloads and members** ([questions 2 to 10 and 13 to 15](research/2026-12-23-clr-interop-hunt.md#owner-questions)): with equal scores
  the alphabet decides (`F(object)` before `F(string)`), and some smaller ones.
- **Luau's library** for scripts that use its syntax: about 20 small functions such as `string.split`, `table.clear` and `math.clamp`, 4 to
  8 KB, behind a flag of their own?
- **`string.format("%c", n)`** gives the UTF-16 character for 256 to 65535, Lua the low byte. Keep it, as `string.char`?
- **.NET, first hour** ([left](research/2026-12-24-first-hour.md#left-by-how-many-users-it-stops)): should `require` find `?.lua` in a new
  project, and should `UserData.Create` throw for a type that is not registered?
- **Unity 7:** should the package dispose debug servers by itself when a play session starts or code unloads? Should `UserData` get a call
  that forgets the types of an assembly?
- **What to delete:** Hardwire, old folders ([review](research/2026-12-24-independent-review.md)).
- **How Unity users get the package after a release.** From 6.7 on Unity blocks unsigned tarballs and registry packages by default, and a
  signature of ours would not help. A git URL and a folder in `Packages` are not in the list of what it checks
  ([note](research/2026-12-24-first-phone-build.md)).
- **Approval** before any pull request to the original project.
