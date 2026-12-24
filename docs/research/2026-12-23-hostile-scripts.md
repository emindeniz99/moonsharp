# Scripts that try to end or hang their host

Date: 2026-12-23. Branch: `fix/hostile-scripts`, based on `next` 8a3cd0a. Tool:
[src/DevTools/Research/Hostile](../../src/DevTools/Research/Hostile/README.md).

Marks: [S] ran, [C] read in the code, [U] an estimate or an assumption.

The goal: no Lua script ends or hangs the process that runs it. What goes wrong is a Lua error or a documented
exception, and the `Script` and others work afterwards. Out of scope: memory, which the library does not limit
([hosting.md](../hosting.md)), and dumps that somebody changed on purpose (below).

## What ended the process or never stopped, and now does not

| Script | Before | Now |
|---|---|---|
| `tostring(t)`, `print(t)`, `("%s"):format(t)`, `error(t)` to the host, with `__tostring = tostring` | process ends | "C stack overflow" |
| `table.unpack(t)`, `concat`, `remove`, `sort` as their own `__len` | process ends | "C stack overflow" |
| `pairs(t)`, `ipairs(t)` as their own `__pairs`, `__ipairs` | process ends | "C stack overflow" |
| `a()` with `__call = pcall`; `pcall(pcall, pcall, ...)` 20,000 times | process ends | `false`, "C stack overflow" from the innermost, as in Lua 5.2 |
| 200 levels of `gsub`, `sort` or a metamethod in C# on a thread of 1 MB or less, Mono | `StackOverflowException`, or the process ends | "C stack overflow" |
| `Table.Serialize` of `${ }` that holds itself | process ends | "table nesting exceeds 200 levels" |
| `load(f)` where `f` is a C# function that never returns nil | never stops | the interrupt handler stops it |
| `json.serialize`, or a result of `ScriptHost`, of a table that holds itself twice at 60 levels | never stops | stops at the time limit |
| `while true do s:upper() end` and other loops over a long string or table | up to 20 s after the limit | within the limit plus one operation |

Exceptions that `pcall` did not catch and that are Lua errors now: a damaged dump in `load` (`FormatException`,
`EndOfStreamException`, `ArgumentException`, `IndexOutOfRangeException`), `...` or a function in `dynamic.eval`,
`__len`, `__lt`, `__tostring` or `__iterator` that cannot be called, an `__iterator` that returns one value,
`package.searchers = { dofile }`, `..` past the longest CLR string, a `\u{...}` escape without a valid code point.

Four wrong results came up on the way: `a + a` raised an error and `#a` broke the VM's stack when the metamethod is
`coroutine.yield`, `"\u{41"` without the brace was a character, `f(1, 2, pcall(tostring, t))` passed two tables
instead of 1 and 2 when `t`'s `__tostring` cannot be called, and `string.format` lost its text when a `__tostring`
called `string.format`.

## Coverage

The `limits` cases ran on .NET, the first 75 of them also on Mono, all other cases on both. The threads had stacks
of 256 KB, 512 KB (Mono), 1 MB (Mono) and 1.5 MB (.NET). The time limit was 3 seconds for a case and 1 for a random
script. A case fails when the process ends or hangs, when another exception than the documented ones comes out, when
the limit is more than a second late, or when the `Script`, a new one, or the count of nested calls does not work
afterwards.

| What | Count | Left on the branch |
|---|---:|---|
| Every grammar rule nested or chained, closed and cut off | 324 cases | nothing |
| Recursion through functions that call back and metamethods, cyclic and shared tables, errors in handlers | 208 | nothing |
| Depth of 26 kinds of recursion | 26 | the table below |
| One operation in an endless loop, on long strings and tables | 129 | one 1.4 s late (50,000 upvalues), one out of memory |
| Odd arguments, dynamic expressions, damaged dumps, prime tables | 105 | three out of memory |
| Library functions at the edges of what they take | 82 | nothing |
| Members of host objects | 26 | exceptions of the members themselves, by design |
| Changed `_ENV`, globals and basic metatables, metamethods that yield or are C# functions | 27 | nothing |
| Source texts with one to five random changes | 80,000 | nothing; they found the `\u{` errors |
| Every library function as every metamethod, callback and operand, in and out of a coroutine | 46 | nothing |
| Random library calls, one script per seed, 3,000 rounds | 2,000 on .NET, 700 on Mono | one out of memory (`string.rep`) |
| Dumps with one to four changed bytes | 10,000 | 4 ended the process, 550 raised another exception, 27 of these broke the `Script` |

The recursion cases also ran on Lua 5.2.4, which raises "C stack overflow" in 28 of them. MoonSharp raises it in 18 of
these and "stack overflow" in 7, where a Lua function calls itself through a library function: that recursion does not
nest in C#, so it stops at the call depth of Lua functions instead. The other three differ for reasons of their own.

## Stack per level

A level is one entry of the native limit of 200: `string.gsub` that calls a Lua function that calls `string.gsub`.

| Runtime, thread | Levels before the error |
|---|---:|
| .NET 8, 1.5 MB and 8 MB | 200 |
| .NET 8, 256 KB | 46 to 82, by kind of call |
| Mono 6.8, 1 MB | 124 to 152 |
| Mono 6.8, 512 KB | 52 to 64 |
| Mono 6.8, 256 KB | 16 to 20 |

- Mono's `RuntimeHelpers.EnsureSufficientExecutionStack` checks nothing [S]. Managed code that runs out of stack
  raises an exception, which a frame can catch when it is at least 64 KB above [S]. So at every fourth level from
  the eighth on a method that needs 128 KB is called in a `try`. When there is enough that takes 0.07 ms. When
  there is not, Mono writes a trace of thousands of frames, 25 ms on a thread of 256 KB, 105 ms with 1 MB [S], so the
  level that failed is remembered until the recursion is back at the eighth.
- The compiler asks less often since `perf/load-and-results`. A level of nested syntax takes at most 0.73 KB on Mono
  6.8, measured on 32 forms of nesting, each on the smallest thread that compiles it at two depths. So it probes at
  the eighth level and then only 16 levels above the lowest one since the last probe, under 12 KB of new stack. The
  call at every fourth level was 35% of the instructions of `load` for a 5 KB source, and the `load` took 3.2 ms instead of
  1.1. The probe itself is 2,048 frames of 48 bytes on this Mono, 96 KB, not 128. `cases/stack.txt`, `syntax.txt`,
  `recursion.txt` and `misc.txt` give the same results with 256 KB, 512 KB and 1 MB as with the old rule, and so does
  each case of `syntax.txt` in a process of its own with 256 KB, where the JIT compiler runs deep in the nesting.
  Not measured: Unity's Mono, ARM64.
- IL2CPP's `SufficientExecutionStack` returns true always, in Unity 2021.3 and 6000.0 [C]. A stack overflow there
  ends the player. Only the count of 200 protects it. A level takes 1 to 2.6 KB on Linux x64, so
  200 levels need up to 601 KB: 1 MB is enough, 512 KB is not
  ([2026-12-23-il2cpp-without-unity.md](2026-12-23-il2cpp-without-unity.md#native-stack)) [S]. ARM64 is not measured.

## Still open

- **Dumps.** MoonSharp reads the code of a dump without checking it. The four that ended the process recursed in
  `ValueStack.VarArgsToDynValue` [S]. A script can build such a text and `load` it, also in `ScriptHost`, whose
  modules include `load`. Since `fix/binary-chunks` a host can refuse the dumps of its scripts
  (`ScriptOptions.BinaryChunks`), and `ScriptHost` does. The code of a dump is still not checked.
- **IL2CPP** on a thread of 512 KB or less, as above.
- **OutOfMemoryException** passes `pcall`, except in the functions that build one long text (`fix/binary-chunks`). Lua
  5.2 has a catchable "not enough memory" everywhere. `Table.Serialize` of a prime
  table that holds itself twice at 40 levels, which only a host can call, fills the memory.
- An exception of a member of a host object, such as `List<T>` for a wrong index or a `Dictionary` for a missing key,
  passes `pcall` and reaches the host as itself. That is documented ([MIGRATING.md](../MIGRATING.md), "Exceptions from
  C# methods called through reflection"), but it lets a script end a host that registers such types and does not
  catch everything.
- Number keys that all have the same hash make a table slow (`i * (2^32 + 1)`); the time limit stops it.

## The last round

`library` found the errors of `\u{...}`, `host` those of array indexes, `environment` those of `coroutine.yield` as
a metamethod, and the random scripts a changed `_ENV` in `dynamic.eval`. `product` came after these fixes and found
nothing, and 1,000 more random scripts on .NET found nothing.
