# Tests and speed on ARM64

Phones have ARM64 processors. These scripts run the tests and compare the speed of two commits on the machine they are
started on. The workflow [arm64.yml](../../.github/workflows/arm64.yml) starts them by hand on GitHub's ARM64 machines, a
Linux server (`ubuntu-24.04-arm`) and Apple silicon (`macos-15`). They run on x64 too, so try a change here first.

| Script | What |
|---|---|
| `test.sh` | The unit suite on .NET, as NativeAOT code and on Mono, in Lua 5.5 and once more as Lua 5.2, and the conformance corpus in its three modes; `REGISTER_VM=1` before it runs all that with register code |
| `speed.py` | The time of the loops and games of [VmLoops](../../src/DevTools/Research/VmLoops/README.md) and the calls of [ClrCalls](../../src/DevTools/Research/ClrCalls/README.md), for two commits, as NativeAOT code and on Mono |
| `install.sh` | Mono and what NativeAOT links with, on a runner of GitHub |

```sh
tools/arm64/test.sh
tools/arm64/speed.py origin/next my-branch                          # about 15 minutes
tools/arm64/speed.py origin/next my-branch --rounds 3 --layouts 2   # about 3 minutes, more noise
```

`--set REGISTER_VM=1` measures the head a second time with that environment variable, in the same table. VmLoops and ClrCalls turn
on register code with it and stop when the build has none.

Without a `mono` on the path both leave Mono out. The programs that measure are those of the checkout, also for an old commit.
Only the interpreter and the source generator come from the two commits.

## Reading the table

- **head / base** below 1 means that the head is faster. **A/A** is the same ratio for the base against the base. It would
  be 1.000 without noise.
- **The order of the functions in a program changes its speed**, by several percent in a single loop. So each side is built
  `--layouts` times as NativeAOT code, each time with its functions in another random order, and the geometric mean of the
  builds counts. The second base has orders of its own, so A/A shows this noise too, not only that of the machine.
  No better order was found (`d7d59103`, 105 loops and games on x64, best of 8 processes, against the mean of 8 random
  orders at 0.990 to 1.011): the 931 functions with 99.9% of the instructions side by side 0.997, the mean of 6 orders among
  themselves (0.984 to 1.008); the same sorted by cost 0.990. The compiler's own order has 0.978, and every normal build
  has it already.
- On Mono A/A is the same files in other processes.
- **Noise of a row**: 95% of the rows have an A/A within it. A ratio outside of it is bold. About one bold row in twenty is
  chance.
- Each time is the best of `--rounds` processes with five repetitions, in CPU time of the thread. The builds take turns in
  another order each round. The collector runs on the same thread (`DOTNET_gcConcurrent=0`), Mono's partly on its own.

## NativeAOT on ARM64

NativeAOT for ARM64 Linux needs .NET 10: .NET 8 and 9 can lose a `double` when an exception is caught
([why](../../docs/research/2026-12-24-nativeaot-arm64-doubles.md)). `nativeaot.sh` builds for .NET 10 everywhere. Apple waits for
[dotnet/runtime 135616](https://github.com/dotnet/runtime/issues/135616): on a Mac a NativeAOT test that computes with doubles after
a caught error can fail without a fault of ours, and so can a number in the table of `speed.py`.

## What it does not show

A missing barrier before the store of a reference. .NET, NativeAOT and the Mono that is installed here have one of their own, IL2CPP does not
([research](../../docs/research/2026-12-24-arm64-publication.md)).

NativeAOT stands in for IL2CPP. The compiler, the collector and the way a generic method is shared are different, so a ratio
here is a hint for a phone, not its number. The program is built with .NET 10, because the NativeAOT compiler of .NET 8 cannot
change the order of functions. A machine of GitHub is shared and its processor can differ from run to run: compare inside one
table only.

Nothing that contains a part of Unity may be built, uploaded or logged by the workflow.
