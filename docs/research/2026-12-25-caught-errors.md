# What an error costs that a script catches

Measured on 2026-12-25, x86-64 Linux with 4 cores: IL2CPP code of Unity 6000.0 with its incremental collector, Mono, NativeAOT and .NET 10,
Lua 5.5, register code. "Old" is 45cdabe2, "before" is `batch/2026-12-25-h` (4b106f7f), "after" is this branch. Marks as in the [README](README.md).
Not run: a phone, ARM64, Unity itself.

## Why it got slower

`pcall(error, "x")` took 1.80 of the time of 45cdabe2 on Mono and 1.16 as NativeAOT code on x64 [C] (1.81 and 1.30 were measured on ARM64). On IL2CPP it took
0.93 [C]: there the two cancel out, because other work of the same days made errors cheaper.

Each error made a list of the calls that ran, and it made it twice: `error` made one to find the place for its message, and the loop
that caught the exception made one for `InterpreterException.CallStack`. Since 22226a51 a function without a name keeps only its position, and its
text "&lt;main.lua:12&gt;" is made when somebody asks. That is right for a load, but both lists asked, for each such function on the stack [C]. It was no
check worth a price: nobody can see either list when a `pcall` catches the error.

`perf/error-names` (51d7a524), written at the same time, makes that text only once for each function. That is in the batch too and helps the errors that
still get a list; the table below is without it. On top of it, as IL2CPP code (cc9001ea against 8c1829b7, four link orders, two series) this change still
takes `pcall(error, "x")` to 0.48 of the time, `error("x")` in a function to 0.42, five calls deep to 0.35, `error(t)` to 0.59, an index of nil to 0.57, `xpcall`
to 0.48 and a library function that throws to 0.87 [C].

## What was done

1. `error` walks up only as far as its level, without a list (`Processor.LocationOfLevel`).
2. An error that a `pcall` of the same loop catches gets no list. The loop looks for the handler first. An error that leaves the loop, for the host or
   for a C# function in between, has the list as before, and so has every error while a debugger is attached.
3. The position and the message of an error of the VM are joined and not formatted.

Nanoseconds, least of many runs, IL2CPP with four link orders in two series that differ by 0.02 at most [C]:

| | IL2CPP before | after | | Mono, old | before | after | NativeAOT, old | before | after |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| `pcall(error, "x")` | 1,801 | 785 | **0.43** | 592 | 1,066 | 421 | 627 | 729 | 376 |
| `error("x")` in a function | 5,697 | 2,230 | **0.39** | 2,232 | 3,100 | 1,693 | 2,065 | 2,249 | 1,065 |
| the same with level 0 | 4,474 | 1,656 | **0.37** | 1,501 | 2,322 | 889 | 1,675 | 1,845 | 851 |
| `error(t)`, a table | 3,198 | 1,746 | **0.55** | 1,352 | 1,861 | 1,132 | 1,255 | 1,400 | 885 |
| `error("x")` five calls deep | 8,128 | 2,661 | **0.33** | 3,399 | 4,308 | 2,268 | 3,212 | 2,723 | 1,636 |
| `xpcall` with a handler | 6,300 | 2,782 | **0.44** | 2,582 | 3,514 | 1,968 | 1,756 | 1,891 | 1,286 |
| `t.x.y`, x is nil | 4,732 | 2,577 | **0.54** | 2,189 | 2,815 | 2,051 | 1,230 | 1,406 | 1,075 |
| `assert(false, "x")` | 4,180 | 2,250 | **0.53** | 1,886 | 2,448 | 1,634 | 1,272 | 1,336 | 1,043 |
| `string.rep()`, thrown | 14,405 | 12,319 | **0.85** | 8,299 | 8,778 | 8,167 | 8,371 | 7,521 | 7,393 |
| a C# method that throws | 34,063 | 31,147 | **0.93** | | | | | | |
| `pcall` without an error | 150 | 146 | 0.99 | 161 | 167 | 169 | 151 | 151 | 152 |

Garbage of one error on .NET: `pcall(error, "x")` 984 to 384 bytes, `error("x")` in a function 2,528 to 824, 50 calls deep 12,624 to 824,
`t.x.y` 1,712 to 1,016 [C].

Levels 0 to 9 of twelve kinds of error under seventeen kinds of callers in pairs (tail calls, `pcall`, `xpcall` with `debug.traceback`, coroutines, metamethods,
`table.sort`, `string.gsub`, loaded chunks), 17,304 programs, give the same text before and after, with both engines, as Lua 5.5 and as 5.2 [C].

## Where the rest goes

`error("x")` in a function takes 22,800 instructions as IL2CPP code, 57,100 before [C], the collector's share in each part:

| | |
|---|---:|
| The text of the message: position, numbers, two strings | 44% |
| The rest of `error`: arguments, the place, raising | 12% |
| The exception object, which carries the error and is not thrown | 7% |
| Finding the handler, taking the frames down, the results of `pcall` | the rest |

**A .NET exception where one is still thrown** is another world: `string.rep()` without an argument takes 170,000 instructions, and 81% of them are
il2cpp's: half of all for walking the C# stack for the trace, a quarter for unwinding it [C]. That grows with the depth of the C# stack, not with
that of the script. Library functions throw for wrong arguments, deep in the code that reads them; `error`, `assert` and the errors of the VM do not throw.

**A C# method called through reflection** costs 453,000 instructions when it throws, because its exception is raised four times on the way: by the method,
twice around the call of reflection, and once by the library, which takes it out of the `TargetInvocationException` [C]. Generated bindings call the method
directly [U: not measured here]. A method that fails often, as part of its work, should return nil and a message, as Lua's own `io.open` does.

## Run it again

[VmLoops](../../src/DevTools/Research/VmLoops/README.md) has the cases as `errors.lua`: `OPS=src/DevTools/Research/VmLoops/errors.lua` with `count.sh`, or the file as the argument of the program.
