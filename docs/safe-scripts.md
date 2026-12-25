# Running scripts you do not trust

What a script can try against its host, what stops it, and the test that proves it on .NET. `new Script()` has `load`,
reads Lua files with `require` and `dofile`, and has no limits: it is for your own scripts. For a stranger's there is one call.

## Settings

A .NET or Unity host that uses `Script`:

```csharp
using System;
using MoonSharp.Interpreter;

var script = Script.CreateSandboxed();

try { script.DoString(code); }
catch (ScriptInterruptedException) { Log("out of time"); }
catch (InterpreterException e) { Log(e.DecoratedMessage); }
catch (Exception e) { Log(e.ToString()); }                    // thrown by a C# function that you gave to the script
```

What it sets, and how to name another value:

| | Default | Why, and when to change it |
|---|---|---|
| `modules` | `Preset_SoftSandbox` without `dynamic` | All of Lua that stays inside the script: `pcall`, metatables, coroutines, `os.time`, `os.date` and `json` too, so that a mod does not miss something and its host does not leave the safe call. `IO`, `OS_System` and `Debug` are refused with an exception |
| `timeLimitMs` | 100 for each call from C#, and as much for compiling a text that you load | Long enough to load a mod, short enough that a player sees a hitch and not a frozen game. **A frame has 16 ms:** set `script.TimeLimitMs = 5` once the script is loaded and you call its functions in each frame. 0 is no limit |
| `memoryLimit` | 16 MB | Far more than a mod's own tables take, and little enough for a phone: the attacks below took a process from 37 to 84 MB at most, with 64 MB to 195. A text of 100,000 characters compiles, one of a million does not. 0 is no limit |
| `languageVersion` | that of `Script.DefaultOptions` | |

```csharp
var mod = Script.CreateSandboxed(timeLimitMs: 500, memoryLimit: 32 * 1024 * 1024);
mod.DoString(code);        // half a second for loading
mod.TimeLimitMs = 5;       // from the next call on

var rules = Script.CreateSandboxed(CoreModules.Preset_HardSandbox);   // the short list
```

- **The default leaves out** `load`, `require`, `dofile`, `loadfile`, `io`, `debug`, `dynamic` and the functions of `os` that reach the system.
- **`Preset_HardSandbox` leaves out** `pcall`, `xpcall`, `setmetatable`, `getmetatable`, `rawget` and its kin, `coroutine`, `os` and `json` as well.

A `DoString` can take up to twice the time limit: once for compiling the text and once for running it. The first call of a process that
comes to its limit gets it once more, because .NET and Mono compile the engine while the first script runs, for 0.1 to 0.2 s. With a limit of a few
milliseconds, call `Script.WarmUp()` and each function of the mod once with a larger one. An IL2CPP player has nothing to compile.

What cannot be named, because a sandbox without it has a hole. Each is a property that you can change on the script afterwards:

- **No bytecode**, `Options.BinaryChunks = BinaryChunks.Refused`.
- **Read-only libraries**, `MakeLibrariesReadOnly()`. A table that you add to `Globals` later is writable for the script. Set its
  `ReadOnly`, or call `MakeLibrariesReadOnly()` again after you have added your tables.
- **No files for `require`.** With `CoreModules.LoadMethods` a script has `load`, `require`, `dofile` and `loadfile`, and they find no
  file until you set `script.Options.ScriptLoader` to a loader that knows only your scripts
  (`new UnityAssetsScriptLoader(dictionary)`). The loader of `new Script()` reads the disk on .NET. `script.DoFile` uses the same one.

What it costs on .NET 10 ([measured](../src/DevTools/Research/Sandbox/README.md)): nothing in the instructions, 30 ns more for a call
from C#, 2 µs more to create the script. The memory limit costs nothing that we could measure while a script holds little. One that holds
more than half of its limit and makes garbage all the time took three times as long, because its memory is measured again and again: give it four times what it
holds. On a phone nothing of this is measured yet.

The same limits are there for a script that you create yourself: `TimeLimitMs`, `MemoryLimit`. `Options.InterruptHandler` is for
what they cannot say, such as a number of instructions, which is the same on every device, or a button "stop". It works next to the time limit.
Both see the time in your own C# functions, but only between two calls of them: a function that takes a second is not cut short. A stop is final:
when your function calls the script again and catches every exception, the script still ends, and the next call from outside starts anew.
The error of `MemoryLimit` is a Lua error, which a script and your code can catch; the next allocation raises it again when nothing was given back.
A script that [waits for C#](await.md) has the whole time again when it goes on.

**Bytecode.** A text is source, never bytecode: with the default,
`BinaryChunks.FromScriptLoader`, `load` refuses a dump, and so do `DoString` and `LoadString` for a text that starts with
`MoonSharp_dump_b64::`. Do not set `Allowed` where a text can come from a player.
The default takes bytecode from your own `DoFile`, `LoadFile`, `LoadStream` and `RequireModule`, and from `require`, `dofile` and `loadfile`
of a script: set `script.Options.BinaryChunks = BinaryChunks.Refused` when you ship none, or when a script can write where the loader reads.
**Dumps are checked.** The code of a dump is checked when it is loaded, whoever loads it, before any of it runs: every
local, upvalue, constant and jump exists in its function, the value stack has the same depth on every way to an
instruction, and what the interpreter knows by a mark or a place (`...`, the call of a `for ... in`) is where the
compiler puts it. A dump that does not prove this is refused with the syntax error `bad binary format (...)`; nothing
is repaired. A dump that passes runs under the same sandbox table, limits and error kinds as source: eight million
changed dumps (one million with random bytes, seven million changed by a tool that knows the format) were refused, ran
or failed as a script fails, with no other exception, no call left on the stacks and no value from outside their
table ([research/2026-12-24-checked-bytecode.md](research/2026-12-24-checked-bytecode.md)). Two things a dump can
still do that its source could not: carry names and line numbers that are not those of any file (they show in error
messages and in the debugger, and nothing runs differently for them); and hold instructions in an order that no source
compiles to, such as a jump into a loop, which runs as the instructions say. A dump of another version of MoonSharp
is refused whole. The register code in a dump, which the faster engine runs, has rules of its own at the same load, and a
function that breaks one is refused with the dump. One refusal could meet a script of your own: `the function ... is too costly to
check; send this script as source`. The check has a budget for each function. Three of 10,500 random programs went over it, each with a
table of several thousand values and conditions and calls among them; the compiler was repaired for those, and no source is known to
reach the budget now. If one does, ship that one script as source
([research/2026-12-24-checked-register-code.md](research/2026-12-24-checked-register-code.md)). Those rules were written
and tested by one author, with 5.9 million changed dumps; the author of the engine read them, and nobody else has read the
engine's instruction loop against them. The check is new, and two readings after its author's attacks still found faults that the attacks
could not see (a check that took seconds, memory that was not counted, a `<close>` variable left unclosed; all
repaired): set `Refused` where scripts need no dumps. One call loads a dump without the check, `Script.LoadVerifiedDump`: only the
host can call it, for one stream, and it is for bytes whose signature or signed hash the host has checked itself
([script-updates.md](script-updates.md#limits)). Nothing that a script calls and no option of a `Script` turns the check off.
The same module has `dofile`, `loadfile` and `require`, which read through `script.Options.ScriptLoader`: set a
loader that knows only your scripts.

`os.execute`, in `CoreModules.OS_System`, which `Preset_Default` has and `new Script()` has not, starts no program on .NET Core and later, in Unity, or on Mono
under Linux and macOS: it returns nil. On the .NET Framework and on Mono under Windows it runs the command with `cmd.exe`.

**The types you register are the other half.** A script calls every public member of a registered type, with any argument. Unity's
classes do not show it the methods that call C# by a name in text ([which](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)).
Do not register `System.Type`, `MethodInfo` or another class of `System.Reflection`: `Type.InvokeMember` and `MethodInfo.Invoke` call
anything. A command and a menu item write [a list of everything that a script can reach](registration.md#a-list-of-what-a-script-can-reach),
with such members marked; keep it in version control. One object is enough for the static members and the constructors of its type: `player:GetType()` and
`player.__new()`. `[MoonSharpHidden]` takes a member out, and `RegisterProxyType` shows a class of yours in place of the real one. Each way
to bind was [tried with a script that calls everything](research/2026-12-25-sandbox-bindings.md). Do not use `InteropRegistrationPolicy.Automatic` here.

The JSON hosts (command line worker, browser, Java) take `timeLimitMs`, `instructionLimit` and `memoryLimit` when they
create a context ([hosting.md](hosting.md#limits)). They have `load`, refuse dumps in it and from the host (unless the context was created with `allowBytecode`), and read modules only
from the host.

The [library's loops](../src/TestRunners/LibraryLoops/Program.cs) are read by a test: one whose length a script chooses reports its work to the
time limit, or stands on [a list](../src/TestRunners/LibraryLoops/reasons.txt) with the reason why no script can make it long. The same holds for buffers.

## Attacks

"Time" is `TimeLimitMs`, "memory" is `MemoryLimit`; `CreateSandboxed` sets both. The host sees one of three things:

- **stopped**: `ScriptInterruptedException`, or the error kind `interrupted` from a JSON host. The script sees nothing,
  because `pcall`, `xpcall` and `coroutine.resume` do not catch it.
- **error**: a `ScriptRuntimeException`, or the kind `runtime` (`memory` for "not enough memory"). The script gets the same message from `pcall`.
- **syntax error**: a `SyntaxErrorException`, or the kind `syntax`. A script that calls `load` gets nil and the message.

After each of these the same `Script` runs the next call, and other scripts are not affected. Two attacks leave it
without memory: a script that keeps its table or string in a global (set the global to nil from C#, or make a new
`Script`), and `load` in a loop (make a new one).

| Attack | What stops it | What script and host see | Test |
|---|---|---|---|
| Endless loop | time | stopped | `Hostile_EndlessLoop` |
| Endless recursion | nothing to set; memory, when the stack does not fit (up to 33 MB) | error "stack overflow" or "not enough memory" | `Hostile_EndlessRecursion` |
| Endless tail recursion | time; memory, when the stack does not fit | stopped, or error "not enough memory" | `Hostile_EndlessRecursion` |
| Endless recursion through `gsub`, `table.sort` and other C# functions | nothing to set: 200 levels | error "C stack overflow" | `Hostile_EndlessRecursion` |
| Table that grows forever | memory | error "not enough memory" | `Hostile_GrowingTable` |
| String that grows forever, by `..`, `gsub`, `table.concat` or `json.serialize` | memory | error "not enough memory" | `Hostile_GrowingString` |
| `string.rep` with a huge count | memory | error "not enough memory" | `Hostile_StringRep` |
| `string.rep` in a loop that keeps nothing | time | stopped | `Hostile_StringRep` |
| Source nested 100,000 levels deep | nothing to set | syntax error "chunk has too many syntax levels" | `Hostile_DeepNesting` |
| JSON or tables nested deep, for `json.parse` and `json.serialize` | nothing to set: 200 levels | error "json nesting exceeds 200 levels" | `Hostile_DeepNesting` |
| Pattern that backtracks for years | time; an instruction limit does not stop it | stopped | `Hostile_PatternBacktracking` |
| A long text, name or path list for a library function, so that one call works or grows without end | time, memory | stopped, or error "not enough memory" | `Limits_AFunctionAsksForMemoryBeforeItTakesIt` and the rest of `LibraryLimitTests` |
| Coroutines without end, kept | memory | error "not enough memory" | `Hostile_CoroutineFlood` |
| Coroutines without end, dropped | time | stopped | `Hostile_CoroutineFlood` |
| Coroutine that starts a coroutine, and so on | nothing to set: 200 levels | error "C stack overflow" | `Hostile_CoroutineFlood` |
| Catching the error of a limit and going on | time | stopped | `Hostile_CatchingTheLimitError` |
| Replacing `string.format` or the metatable of strings | `MakeLibrariesReadOnly` | error "attempt to modify a read-only table" | `Hostile_OverwritingLibraryFunctions` |
| Replacing the global `print` | globals of its own for each chunk ([hosting.md](hosting.md#read-only-libraries)) | no error; other chunks keep theirs | `Hostile_OverwritingGlobals` |
| `load` of a long text, or of a function that never ends | memory | error "not enough memory" | `Hostile_LongLoad` |
| `load` of short texts in a loop | memory | error "not enough memory" when the script keeps the functions. Of the other chunks a `Script` keeps the name only, 130 bytes or so. When names fill the limit, every call fails from then on: make a new `Script`, or use an instruction limit, which stops the script earlier. | `Hostile_LongLoad` |
| `load` of a changed dump | the default, or `BinaryChunks.Refused` | `load` returns nil | `Hostile_LongLoad` |
| A dump in a file that you run with `DoFile` | `BinaryChunks.Refused` | error "attempt to load a binary chunk (ScriptOptions.BinaryChunks is Refused)" | `BinDump_HostCanRefuseTheDumpsOfScripts` |
| A dump as the text for `DoString` | the default, or `BinaryChunks.Refused` | error "attempt to load a binary chunk (mode is 't')" | `BinDump_ATextFromTheHostIsADumpOnlyWhereDumpsAreAllowed` |
| Metamethod that calls itself | nothing to set: 200 levels | error "C stack overflow" | `Hostile_MetamethodLoops` |
| Table that is its own `__index` or `__newindex` | nothing to set | error "loop in gettable", "loop in settable" | `Hostile_MetamethodLoops` |
| Metamethod that never returns | time | stopped | `Hostile_MetamethodLoops` |
| Files, processes, environment variables | the modules of `CreateSandboxed` | the functions are nil | `Hostile_FilesAndProcesses` |

The tests are in
[HostileScriptTests.cs](../src/MoonSharp.Interpreter.Tests/EndToEnd/HostileScriptTests.cs). For the JSON hosts, the
corpus has the suites [hostile](../src/Hosting/fixtures/hostile.suite.json), with these attacks in one context, and
[memory-limit](../src/Hosting/fixtures/memory-limit.suite.json), with the texts that the host makes: long
output, a result or an error message that is longer as JSON, long function names in a deep stack. The browser and Java
run the same files.

## What is not protected

- **The memory of the process.** The limit counts what a script holds. Garbage, and the copies that a host makes of a
  text, come on top; in a Unity player plan for [three times the limit](hosting.md#memory). With a limit of 64 MB, single scripts took a worker to 470 MB (.NET 8). Cap the process too
  ([hosting.md](hosting.md#memory)).
- **Your own functions.** A C# function that a script can call has no limits. Memory behind userdata does not count. An
  exception that is not a `ScriptRuntimeException` passes `pcall` and reaches the host as it is, not as an `InterpreterException`: a script that calls
  `player:SetName(nil)` ends in your `ArgumentNullException`. Catch `Exception` around the call, or check the arguments.
- **What a script gives to your functions.** Reading a table runs no code of the script: `Get`, the indexer, `RawGet`, `Length`, `Pairs`
  and the conversions do not ask its metatable. Code of the script runs when you call something of it: `Script.Call`, a function that you took as a delegate, and
  `CallbackArguments.AsStringUsingMeta`, which calls `__tostring`. The script still chooses every key, type and length, so take numbers and text where you can and check them.
- **Your events.** Each function that a script adds to an event of yours is a call with the whole time limit, and nothing limits how many it adds:
  30 of them can hold one `Died?.Invoke()` for 30 times the limit. One that fails or is stopped throws out of it. Let a script add to an event only through a function of yours that counts.
- **The clock.** A script sees the time and the time zone of the machine, through `os.time`, `os.date` and `os.clock`. `Preset_HardSandbox` has none of the three.
- **The size of one long `load`.** Compiling is counted while it runs, so the limits of memory, time and instructions stop
  it. But it takes far more than its text: 110 to 210 bytes per character at its peak, and it keeps 60 to 120. With 64 MB, texts of
  0.3 to 0.6 million characters still compile, in 0.3 s, and the managed heap goes to 80 to 140 MB (.NET 8, Linux x64).
- **Scripts that share a `Script` or a context.** They share its memory: one that fills it leaves nothing for the
  others. Read-only libraries protect functions, not globals or your own tables inside tables. Use one `Script` for
  each author.
  One of them can also decide what a later one gets ([hosting.md](hosting.md#scripts-that-do-not-trust-each-other)).
- **Library functions in the JSON hosts.** They have no option for read-only libraries, so a script can replace
  `string.format` for later calls in its context.
- **What `print` writes in a plain `Script`.** It goes to `Options.DebugPrint`, call by call. The JSON hosts limit it.
- **Text in errors.** A script chooses its messages, chunk names and function names, and how long they are. An
  exception holds at most 200 stack frames. Cut the texts before you log them.
- **Load on the machine.** A script may use its whole time limit in every call. Limit how often it is called.
- **The `debug` module, `io` and dumps.** Do not give any of them to a script that you do not trust. Reading a file asks no limit.
- **Small thread stacks under IL2CPP.** 200 levels of C# calls need up to 637 KB on Linux x64 and 705 KB on ARM64
  ([measured](research/2026-12-24-il2cpp-arm64.md#native-stack) before the register engine). On a smaller stack the player ends. A thread that
  you start yourself for scripts gets 1 MB or more.

The tests that the tables name are part of the suite that runs on .NET, Mono, NativeAOT and as IL2CPP code.
