# A script could end the process on Mono for ARM64

Date: 2026-12-25. Found by the ARM64 run of `45cdabe2`: Mono's unit suite ended with a segmentation fault on a Linux ARM64 server, in
`Lua55_ACSharpCloseRunsAtTheLastNativeLevel`, with the register engine and with the stack engine.

## What was wrong

- Mono's `EnsureSufficientExecutionStack` never refuses, on x64 and on ARM64 [C]. So `HasStackLeft` uses 96 KB of stack at every fourth level and
  catches the `StackOverflowException` when they are not there.
- **Mono 6.8 on ARM64 Linux raises no such exception. The process ends** [C]. A C# method of five lines that only calls itself does it, so it is
  Mono's and not ours. The probe that should protect a script was what ended the process.
- A thread of 256 KB, of 512 KB and of 1 MB: all three ended. At 1,280 KB and more all 200 levels ran.
- **Mono 6.14 on macOS (Apple M1) is not affected** [C]: the same tests pass there, 2,302 passed and 0 failed. Whether the system or the
  version makes the difference is unknown, and so is what the Mono of Unity's editor does on an Apple machine [U].

| Thread | Before, ARM64 Linux | After | x64, unchanged |
|---|---|---:|---:|
| 256 KB | the process ends | 13 levels | 24 levels |
| 512 KB | the process ends | 50 | 76 |
| 1 MB | the process ends | 123 | 176 to 180 |
| 2 MB, what Mono gives a thread of C# without a size | 200 | 200 | 200 |

## The repair

On Mono for ARM64 a thread gets its number of levels from the size of its stack (`MonoArm64Stack`), which Mono has in a private field. Nothing is
probed. A level of a C# function that calls back into Lua counts 7 KB with 160 KB in reserve, one of the parser, of JSON and of the
conversions 2 KB with 96 KB in reserve. The parser's limit counts the levels of C# functions below it. A thread that Mono did not start says no size: the
main one counts as 8 MB, any other as 512 KB, the least that macOS gives. The limit of 200 stays.

## The numbers

Under qemu with Ubuntu's Mono 6.8.0.105 for ARM64, the version of the server, which crashed there too in the same way. The stack that was never written
to, `src/DevTools/Research/StackReserve`.

| 200 levels on 8 MB, register engine | KB | A level |
|---|---:|---:|
| `load` or `require` of a chunk that does it again | 1,368 | 6.8 |
| `load` of a deep source at each level | 1,209 | 6.0 |
| operator, indexer of a C# class | 1,177 | 5.9 |
| `table.sort` | 1,079 | 5.4 |
| `string.gsub` | 1,064 | 5.3 |
| a delegate | 852 | 4.3 |
| the other 50 of `EndlessRecursions` | 1,146 and less | 5.7 |

The parser takes up to 1.8 KB for a level (functions in functions, 190 levels in 337 KB), JSON and the conversions less than 0.7.

With the repair, one process each: the 56 recursions at 256 KB (two ways of binding) and at 512 KB, and at the last level that runs 17 things a script
does for the first time, at 256, 512 and 1,024 KB. 219 processes, none ended early. **At least 117 KB of the 256 were never used.**

## Not known

- Unity's Mono on ARM64. It gets the same limit.
- IL2CPP is another case: no size, no exception, the count of 200 only ([ROADMAP](../ROADMAP.md)).
