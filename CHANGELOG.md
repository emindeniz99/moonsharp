# Changelog

Notable changes of this fork, newest first, in the format of
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/). The fork has no release
yet; the "Unreleased" section covers everything since the fork point, upstream
commit `fbd0367` (2026-10-14, after MoonSharp `v3.0.0-beta.1`).

Each change that a script or a host can observe, with what it was before and who
is affected, is in [docs/MIGRATING.md](docs/MIGRATING.md), with an index by topic. The
measurements behind the performance work are in [docs/research](docs/research/README.md).

## Unreleased

### Before you move from MoonSharp 2.0 or 3.0 beta

Scripts and C# mostly run as they are: the namespace, the API and the assembly name are the same. One line comes before
everything else: a new `Script` runs **Lua 5.5**, so set `Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52` once
to keep scripts as they ran, or read [docs/lua-5.2-to-5.5.md](docs/lua-5.2-to-5.5.md) and move them. Then check these
eleven; [docs/MIGRATING.md](docs/MIGRATING.md) has each change with the old and the new behaviour. [docs/upgrading.md](docs/upgrading.md)
is the list that came from doing it: a host and the tutorials of 2.0.0 on this package, with the text of each error.

1. **Remove the other MoonSharp** from the project (the Asset Store's, a DLL, a package). Two assemblies of one name do not
   load together.
2. **Unity 2021.3** is the oldest that works.
3. **`math.random` gives other numbers for a seed** than before. A level or a loot table made from a stored seed changes.
4. **Error texts are Lua's** and name the variable: "attempt to index field 'x' (a nil value)" in a Lua 5.2 script, "attempt to index a nil
   value (field 'x')" in a Lua 5.5 script. Code that searches in `Message` needs a look.
5. **`string.sub` needs its start index, `%` with a negative divisor and `and`/`or` with several results** follow Lua 5.2
   now, as many library functions do in rare cases.
6. **Values that the VM gives to C# are read-only.** `DynValue.Assign` on one of them, or on what `Closure.GetUpvalue`
   returns, does not work any more. Set the table field, or use `Closure.SetUpvalue`.
7. **Overloads: a fraction picks `double` or `float`**, not `int`, and an exact type wins over a custom converter. Check
   overloaded methods that scripts call with numbers.
8. **A number for a `char` parameter is refused**; it arrived as the first digit.
9. **`os.time(table)` reads local time**, as Lua does. It read UTC.
10. **Two threads in one `Script`** are refused more reliably. Give each thread its own.
11. **`new Script()` has no `io`, `os.exit`, `os.getenv` and the like on .NET**, as in Unity. A script that uses them gets an error that names the
    remedy: `new Script(CoreModules.Preset_Default)`.

Compile bytecode (`Script.Dump`) again: a dump loads only in the version that wrote it, and a dump of today keeps the positions of errors.
Load it with `DoFile`, `DoStream` or `require`: `load` and `DoString` take source only, unless
`Options.BinaryChunks` is `Allowed`.

### Added

- `ScriptCache` keeps the bytecode of scripts that come as text, from a server for example, on the device: later starts load 200 KB of scripts in 0.6 of the
  time. One line turns it on; a missing, old or damaged entry is compiled again, silently
  ([docs/script-updates.md](docs/script-updates.md#compile-a-script-once-on-each-device)).
- Unity: **Compile Scripts at Build** loads the bytecode that it compiled, with the check that a player runs, and stops the build with the
  file and the message when a player would refuse it ([docs/game-start.md](docs/game-start.md#compile-the-scripts-when-you-build)).
- `Script.CreateSandboxed()` makes a script for code you do not trust in one line: no files, no `load`, no bytecode, read-only libraries, no
  files for `require`, 100 ms for each call and 16 MB, each limit by name ([docs/safe-scripts.md](docs/safe-scripts.md)).
- `moonsharp-luacats --reach reach.txt` and **MoonSharp > List What Scripts Reach** in Unity write one sorted line for everything that a script can call,
  with the members marked that take a `Type` or a name as text, are static, come from the engine or return `object`; `--check` fails when it changed
  ([docs/registration.md](docs/registration.md#a-list-of-what-a-script-can-reach)).
- `Script.TimeLimitMs` stops a call, or the compiling of a text, that takes too long, without an `InterruptHandler` of your own and a clock to set before each call.
- `Script.LoadVerifiedDump(stream)` loads bytecode without the check of its code, for bytes that the host has verified itself (a signature,
  a hash from a signed manifest): 6.6 ms instead of 12.5 for 500 KB of dumps. Every other load checks a dump, and nothing a script calls
  reaches this one. [docs/script-updates.md](docs/script-updates.md#limits) has the order: signature, hash, load.
- Errors as data: an exception of a script says its kind, its place with columns, the variable it blames and the calls as a list, on every way
  out of the library, the JSON hosts included ([docs/features.md](docs/features.md#errors-as-data)). The texts may change, these fields may not.
- A changed script goes on in the running game: with `Options.HotReload`, `script.Reload("enemy.lua")` changes functions wherever they are held and keeps variables, tables and
  coroutines; after an error the old text goes on. In the Unity editor a `.lua` file saved in Play mode does it by itself ([docs/script-reload.md](docs/script-reload.md)).
- `ScriptProfiler` says which Lua and C# functions of a script cost the time, for 0 to 5% more time in most game programs while it is on; a Unity sample writes the
  ten most expensive ones to the Console ([docs/profiling.md](docs/profiling.md)).
- Unity: release builds have no debug server, without work for you; `MOONSHARP_DEBUG_SERVER` brings it back
  ([docs/debugging.md](docs/debugging.md#in-unity), with a component for Unity). A trimmed .NET program loses it when nothing uses it.
- A list of the types whose API stays for a major version ([docs/features.md](docs/features.md#which-api-stays)). The other public types may change.
- Lua 5.5 scripts: `string.byte` gives the UTF-16 unit above 255 too, and `string.char` takes it. Lua 5.2 scripts keep 63.
- Lua 5.5 scripts: `string.unpack` and a binary file refuse a character above 255; they took its low byte.
- `tostring({})` and `%p` count the objects of each script from 1, when they are first shown: two equal runs print the same.
- Unity: **MoonSharp > Compile Scripts at Build** puts bytecode in place of the source of every `.lua` file into a player, without code of
  yours and without files in the project. Off until you turn it on ([docs/game-start.md](docs/game-start.md)).
- A script waits for C# work ([docs/await.md](docs/await.md)): a call of a registered method, a delegate or a generated
  binding that returns a `Task`, a `Task<T>`, a `ValueTask`, Unity's `Awaitable`, UniTask or anything else with `GetAwaiter`
  stops the script in that line, without blocking and without a thread, and goes on with the result; the task's exception is
  a script error there, which `pcall` catches. A callback writes `return context.Await(task)`. The host runs such a script
  with `DoStringAsync` or `CallAsync`, now with a `CancellationToken`, or resumes a coroutine itself (`Coroutine.Awaited`,
  `Coroutine.Abandon`). No garbage for a task that is done already, 80 bytes for a wait. A `<close>` variable of Lua 5.5
  stays open across a wait; a cancel closes those whose `__close` is a C# function. Not run in Unity yet.
- Lua 5.5, and it is what a new `Script` runs; Lua 5.2 is a choice per script (`new Script(modules, LuaVersion.Lua52)`)
  or for all of them (`Script.DefaultOptions.LanguageVersion`). [docs/lua-5.2-to-5.5.md](docs/lua-5.2-to-5.5.md) says
  what an old script and a C# host see. In it: 64-bit integers as a number subtype (`DynValue.IsInteger`, `Integer`,
  `NewInteger`), the operators `//`, `&`, `|`, `~`, `<<`, `>>`, the integer `for` loop, table keys and the
  library of Lua 5.5 (`utf8`, `string.pack`, `table.move`, `warn` with `ScriptOptions.WarningHandler`, integers
  in every result that is a count or a position), `<const>`, `<close>` with `__close` and `coroutine.close`,
  read-only loop variables, `global` declarations and named varargs (`function f(...t)`), checked against Lua 5.5.1
  and its official test suite (the list per file is in `src/DevTools/Research/Lua55/official-suite.md`). The
  hosts and the command line tools take the version (`"lua": "5.5"` for a context, `moonsharp --lua 5.5`,
  `moonsharp-host run --lua 5.5`), a compiled chunk names the version it was compiled for and the other
  version refuses it. A Lua 5.2 script behaves as before; the hosting contract creates Lua 5.5 contexts too unless asked for 5.2
  ([docs/research/2026-12-24-lua-5.5.md](docs/research/2026-12-24-lua-5.5.md)).
- Integers between C# and Lua 5.5 scripts: `sbyte` to `long` arrive as integers and come back exactly, a number that the C# type does not
  hold is a script error that names the parameter, and `DynValue.NewNumber(int)` and `NewNumber(long)` make integers, which a Lua 5.2 script
  gets as the number it always had. `ScriptExecutionContext.Return(long)` and `CallbackArguments.TryGetInteger`.
- Weak tables: `__mode` works. Entries whose key or value nothing else holds go when a script calls `collectgarbage()` or the game calls
  `Script.CollectWeakTablesBlocking()`, best at a change of level ([docs/hosting.md](docs/hosting.md#weak-tables)). Tables without `__mode` cost nothing more.
- Typed Lua in Unity: **MoonSharp > Generate LuaCATS Definitions** writes what your scripts can use for lua-language-server, for completion
  and a check of all scripts ([docs/luacats.md](docs/luacats.md#in-unity)). Global functions made from delegates have their types now, and
  `string?` of C# is `string?` in Lua.
- The tools follow the version of the script: LuaCATS definitions with `integer` and the library of Lua 5.5, `5` and `5.0` apart in the
  debuggers, watches and conditions with `//` and the bitwise operators, and a shell that names its version and prints as `print` does.
- Hosting ([docs/hosting.md](docs/hosting.md)): a JSON host contract with a .NET
  CLI worker, a browser package (.NET WebAssembly, TypeScript API, Web Worker) in
  an interpreter build and an AOT build, a Java client with a worker process and
  in-process CoreCLR and NativeAOT backends, per-call instruction and time limits,
  and `moonsharp-host compile` for bytecode with source locations.
- A conformance corpus in `src/Hosting/fixtures` that every host runs: .NET from
  source, from bytecode and under a decimal-comma culture, Chromium, Firefox,
  WebKit and the three Java transports, each against its own known-failures file.
- Exact 64-bit integers as opt-in `int64` and `uint64` modules, CLR `long` and
  `ulong` in both directions, and exact JSON on request
  ([docs/int64.md](docs/int64.md)).
- A Roslyn source generator that writes userdata descriptors at compile time,
  shipped in the Unity and the NuGet package ([docs/source-generator.md](docs/source-generator.md)).
- The Unity package imports `.lua` files as `TextAsset`s, so scripts need no `.txt`
  extension. `MOONSHARP_NO_LUA_IMPORTER` turns it off, for projects with another
  importer for `.lua` ([docs/unity-setup.md](docs/unity-setup.md#lua-files-as-assets)). Not run in a Unity
  editor yet, only against a stub of Unity's API.
- The source generator gives one warning (MSUD003) for a type of another assembly, such as `Vector3`, whose members it cannot
  all bind, in place of one for each member (MSUD001) with advice that only the author of the type can follow.
- In Unity, a development build with IL2CPP, and play mode of a project that builds with IL2CPP, write one warning to the
  Console for the first type that scripts reach through reflection: generated bindings are about three
  times faster there, up to five. `MOONSHARP_NO_REFLECTION_WARNING` turns it off.
- Seven samples in the Unity package, imported from the Package Manager window: a first script, game rules in Lua that
  change while the game plays, scripts from players with limits, a script that waits for C# while it loads,
  functions of a script that run over many frames, what each function costs, and new scripts for an app in the store, signed with one of two keys, never a part of a
  version, and back to the last one that works ([docs/script-updates.md](docs/script-updates.md)). Their source is in
  [src/Unity/Samples](src/Unity/Samples). Not run in a Unity editor yet.
- Scripts over many frames ([docs/frames.md](docs/frames.md)): `routines.lua` of the new sample is a scheduler in Lua with
  `routines.start(f, owner)`, `wait(seconds)`, `wait_until(condition)` and `routines.stop(owner)`, called once in a frame.
  No garbage in a frame, and none for a start after a function has ended. A wait outside of such a function, and a value
  where `wait_until` or `routines.start` need a function, are errors in the line of the game's script.
- A new engine runs scripts as register code: game programs take about 0.6 of the time as IL2CPP code
  ([docs/register-code.md](docs/register-code.md)). A load takes half the time that it took with the stack code of before beside it, and code and
  bytecode half the room. Compile stored bytecode again: that of before is refused. **The stack engine is gone**, which makes the download of a game
  about 90 KB smaller; `ScriptOptions.RegisterVm = false` is an error that says so
  ([MIGRATING](docs/MIGRATING.md#the-stack-engine-is-gone)).
- In a Lua 5.5 script a float and an integer together are nearly as fast as two of one kind: `hp > 0` with a float in `hp` took nine
  times the instructions. So are loops with a step other than 1.
- Typed calls from C# to Lua (`Closure.Call<T1..T4, TResult>`) and Lua functions
  converted to delegates (`Closure.ToDelegate`), without boxing.
- `Closure.SetUpvalue`, and `CallbackArguments` readers (`TypeAt`, `NumberAt`)
  with `ScriptExecutionContext.Return` so a C# function can read arguments and
  return values without a `DynValue`.
- `moonsharp script.lua a b` gives a script its arguments, in `...` and `arg` as `lua` does.
- `moonsharp` and `moonsharp-host run` take `--memory-limit`, `--time-limit` and `--instruction-limit`. The
  worker, the browser and the command line refuse an option they do not know; a misspelled
  limit used to be no limit ([docs/MIGRATING.md](docs/MIGRATING.md)).
- The errors a new user meets first say what to do: a type that is not registered, a missing
  argument, an async function, `require` without a path, a second thread. The stack
  trace of an error starts with the calls of the script, so an error that nothing catches shows its line, also in
  Unity's console. An exception of a C# function has them in its `Data`.
- `InterpreterException.ErrorValue`: the value a script raised with `error`, as
  `pcall` returns it.
- Read-only tables: `Table.ReadOnly`, and `Script.MakeLibrariesReadOnly()`, after
  which a script cannot replace `string.format` or any other library function
  for the scripts that run after it
  ([docs/hosting.md](docs/hosting.md#read-only-libraries)).
- A memory limit per `Script`: `Script.MemoryLimit` raises "not enough memory" in a
  script whose tables, strings, functions and coroutines take more, and does not
  count garbage. `Script.MeasureMemory()` says how much a script holds
  ([docs/hosting.md](docs/hosting.md#memory-limit)). Every host of the JSON contract
  takes it as `memoryLimit` when it creates a context.
- Luau's syntax as an option, `ScriptOptions.LuauFeatures`, off by default: `+=` and the
  like, `continue`, `` `{x}` ``, if expressions, `//`, `0b1010`, `1_000`, `for k, v in t do` with
  `__iter`, and type annotations, which are read and ignored. `moonsharp --luau` on the command
  line and `luau: true` for a context in the .NET, browser and Java hosts. Ported from
  the original project's `luau` branch by Max Hayman
  ([docs/lua-differences.md](docs/lua-differences.md#luaus-syntax-as-an-option)).
- [docs/safe-scripts.md](docs/safe-scripts.md): the settings for scripts that a host
  does not trust, a table of attacks with the test for each, and what is not protected.
- LuaCATS definitions generated from a configured `Script`
  (`moonsharp-luacats`), and documented explicit type registration
  ([docs/luacats.md](docs/luacats.md), [docs/registration.md](docs/registration.md)).
- `package.preload`, `package.path`, `package.searchers`, `package.searchpath`,
  `package.cpath` and `package.loadlib` as in Lua 5.2; `loadstring`,
  `table.maxn` and `math.log10`; `collectgarbage` with Lua 5.2's options.
- `debug.getinfo` as in Lua 5.2, without `activelines`; like the rest of the
  `debug` module, only in `Preset_Complete`.
- The debug server (`MoonSharp.VsCodeDebugger`) has breakpoint conditions, hit
  counts and log points, breakpoints in files that are not loaded yet, changing
  variables, exception filters, `stopOnEntry`, and one thread per attached script
  ([docs/debugging.md](docs/debugging.md)). `DebugService` has what it needs for
  that: `GetBreakpointLines`, `BreakpointFilter`, `GetLocals`, `GetUpvalues`,
  `SetVariable` and `IsErrorCaught`.
- Benchmarks in `src/DevTools/Benchmarks` (lifecycle, A/B comparison of two
  builds, workloads shared with native Lua) and size tracking in `tools/size`.
- CI for NativeAOT, the hosts and the corpus, LuaCATS, and a Unity editor and
  IL2CPP matrix for 2021.3, 2022.3 and 6000.0 (waiting for the Unity secrets).

- `Script.CheckString` and `Script.CheckStream` compile a chunk and keep nothing of it, for hosts that check
  scripts before they store them. `InterpreterException.ChunkName` and `Line` give the position of an error
  without reading its message.

### Changed

- `Script.RecycleCoroutine` and `CoroutineType.Recycled`, new since MoonSharp 2.0.0, are obsolete and go in a later version: use `CreateCoroutine`
  ([MIGRATING](docs/MIGRATING.md#scriptrecyclecoroutine-is-obsolete)).
- A Lua 5.5 script gets one value of a call or `...` that a named field follows, `{f(), x = 1}`, as Lua gives; a Lua 5.2 script keeps all of them
  ([MIGRATING](docs/MIGRATING.md#a-named-field-after-a-call-or--cuts-it-to-one-value-in-lua-55)).
- A script with a debugger attached runs as fast as without while there is nothing to look for: no step and no pause.
  It took 6 to 12 times as long from `AttachToScript` on, also with no client connected, and ran no register code. A
  breakpoint slows only the function that it is in, and a step over a long call takes 3 times as long as the call
  alone, not 10. A step stops where a statement starts: no longer in the rest of a line after a call, at `repeat`, at
  `else` or at the `end` of an `if`, and a breakpoint on such a line, or on `global x` of Lua 5.5, moves to the next statement ([debugging.md](docs/debugging.md#limits)). `DebugService.RequestPause()` is new,
  for a debugger of your own that asks for a pause ([MIGRATING](docs/MIGRATING.md)).
- An IL2CPP game is about 0.6 MB smaller to download (2 MB of machine code): the library no longer brings
  `System.Linq.Expressions` into it, nor a copy of `List` and `Dictionary` for each of its own structs
  ([measured](docs/research/2026-12-25-il2cpp-generics.md)).
- An IL2CPP game reads and writes upvalues in 0.92 of the time, and scripts of whole games take 0.985 ([measured](docs/research/2026-12-25-il2cpp-inlining.md)).
- A loaded script holds 5% less memory: its text, which only a debugger or a host asks for, is held as one byte for each character when it
  is ASCII ([measured](docs/research/2026-12-25-kept-by-a-load.md)). In an IL2CPP game it holds another 11% less. Later another 4% went, a list for
  debuggers, who ask the code now.
- A script loads in 0.87 of the time in an IL2CPP game and in 0.82 on .NET 10, with a fifth less garbage
  ([measured](docs/research/2026-12-25-load-time.md)). Then another tenth went in an IL2CPP game, because nothing is made between the text and
  the code any more but one tree ([measured](docs/research/2026-12-25-after-one-engine.md)). And another 4 to 10%: the text is read as
  bytes, and a word that was seen before is known by two numbers. `json.parse` gains by the same
  ([measured](docs/research/2026-12-25-late-compiling.md)).
- An error that a script catches with `pcall` takes 0.33 to 0.55 of the time in an IL2CPP game, and a third of the garbage, however deep the script is.
  Errors out of library functions for wrong arguments still throw an exception of .NET and take 0.85
  ([measured](docs/research/2026-12-25-caught-errors.md), [MIGRATING](docs/MIGRATING.md#an-error-that-a-script-catches-has-no-list-of-its-calls)).
- Lists of numbers take a third of the memory (100 numbers 1,152 bytes instead of 3,200) and tables with fields a tenth less. The garbage collector
  has less to look at. `t[#t + 1] = x` with numbers takes 0.6 of the time in an IL2CPP player.
  A stack of numbers stays one: `t[#t] = nil` and `table.remove` take the last value and nothing else changes.
- A number becomes text with no garbage but the string, and in fewer steps: `'score ' .. n` makes one string (the text
  of a whole number from 0 to 1023 is kept), `tostring(n)` no array, and the digits of a float no longer go through the
  runtime's formatter and parser. On Mono `'x ' .. i / 3` takes 2,180 instructions where it took 4,162, and in a Lua 5.5
  script 2,680 where it took 26,658; `string.format('%.2f', x)` 4,506 where it took 5,488
  ([research](docs/research/2026-12-24-number-text.md)).
- A Lua 5.2 script writes a number that is not whole as Lua 5.2 does, with 14 digits (`%.14g`): `100 * 1.1` is `110`
  and `1 / 3` is `0.33333333333333`, where they were `110.00000000000001` and `0.3333333333333333`. MoonSharp 2.0.0 on
  Unity printed `110` too. A whole number keeps all its digits up to 2^53; JSON, `Table.Serialize` and
  `DynValue.ToString` keep the digits that read back; Lua 5.5 scripts write what Lua 5.5.1 writes
  ([MIGRATING](docs/MIGRATING.md#a-lua-52-script-writes-a-number-with-14-digits-as-lua-52-does)).
- An argument that a C# method cannot take names its parameter: "bad argument #2 'health' (int expected, got no value)"
  in place of "cannot convert a void to a clr type System.Int32 (is an argument missing?)", with every kind of binding.
  `script.Call` of nil asks whether the script defines the function and whether it loaded
  ([MIGRATING](docs/MIGRATING.md#an-argument-that-a-c-method-cannot-take-names-its-parameter)).
- Two errors that a beginner meets first say what to do: a type with `[MoonSharpUserData]` that is not registered names
  `GeneratedUserData.RegisterAll()`, and a fraction for an integer of C# names the number, `//` and `math.floor`.
- C# events hold each Lua function as a delegate of its own, as with `+=` in C#: raising `Action<string>` makes no garbage (it was 104 bytes) and
  takes 62 ns instead of 106, an `EventHandler` half of its 224 bytes. When a function was added twice, `remove` takes the last one.
- **A text is never bytecode unless the host says so:** `Options.BinaryChunks` is `FromScriptLoader` in a new `Script`, it was
  `Allowed`. `load(string.dump(f))` returns nil and "attempt to load a binary chunk (mode is 't')", and `DoString` and `LoadString`
  refuse a dump as text. Bytecode loads as before with `DoFile`, `LoadFile`, `DoStream`, `LoadStream` and `require`.
  `Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed` brings the old behaviour back.
- `BinaryChunks.Refused` refuses bytecode in the host's own `DoFile`, `LoadFile`, `RequireModule` and `LoadStream` too, not only in
  what a script loads. Who ships bytecode uses `FromScriptLoader`.
- `DoStringAsync`, `DoFileAsync`, `DoStreamAsync`, `CallAsync` and `ResumeAsync` start the script on the caller's thread and
  no longer on the thread pool, and the Unity package has them too. A method that returns a task makes the script wait
  instead of giving it the task object ([docs/MIGRATING.md](docs/MIGRATING.md#a-script-waits-for-a-c-method-that-returns-a-task)).
- `Table`, `Closure`, `Coroutine` and `UserData` are sealed, which makes casts to them faster in IL2CPP players
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- The hosting worker, the command lines and the CoreCLR component for Java need the .NET 10 runtime instead of .NET 8, which gets
  no security fixes any more. The library itself is unchanged.
- An overload that takes all the arguments of a call comes before one that drops some, in both versions of Lua: `F(string)` beside
  `F(params object[])` with `("a", "b")` lost the `"b"`.
- Loops with `pairs` or `next` over string keys, metamethods, `math.random`, patterns, `tonumber` and `sub(i, i)` do less
  work, most of all in IL2CPP code, where each character read from a string is a call: a step of `pairs` hashes no key
  (19% fewer instructions on Mono, 13% on .NET 8), a metamethod's name and the key of the random generator are hashed
  once, a pattern is read from an array, and a string of one character is not allocated again
  ([measurements](docs/research/2026-12-24-string-scan.md)).
- C# objects are faster from Lua: with the new engine and generated bindings, reading a property takes 0.38 of the
  time it took, writing one 0.42 and calling a method 0.68 as IL2CPP code. Bindings then also read their arguments where
  they lie, which takes another eighth of the instructions of a method with two numbers; build the project again for
  that, bindings of an older generator keep working ([measurements](docs/research/2026-12-24-clr-calls.md#from-register-code)).
- The library adds 228 KB less to the download of an IL2CPP game, 1.16 MB instead of 1.39 (compressed, ARM64, stripping level
  High): LINQ, `HashSet`, `BigInteger`, .NET's date parser and the code to start a process no longer come with it
  ([each step](docs/research/2026-12-25-binding-size.md#what-went)).
- Generated bindings take about a quarter of the room: 51 KB instead of 205 for a game with 50 types and 1,150 members, compressed,
  as IL2CPP code for ARM64 ([what each kind of member costs](docs/research/2026-12-25-binding-size.md)). Build the project
  again for it.
- A game starts sooner: in an IL2CPP player the first `new Script()` takes 0.63 of the time and the first script of 6.5 KB 0.83, and on Mono the
  first use of a C# type 8 ms instead of 55. What few games use is set up when it is used first.
- Small tables are smaller: `{x = 1, y = 2}` takes 256 bytes in an IL2CPP player instead of 368, and making one 0.80 of the time. Programs that
  make many of them take about 0.92.
- `for i, v in ipairs(t)` and `for k, v in pairs(t)` start without a call: a loop over four values takes 0.50 and 0.66 of the time.
- Scripts that read and build text are faster: programs that parse CSV, a dialogue file or JSON take 0.44 to 0.58 of the
  time as IL2CPP code. A pattern is taken apart once, `find`, `match`, `gmatch`, `sub`, `byte` and `tonumber` run without a call frame, and
  `a .. b .. c` makes one string ([measurements](docs/research/2026-12-24-strings-registers.md)).
- The call of a library function costs less: `string.upper`, `string.char` and `math.fmod` take 0.72 to 0.77 of the time, `gsub` and
  `table.concat` 0.89, `string.format` of texts such as `"%s  HP %d/%d"` 0.56 to 0.68 ([measurements](docs/research/2026-12-25-library-calls.md)).
- `tostring` of a number, `string.char`, `string.upper` and `string.lower` of a short text and `string.format` of a line run without a call
  frame: 0.28 to 0.65 of the time. `tonumber('12.5')` takes 0.41, `<` of two texts 0.35, `string.format('%-10s|%5s', ...)` 0.36, and
  `gsub` with a text without `%` 0.86.
- `table.concat`, `string.rep`, `string.char` and `table.remove` allocate nothing beside their result, and a loop over `string.gmatch` 88 bytes less
  ([measurements](docs/research/2026-12-25-text-garbage.md)).
- A load makes fewer objects: the lists of the tree are arrays of their exact
  length, a block keeps its locals in an array, an operator chain is parsed and
  compiled over shared stacks, and the lexer reads a character of the source
  1.39 times instead of 2.76. A reload of a 4.9 KB script allocates 19% fewer
  bytes on .NET 8 and a third fewer objects (counted on Mono); a load takes 9%
  fewer instructions
  ([measurements](docs/research/2026-12-24-load-garbage.md)).
- Loading a script is faster and makes less garbage: the lexer makes no object
  for a token and no string for a name it has seen, a reserved word, an operator
  or a comment, and a source is split into lines only for a debugger. Per KB of
  source: 36% fewer instructions on Mono and 17% on .NET 8, 32% fewer bytes; on
  Mono a load took 5.5 times Lua 5.2's time and takes 3.6 times
  ([docs/research/2026-12-24-parser.md](docs/research/2026-12-24-parser.md)).
- A game starts faster ([docs/game-start.md](docs/game-start.md)): the first `Script` finds its library without
  reflection, the first use of a C# type takes a third of the time with generated bindings and half with reflection, a
  chunk keeps its text once, and a program that uses the DLL no longer reads the names of all types at its first `Script`.
- Integer keys stored one after the other take one entry of a table's hash
  part for their place in the order of `pairs`, not one each, also when the
  table has a named field first or starts at 0; a table filled from key 2 on
  uses the array part. Such fills are 1.9 to 3 times faster and take 44 bytes
  less for each key.
- Values live in the VM as structs, with struct call frames, Lua-style upvalues
  and stacks that grow on demand: `new Script()` dropped from 2.32 MB to under
  200 KB. Every `DynValue` the VM hands out is read-only, and
  `Closure.GetUpvalue` returns a read-only copy.
- Tables have an array part, store values without a `DynValue` per entry, and
  keep insertion order for `pairs` and JSON.
- Fused instructions, inline caches for fields, globals, metamethods and methods
  of strings (`s:sub()`), and library functions called without a call frame. The
  dump format changed and dumps of older versions are refused: compile them again. A generic
  `for` keeps its three values on the stack now and makes no garbage, with
  `pairs`, `ipairs` or `next`, however it ends. Arithmetic on
  number literals (`-3`, `60 * 60`) is done by the compiler, and one field read
  or method call over objects of several classes misses its cache less.
- Conditions, assignments, table reads and writes, `pairs` and `ipairs` loops and
  the start of a call take one instruction each. A script error that a `pcall`
  catches throws no C# exception. Small loops and game-style programs need about
  0.7 of the time on Mono and .NET 8
  ([measurements](docs/research/2026-12-24-vm-instructions.md)).
- Loaded code takes about half the memory, 513 KB instead of 982 KB for a chunk of
  172 functions on .NET 8, and its instructions hold no references for a garbage
  collector to follow: with 200 such chunks loaded a full collection takes 27 ms
  instead of 120 or more ([measurements](docs/research/2026-12-24-struct-code.md)).
- A chunk is freed with its last function, coroutine or call: code and text. A `Script` that
  reloads its modules, or loads short texts in a loop, no longer grows by all of them
  ([measurements](docs/research/2026-12-24-chunk-code-structs.md)). `Script.GetSourceCode` of a
  chunk that is gone has its name and no text, and `Script.MemoryLimit` counts the chunks that
  something holds.
- Lua patterns run a port of Lua 5.2.4's matcher; `string.format` follows Lua 5.2
  and C's printf with exact digits on every runtime.
- Fewer allocations per call: C# functions read their arguments on the value
  stack, `...` and coroutine yields copy nothing, generated interop calls
  allocate nothing, and neither do `pcall` and `xpcall` of a Lua function or
  `local a, b = f()`. Table constructors size the table once. Calls from C# with
  objects of registered types as arguments
  (`Script.Call` with up to four arguments, typed calls, delegates from
  `ToDelegate`) allocate about half as much. Methods, properties and fields
  that Lua uses through reflection need no `DynValue` for arguments, results
  and values read or written, and no argument array or callback per call: what is
  left is a box per number under reflection and a `UserData` per object from C#.
  In the optimized access modes a number needs no box either, and constructors
  and field writes are compiled. Indexers, operators and `==` of userdata need no
  callback per use: `list[1]` allocates nothing, 400 bytes before
  ([measurements](docs/research/2026-12-24-clr-calls.md)).
- In a Lua 5.5 script, `table.unpack`, `table.sort`, `table.concat`, `math.modf`, `string.byte`, `string.upper` and the utf8
  functions allocate no more than in a Lua 5.2 script; a loop over `utf8.codes` allocates nothing.
- With Unity's incremental garbage collector, which is on by default, Lua code in an IL2CPP player takes about 0.7 of the
  time, calls of Lua functions less than half. With that collector off it takes 1.04 of the time. Measured on x64, not on a
  phone; [which setting to take](docs/unity-setup.md#the-incremental-garbage-collector).
- Calls from C# into Lua run fewer instructions, most of all as IL2CPP code: 0.16 of them for a call with
  an object, 0.5 for numbers and strings, 0.77 for a call without arguments; 0.67 to 0.96 on .NET 8 and
  Mono ([measurements](docs/research/2026-12-24-host-calls.md)).
- `Script.Call` of a Lua function with up to four arguments, methods with `ref` and
  `out` parameters in generated bindings, `coroutine.resume` with one value and
  `coroutine.status` allocate nothing. A callback returns several results with
  `context.Return(x, y, z)`. [docs/frame-garbage.md](docs/frame-garbage.md) says how
  a script makes little garbage.
- Code from the source generator allocates nothing when a script reads or writes a
  property or field with a number, string, boolean, table or enum (40 bytes before), and
  40 bytes less for an object from C#. For this `HardwiredMemberDescriptor` has two more
  protected methods, and `ScriptExecutionContext.Return` takes an object. A source
  generator that is newer than the library stops the build with error MSUD004; code that
  an older generator wrote keeps working
  ([docs/source-generator.md](docs/source-generator.md#versions)).
- Fewer allocations in the standard library: loops over `pairs`, `ipairs` and
  `next` allocate nothing per step, library functions return numbers, strings and
  several results (`string.find`, `gsub`, `table.unpack`) without a `DynValue`, and `table.sort`, `table.unpack` and `string.gsub` with a
  Lua function make none per element, comparison or capture.
- Lua 5.2 semantics where MoonSharp differed: empty result lists, `and`/`or`
  results, operator precedence, multiple assignment, `%` with negative divisors,
  `>` and `>=`, `tonumber`, `math.fmod`/`modf`, `bit32`, `load`, `io.open` modes,
  the required start index of `string.sub`, one nil from `next` at the end,
  numbers of 2^31 or more as string positions and `gsub` counts, `xpcall` with
  a nil handler or a handler that raises an error ("error in error handling"),
  any value as the `env` of `loadfile` and its `mode`, any value as the argument
  of `error` (`pcall`, `xpcall` and `coroutine.resume` pass the same object on)
  and as the handler of `xpcall`, three values from `pairs` and its argument
  check, any result of `__tostring` from `tostring`, 5.2's sort algorithm and
  errors in `table.sort`, no result from `table.insert`, `table.sort` and
  `print`, `__index` of a table given to `string.gsub`, the function names and
  argument numbers in `bad argument` messages, `math.huge` as infinity, and
  `inf` and `nan` as the text of infinities and NaN.
- Runtime errors name the variable with Lua 5.2's text: "attempt to index field
  'x' (a nil value)". Hosts that match on the old text need a change
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- `debug.traceback` writes Lua 5.2's text: "in function 'name'", "in function
  <chunk:line>", "[C]: in", and "..." in the middle of a deep stack.
- `ScriptOptions.UseLuaErrorLocations` gives the positions of Lua 5.2: chunk names
  without `=` or `@`, `[string "..."]` for chunks that `load` names, and the line
  of the operator or call in a statement over several lines. The default format
  stays `script:(3,5-9): message`.
- Overload resolution: a fractional number picks a floating-point overload, an
  exact type match beats a custom converter, and derived types expose their base
  classes' static members.
- `require` finds scripts in Unity without setup: the `ModulePaths` of
  `UnityAssetsScriptLoader` starts as `?.lua` and `?` instead of empty.
- `UnityAssetsScriptLoader` finds an asset named `util` as `util.lua` too, so `DoFile`
  and `?.lua` module paths work with `.lua` and `.txt` files.
- Number text, JSON and string case no longer depend on the process culture.
- `math.random` gives the same numbers for a seed on every runtime, those of
  Lua 5.4 (xoshiro256**) instead of `System.Random`'s. Every existing seed gives
  other numbers than before.
- The Unity package requires Unity 2021.3. NativeAOT counts as an AOT platform,
  and trimmed apps keep the standard library and the members of registered types.

### Fixed

- Powers of nan, 1, -1, infinity and -0.0 are those of C in Unity too: `nan ^ 0`, `1 ^ nan` and `(-1) ^ math.huge` gave nan there, as its `Math.Pow` does.
  `x ^ 2` is `x * x`, as in real Lua, and takes about half of the time.
- An assignment evaluates its table and key before the value, as Lua does: `log[#log + 1] = f()`, where `f` adds to `log`, and `t[next()] = next()`
  gave other results than in Lua ([MIGRATING](docs/MIGRATING.md#a-single-assignment-evaluates-its-target-first)).
- A property whose getter gives no value or several is one value
  ([MIGRATING](docs/MIGRATING.md#a-property-of-a-userdata-is-one-value)).
- **The log of a game on Unity 2021.3 or 2022.3 names the C# method that threw**, when the exception went out through a script. The stack
  trace began at `Script.Call` in an IL2CPP player.
- The exception of an endless recursion keeps 200 calls and 17 to 35 KB; it kept 131,072 calls and 10 to 20 MB, which no memory limit counted
  ([MIGRATING](docs/MIGRATING.md#an-exception-keeps-200-calls-of-a-deep-stack)).
- Many structs of C#, such as `Vector2Int`, as keys of one table: a read takes the same time for any number of them; it was 7 to 18 µs with 4,000.
  The table keeps a copy of the key ([MIGRATING](docs/MIGRATING.md#a-struct-of-c-as-a-table-key-is-found-by-its-value-and-the-table-keeps-a-copy)).
- An argument that does not fit a C# method names the method too: "bad argument #2 'health' to 'Spawn' (int expected, got string)".
- NativeAOT and IL2CPP before Unity 2022.1: a table for an `IEnumerable<short>` works with generated bindings, and else gives an error that `pcall`
  catches and that says what to write.
- `function f(a)) end` is an error; the second `)` was skipped. In a Lua 5.5 script a name right after a number, as in `1.0local`, is "malformed
  number", and `\n\r` is one line end ([MIGRATING](docs/MIGRATING.md#the-parser-takes-three-texts-as-lua-does)).
- Two threads that load into one `Script` at the same time, or a call during a load, are refused with a clear message; the loads failed now and then with .NET exceptions.
- A table that takes more than half of the memory limit can add and remove keys, and `Table.CollectDeadKeys` never raises "not enough memory".
- **A script could outlive its stop.** When a C# function called the script again and caught every exception, a stop by
  `InterruptHandler` or `TimeLimitMs` was over and the script went on. Now it holds until the host's call has returned
  ([MIGRATING](docs/MIGRATING.md#a-stop-holds-until-the-hosts-call-has-returned)).
- **The limits did not see the time in C# functions.** Fifty calls of 20 ms ran for a second under a limit of 100 ms. The handler and the time limit are
  asked after 10 ms in them now ([MIGRATING](docs/MIGRATING.md#the-limits-see-the-time-in-c-functions)).
- Under a memory limit a script goes on after a `pcall` that caught a deep recursion; with some limits everything after it was "not enough memory".
- **A library call of a script could work for seconds past the time limit, or take gigabytes past the memory limit**: `string.pack`,
  `require` and `package.searchpath` with long names and paths, patterns with very long sets, `os.date` with a long format, and any function with a long
  string as its second argument ([MIGRATING](docs/MIGRATING.md#library-calls-that-worked-for-seconds-now-ask-the-limits)). A check in CI
  (`src/TestRunners/LibraryLoops`) now reads every loop of the library.
- **An error names the variable also when the other operand has a comparison in it.** `local t, x; t[1] = (x == nil)` said "attempt to
  index a nil value"; it says "attempt to index local 't' (a nil value)" now, as Lua does
  ([MIGRATING](docs/MIGRATING.md#scripts-run-as-register-code)).
- **A script could read and set a property that `[MoonSharpHidden]` hides**, with `player:get_Secret()` and `player:set_Secret(x)`, and use a hidden indexer
  or event. With `InteropRegistrationPolicy.Automatic` `player:GetType()` led to all of C#. Both are closed, and so are six more methods of Godot that call by a
  name (`Tween.TweenProperty`, `MultiplayerApi.Rpc`). Make generated and hardwired bindings again: an old one that shows a hidden method is refused.
- **A script could call private extension methods** of a class that was registered with `UserData.RegisterExtensionType`, and hidden ones.
- A proxy type keeps its members in a trimmed program (NativeAOT, WebAssembly). A script got an error for each.
- **A script could call private C# through a Unity component.** `hero:SendMessage("Secret")`, `Invoke`, `InvokeRepeating`,
  `BroadcastMessage` and `StartCoroutine("Secret")` came with every registered `MonoBehaviour`, and so did the static members of
  `UnityEngine.Object`. Scripts do not see them now, in no way to bind; `[MoonSharpShowMember]` shows one
  ([MIGRATING](docs/MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)).
- On Mono and in Unity a float of a Lua 5.5 script and a number as JSON have the digits that .NET writes. The runtime's
  formatter rounded a tie at the seventeenth digit away from zero and misread numbers below 2.2e-308:
  `-1207630610.6445313` for `-1207630610.6445312`, `5.000000000000002e+103` for `5.0000000000000016e+103`. The digits
  now come from the exact value by integer arithmetic on every runtime; 20 million numbers give the texts of Lua 5.2.4
  and Lua 5.5.1 themselves on .NET and on Mono ([MIGRATING.md](docs/MIGRATING.md#on-mono-a-number-has-the-digits-that-net-writes)).
- **A script could call private C# through a Unity object.** `hero:SendMessage("Secret")`, `Invoke`, `InvokeRepeating`,
  `BroadcastMessage` and `StartCoroutine("Secret")` came with every registered `MonoBehaviour` and `GameObject`, and the static
  members of `UnityEngine.Object` with every component. Scripts do not see them now, in no way to bind; `[MoonSharpShowMember]`
  and `UserData.ShowMember` show one ([MIGRATING](docs/MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)).
- `debug.traceback(co, err)` shows the calls of a coroutine that died of an error, as Lua does. It showed none.
- A DLL that was compiled against MoonSharp 2.0.0 and is not compiled again finds `Script.Dump(function, stream)`,
  `ObjectValueConverter.SerializeObjectToDynValue(script, o, valueForNulls)` and `DoStringAsync`, `DoStreamAsync`, `DoFileAsync`
  without a token: each got an optional parameter since, and such a DLL ended with `MissingMethodException`.
- A script with a debugger attached makes no garbage for its instructions: the loop allocated an array of 56 bytes for
  each, a third to two thirds of the time of a debugged run.
- `closure.CallAsync(token)`, `script.CallAsync(function, token)` and `coroutine.ResumeAsync(token)` compile in Unity: its
  C# compilers (Roslyn up to 4.8) called a call with a token and no other argument ambiguous (CS0121). Each has an
  overload without `params` now.
- `string.byte(s, 1, -1)` of a text of many millions of characters and `os.date` with a very long format raise an error that `pcall`
  catches ("stack overflow (string slice too long)", "not enough memory") instead of an `OutOfMemoryException` of the host.
- `pcall(string.rep)` names the library in a wrong argument, as Lua does: "bad argument #1 to 'string.rep'", not `'rep'`. The same for
  `xpcall` and for every function of a library table.
- `json.serialize` of a large table lets the interrupt handler run between values, so a time limit stops it. 200,000 fractions took 0.15 s in
  one piece.
- Scripts can handle events with numbers, enums and structs, such as `event Action<int> ScoreChanged`: `game.ScoreChanged.add(f)`. They were
  missing without a word. Raising one makes no garbage.
- On Mono `110.12220224` is the nearest number, as in Lua: its `double.Parse` gives the one beside it for one numeral in 2,800.
- `tostring(1e21)` is `1e+21`, as in Lua, not `1E+21`; the same for `..`, `print` and every other text of a number.
- On .NET 11 a number of a script gave a C# `decimal` too many digits (0.1 was 0.1000000000000000055511151231, as .NET 11's own cast
  gives), and `os.date("*t")` had `isdst = false` in the first of the two hours when summer time ends. Both are as on .NET 10.
- With a memory limit, a deep recursion could hold 2.7 times the limit for a moment: the stack doubled and was counted
  afterwards. It is counted first now, and refused without the larger array. A message handler of `xpcall` and a `__close` get a small room
  of their own then, 256 values and 64 calls, and a handler that needs more memory than there is leaves the error as it was
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- With a memory limit, a long string that C# hands to a script again and again counts once until the next measurement. A property of
  1.5 million characters used up the room of 8 MB at every second read, and each time everything the script holds was measured.
- `table.unpack` of many values under a memory limit fails before it makes the list of the results: 900,000 nils were 7 MB under any
  limit.
- `debug.getupvalue`, `setupvalue`, `upvalueid` and `upvaluejoin` number the upvalues as Lua does: `_ENV` was the first of every
  function, so `debug.setupvalue(f, 1, v)` replaced the environment of `f`. `upvaluejoin` changed the wrong one of its two functions
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- `os.date` works in the first and the last day that .NET has. In Lua 5.5 mode `package.loaders` is gone
  and `file:read("n")` stops after 200 characters ([docs/lua-5.2-to-5.5.md](docs/lua-5.2-to-5.5.md)).
- On .NET 9 and later a script could end the process: a `__tostring` that is `tostring` (or `print`, `string.format`) on a thread with up to
  1.5 MB of stack, .NET's default for all but the main thread. So could C# that calls itself through `ScriptExecutionContext.Call`: a
  callback, a registered method, a userdata with `__call`. They give the error "C stack overflow" again, as on .NET 8.
- On Mono for ARM64 Linux a recursion through C# (`string.gsub`, `table.sort`, a delegate) on a thread with a stack of 1 MB or less ended the
  process. It gives the error "C stack overflow" now.
- Three things on IL2CPP, for types without generated bindings ([docs/MIGRATING.md](docs/MIGRATING.md)). A Lua function passed as `Action<int>` on Unity
  2021.3 is refused at once with the fix in the message, not when the game calls it. A left out `Fruit? f = Fruit.Plum` was a random
  number before Unity 6 and is an error now. A generic extension method that does not fit the type is not offered.
- In Lua 5.5 mode an optional argument that is a call without a result, as in `s:sub(2, f(), 3)`, is left out, as in Lua. It was the error
  "number expected, got nil" in `string.byte`, `string.sub`, `table.concat`, `table.unpack`, `utf8.len` and others.
- With a memory limit, a recursion that called C# functions 5,000 levels deep left 0.3 MB that counted for good, and a deeper one more.
- A time limit without a memory limit could come seconds late in a loop over `{ ... }`, over `object[...]` of a C# object or over `math.max(...)`
  with tens of thousands of values: 5.2 s instead of 0.1 s over 200,000. Their values count now, whichever way the script runs.
- `return n, f(n - 1)`, many levels deep, copies the values again at each level, and the interrupt handler was not asked meanwhile: a time
  limit stopped 20,000 levels up to 0.7 s late. The copies count as work now, as those of arguments do.
- With a memory limit, `pcall` of an iterator of `string.gmatch` kept its text after the call, one in each coroutine, and nothing
  counted it: 100 coroutines held 600 MB under a limit of 42 MB.
- More holes in the limits, found by random programs under random limits
  ([docs/MIGRATING.md](docs/MIGRATING.md)). The memory limit counts strings from C#
  properties and in tables that C# fills (600 MB went under a limit of 8 MB), the
  constants and names of chunks, and no longer misses the texts of finished
  `string.gmatch` loops and the names of failed loads. Failed loads, `string.gsub` with an
  empty pattern and `json.serialize` of a long string let the interrupt handler run.
- A delegate compiled from an expression tree can be called from Lua in a NativeAOT program of .NET 10. It threw a `TargetException`, because
  .NET 10 describes such a delegate by a method and a target that do not belong together.
- The message of `assert` has to be a string or a number in Lua 5.2 mode, as in Lua 5.2.4 (a table became the text
  "table: 0000A1"), `select('#x')` counts as `select('#')` does, and `io.type()` without an argument is an error
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- Event handlers of scripts (`obj.Event.add(f)`) leave nothing behind when their object is gone. On Mono and IL2CPP a table grew with
  every such object, and every collection read all of it: after three million objects a small collection on Mono took 9 ms instead of 0.3
  ([docs/research/2026-12-24-soak.md](docs/research/2026-12-24-soak.md)).
- Four holes in the limits ([docs/MIGRATING.md](docs/MIGRATING.md)). The memory limit
  counts a function or a userdata that a C# function returns (a table of `gmatch`
  iterators reached 437 MB under 64 MB). A load that fails keeps neither its text nor
  its charge (about 1,100 failed loads used up a limit for good). The lines of a source
  count when a debugger or the host reads them, not at every load. `rawget`, `rawset`,
  `next`, `pairs` and table constructors count the hash of a long string key as work,
  so the interrupt handler runs between two of them.
- Hosts: a request that named a context nobody had created, or one that was disposed, ran in a new context
  without limits, and is an error now; `validate` no longer counts against the memory limit of its context;
  a script that gives `require` another value no longer changes what the host loads; `chunk` and `line` of an
  error are the interpreter's, not read from the message ([docs/MIGRATING.md](docs/MIGRATING.md)).
- Hosts: `timeLimitMs` also stops the compiling of a long source that the host passes to `run` or `validate`, in the worker, the browser
  and Java alike.
- Hosts: `ScriptHost` stopped a call that the host made itself through `ScriptHost.Script` with the clock of the operation before it.
- Hosts: a `ScriptHost` whose scripts call a function of the host that calls the host again kept neither the
  output nor the time limit of the outer call; a context held the buffer of its longest output for good; a
  `load` that answered with an error could run later; a negative limit meant no limit
  ([docs/MIGRATING.md](docs/MIGRATING.md), [research](docs/research/2026-12-24-host-attack.md)).
- The memory limit counts every new string once: not those that the script holds
  already, and also those from `json.parse` and caught errors, which were free
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- A memory, time or instruction limit stops a long `load` while it is compiled. One
  script could take gigabytes under a limit of 64 MB
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- A call that gives 64 results or more keeps them when the host's interrupt handler
  calls Lua ([docs/MIGRATING.md](docs/MIGRATING.md)).
- Tables no longer do work in proportion to their size for one store
  ([docs/research/2026-12-24-algorithms.md](docs/research/2026-12-24-algorithms.md)):
  a store next to a hole (`t[1] = nil; t[1] = 0` on a long array) scanned the
  table, and holes made from the end, or `Table.Remove` of many keys, rebuilt
  the hash part each time (3.1 s for 16,000 keys, now 24 ms for 128,000).
- A script can no longer choose keys that all share one bucket of a table:
  number keys (p × 340573321, p × 4294967297) and, on Mono and other runtimes
  whose string hash has no seed per process, strings worked out to have one
  hash. 8,000 such keys took 420 ms (numbers) and 581 ms (strings, Mono); now
  3 ms and 5 ms. The order of `pairs` does not depend on the secrets.
- On Mono, a plain `string.find` whose pattern nearly matches everywhere can be
  stopped by the interrupt handler (it ran for 312 ms on 32,000 characters,
  quadratic), and `string.reverse` no longer boxes each character (305 ns per
  character, now 2).
- The debug server works from end to end, with tests that drive it over TCP. It
  reported every breakpoint as a pause, columns from 0 and invalid JSON for control
  characters; it refused breakpoints on lines without code, showed no locals under
  `pcall` and wrong ones out of scope, stepped into coroutines on "step over",
  stopped on errors that `pcall` catches, and left a script stopped forever when
  its client vanished ([docs/MIGRATING.md](docs/MIGRATING.md)).
- The debug server takes breakpoints in files with a lambda (loading one could
  raise an error in the host), in chunks from bytecode and in chunks named
  `@file`. It cuts off huge strings and tables, and a pause stops between
  statements.
- `dynamic.eval` and the debugger's watches and conditions refuse text after the
  expression: `a = 5` was read as `a`.
- `IDebugger.SetSourceCode` and `SetByteCode` are called only when
  `GetDebuggerCaps()` asks for them.
- `Script.DebuggerEnabled = false` turns an attached debugger off, and
  `IDebugger.SignalExecutionEnded` is called. The VM ignored the property.
- Wrong results that random programs showed against Lua 5.2.4: `function t.f() end`
  in a loop ended the loop, closures made in a `goto` loop shared their locals,
  a table constructor and a numeric `for` called their functions out of order, a
  call without a result changed how many values the call before it gave, and a
  `__call` that leads back to itself ended the host process
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- A `Script` stays usable after a failed call or a stack overflow.
- Script calls no longer end the host process with a CLR exception (`pcall()`,
  missing files, `table.unpack`, out-of-range `os.time` and `string.rep`, and
  others); they raise Lua errors.
- `Script.Call` and `ScriptExecutionContext.Call` run `pcall`, `xpcall` and
  `tostring` with `__tostring`; they returned an internal tail-call request or
  raised "cannot be called directly".
- `math.frexp` of zero, infinities and nan, `math.ldexp` with a fractional
  exponent, `math.max`/`math.min` with nan and `math.random`'s argument checks
  follow Lua 5.2.
- `math.random` keeps to bounds past 2^31; it returned numbers outside them.
- `file:seek()` gives the position after what the script read, not after the
  reader's buffer; `io.open` returns an error number as its third value;
  `file:read("*n")` stops at the white space after a number.
- `file:read("*n")` and `io.read("*n")` read `+5`, `1e-2`, hexadecimal numbers and
  the rest of what Lua 5.2 reads, and stop where it stops.
- `file:read`, `io.read` and `lines` with several formats return the values before
  the first one that fails, and one nil. `f:read("*l", 5)` lost the last line.
- `debug.setuservalue` works; it read its table from argument 1 and refused
  every userdata.
- C# methods called through compiled code (`LazyOptimized`, `Preoptimized`) work
  where only reflection did: a missing optional struct argument, a `ref` return,
  and the `Get`, `Set` and `Address` methods of arrays, which also stopped
  `Preoptimized` from registering an array type. Hardwired arrays get the length
  that `__new` asks for; `Ints.__new(4)` made an array of one element.
- The default script loader finds scripts in IL2CPP players. It looked up Unity's `Resources` by
  name, which stripping removes at every level, so `DoFile` and `require` failed with "Cannot
  load script". The Unity package calls Unity's API itself now
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
- IL2CPP players built with Managed Stripping Level Medium or High keep the standard library
  and the debug server's messages. Unity does not read a `link.xml` inside a package; editor
  code of the package now passes it to the build.
- `array:Get`, `array:Set` and `array:Address` of a registered array type work in IL2CPP
  players. A call ended the player with a segmentation fault.
- Odd whole numbers from 2^52 on reach `long` and `ulong` parameters unchanged on IL2CPP; they
  came as the even number next to them, `9007199254740991` as `9007199254740992`. The same
  for the arguments of `bit32`.
- The private setter of an inherited property stays out of reach on IL2CPP, as on .NET. A script
  could set `[MoonSharpVisible(true)] int P { get; private set; }` through a derived class.
- `obj.Event.add(f)` works in IL2CPP players stripped at High; it raised
  `MissingMethodException`.
- `UnityAssetsScriptLoader` loads every script when two have one name; it stopped at
  the second and left out the scripts after it.
- The lexer reads `1e15+0.5` as a sum, not as one malformed number.
- Literals, `tonumber`, arithmetic on strings and `file:read("*n")` read a number
  the same way on every runtime. On Mono and .NET Framework, `1e999` was an error and
  `tonumber("-0")` lost its sign; everywhere, `0x1p99999999999` threw a CLR exception
  through `load`, and a hexadecimal literal above 64 bits was an error.
- `f()()` calls the first value when `f` returns several.
- Errors of `coroutine.resume` and `coroutine.wrap` keep their position; they and
  `xpcall` message handlers catch compile errors (`require` of a broken module), and
  `dofile` reports them with their position.
- `coroutine.yield` outside a coroutine raises an error also after a library
  function called a Lua function.
- An `xpcall` message handler sees the line of the operator that failed
  (`debug.getinfo`, `debug.traceback`).
- Metamethods and C# recursion stop at 200 levels with an error, and long
  library calls (`gsub`, `string.rep`, `table.sort`) honour the interrupt limits.
- Scripts could still end or hang the host: library functions that call each other
  (`__tostring = tostring`, `pcall(pcall, ...)`), recursion on a thread with a small
  stack under Mono, damaged binary chunks, and loops over long strings, `load` and
  `json` under a time limit ([docs/MIGRATING.md](docs/MIGRATING.md)).
- `pcall(tostring, t)` with a `__tostring` that cannot be called keeps the values
  before it, and `string.format` works in a `__tostring` that `string.format` calls.
- `pcall` and `load` now catch what were exceptions for the host: a bad `\u{...}`
  escape, a wrong index of a C# array, a comparison of a host object with another
  type, metamethods that cannot be called, `...` in `dynamic.eval`.
- A metamethod that is `coroutine.yield` yields, as in Lua, instead of an error.
- "not enough memory" is a Lua error when `string.rep`, `table.concat`, `..` and other
  functions that build one long text have no memory for it.
- `os.date` refuses a wrong conversion such as `%E`, `f.read(f)` works, and `require`
  says that `package.path` must be a string.
- `string.startsWith` and `string.endsWith` do not depend on the culture.
- Keys set to nil are forgotten, and hosts no longer see them.
- `json.parse` reads nested arrays and string escapes; `json.serialize` keeps
  every key of a mixed table and escapes all control characters.
- The `io` module works on browser WebAssembly; standard streams set after a
  script is created are used.
- Binary dumps keep source locations.
- Dynamic expressions (`dynamic.eval`, watches) compute `^`; it was an error.
- What a property setter throws reaches the host, also an `ArgumentException`,
  and `new Script()` copies `ColonOperatorClrCallbackBehaviour` from the default
  options.
- An override of a property with one accessor keeps the other one of the base class,
  and `Preoptimized` registers classes that override a setter alone.
- Types whose members hide inherited methods with `new`, or whose methods hide inherited
  fields, properties or events, can be registered.
- An override of a property marked `[MoonSharpHidden]` stays hidden from scripts, as an
  override of a method does.
- The source generator accepts members that hide inherited ones, `[Obsolete("...", true)]`
  members, `dynamic`, generic partial structs, records, `required` members and checked
  operators; each of them stopped the build, the registration or was skipped.
- A number converts to an enum for `Enum?`, `params Enum[]`, `ref Enum`, lists and dictionaries
  too, and one that does not fit is a script error instead of a CLR exception.
- `char?` takes a string, as `char` does.
- An omitted argument with a nullable enum default, or an `[Optional]` one without a default,
  no longer throws `ArgumentException`.
- Array parameters marked `[Out]` get the script's argument instead of null.
- The overload chosen for a call no longer depends on earlier calls with a related argument
  type, or without the colon.
- Overload resolution does not count `out` parameters, the object of an extension method or a
  `Script` parameter as places for a script's arguments, so it no longer drops an argument
  that another overload takes.
- Calls of overloaded methods from scripts on several threads no longer run a wrong overload or
  throw, and equal overloads are chosen in the same order under every culture.
- What Scripts on several threads share (descriptors, their caches, converters) is safe on ARM64 with IL2CPP, where
  another thread could have seen an object before its fields. Custom converters can be set while scripts run.
  `Script.WarmUp` prepares everything that is cached on first use: call it once before your threads start.
- A property that returns a reference no longer stops its type from being registered with
  `Preoptimized`, or a script from reading it with `LazyOptimized`.
- A table with two keys that convert to the same dictionary key is a script error, not an
  `ArgumentException`.
- Generic extension methods on arrays, or with constraints the type does not meet, are skipped
  instead of throwing for every userdata that is asked for their name.
- `SetClrToScriptCustomConversion<T>(null)` removes the converter, as documented.
- A second loop over the enumerator of a C# iterator method ends instead of throwing
  `NotSupportedException`.
- Comparisons work with a `CompareTo` that returns `int.MinValue`.
- A script call of a delegate with several targets runs them all.
- `Closure.GetDelegate<T>` converts the first of several results.
- Lua event handlers get the arguments of the event, not 16 values padded with nil.
- What the `add` or `remove` of an event throws reaches the host as it is, and a failed one
  leaves MoonSharp's list of handlers as the event's.
- `PropertyTableAssigner` passes on what a setter throws, names a property without a setter in a
  script error, and `SetSubassignerForType(type, null)` removes the subassigner.
- Hardwired code gets the default values of optional parameters, and compiles for conversion,
  `++`, `--`, `true` and `false` operators and for types with `Span` methods.
- A C# list or dictionary that contains itself is an error when it is converted to a table; it
  ended the process with a stack overflow.
- A generated descriptor no longer lets a script use the private setter of an inherited property
  that `[MoonSharpVisible(true)]` shows.
- Hardwired code registers enums, nested ones included.
- Recursion through `pcall` or `xpcall` ends with "C stack overflow" at 200 levels, as in Lua 5.2;
  `local function f() return pcall(f) end f()` did not end.
- `dofile` and `require` end with "C stack overflow" at 200 nested levels, as in Lua 5.2; a file
  that ends in `return dofile(itself)` ran until the memory was gone.
- `JsonTableConverter.ObjectToJson` of an object that leads back to itself (Unity's `Vector3` does, through
  `normalized`) is an error; it ended the process.
- Files: a line ends at `"\n"` only and `"*L"` adds none, binary files are read byte for byte, append mode always
  writes at the end and `"a+"` reads from the beginning, a read and a write continue where the other ended, and
  `io.tmpfile` can be read.
- `os.rename` replaces a file that exists, `os.execute` returns true for a command that worked, and `os.exit`
  takes a boolean, as in Lua 5.2.
- Files that a script leaves open are closed with their text, at the latest when the process ends.
  `IoModule.CloseFiles(script)` closes them at once.
- A full disk or a failing device is nil and a message in `f:flush`, `f:seek` and `f:read`, and a Lua error in
  `os.tmpname`; it ended the host.
- `require` makes a Lua error of an exception of the script loader, as `dofile` does.
- `debug.debug` ends at the end of its input and with `cont`, as in Lua; without a console it never ended.
- The `moonsharp` command line tool reports errors with exit code 1 and without a .NET stack trace.
- `__len` and `__unm` get their operand twice, as in Lua 5.2.
- `ScriptOptions.UseLuaErrorLocations` leaves out the position where Lua 5.2 has none: `next`,
  `rawset`, comparisons in `table.sort`, C# functions called by C# functions, and others.
- A wrong argument of `require` is reported at the call of `require`, not inside it.
- In an IL2CPP player the debug server answers while a script allocates without a pause: the collector kept the server's thread waiting for
  seconds, so a pause in an endless loop came late. A program that ends without `Dispose()` of the server ends: it hung.
- The VS Code debugger stops where a C# function throws an exception that is not a script error.
- A registered interface shows the members of the interfaces it extends, as C# does.
- `print` writes to the Unity console in a project that compiles the package. It wrote nowhere until
  the host set `ScriptOptions.DebugPrint`.
- Hosts: the worker speaks UTF-8 under every locale and takes arguments of 128 levels; `bigint`
  arguments arrive as numbers; calls to a lost browser worker are rejected; the Java pool survives
  a dead worker during `load`, an interrupt and `close()` during a call, and reads strings of more
  than 20 million characters. The worker ends within 10 seconds when its JVM is killed; an endless
  script kept it running. Invalid JSON numbers and escapes are refused, and so is a result with the
  keys `1` and `"1"` in one table.
- A Lua function of another `Script` is refused with a script error wherever it would be started
  (calls, metamethods, iterators, `pcall`, `table.sort`, `string.gsub`, `load`, `debug.getinfo`).
  The script ran one of its own functions in its place, or failed with an `IndexOutOfRangeException`.
- `coroutine.resume` of a coroutine that runs or waits is refused and changes nothing. It marked the
  coroutine dead while it ran, and `Script.RecycleCoroutine` then took the stacks of a running
  coroutine.
- `coroutine.resume` and `coroutine.wrap` of a coroutine with an `AutoYieldCounter` run it to its
  next yield or its end. The script got an internal `YieldRequest` value, and the host an
  `IndexOutOfRangeException` or `ArgumentException` later.
- The check for two threads in one `Script` holds until the outermost call returns and covers the
  script's coroutines. A nested call switched it off, and each refused entry used up one of the
  thread's 200 nesting levels for good.
- Two threads that enter one `Script` at the same moment: one gets in and the other is refused. Both
  could get in, and the script could then refuse every thread for good.
- An extension method registered after the first call of a method goes on to win the calls it
  matches best. It won one call, then the choice cached before it came back, in every `Script`.
- A number past the integer range (`select(2^31, ...)`, `string.char(1/0)`, `table.unpack(t, 1/0, 3)`) means
  the same on every runtime. .NET 9 and later, and ARM64, gave other results than x64 on .NET 8.
  The same for the iterator of `ipairs` called with a number of the script's own, and for the numbers
  given to the flag functions of an enum (`-1` is every flag of an unsigned enum on every runtime).
- `new StandardUserDataDescriptor(...)` for a type with nested types works as the first use of the library.
- A custom converter may give a type that C# widens to the one asked for, such as an `int` for a `long`, in
  every access mode and in generated code. Only `Reflection` took it.
- Code that is unloaded can be collected: when a collectible `AssemblyLoadContext` unloads (code reload in
  Unity 7), the registries of types, extension methods, delegate types and custom converters drop its types.
- In Unity, `UnityAssetsScriptLoader` reads the scripts again in every play session. Without a domain reload
  (Unity 7, or Domain Reload turned off) the default loader ran the old text of a changed script.
- A binary chunk with a wrong value where it says whether it has upvalues is a load error; it ended the host with a
  `NullReferenceException`.
- `ScriptOptions.UseLuaErrorLocations` gives a wrong key in a table constructor the line of its field.
- `--=[ text ]=--` is a line comment, not the start of a long one.
- A call through a `__call` that is no function names the value the script calls, at the call, as in Lua 5.2.
- `pcall(error, "m", 5e-324)` ended the host; `error` cuts the fraction of its level.
- A numeral with hundreds of digits and an exponent beyond 1000 is no longer 0 or infinity.
- `tonumber(s, base)` skips only Lua's spaces, not a no-break space.
- `"\z\n  b"` keeps the spaces after `\n`.
- A long string or comment may hold a NUL character.
- `math.ldexp` cuts the fraction of its exponent, and `math.ldexp(0, 1731)` is 0, not nan.
- `table.concat` and the lengths from `__len` read numbers beyond 32 bits the same on every
  processor.
- `string.gsub` with a count of `math.huge` replaces every match; it replaced nothing.
- `rawequal`, `rawget`, `rawset`, `getmetatable` and `setmetatable` refuse a missing
  argument.
- A number goes to the `double` overload of a method that also has one for `decimal`, as in C#:
  with `System.Math` registered, `Math.Abs(1e300)` failed and `Math.Max(0.1 + 0.2, 0)` lost digits.
- Hardwired code runs an override of `F(int)`, not a method `F(long)` of the same class, when a
  script calls the first.
- Hardwired code compiles for types with `in` parameters, operators included, and for records.
- "cannot access field ... of userdata" names a key that is not a string, such as `o[1]`.
- The source generator accepts operators with `in` parameters, and an operator that both
  operand types declare; the code it wrote for them did not compile.
- Types with a method or property that returns a ref struct (`Span<T>`), such as `string` and
  `Memory<T>`, can be registered with `Preoptimized`, which threw `InvalidProgramException`.
- Types with a pointer property (`UnmanagedMemoryStream`) or a nested ref struct with a constructor register under
  `Preoptimized`, and on Mono `string` and `Console`, which have methods with `__arglist`.
- A generated descriptor of a closed generic type shows no nested types, as reflection does not.
- `Type.Method()` for a method that needs an object always says so; after a call on an object that
  has an extension method of that name it said that no overload matches.
- `io.open(name, "a")` opens a pipe or a terminal, such as `/dev/stderr`.
- `file:seek` takes `"2"` for 2 and refuses 1.5, which it rounded.
- `file:read` refuses a wrong format such as `"l"` at the end of a file too.
- `io.close(nil)` is an error; it closed the default output.
- `io.output(f)`, `io.input(f)` and `f:lines()` refuse a closed file.
- `os.rename("./x", "x")` succeeds.
- On Mono, `f:read`, `f:flush` and another `f:read` on a file opened with `"r+"` left out a part of it.
- `\z` in a string skips the whitespace right after it only, not the blanks after a
  later escape such as `\n`.
- `string.find` with a long pattern without special characters counts towards a time limit.
- `UserData.RegisterDelegateType` after a script has called an overloaded method changes the
  overload that the next call chooses.
- `pcall` and `xpcall` catch the error when the C# function they call returns a tail call of a
  value that cannot be called. It passed them, to an outer `pcall` or to the host.
- A `Script` runs its next call after code from a damaged binary chunk failed. Such code can move
  the stack below or past its array, and every later call failed with `IndexOutOfRangeException`.
- `os.time(table)` reads the fields as local time, as Lua does and as `os.date("*t")` writes
  them, so `os.time(os.date("*t", t))` is `t` in every time zone. It read them as UTC. `os.time`
  also gives whole seconds, and a negative number for a date before 1970 instead of `nil`.
- A number given for a `char` parameter, field or property is refused. It arrived as the first
  character of the number's text: `65` as `'6'`, `-1` as `'-'`.
- An array with two or more dimensions that reaches a script (a field, a return value,
  `DynValue.FromObject`) is a script error that `pcall` catches, "cannot convert clr type
  System.Int32[,]". It threw `ArgumentException` into the host.
- An `xpcall` message handler written in Lua runs for a "stack overflow" error. Both stacks were
  full, the handler had no room, and the script got "error in error handling".
- `math.rad` and `math.deg` round as Lua's do: `math.rad(3)` is `0.05235987755982989`, it was
  `0.052359877559829883`. About one result in ten moves by its last bit.
- A carriage return alone is a line break, as in Lua: a line comment ends at it (it ran on over
  the code after it), a long string keeps it as `\n`, a backslash before it is a `\n`, and
  lines are counted at it.
- `string.dump` and `Script.Dump` refuse a function that holds a string with an unpaired
  surrogate (`"\u{D800}"`). The dump stored U+FFFD in its place, so the function ran with
  another string from bytecode than from source.
- `coroutine.resume` and a `coroutine.wrap` function refuse a coroutine of another `Script`
  ("attempt to resume a coroutine owned by another script"); it ran inside the other script's
  call. The host's `Coroutine.Resume` is unchanged.
- `DynValue.NewString(null)` is the empty string. It made a string value without a string, which
  ended with a `NullReferenceException` as a table key, under `#` and in other places.
- `debug.setupvalue` and `debug.upvaluejoin` refuse a function of another `Script` ("attempt to
  change an upvalue of a function owned by another script").
- The hosts (`ScriptHost`, worker, browser, Java) refuse a dump as text in `validate`, `load` and
  `run` unless the context was created with the new option `allowBytecode`.
- `Script.LoadString` and `DoString` refuse a dump as text (`MoonSharp_dump_b64::...`) while
  `Options.BinaryChunks` is not `Allowed`: a text can be a player's. `LoadStream` and `LoadFile` take
  the host's own dumps as before.
- `Script.CanLoadDump(stream)` says whether a dump is of this version of MoonSharp and Lua, for a host that keeps dumps of downloaded source.
- Dumps have one format (0x171, with a byte of flags for source locations, Luau's instructions and
  Lua 5.5). A dump of any other version is refused with "bad binary format (the chunk was made by
  another version of MoonSharp: compile it again)"; before, the formats of earlier versions loaded
  unless they held a generic `for` ([docs/MIGRATING.md](docs/MIGRATING.md)).
- A `for ... in` over a value that cannot be called says "attempt to call a nil value", as Lua 5.2
  does; it said "attempt to call a nil value near 'for..in'". The interpreter knows that call and
  `...` by marks of the compiler now, never by a name.
- The code of a dump is checked when it is loaded. One that was changed so that the compiler could
  not have written it is refused with "bad binary format (...)"; before, it could fail with any .NET
  exception, end the process or write into its caller's locals. Dumps that `Script.Dump` wrote load
  as before, about a tenth slower ([docs/safe-scripts.md](docs/safe-scripts.md), "Dumps are checked").
- A dump with Luau's instructions loads only where `LuauFeatures` is set, as its source does. A
  string or a file is one dump and nothing after it, and a text that starts with
  `MoonSharp_dump_b64::` is a dump or an error, never source. What the check of a dump needs counts
  against `MemoryLimit`, and `InterruptHandler` can stop it in a script's `load`
  ([docs/MIGRATING.md](docs/MIGRATING.md)).
  `Options.BinaryChunks` is not `Allowed`: a text can be a player's, and nothing checks the code of a
  dump. `LoadStream` and `LoadFile` take the host's own dumps as before.
- **Syntax errors say what is missing**, in Lua's words: "'then' expected near '='", "'end' expected (to close 'if' at line 1)
  near <eof>". Most of them said "unexpected symbol". `function f(a,) end` is refused, as in Lua.
  An error at `..` or `...` names it; it said `'.'` and `'..'`.
- `error(msg, 2)` names the caller that Lua names when the function between them ended in a tail call
  (`return raise(msg)`): the levels do not count a function whose frame Lua has given away. The JSON library lunajson
  reports its parse errors that way.
- `debug.getinfo(level)` counts the same way: such a function is no level and the function it called says `istailcall`, so a helper
  that reads `debug.getinfo(2, "Sl")` finds the line that Lua finds. `debug.traceback` keeps the line of that function and writes
  `(tail call)` behind it; Lua has only `(...tail calls...)` there.
- `require` of a module that does not compile says "error loading module 'x' from file 'x.lua':" before the syntax error, as Lua does.
- A file whose first line starts with `#` loads, whatever follows the `#`; only `#!` did. In a Lua 5.5 script an error of a call
  over several lines names the line of that call (the fourth line of a chain, not the line where the statement starts), and
  `coroutine.wrap` passes `error(404)` on as the number. All three from the official tests of Lua 5.5.1, of which 15 of 29 files
  pass; [the list](src/DevTools/Research/Lua55/official-suite.md) says for each other file what stops it and what is behind that.
  A string that ends inside an escape (`"\x5"`, `'\u{41'`) names the escape and is no "unfinished string"; a negative level is
  "level out of range" for `debug.getlocal` and `debug.setlocal`.
- `debug.getlocal` and `debug.setlocal`, in both versions of Lua: the named locals of a level, the parameters of a function. An
- `debug.getinfo` gives the `source` of a file as `@` and its name with `UseLuaErrorLocations`, as Lua does. busted reads it to find the line
  of a failed test, and gave a line of its own code before. luaunit 3.4 and busted's core print what they print in Lua
  ([libraries](docs/libraries.md)).
  error handler or a test framework can print the locals of the function that failed.
- A wrong argument is named as in Lua: "FILE* expected", and in a Lua 5.5 script "got FILE*" for a file and the `__name` of a
  table's metatable, in every function of the library.
- Four more things of a Lua 5.5 script from the official tests: `pcall(t)` follows a `__call` that is a table with a `__call`, as
  `t()` does; `global _ENV` compiles and the first global used after it is the error; "number (field 'huge') has no integer
  representation" names the variable; and a message says "My Type" for a table whose metatable has that `__name`. `goto.lua` and
  `math.lua` of the suite pass, 15 of 32 files now.
- `src/DevTools/Research/Lua55/official-suite.py` runs the official tests of Lua 5.5.1 and fails when a file that passed stops, or
  stops at another line; `tools/quick-check.sh` runs it.
- Seven small things of a Lua 5.5 script that the official tests of Lua 5.5.1 found: the error of a metamethod that is no function
  names it ("attempt to call a number value (metamethod 'add')"), `tostring` refuses a `__tostring` that returns no string,
  `string.format` takes repeated flags and says "invalid format (too long)" where Lua does, `%s` and `print` use `__name`,
  `coroutine.isyieldable()` is false inside a function that `string.gsub` or `table.sort` calls, `coroutine.close(co)` inside the
  `__close` handler of that close answers true, and the iterator of `ipairs` counts beyond 32 bits when called by hand.
- `tostring` of a table, a function, a coroutine or a file writes its number as Lua writes an address: "table: 0x000000e9",
  where it was "table: 000000E9". Tests that look for "0x%x+" find it.
- `os.setlocale` answers "C" for the C locale and nil for any other, as Lua does where no other locale is installed. It said
  "n/a" to everything, which a library read as success.

### Removed

- `MoonSharp.RemoteDebugger`, the debugger in the browser: its page needs Flash. `MoonSharp.VsCodeDebugger` is the debugger, and `!debug` in the
  `moonsharp` program starts its server ([the lines to change](docs/MIGRATING.md#the-flash-debugger-is-gone)).
- The build symbol `USE_DYNAMIC_STACKS` and branches for platforms that Unity 2021.3 does not have
  ([docs/MIGRATING.md](docs/MIGRATING.md#build-symbols-that-are-gone)).
- The public `LuaBase`, `CharPtr` and `LuaLBuffer` classes (KopiLua's string
  helpers).
- Public names that no host needs: the protocol classes of the VS Code debugger, two methods that `MoonSharpVsCodeDebugServer.Port`
  replaces, and a few of the interpreter ([docs/MIGRATING.md](docs/MIGRATING.md#the-public-api-before-the-first-release-members-that-go)).
