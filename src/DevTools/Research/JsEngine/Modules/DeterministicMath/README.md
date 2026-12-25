# DeterministicMath

`Math.sin`, `Math.pow`, `**` and the like with the same last digit on every phone, PC and browser, as a [module](../README.md):

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsDeterministicMath.Library } });
engine.Run("Math.cos(0.1)"); // 0.9950041652780257 everywhere; without the module 0.9950041652780258 on Linux
```

It is for a game that runs in lockstep on several devices or replays inputs. [Numbers](../../README.md#numbers) has the table of who differs how much without it, and what else such a game needs.

It puts `sin`, `cos`, `tan`, `asin`, `acos`, `atan`, `atan2`, `sinh`, `cosh`, `tanh`, `asinh`, `acosh`, `atanh`, `exp`, `expm1`, `log`, `log1p`, `log2`, `log10`, `cbrt` and `pow` into `Math`, and `**` asks its `pow`. The others are the same
everywhere without it.

## What it is

fdlibm of Sun Microsystems in C# (`SameMath.cs`), which V8 has compiled in, so all but the power also give what Node 24 gives (V8 can be built with glibc's `sin` and `cos` instead). V8 13 of Node 24 asks the device for the power. That of
fdlibm, which Node 22 still has, misses the nearest double in 8.7% of 20,000 cases, `10 ** -5` among them, which shows as 0.000009999999999999999. The last step is therefore another here: 0.19%, at most 0.52 of a last place, glibc 0.05% and
0.50, and all `10 ** k` from -200 to 200 are right. Checked against V8's C++ text, with the same last step, bit by bit: 460,000 usual arguments, 420,000 odd ones and 60,000 angles up to 1.8e308 with the 3,006 nearest to
multiples of pi/2, on .NET, NativeAOT, Unity's Mono and as IL2CPP code for x64 and ARM64 (qemu). `../../Tests/same-math.js`
keeps it so: `Tests/check.sh` runs it with any host, with `JS_MATH=same`.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes, measured by `../size.sh`:

| | machine code | metadata | download |
|---|---:|---:|---:|
| stripping level Minimal, Unity's default | 15,636 | 5,104 | 14,042 |
| High | 15,700 | 4,724 | 14,119 |

Without the module a game does not have it at either level. While it was a group of the engine's own assembly, every game had 15,604 bytes of it at Minimal.

Speed: a function of the module is called, while the engine does `Math.sin` of the device's system as an instruction, so 25 to 45 ns are added, and `x ** y` takes twice as long. The engine has nothing for the module but one
null check in `**`. ns for a round of `sink += Math.sin(a[i])`, of which 22 are the loop's and 36 QuickJS-ng's; the best of 5 runs in turn on one core, x64, 2026-12-25:

| | `sin` | `cos` | `tan` | `atan2` | `asin` | `exp` | `log` | `cbrt` | `x ** y` | `x ** 3` | `x ** 2` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| NativeAOT, the device's | 51 | 49 | 55 | 70 | 66 | 38 | 38 | 76 | 76 | 70 | 53 |
| with the module | 90 | 92 | 98 | 106 | 66 | 80 | 74 | 68 | 152 | 148 | 59 |
| IL2CPP, the device's | 49 | 49 | 55 | 68 | 62 | 36 | 37 | 74 | 82 | 78 | 40 |
| with the module | 76 | 78 | 84 | 92 | 60 | 74 | 66 | 68 | 141 | 137 | 43 |
| QuickJS-ng | 84 | 82 | 88 | 96 | 84 | 74 | 66 | 86 | 74 | 72 | 72 |
