# Text for a report to dotnet/runtime

**Not sent, decided on 2026-12-24.** The owner agreed to a report if the fault is confirmed and the open issues were looked at again. Both were done, and
.NET has no use for it: Linux ARM64 is wrong only with .NET 8 and 9, whose support ended on 2026-11-10
([announcement](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support)), and macOS is reported already in
[135616](https://github.com/dotnet/runtime/issues/135616), up to 10.0.15, with a draft of a fix. The text stays as a record.

Written on 2026-12-24 for the form "Bug Report" of dotnet/runtime; each heading below is a field of it. The
measurements behind it are in [2026-12-24-nativeaot-arm64-doubles.md](2026-12-24-nativeaot-arm64-doubles.md). Before sending, look whether
[issue 135616](https://github.com/dotnet/runtime/issues/135616) has news. Its cause is in the Mach-O file, so Linux needs a report of its
own; the macOS line for .NET 8 can go there as a comment.

**Title:** NativeAOT linux-arm64: a double local has a wrong value after a caught exception (8.0.32, 9.0.21; not 10.0.13)

---

### Description

In NativeAOT code for linux-arm64 a method loses the value of a `double` local when a method that it calls throws and catches an exception.
The local is in d8, which a callee has to preserve. After the exception was caught it holds something else. There is no error; the
program goes on with the wrong number.

Integers and references in callee-saved registers are right.

### Reproduction Steps

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <PublishAot>true</PublishAot>
  </PropertyGroup>
</Project>
```

```csharp
using System;
using System.Runtime.CompilerServices;

static class Program
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static double Number(int i) => i + 0.5;

    // Uses d8 and d9 itself, so it saves the caller's values and has to give them back.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static double Throw(int n)
    {
        double a = Number(100), b = Number(200), sum = 0;

        for (int i = 0; i < n; i++)
        {
            if (Number(i) > 1)
                throw new InvalidOperationException();

            sum += a * b;
        }

        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Catch()
    {
        try { Throw(10); }
        catch (InvalidOperationException) { }
    }

    static int Main()
    {
        double kept = Number(0);
        int wrong = 0;

        for (int i = 0; i < 3; i++)
        {
            Catch();
            Console.WriteLine($"{Environment.Version}: expected {Number(0)}, got {kept}");

            if (kept != Number(0))
                wrong++;
        }

        return wrong;
    }
}
```

On an ARM64 Linux machine: `dotnet publish -c Release -o out`, then run the program in `out`.

### Expected behavior

```text
8.0.32: expected 0.5, got 0.5
```

three times, exit code 0.

### Actual behavior

```text
8.0.32: expected 0.5, got 0
```

three times, exit code 3. In other programs the value was a denormal number such as 2.121995791E-314, or 8.5E-294.

### Regression?

Not known. It happens with 8.0.32 and 9.0.21 and does not with 10.0.13, where the compiled `Main` keeps the value in d8 too. Older versions
were not tried.

### Known Workarounds

- .NET 10 on linux-arm64.
- `[MethodImpl(MethodImplOptions.NoOptimization)]` on the method that has the local: it is on the stack then.

### Configuration

| | Result |
|---|---|
| linux-arm64, NativeAOT, 8.0.32 | wrong |
| linux-arm64, NativeAOT, 9.0.21 | wrong |
| linux-arm64, NativeAOT, 10.0.13 | right |
| linux-arm64, JIT, 8.0.32 | right |
| linux-x64, NativeAOT, 8.0.32 | right |
| osx-arm64, NativeAOT, 8.0.32 and 10.0.13 | wrong |

- The program above ran for the three linux-arm64 rows with NativeAOT under qemu-aarch64 8.2.2, cross-compiled on x64 with SDK 10.0.402, clang
  and lld 18, and on linux-x64.
- A longer program with the same check ran on real machines: 8.0.32 wrong and 10.0.13 right on a Neoverse N2 with Ubuntu 24.04, both wrong
  on an Apple M1 with macOS 15. The JIT row is from it too, under qemu.

### Other information

- It does not depend on the number of frames between the throw and the catch (1 and 20 tried), on a `finally`, on a second exception thrown from
  the catch, or on collections in between.
- #135616 reports the same symptom for osx-arm64 with .NET 10. By the analysis there the cause is the compact unwind data of the Mach-O file, which
  linux-arm64 does not have, and there 10.0.13 is right. So this looks like another cause.
- That issue does not mention .NET 8. On osx-arm64 8.0.32 is wrong as well.
