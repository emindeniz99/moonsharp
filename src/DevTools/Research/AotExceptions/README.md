# Locals after an exception, as NativeAOT code

A method calls something that throws and catches an exception, and then looks at its own doubles, integers and references.
No MoonSharp in it. It came from `LoadLimits_TheInterruptHandlerRunsInEveryPartOfTheCompiler`, which failed as NativeAOT
code on a real ARM64 processor because a `double` had become another number.

```sh
dotnet publish -c Release -f net8.0 -o OUT src/DevTools/Research/AotExceptions && OUT/AotExceptions    # and net10.0
```

[tools/arm64/test.sh](../../../../tools/arm64/README.md) runs it with both versions and only reports what it says.

Linux, 2026-12-24, wrong doubles in 50 calls, the same for a catch, a `finally` and with collections:

| | .NET 8.0.32 | .NET 9.0.21 | .NET 10.0.13 |
|---|---:|---:|---:|
| ARM64 NativeAOT, under qemu | 50 | 50 (an earlier version of the program) | 0 |
| ARM64 with the JIT, under qemu | 0 | | |
| x64 NativeAOT | 0 | | |

Integers and references were right everywhere. A method for ARM64 may keep a double in the registers d8 to d15 across a call,
and whoever catches an exception must restore them; x64 on Linux has no such registers. On macOS .NET 10 has a fault of its own with the
same effect ([dotnet/runtime 135616](https://github.com/dotnet/runtime/issues/135616), open).
