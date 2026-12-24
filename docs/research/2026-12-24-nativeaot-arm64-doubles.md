# .NET loses doubles after an exception in NativeAOT code for ARM64: 8 and 9 on Linux, 8 and 10 on macOS

Date: 2026-12-24. Program: [AotExceptions](../../src/DevTools/Research/AotExceptions/README.md), one file without MoonSharp.

**What happens.** A method keeps a `double` in a register across a call. Something in that call throws and catches an exception.
Afterwards the double is another number. No error is raised.

| Wrong of 40, in each of 8 tests that catch | doubles | integers | references |
|---|---:|---:|---:|
| Linux ARM64, NativeAOT, .NET 8.0.32 | 20 | 0 | 0 |
| Linux ARM64, NativeAOT, .NET 9.0.21 | 20 | 0 | 0 |
| Linux ARM64, NativeAOT, .NET 10.0.13 | 0 | 0 | 0 |
| Linux ARM64, JIT, .NET 8.0.32, optimised | 0 | 0 | 0 |

The same on a real processor (Neoverse N2, run 51581036775), in the lines that its log has: 20 of 40 with .NET 8.0.32 and 0 of 40 with 10.0.13. [C]

The table was measured under qemu-aarch64 8.2.2, built on x64 with the SDK 10.0.402, `clang` and `lld` 18. The eight tests are a catch, a `finally`
before it, a second exception from a catch, and collections on the way, each through 1 and 20 frames. Without an exception nothing
is wrong. [C]

**Which doubles.** The machine code of the method is the same in all of them: `a` is in the register d8 and `b` in d9. `a`
is wrong every time and `b` never. So a method that catches does not always give back the registers d8 to d15, which it must. The compiler
puts a value there that is used in a loop. One that is used once it leaves on the stack, where it is safe: a version of the
program without the loop finds nothing. [C]

**Where it was found.** `LoadLimits_TheInterruptHandlerRunsInEveryPartOfTheCompiler` failed on a real ARM64 processor (Neoverse N2,
`ubuntu-24.04-arm`, .NET 8.0.32, run 51576088940): "Expected: less than -9223372036854763808 But was: 10". The number is
`long.MinValue` + 12000. The test computes its limit from a `long` as a double, times 0.2, 0.5 and 0.8, in a loop that catches an
exception each time. In a copy of that loop the compiler has the double in d8. [C] That the garbage in d8 was what made the limit
`long.MinValue` in that run is the explanation that fits; the register was not seen.

**Apple.** .NET 10 has a fault with the same effect on macOS: [dotnet/runtime 135616](https://github.com/dotnet/runtime/issues/135616),
reported for 10.0.11 to 10.0.15 and open. The unwind data in the Mach-O file has the flags of these registers in the wrong place, by
the analysis there; [138671](https://github.com/dotnet/runtime/pull/138671) is a draft that corrects it. iOS is only presumed to be affected. [S]
On an Apple M1 (macOS 15, run 51584863220) the program has 20 of 40 doubles wrong with .NET 10.0.13 and 20 of 40 with 8.0.32, in the lines that the
log has. [C] The issue does not mention .NET 8.
No issue for Linux was found with four searches, and what changed between 9 and 10 was not looked for.

## Who is affected

- NativeAOT programs for ARM64: our own library for the JVM, and a host that publishes its game server this way. A script causes
  a caught exception with `pcall` and an error.
- Not IL2CPP, so not phones. On 2026-12-24 the program as code of Unity 6000.0.85f1 for ARM64, under qemu, had 0 wrong doubles, integers
  and references of 40 in each of the ten lines. In `Program_Doubles` the two locals are in d8 and d9 across every call, saved and
  restored by `stp` and `ldp`. IL2CPP throws with C++ exceptions, whose unwinder restores them. [C]
- Not .NET with the JIT: it puts the same two locals in d8 and d9, and both stay right. [C]
- Not x64 on Linux, which has no such registers.

With .NET 10 the whole NativeAOT suite passes on that machine, 2145 of 2145.

What it means for the interpreter's own methods was not looked at.

## What we do

NativeAOT builds for ARM64 Linux use .NET 10: the unit suite (`nativeaot.sh`) and `MoonSharp.Hosting.Native`. On ARM64 macOS
no version that we ran is safe: a host there uses the CoreCLR component ([hosting.md](../hosting.md)), and publishing the NativeAOT library warns. `tools/arm64/test.sh` runs the program with .NET 8 and 10 on the real machines.

## For a report to .NET

Nothing was reported. Two facts are not in issue 135616 as it was read on 2026-12-24: Linux ARM64 has the fault with .NET 8.0.32 and 9.0.21 (not
with 10.0.13), and macOS ARM64 has it with 8.0.32 too, not only with .NET 10. Both 8.0.32 results are from real processors, 9.0.21 is from qemu.
A report needs `Program.cs`, the table, and:

```sh
dotnet publish -c Release -f net8.0 -r linux-arm64 -o OUT src/DevTools/Research/AotExceptions    # on an ARM64 machine
OUT/AotExceptions; echo $?                                                                       # the number of wrong values, 160
```
