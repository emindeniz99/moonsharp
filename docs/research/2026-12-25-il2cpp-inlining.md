# Small methods inside the register loop, for IL2CPP

Measured on 2026-12-25 on 4 cores of x86-64 Linux with Unity 6000.0's il2cpp and clang 18, incremental collector, Lua 5.5,
register code, against 174946f9. This is step 1 of [the design study](2026-12-24-next-engine-design.md). Marks as in the
[README](README.md).

## The result

The nine games of `src/DevTools/Research/VmLoops`, instructions without those of the collector:

| | IL2CPP x64 `-O3`, all code | IL2CPP ARM64 `-Os`, the loop and the methods it calls |
|---|---:|---:|
| entities | 0.953 | 0.919 |
| vectors | 0.923 | 0.930 |
| particles | 0.931 | 0.905 |
| path | 0.943 | 0.917 |
| events | 0.976 | 0.961 |
| inventory | 0.981 | 0.950 |
| results | 0.913 | 0.951 |
| behaviour | 0.966 | 0.961 |
| parse | 0.972 | 0.917 |
| geometric mean | **0.951** | **0.935** |

About 60% of the instructions of a game are in the loop and those methods, so ARM64 should be near 0.96 for all code [U]. Time on
x64: 0.962 and 0.960 in two series of 5 rounds, 4 link orders each [C]. .NET 10 takes 0.985 of the instructions, Mono 0.989 [C].
No phone ran it.

## What did it

il2cpp compiles each generated file alone, so a method of another file is a call unless it has `AggressiveInlining`. Then il2cpp
writes a copy into each file, with `inline` in front, which is a hint: clang still calls the copy when it is large [C]. An
attribute is therefore not enough, and a count has to include these copies (`NAME_inline`): a first count left them out and
showed 0.86 for ARM64 where 0.955 was right.

| Step | x64 | ARM64 |
|---|---:|---:|
| The attribute on `FieldCache.TryGet`, `Upvalue.Slot`, `Table.TryGetArrayValue`, `TrySetArrayValue` | 0.993 | 0.992 |
| Also on `CallStack.Push`, `RemoveRegisterCall` and `Processor.SavePc` | 0.980 | 0.955 |
| `TryGet` cut in two: a small part for the usual case and a call for the rest | 0.970 | 0.947 |
| The cache keeps the key object of the table it found | 0.951 | 0.935 |

The last one helps every runtime. A cache compared the key of the table with its own by reference first, then by text. The name
`sub` in a script and in the string library are two objects, so each `s:sub()` compared texts. Now the cache takes over
the object in the table when it finds an entry.

`ValueStack.PushCopy` was tried and left: clang calls the copy at all 8 places.

## Tried and not kept

- **256 cases in the switch**, so that it needs no range check. The C# compiler removes cases that lead to the default. With a
  target of their own il2cpp keeps them, and clang merges them again with `-Os`: 1.000 on ARM64, 0.987 on x64 with `-O3` [C].
- **The countdown out of the head.** Without any count the games take 0.965 (x64, all code) and 0.942 (ARM64, the loop and its
  methods) [C]. That is the most it can give: a count at jumps, calls and returns takes part of it back. The countdown is also how
  a debugger stops at a statement, how a coroutine yields after N instructions, and how a debugger that attaches is noticed, so
  each needs another way. And the numbers of a limit change: `InterruptHandler` would get a count of blocks instead of instructions.
  This is a decision for before the first release; see the ROADMAP.

## Commands

```sh
python3 src/DevTools/Research/VmLoops/arm64_games.py CROSS_ROOT BEFORE/app AFTER/app
```

The x64 programs were counted with callgrind (`count` in `src/DevTools/Research/VmLoops/Program.cs`), 1 as the scale.
