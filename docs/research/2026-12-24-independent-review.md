# Independent review of the batch of 2026-12-24

Written on 2026-12-24 by reviewers who had not seen this code before. Reviewed: branch `batch/2026-12-24` at
`a14a943`, above all what `git diff origin/master...HEAD` changed (294 files, 21,723 lines added, 3,486 removed).

Method: five reviewers, one area each (VM, compiler with tables and dumps, standard library and numbers, C#
interop with threads and limits, design). Each read the code, wrote a small program for every suspicion and ran
it on this fork and on Lua 5.2.4. The top findings were run a second time by another reviewer.

Everything ran on .NET 8.0.32, Linux x64, against the Release build. **Not run:** Mono, NativeAOT, IL2CPP, Unity,
ARM64, the browser and Java hosts, the source generator and Hardwire.

Marks: [C] reproduced with a program in the folder, [S] read in the code only, [U] not confirmed.

The programs and the full notes of each area are in
[2026-12-24-independent-review/](2026-12-24-independent-review/): `vm/`, `compiler/`, `stdlib/`, `interop/`,
`design/`, each with a `FINDINGS.md`. A `.lua` file runs with the CLI (`src/MoonSharp`) and with `lua5.2`; its
first comment has the expected and the actual output. The `.cs` files of `interop/` run with `./run.sh NN-name`
after a Release build of the interpreter; the others need a console project that references the DLL.

Nothing was fixed here. One finding (B12) was fixed on `fix/unity7-coreclr`, because Unity 7 makes it worse.

## Summary, ranked

1. **The fork is for Unity first and has never run in Unity.** No editor, no player, no phone. Every other point
   is smaller than this one. [S, `README.md`]
2. **Three bugs let a script or a host run wrong code or break the VM's state** (B1 to B3 below): a function of
   one `Script` called in another runs that other script's code; a refused `coroutine.resume` marks a running
   coroutine dead; `pcall` does not catch a tail call request to a value that cannot be called. [C]
3. **The safe choice is not the default.** `new Script()` gives scripts `os.exit`, `io` and `load` of bytecode on
   .NET. A damaged dump passed to `load` throws `IndexOutOfRangeException` into the host, past `pcall`. An endless
   loop never returns unless the host knows `InterruptHandler`. [C, `design/`]
4. **The core is in good shape.** About 1,650 generated programs, 46,000 `string.format` calls, 360,000 numbers,
   3,000 table histories and 330 interop expressions in three access modes matched Lua 5.2.4 or each other. The
   new instruction loop, fused instructions and results without tuples held under everything thrown at them.
5. **The standard library has old bugs nobody looked for**, mostly in `os` and `io`: `os.time` ignores the time
   zone, `math.ldexp` is wrong at the edges, `read("*L")` adds a newline. [C, `stdlib/`]
6. **The package carries the names of upstream.** NuGet id `MoonSharp`, UPM name `org.moonsharp.moonsharp`,
   version 3.0.0.0, a README that describes upstream. There is no release, so nobody can install it. [S]
7. **A `Script` keeps every chunk it loads.** 20,000 small `DoString` calls kept 54.7 MB. A game that calls
   `DoString` per event grows until it dies. Known (chunk-memory note), not in the README. [C, `design/`]
8. **Too much that a Unity developer never uses**: Java in three modes, a browser AOT build, a debugger for
   Flash, Hardwire, 11,000 lines of one-off research programs. Each change pays for them. [S]
9. **The work goes where measuring is easy** (.NET JIT speed, Lua message text). The risk is where measuring is
   hard: IL2CPP, devices, memory over hours. 236 commits in the batch, and CI saw none: it runs on `master` only.

## Bugs, reproduced

Ranked by harm. "Old" means `origin/master` or upstream has it too; the rest came with the batch or was not
checked. File and line are of `a14a943`, under `src/MoonSharp.Interpreter/`.

Status on 2026-12-24, after the review: B1 to B8 and B14 are fixed, and of B15 everything but the refill of the lowest empty slot (B9 to B11 with the fuzzing work, B13 on its own branch; [ROADMAP.md](../ROADMAP.md) has the list and what is left of the damaged dumps). B1, B2, B4, B5 and B7 were fixed first, each with a test that fails before and an entry in [MIGRATING.md](../MIGRATING.md). For B4 the coroutine goes on inside the script's resume; the forced yield is not handed on to the host. The rows below describe the code as it was reviewed.

| # | Bug | How to see it | Cause | Smallest fix |
|---|---|---|---|---|
| B1 | A function or metatable of Script A, reached in Script B through a callback result or a shared table, runs at A's address in B's bytecode: B runs one of its own functions, or the host gets `IndexOutOfRangeException`. Two scripts from one source give no error at all. | `interop/01-foreign-closure.cs`: "A.greet called in B: B.wipe ran" | A closure is an entry address. `Script.Call` and `Table.Set` check the owner; the frame builder does not (`Execution/VM/Processor/Processor_InstructionLoop.cs:1777`, `:1910`). | Compare `closure.OwnerScript` with `m_Script` where the frame is built, and raise the ownership error. |
| B2 | `coroutine.resume` of a coroutine that is running or normal fails, as it should, and then marks it dead. Main becomes "not main"; schedulers that poll `coroutine.status` drop a live coroutine. From C#, `Script.RecycleCoroutine` then accepts it and the host gets `IndexOutOfRangeException`. | `interop/02-resume-running-coroutine.lua` and `.cs`, `vm/03-...lua` | The state check throws inside the `try` whose `finally` sets `Dead` (`Processor_Coroutines.cs:137`, `:217-221`). | Check the state before the `try`, so a refused resume changes nothing. |
| B3 | `pcall(f, x)` where `f` is a C# function that returns a tail call request (`DynValue.NewTailCallReq`, `GetMetamethodTailCall`) for a value that cannot be called: the error passes this `pcall`. Without an outer one it reaches the host; in a coroutine it kills the coroutine. | `vm/02-pcall-misses-tail-call-to-non-function.cs` | The handlers travel as loose arguments until a frame exists; the "attempt to call" branch throws before that (`Processor_InstructionLoop.cs:1822`, `:2317`; `CoreLib/ErrorHandlingModule.cs:65`). | Check the target in `ErrorHandlingModule.cs:65` and return the error result. |
| B4 | A coroutine with `AutoYieldCounter` that a script resumes hands the internal yield request to Lua as a value. The next host `Resume` throws `IndexOutOfRangeException`, or `ArgumentException` past `pcall`. | `interop/07-autoyield-resumed-from-lua.cs` | `coroutine.resume` and `wrap` return a forced yield as a result (`CoreLib/CoroutineModule.cs:76`, `:41`). | Resume again while the result is a forced request. |
| B5 | The guard against two threads in one `Script` is off after any nested call or coroutine. And every refused entry leaks one level of native nesting: after 199 refusals each `Script` on that thread fails with "C stack overflow", new ones too. The count is a thread static, so in Unity 7 it also survives play sessions. | `interop/03-thread-guard.cs` | `LeaveProcessor` clears the owner on every exit (`Processor.cs:170`). `EnterNative()` runs before the check, outside the `try` (`Processor.cs:93`, `Processor_HostCall.cs:25`, `Processor_Coroutines.cs:123`). | Clear the owner when the depth is back at zero. Call `EnterProcessor()` first. |
| B6 | `os.time(table)` reads the fields as UTC, `os.date` writes local time: `os.time(os.date("*t", t)) - t` is -18000 in New York. Wrong on every device that is not on UTC. Old. | `stdlib/01-os-time-ignores-time-zone.lua` with `TZ=America/New_York` | `CoreLib/OsTimeModule.cs:104` | Build the `DateTime` as local time. |
| B7 | An extension method registered after a method's first call wins once, then the old choice returns for good, in every `Script`. | `interop/04-stale-overload-after-extension.cs` | The overload cache is skipped once, never cleared (`Interop/StandardDescriptors/ReflectionMemberDescriptors/OverloadedMethodMemberDescriptor.cs:210-255`). | Clear both caches where the extension list is read again. |
| B8 | `xpcall` with a Lua handler gives "error in error handling" for a stack overflow. The handler never runs; a traceback handler shows nothing for the error where it helps most. | `vm/01-xpcall-handler-lost-on-stack-overflow.lua` | The handler runs before the frames are removed and both stacks are full (`Processor_InstructionLoop.cs:772`, `:954`; `Processor.cs:17`). | Keep a reserve in both stacks for a running handler, as Lua does. |
| B9 | `"\z"` eats too much: `"\z   \n  x"` loses the two spaces after the newline. A wrong string constant, without an error. Old. | `compiler/01-z-escape-eats-whitespace.lua` | `zmode` is never cleared after an escape (`Tree/Lexer/LexerUtils.cs:131-147`). | Clear it in every escape branch. |
| B10 | `math.ldexp(m, e)` is `m * 2^e`: `ldexp(frexp(x))` is infinite for x from 2^1023, `ldexp(0, 1024)` is nan, `ldexp(1, 1.5)` is 4. Old. | `stdlib/04-math-ldexp.lua` | `CoreLib/MathModule.cs:226` | Scale in two steps, truncate `e`. |
| B11 | `string.gsub(s, p, r, math.huge)` replaces nothing; so do 2^63 and 1e100. ROADMAP says such a count replaces every match. | `stdlib/09-gsub-count-math-huge.lua` | `CoreLib/StringLib/LuaPatterns.cs:225` | Treat a count past the range as "all". |
| B12 | `select`, `string.char`, `table.unpack` and `table.concat` with a number past the `int` range depend on the runtime: .NET 10 and ARM64 give other results than x64 on .NET 8. | `stdlib/10-out-of-range-arguments-depend-on-runtime.lua` | Plain casts (`CoreLib/BasicModule.cs:208`, `TableModule.cs:22`, `:346`, `StringModule.cs:78`). | **Fixed** on `fix/unity7-coreclr` (`3ea0a21`). |
| B13 | Files: `read("*L")` adds `"\n"` to a last line without one; line reads split at a lone `"\r"`; `io.tmpfile()` cannot be read back; in `"r+"` a write after a read lands at the end. | `stdlib/05` to `08` | `CoreLib/IO/FileUserDataBase.cs:145`, `CoreLib/IoModule.cs:358` | One fix each; see `stdlib/FINDINGS.md`. |
| B14 | A multi-dimensional array given to a script throws `ArgumentException` in the host, past `pcall`. A number for a `char` parameter arrives as the first digit of its text: 65 is `'6'`. | `interop/05-multidim-array.cs`, `06-number-to-char.cs` | `Interop/Converters/ClrToScriptConversions.cs:206`, `ScriptToClrConversions.cs:167` | Refuse rank above 1; refuse number to `char` or use the code. |
| B15 | Smaller: unpaired surrogates change in a dump; a lone `"\r"` does not end a comment; `os.time` is nil before 1970 and has a fraction; `math.rad(3)` differs in the last bit; storing into the lowest empty slot of a large array costs time in proportion to its length (2,000 stores on 400,000 elements: 1.1 s, Lua 0.001 s). | `compiler/02` to `04`, `stdlib/02`, `03`, `11` | see the area notes | see the area notes |

Known before and still open, seen again: a damaged dump given to `load` fails cleanly when loading, then about
4 of 100 throw `IndexOutOfRangeException`, `NullReferenceException` or `InvalidCastException` when run, past
`pcall`; 14 of 6,000 left the `Script` broken (`compiler/tools-dump-mutation-fuzz.cs`,
`design/02-dump-mutation-default-options.cs`). `ScriptOptions` allows binary chunks from scripts by default.

## Suspicions, not proven

- `Script.GlobalOptions.CustomConverters` is plain dictionaries without a lock; set while scripts run on other
  threads it can break a dictionary being read. [U, `Interop/CustomConvertersCollection.cs:12`]
- `Script.Call(f, DynValue.Void, x)` reaches `...` as void, not nil; a callback and the host can see it, Lua
  code cannot. [U]
- A tuple value has three encodings (a `DynValue`, a stack window, an iterator state). Two readers handle only
  two. No path was found that lets the third escape a generic `for`; a miss would be an `InvalidCastException`. [U]
- Fused comparisons assume the instruction two places on is the one they were fused with, without a check.
  Right for what the compiler emits; a dump goes through fusion again. [U]
- 16 of 6,000 damaged dumps ran past a 3 second limit. Not checked whether those are real loops. [U]

## Design

**Defaults and traps for a game developer** (details and line numbers in `design/FINDINGS.md`, section 1):

- `new Script()` is `Preset_Default`: `os.exit(7)` in a script ended the host with code 7. The hosting layer
  already builds the safe set (`src/Hosting/MoonSharp.Hosting/ScriptHost.cs:40-63`); a plain C# host has no such
  preset to ask for.
- A runaway script freezes the game. `ScriptOptions.InterruptHandler` works well (pcall cannot catch it, the
  script is usable after), but it is off, the README does not name it, and `ScriptInterruptedException` is not a
  `ScriptRuntimeException`, so the usual `catch` misses it.
- `print` writes nowhere in Unity (`Platforms/LimitedPlatformAccessor.cs:159`). The package already calls
  Unity's API in other places; `Debug.Log` is three lines.
- A logged exception has no Lua position: only `DecoratedMessage` has it, and `ToString()` is not overridden.
  The fork's own CLI ends with a C# stack trace for a script error (`src/MoonSharp/Program.cs:118`).
- A C# exception from a host method passes every `pcall` and ends the whole Lua call chain.
- Recursion stops 8 to 9 times earlier than in Lua 5.2 (43,685 levels for `return 1 + f(n-1)`), and the depth
  depends on the number of locals. Tail calls become real only above 65,536 frames. Neither is documented.
- A fraction for an `int` parameter rounds half to even without a word (`I(2.5)` is 2, `I(3.5)` is 4). C# arrays
  and lists are copied to tables, so `obj.Arr[1] = v` is lost without an error. "Async method support" in the
  README means `DoStringAsync`; a C# method that returns `Task` fails when called.
- MIGRATING has 203 sections, newest last. About 15 of them break working code (values from the VM are
  read-only copies, `==` on two `Get` results, `RawGet` returns null). They are nowhere listed together.

**Complexity that does not pay** (`design/FINDINGS.md`, section 2):

- `src/MoonSharp.RemoteDebugger`: 9,753 lines, its only client is a Flash page. Delete it.
- Four interop paths (reflection, compiled expressions, source generator, Hardwire). Freeze Hardwire; drop
  `BackgroundOptimized`.
- Three Java modes and two browser builds. Keep the worker process and the interpreter build.
- Dead in `src/`: `Xamarin`, `Unity/MoonSharp` (a Unity 2019 project), `MoonSharp.Documentation`,
  `moonsharp_netcore`, `.vs`, `MoonSharp/packages` (5.5 MB), three of four solution files, and `#if` symbols that
  no build defines (`ENABLE_DOTNET`, `NETSTANDARD1_6`, `USE_DYNAMIC_STACKS`, a console chain in
  `Platforms/PlatformAccessorBase.cs:77-121`).
- The interpreter DLL grew from 372,224 to 501,248 bytes under a rule that says "no unnecessary code".
- The instruction loop: 83 opcodes, 27 of them fused or loop forms, one 662-line method. The design is sound:
  the original instructions stay, a fused one falls back to them, dumps and the debugger see the originals. But
  operands sit in "free" fields by convention, no test names a fused opcode, and the suite never runs with
  fusion off, although that path exists for the debugger.
- Three near copies of `EnterNative(); EnterProcessor(); try` gave B5. Two overload caches with three rules
  for when they are stale gave B7. Handlers passed as loose arguments gave B3.

**Test gaps:**

- No test with fusion off; no check of loaded bytecode before it runs.
- No test for any of B1 to B8. The cases are small; each fix should bring its test.
- The hunts that found real crashes (hostile scripts, random programs, damaged dumps) are one-off programs.
  None runs in CI.
- No long-run memory test, no test that states the threading contract, nothing on Unity or a device.
- CI does not run on `next` or on the batch.

**Documents that mislead:**

- README, top and bottom, is upstream's text: "99% compatible, only weak tables missing" (see
  `docs/lua-differences.md`), Xamarin, the moonsharp.org tutorials, the NuGet badge of upstream's package.
- ROADMAP: `:243` says the upstream bugs have ignored tests (none is ignored); `:27` says CI fails on size and
  names 431,616 bytes (it warns, at 501,248); `:178` says 10 to 20 times slower than native Lua (one rough run
  here: 0.4 to 3 times `lua5.2` on .NET 8); "In progress" lists finished work.
- Of 22 claims checked, the ones written in the last weeks were right and the inherited ones were wrong.

## What is good

- `DynValue` stayed a class for hosts; the struct is internal. The public API survived a new VM.
- A `Script` is usable after a stack overflow, an interrupt, 300,000 caught errors, 200,000 failed host calls.
- Fusion falls back cleanly under every metamethod, NaN, `-0`, odd keys and yields. Multiple results without
  tuples matched Lua in every position, up to 60,000 values.
- Forced yields, an attached debugger and a dump and reload each gave the same output as a plain run for the
  generated programs.
- The three access modes agree with each other. Eight threads registering and calling at once: 115,200 runs,
  no wrong result. 52 scripts that try to outrun a time limit all stopped within 0.64 s.
- Numbers: the shortest text that reads back, the same on every path, checked on 360,000 values and under a
  Turkish culture. `string.format`, `tonumber`, patterns and `table.sort` match Lua.
- Explicit registration is the default and `docs/registration.md` is right. `docs/lua-differences.md` was right
  on every row tried. The documents say plainly what was never run.
- The corpus runs on .NET, three browsers and Java, with empty known-failure lists. Tools and actions are pinned.

## Direction

The five things that would help users most, in order:

1. **Run it in Unity and on a phone, and fix what falls out.** It is the product; stripping, `Resources`, the
   importer, IL2CPP generics and IL2CPP speed are guesses until then. Size: one hour of the owner, then 3 to 6
   days. First step: open `src/Unity/UnityTestBed` in a local editor with a Personal licence and press play. Do
   not wait for the CI secrets. Then one session in Unity 7 for the list in `docs/unity7.md` (branch
   `fix/unity7-coreclr`).
2. **Fix B1 to B8, each with its test.** They are small, the causes are known, and three of them reach the host
   as CLR exceptions. Size: 2 to 3 days. First step: B2, a move of two checks.
3. **Make the first hour safe.** A sandbox preset for scripts from outside and a README sample that uses it with
   a time limit; binary chunks from scripts off by default; `print` to `Debug.Log`; `ToString()` with the Lua
   position; the CLI catches script errors. Size: 3 days. First step: the `ToString()` override, half a day.
4. **A name, a version and a release.** Own NuGet id and UPM name, a version that cannot be taken for upstream's
   3.0, a tagged preview, a README written for this fork, and "the 15 changes that can break you" at the top of
   MIGRATING. Size: 2 to 3 days plus the owner's choice of names. First step: the owner picks the package id.
5. **Lock down what exists, then free chunk memory.** A test leg with fusion off (1 day), CI on `next` (1 hour),
   the hostile-script and dump fuzzers as a CI job with a fixed seed (1 to 2 days), a check of loaded bytecode
   (3 days). Then option C of the chunk-memory note (5 to 8 days); until then one README paragraph: load once,
   call functions. First step: the push trigger for `next`.

What to stop:

1. Speed work on .NET JIT numbers, until IL2CPP numbers exist.
2. The register VM prototype. Close the decision as "no" and delete its branches and workflow mode.
3. Fixes to the remote debugger, Java in-process hosting, the browser AOT build.
4. New fused opcodes, until the leg with fusion off and the bytecode check exist.
5. Hunts that end as a note and a one-off program. Make each a CI job or leave it.
6. Lua message-text conformance. A Unity user never compares with `lua5.2`.
7. One MIGRATING section per fix. Keep "breaks working code" short and on top; the rest is the changelog.
8. Several branches that edit `Processor_InstructionLoop.cs` at once. One writer for that file.
9. Growing ROADMAP. Keep decisions, next steps and owner items; the changelog has "Done".

## Decisions for the owner

- B1: an error for a function of another script, or make such calls work? The error is the small choice.
- Should binary chunks from scripts be off by default (`BinaryChunks.FromScriptLoader`)? It breaks scripts that
  `load(string.dump(f))`.
- Should `new Script()` stay `Preset_Default` on .NET, with a named safe preset beside it, or change?
- B6 changes what `os.time` returns on every device that is not on UTC. Hosts may have saved such numbers.
- Delete `MoonSharp.RemoteDebugger`, the dead folders, and Hardwire or only freeze it?
- The package ids and the version.
