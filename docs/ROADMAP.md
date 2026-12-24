# Roadmap

This fork is a Lua engine in pure C#: Lua 5.5 by default, Lua 5.2 by choice. It keeps MoonSharp's API, its access to C# types and its
debugger. It runs in Unity (Mono and IL2CPP, the main market is phones), on .NET, in browsers and on the JVM.

This page has the decisions with their reasons, what is open, and ideas. What is done is in [CHANGELOG.md](../CHANGELOG.md), what a script
or a host notices of it in [MIGRATING.md](MIGRATING.md), and what was measured in [research/](research/README.md). What is planned or put
off is written here, so that nothing lives only in a chat or a pull request.

1. [Decisions](#decisions)
2. [Where it runs](#where-it-runs)
3. [Size tracking](#size-tracking)
4. [On branches, not merged](#on-branches-not-merged)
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
| 2026-12-24 | Lua 5.5 is the default, Lua 5.2 is one setting. This replaces "64-bit integers are a library type" of 2026-10-28; that type stays for Lua 5.2 scripts ([int64.md](int64.md)). | A 5.2 script pays almost nothing for it, and a new script gets integers ([lua-5.5](research/2026-12-24-lua-5.5.md)). |
| 2026-10-29 | A value takes 24 bytes in a table. A 16-byte value is not tried yet. | Tables of fractions, strings and tables shrank by a third, tables of small integers grew to 1.9 times. The smaller value costs a type test at every read ([row A](research/2026-12-24-next-engine-verdict.md)). |
| 2026-10-28 | Modernise MoonSharp in place, one measured step at a time, and do not start again from Lua-CSharp. | Lua-CSharp cannot call C# types that you do not own, and had no debugger and no synchronous coroutines. |
| standing | Safe C# only, no `unsafe` and no `Unsafe`. Public Unity mechanisms only. | A bug must stay an exception and not become memory corruption. The `Unsafe` package also fails to load in some Unity 6 setups ([Lua-CSharp#337](https://github.com/nuskey8/Lua-CSharp/issues/337)). |

### The language and its library

| Date | Decision | Reason |
|---|---|---|
| 2026-12-22 | Error positions keep MoonSharp's format, `script:(3,5-9): message`. `ScriptOptions.UseLuaErrorLocations` gives Lua's, `script:3: message`. | Hosts read the format, and the columns help. |
| 2026-12-22 | A number prints enough digits to read it back, also in Lua 5.2, which prints 14. In a Lua 5.2 script `string.char` takes codes above 255. | Lua 5.5 and Luau print them too; strings are UTF-16. |
| 2026-10-28 | Where MoonSharp differed from Lua without a reason, it follows Lua, also when that breaks a script. Each change is in MIGRATING.md. | Breaking changes are allowed when they buy speed or correctness. |
| 2026-10-28 | `pairs` goes in the order in which keys were added. | It costs 0.7% ([measured](research/table-order.md)), and JSON keeps its order from run to run. |
| 2026-10-28 | `sin`, `cos`, `exp`, `log`, `pow` and `^` use the platform's maths library, so their last bit may differ between platforms. | `+ - * /`, `sqrt` and `floor` are exact everywhere. Nobody has met a problem that a library of our own would solve. |
| 2026-10-28 | Functions that the VM calls without a frame may be missing in a traceback while they run, and closures without captured variables may be one object. | Each buys speed and changes no result. |

### C# and scripts

| Date | Decision | Reason |
|---|---|---|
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
| Unity 2021.3, 2022.3 and 6, IL2CPP | A benchmark ran in an Android player in October 2026 ([comparison](comparison-xlua-ng.md)). **Neither the tests nor today's engine have run in a player or an editor.** Without the engine, on Linux x64, the suite runs as IL2CPP code of 2021.3, 2022.3 and 6000.0, with register code and both versions of Lua: about 2,260 tests pass and 2 to 4 fail, for reasons outside the library ([numbers](research/2026-12-24-incremental-collector.md#result), [reasons](research/2026-12-24-il2cpp-older-unity.md#result)). On emulated ARM64 6 of 2,007 failed, before the register engine ([ARM64](research/2026-12-24-il2cpp-arm64.md)) |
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

The sections of a DLL are padded to 512 bytes, so the size moves in such steps. Two builds of one source are the same byte for byte.
`size.sh` turns off the version stamp and maps the paths of the sources, because both change the bytes.

The DLL had 371,712 bytes at the fork point, 452,608 when the phone was measured in October 2026, and has 762,880 now.

Open:

- An Android ARM64 build of the size probe, and an iOS one. Android needs a second editor image of 7 GB, so a workflow that is started by
  hand for one Unity version is the cheap way; iOS needs a Mac with Xcode.
- A baseline for the NativeAOT number, once CI gives the same number as a local build.

## On branches, not merged

As of 2026-12-24, 22:20 UTC. The branch has the documents.

| Branch | What it brings |
|---|---|
| `feat/register-vm-dumps` | Register code in bytecode, so that a compiled script runs on the fast engine. Item 1 of the next part |
| `feat/checked-bytecode` | The code of a dump is checked when it is loaded |
| `perf/chunk-code` | A chunk is freed with its last function |
| `feat/weak-tables` | `__mode`, on top of `perf/chunk-code` |
| `perf/load-speed` | A load of source makes 18% less garbage on Mono |
| `docs/register-objects-il2cpp` | Members of C# objects without a detour in register code |
| `research/typescript-to-lua`, `feat/typescript-definitions` | A trial of TypeScript by way of TypeScriptToLua, and declarations for it. Not merged; it answers the trial that was planned on 2026-10-28 |

## Next: the engine

The plan is [the verdict](research/2026-12-24-next-engine-verdict.md#3-one-plan) on three studies. It has for each item what a player gets,
the days, the risk, and the cheapest experiment that could stop it.

1. **Register code in dumps, checked at load.** Until then a script that arrives as bytecode runs on the stack engine, and a game that
   compiles its scripts in the build loses the speed ([game-start.md](game-start.md#what-must-match)).
2. **Register against stack engine on real ARM64 processors**, with `arm64.yml`. One run on Linux exists
   ([numbers](../tools/arm64/results/2026-12-24-register-vm-linux.md)).
3. **One unit for limits**: counted for each block and weighted, so that a budget means the same in both engines and in later versions.
4. **The call from register code into C#** without the way through the stack engine.
5. **Lua calls**: a short case for a fixed number of arguments.
6. **Known floats and integers**: instructions that do not test the type again.

Not done, with the reasons there: C# from Lua in the build, a value of 16 bytes, a heap of our own, lists of numbers as `double[]`, fused
pairs, Lua functions inlined into Lua functions.

### Smaller costs that are known

Measured before the register engine unless a line says otherwise. Bytes are for 64-bit .NET.

- **A call from C#**: a function that ends without `return` takes the general way out, 70 instructions on IL2CPP, and `Update` and `OnClick`
  end like that ([what is left](research/2026-12-24-host-calls.md#what-is-left)).
- **Several results** into globals, fields, upvalues or C# make a tuple: 160 bytes for two.
- **`pcall` of a value with `__call`, and `xpcall` without a function as its handler** take the long way through the library.
- **Library functions** make a `DynValue` for each string, table or large number that they take: 40 of the 72 bytes of
  `string.upper('abc')`. `gsub` with a C# function, or with more than four captures, makes one for each capture.
- **A new closure** takes 152 bytes.
- **`pairs` and `ipairs` of a table with a metatable** make 128 to 168 bytes a loop, as does a host function that returns the three values
  of a loop as a tuple.
- **`rawget` and `rawset`** take 1.2% more instructions since they count their key for the time limit; most of it is not explained.
- **`a .. b .. c`** joins two strings at a time, so a long chain copies its text again and again. Lua joins them in one step
  ([algorithms](research/2026-12-24-algorithms.md)).
- **Inline caches**: a site that once met an `__index` function stops caching for good. Members of C# objects have no cache. Two to four
  entries for each site were measured and dropped ([note](research/2026-12-22-constants-and-method-caches.md)).
- **Lua 5.5 against 5.2**: `string.format("%02d:%02d")` takes 1.14 of the instructions; `string.rep`, `table.unpack`, `assert` and
  `table.remove` 1.06 to 1.07.
- **Loading**: each name is hashed again for every block around it, 5% of a load on Mono ([parser](research/2026-12-24-parser.md#left)).
- **Fusion of the stack code** gets no more work (upvalue operands, `repeat ... until`), because only functions without register code run
  it.
- **Collections**: the buckets of a table inside its entries make tables 11 to 14% smaller; positions as numbers take a quarter off the
  scripts' part of a collection, but the debugger must keep breakpoints by position
  ([note](research/2026-12-24-collection-length.md#three-proposals)).

### Tables

- The array part never shrinks: an array of a million elements that is emptied keeps 28 MB until the script takes a new table. Shrinking
  where Lua does was tried, and a table with one named field then grew and shrank in every cycle.
- An array with a named field allocates when it is emptied and filled again: 61 KB in a cycle of 1,000 elements.
- Integer keys that arrive from high to low, or in any order, stay in the hash part. Moving them would keep an entry of 60 bytes for the
  order.

## Open: correctness and safety

- **A damaged dump can end the process.** MoonSharp does not check bytecode. Until `feat/checked-bytecode` is merged, a host refuses it with
  `ScriptOptions.BinaryChunks` ([safe-scripts.md](safe-scripts.md)).
- **A `Script` keeps every chunk that it compiles**, about 50 KB for a module of 1.4 KB, so a `Script` that compiles in a loop grows without
  end ([measured](research/2026-12-23-chunk-memory.md)). The fix is `perf/chunk-code`.
- **Small stacks on IL2CPP.** Only the count of 200 levels protects a thread there. 200 levels need up to 637 KB on x64 and 705 KB on ARM64
  ([measured](research/2026-12-24-il2cpp-arm64.md#native-stack), before the register engine). Lower the count there, or tell hosts the size
  that a thread needs.
- **Memory limit:** `Table.CollectDeadKeys()` can raise "not enough memory", because it counts the new array before the old one is gone.
  `dynamic.prepare` counts about three times what it takes.
- **Time limit:** the time in a function of the host is seen only at the next check after it returns. The length of a table without an owner
  (`new Table(null)`) is searched without asking the interrupt handler: 3.9 s for a million keys and a script that wants it so. The VM and
  the library could pass their script to the search. A lookup through a chain of `__index` tables counts a long key once and hashes it in
  each table.
- **Threads:** two threads that load into one `Script` at the same time are not refused. Reading `Table.Length` writes the length that it
  found, so two readers on an ARM64 processor could get a shorter one once; finding it when `ReadOnly` is set would end that.
  `Script.WarmUp` cannot reach the generic conversions of a game's own types
  ([left](research/2026-12-24-arm64-publication.md#what-is-left)).
- **JSON hosts:** a script can still decide through `package.preload`, `package.searchers` and a global what a later `load` of the same
  context gets. One context for one stranger, or a `load` that does not ask `package` ([not fixed](research/2026-12-24-host-attack.md)).
- **Error texts:** at `a .. .. b` the lexer says `near '.'`, Lua `near '..'`. A cyclic `require` reports its stack overflow at the module or
  inside `require`, Lua at the call. `debug.traceback` and `debug.getinfo` list a function that ended in a tail call, whose frame the VM
  keeps.
- **Libraries:** 28 from LuaRocks ran against real Lua ([libraries.md](libraries.md)). Not tried: those with C parts, and four without a
  source rock (lume, moses, luafun, tween). The run is not in CI, because it downloads from luarocks.org and lua.org.
- **Tests:** run the official suite of Lua 5.2 in CI, with `suite/workarounds.txt` shrinking. Nothing measures that a coroutine with
  `AutoYieldCounter` gives the fast path back. After one failed assertion, `TestRunner` repeats its message in every later failure.
  `QueueOverGrowingIntegerKeysStaysSmall` failed as NativeAOT code on ARM64 macOS; its next run there prints the number. Dead code in the
  loop is listed in [planted faults](research/2026-12-24-planted-faults.md); remove it with the next measured change there.
- **Suites that say Lua 5.2:** ten of the seventeen corpus suites and 158 `[Lua52]` labels in the tests. Read the suites case by case for
  what holds in Lua 5.5 too. The benchmarks create scripts with the default version and cannot be told another.

### What Lua 5.5 mode still lacks

Each line was run against Lua 5.5.1 on 2026-12-24. Of the 32 files of [the official test
suite](../src/DevTools/Research/Lua55/official-suite.md) 12 pass, and most of the others stop at one of these. What is different on purpose
is in [lua-differences.md](lua-differences.md#lua-55-mode).

- **`<close>`:** a `__close` handler cannot yield, and a coroutine cannot close itself.
- **The debug library:** no hooks, no `getlocal` and `setlocal`; `getinfo` without the options `r` and `L`, without `extraargs`;
  `istailcall` is false after an ordinary tail call; level 0 of a suspended coroutine is its function, where Lua has `yield`; numbers take
  no metatable.
- **The rest:** no `io.popen`; `pairs(io)` does not list the standard streams; a file has no metatable that a script can see;
  `collectgarbage` takes the options of 5.5, but the collector is .NET's, so `"param"`, `"step"` and the generational mode change nothing; a
  code point above `10FFFF` is a syntax error.
- **Players for ARMv7:** `MOONSHARP_COMPACT_VALUES` has run on no device.

## Open: C# types and calls

- **What still allocates**, each a budget in `InteropAllocationTests`: an object from C# 56 bytes, a struct 88; by reflection a box of 24
  for each number; `x = array[i]` 24, `grid[x, y]` 80; `obj.Method` without a call 296; `params` its array. Methods with `params`, `ref`, a
  `Script` or a context, and extension methods, take the older way in the optimized modes.
- **Values of a type with its own `Equals`**, every struct among them, share one hash for each type, so many of them as keys of one table
  are searched one by one. Their `Equals` may follow state that changes
  ([MIGRATING](MIGRATING.md#userdata-and-coroutines-no-longer-share-one-hash-code)).
- **NativeAOT, and IL2CPP before Unity 2022.1:** a table that becomes a `List<T>` or `Dictionary<K,V>` of a value type that the app never
  uses itself has no native code. 23 trim warnings remain ([hosting.md](hosting.md#nativeaot-and-trimming)).
- **While a debugger is attached** its table of coroutines grows on Mono and IL2CPP with every coroutine that ever ran.
- **Hardwire:** a script's write to a struct does nothing, and members that are not public are left out. It warns about both.
- **Typed calls** are on `Closure` only; `Script.Call<TResult>` for a value that may be a C# function or have `__call` is missing.
- **Error texts:** an argument that does not fit names its parameter, not the method, because the conversion does not know it.
- **Source generator:** a `link.xml` for the members that it binds by reflection; `void` delegates that drop the result without a `DynValue`
  ([follow-ups](source-generator.md#follow-ups)). A store into a generated member takes 4 to 8% more time on .NET than it did, for 40 bytes
  less, because generated code cannot see the VM's own value type.
- **Public API before the first release** ([note](research/2026-12-24-public-api.md)): the remote debugger shows its web server;
  `IoModule.CloseFiles(script)` is where nobody looks for it.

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
- The debugger's `link.xml` keeps the debug server in every player of a project that has its package (75 KB of IL), also when no code uses
  it. An entry for each message type that applies only when the type is used would end that.

## Open: hosts, browser and tools

- **JSON hosts:** no option for read-only libraries; cancelling a call from another thread; an int64 value of a Lua 5.2 context is an
  `output` error as a result; in-process builds for macOS and Windows; the bytecode run of the corpus on the browser and Java hosts; results
  per host over time.
- **Browser:** which assumption replaces the 5 s target; budgets for the desktop start from CI's own numbers; measure the download again,
  since it is from October 2026; `WasmEnableSIMD=false` when the Lua workloads change; a cached runtime for repeat visits; whether the exact
  rounding of `string.format` is worth the 25 KB of `System.Runtime.Numerics`.
- **What an attached debugger costs**, 6 to 12 times the time ([measured](research/2026-12-24-debugger-traps.md)), in this order:
  1. A local in place of the array that the loop makes for each instruction: 4.6 times in place of 9.5. The note
     says that this is done on `perf/debugger-no-copy`; no such branch is on GitHub.
  2. Do not look at each instruction while there is no breakpoint, no step and no pause. A day, and a development build with the server in
     it runs as without.
  3. Breakpoints as traps in the code, 2 to 5 days, when a game is too slow to debug with a breakpoint set.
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
3. **Signed bundles.** In place for Unity: the sample of [script-updates.md](script-updates.md), source with a signed manifest that names
   the app, the language and the API. Left: the same for the other hosts, and for bytecode, once it is checked. Which signature algorithms
   Unity, the browser and Java all have is not looked up [U].
4. **Finding faults on players' devices.** In place: errors that name the variable, tracebacks as in Lua. Left: the frames of a coroutine
   that died of an error (`perf/chunk-code` keeps them), and a profiler that says the time of each Lua function and is cheap enough for a
   development build.
5. **Memory against Lua-CSharp.** `coroutines` and `strings` of its own suite took 4 to 15 times its bytes in October 2026
   ([numbers](research/lua-csharp-own-bench.md)). Run that suite again before choosing what to cut.

## Needs the owner

**A first release** has a page of its own with the steps: [release-readiness.md](release-readiness.md). It covers the repository settings
(private vulnerability reporting among them), the names, the phone run and NuGet.

**To do, without a decision:**

- **The phone run and the editor**, on a Mac: [PHONE.md](../src/Unity/PhoneTest/PHONE.md). `phone.py doctor` says what is missing.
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

- **What `new Script()` contains on .NET**: files and processes are in `Preset_Default`. A named safe preset beside it, or another default?
  Unity leaves them out already ([verdict, part 4](research/2026-12-24-next-engine-verdict.md)).
- **Bytecode from scripts:** `BinaryChunks` starts as `Allowed`. Should it start as `FromScriptLoader`, or stay once dumps are checked?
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
- **What to delete:** the remote debugger, Hardwire, old folders ([review](research/2026-12-24-independent-review.md)).
- **How Unity users get the package after a release.** From 6.7 on Unity blocks unsigned tarballs and registry packages by default, and a
  signature of ours would not help. A git URL and a folder in `Packages` are not in the list of what it checks
  ([note](research/2026-12-24-first-phone-build.md)).
- **Approval** before any pull request to the original project.
