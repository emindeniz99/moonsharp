# Locals after an exception, as NativeAOT code

A method calls something that throws and catches an exception, and then looks at its own doubles, integers and references.
No MoonSharp in it: one file of C# 9 on the base library. It prints each wrong value, and its exit code is their number.

```sh
dotnet publish -c Release -f net8.0 -o OUT src/DevTools/Research/AotExceptions && OUT/AotExceptions    # and net10.0
```

On Linux ARM64 .NET 8 and 9 get 160 doubles wrong and .NET 10 none. As IL2CPP code of Unity 6000.0.85f1 for ARM64 (qemu) and x64
the first version, `c73dec56`, had nothing wrong. The note says why it matters and what was measured:
[2026-12-24-nativeaot-arm64-doubles.md](../../../../docs/research/2026-12-24-nativeaot-arm64-doubles.md).
[tools/arm64/test.sh](../../../../tools/arm64/README.md) runs it with both versions and only reports what it says.

A change to the program needs a look at the machine code: only a double that the compiler keeps in d8 to d15 across the call shows
the fault (`objdump -d OUT/AotExceptions`, method `Doubles`).
