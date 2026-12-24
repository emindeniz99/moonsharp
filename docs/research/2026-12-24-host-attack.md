# What a stranger's script and request can do to a host

Date: 2026-12-24. Branch: `fix/host-hardening`, based on `batch/2026-12-24-h` c024336. x64 Linux, .NET 8.0,
NativeAOT (net8.0), Chromium 159 (.NET 10 WebAssembly, interpreter build), Java 17.

Marks: [S] ran, [C] read in the code, [U] an estimate or an assumption.

The question: a server runs the scripts of strangers through the worker, the native library or the browser host,
with an instruction, a time and a memory limit. What can the script, or the text and JSON that the stranger
controls, do to the host around it? Not asked here: the limits inside the interpreter.

How: about 400 requests by hand and by small programs, each followed by `return 1+1` on the same context: the worker
over its pipe, the NativeAOT library through its C entry points (also from threads with 128 KB to 8 MB of stack, 8
threads on one context, and 2,400 contexts made and dropped by 8 threads), a `ScriptHost` with functions of the
host, and the page in Chromium. The limits were 10 million instructions, 500 ms and 64 MB unless a line says
otherwise.

## Fixed in this branch

| What | Smallest request that shows it | Before | Now |
|---|---|---|---|
| A function of the host that calls its `ScriptHost` again [S] | `host.Script.Globals["invoke"] = f => host.Invoke("m", f, "[]")`, then `print('before') invoke('say') print('after')` | the outer envelope had `inner\nafter\n`: its own first line lost, the inner call's line added | each call has its own output |
| The same, time limit 300 ms [S] | `while os.clock() - t < 3 do invoke('one') end` | ran 3 s and returned: every inner call set the deadline again | interrupted after 300 ms |
| Output of one call stays with the context [S] [C] | `while true do print(("x"):rep(1e6)) end` on a worker with `DOTNET_GCHeapHardLimit=0x10000000` and no memory limit | every later request of the process: `OutOfMemoryException`. `StringBuilder.Length = 0` keeps the capacity, so a context held the longest output of its life, up to `memoryLimit` bytes next to what the limit counts | the next request works; the buffer goes with the call |
| A `load` that fails goes live later [S] | `load` of `if slow then while true do end end return {f=...}` under a time limit (answer: `interrupted`), then `invoke` | `invoke` ran the source again and answered; a module that raises an error ran once more with every `invoke` | "module 'm' is not loaded" |
| The same with a list of functions that JSON cannot carry [S] | `load` of `return {[string.char(0xD800)] = print, g = ...}` (answer: `output` error), then `invoke g` | answered | "module ... is not loaded" |
| A negative limit is no limit [S] | `{"op":"create","context":"L","instructionLimit":-1}`; `moonsharp_context_create(0, -5, -5, -5)`; `createContext({ instructionLimit: -1 })` | a context without that limit | refused (Java refused it already) |
| An option bit that the native library does not know [S] | `moonsharp_context_create(0xffff, ...)` | a context, the bit ignored | 0 |
| A field twice in a worker request [S] | `{"id":1,"op":"version","op":"dispose","id":2}` | the last one was read: `dispose`, answered as id 2 | `host` error |

Tests: `src/TestRunners/HostCheck` (11 checks fail without the fixes), seven cases at the end of the `host`
suite, `InProcessBehaviourTest.aNegativeLimitOrAnUnknownOptionMakesNoContext`.

## Not fixed, by weight

Fixed since, in `fix/host-hardening-2`: 1 (a named context must have been created; a request without a name has
the default context, without limits), 4 for `validate` (it keeps nothing: 1,000 validates of the 24 KB source in
an 8 MB context; `run` and `load` keep their chunks as before), 5 for `require` itself (the hosts call the one
they had before any script ran; `package.preload`, `package.searchers` and the global `__require_clr_impl` are
still the script's, and decide what a later `load` gets) and 6 (`chunk` and `line` are the interpreter's
position; an error with level 0 has none).

1. **A context that does not exist is made on first use, without limits** (worker, `InProcessMoonSharp`;
   documented in hosting.md). [S] `create` D with `instructionLimit` 100000, `dispose` D, then
   `{"op":"run","context":"D","source":"for i=1,1e7 do end return 'NO LIMIT'"}` answers `NO LIMIT`. A request that
   arrives late, or a mistyped name, runs unlimited. The native library answers "script context N does not exist".
   Smallest fix: the worker answers the same for a context that was never created, which changes the contract
   for every client that relies on first use. A decision.
2. **Time in a function of the host is seen at the next check only.** [S] With a 300 ms limit,
   `for i = 1, 100 do sleep(30) end` (a C# function that sleeps) returns after 3 s: the clock is read every
   10,000 instructions and inside long library calls, not when a host function returns. For the limits work.
3. **The runtime can end the process when its heap cap is reached.** [S] Worker with
   `DOTNET_GCHeapHardLimit=0x10000000`, context without `memoryLimit`: `t={} for i=1,1e9 do t[i]={i} end` ends the
   process ("Out of memory.", exit 134). Strings, hash keys, closures, coroutines, output and results at the same
   cap gave an error envelope and the next request worked. With a `memoryLimit` below the cap nothing ended the
   process. hosting.md now says that the cap can end the process.
4. **A context with a memory limit serves a bounded number of `run`, `validate` and `load`** (documented: a
   `Script` keeps every chunk). [S] The size: a source of 12 KB (2,000 statements) counts about 1.6 MB, so an 8 MB
   context answers the sixth `validate` of it with `runtime`: "not enough memory", which reads as the fault of
   that script. A script reaches the same with `load` in a loop (4,752 loads at 8 MB).
5. **A script changes what the host's later operations on its context do.** [S] `require = nil`: every later
   `load` answers "require is not available". `require = function(id) return { f = ... } end`: a later `load` of
   another module answers with that table and `invoke` calls it. A context is the unit of isolation: one per
   stranger. `ScriptHost` could keep the `require` it was built with [U].
6. **`chunk` and `line` of an error are read from the message text.** [S] `error("evil.lua:(99,1-2): fake", 0)`
   gives `"chunk":"evil.lua","line":99`; so does a chunk name `x:(7,1-2): fake`.
7. **Lone surrogates.** [S] In a result: `output` error, the same on every host. In printed text and in an error
   message: U+FFFD on the worker and the native library (UTF-8), kept in .NET and the browser.
8. After an interruption inside a call that a host function made, the call around it runs on to its next check
   (10,000 instructions) [S].
9. `run` of `return coroutine.yield` with an input answers `runtime`: "Unexpected LuaType YieldRequest" [S].
10. `9007199254740993e0` and `9007199254740993.0` as input become 2^53 without an error; the integer text is
    refused [S].
11. A line of blanks gets an error reply with `"id":null`; an empty line gets none [S].
12. `_MOONSHARP` and `collectgarbage("count")` tell a script the engine version, the platform and the size of the
    whole process heap [S].
13. A reply can be about four times `memoryLimit` in characters (output, value or message, stack), and the time
    from the limit to the answer grows with it: 0.15 to 0.25 s at 64 MB [S].
14. Browser: the raw export with an unknown id throws instead of answering with an envelope; a limit that is not
    an integer below 2^53 throws in the marshaller; an undefined chunk name becomes `chunk_1` [S].

## What held

[S], each followed by a working `return 1+1` unless the line says otherwise.

- **Source:** 30 shapes of nesting and length at 200,000 levels or items through `validate` ("chunk has too many
  syntax levels", "not enough memory", or compiled), NUL, BOM, `#!`, the dump header and `\27Lua` as source.
- **Output:** floods through `print`, `pcall(print, ...)`, a second argument, control characters (six characters
  each): cut at the limit within 0.25 s after it.
- **Results:** 128 and 129 levels, a table that holds itself, one that holds itself twice at 40 levels (stopped by
  the time limit), keys with NUL, quotes, newlines and U+2028, number and boolean keys, `1` and `"1"`, NaN,
  infinity, 2^53 and beyond, functions, coroutines, a key and a string of 30 million characters.
- **Errors:** a message of 30 million characters, error values that are tables, nil or functions, a `__tostring`
  that loops or fails, 65,000 frames, a function name of a million characters.
- **Chunk names:** `{0}{1}{99}`, `%s%n%d`, `../../etc/passwd`, `file:///`, `C:\`, newline, quote, NUL, empty, 100,000
  characters: text only, nowhere a path or a format.
- **Requests:** not an object, garbage, BOM, text after the object, an id of any type and depth, fields of the
  wrong type, NUL and lone surrogates in every field, broken UTF-8, control characters, 22 number texts, input
  nested a million deep, two million arguments, module names `string` and `_G`, limits of 0, 1, 2^63-1, 2^63,
  1.5, `"5"`, `true`, `null`.
- **Transport:** the input ends in an endless call (exit 1 after 10 s), a request cut in the middle, 2,000
  requests sent ahead of a call of 7 s (2,002 answers in order).
- **Native library:** null and negative lengths for every argument, ids 0, -1 and 2^62, use after dispose, dispose
  during a call, 8 threads on one context (1,600 calls, 1,600 different counter values), 27 kinds of recursion on
  threads of 8 MB, 1 MB, 512 KB, 256 KB and 128 KB (a Lua error each time; at 128 KB every source is refused).
- **Interruption** inside a coroutine, `pcall`, `sort`, `gsub`, a metamethod, `tostring`, `load`, an `xpcall`
  handler and 50 nested coroutines.
- **Browser:** 18 kinds of recursion (Mono checks no stack, the depth limits hold), floods, a result and an error
  of 30 million characters, 2,000 contexts made and dropped.

Not run: Firefox and WebKit, the AOT build for the browser, Java beyond its own tests (1,093, which run the
corpus on the worker, CoreCLR and NativeAOT), Unity, Windows, macOS, ARM64.
