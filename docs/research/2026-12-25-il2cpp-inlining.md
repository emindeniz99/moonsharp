# Small methods inside the register loop, for IL2CPP

Measured on 2026-12-25 on 4 cores of x86-64 Linux with Unity 6000.0's il2cpp and clang 18, incremental collector, Lua 5.5,
register code, against batch/2026-12-25-d (81e47556). This is step 1 of [the design study](2026-12-24-next-engine-design.md). Marks as
in the [README](README.md).

## The result

`Upvalue.Slot`, `Table.TryGetArrayValue`, `TrySetArrayValue`, `CallStack.Push`, `RemoveRegisterCall` and `Processor.SavePc` have
`AggressiveInlining` in IL2CPP builds. Of the nine games of `src/DevTools/Research/VmLoops` [C]:

| | x64 `-O3`, all code but the collector's | ARM64 `-Os`, the loop and the methods it calls |
|---|---:|---:|
| Instructions, geometric mean | 0.986 | 0.977 |
| from | 0.968 (behaviour) | 0.963 (parse) |
| to | 0.996 (entities) | 1.004 (particles) |

Time on x64, two series of 6 rounds with 4 link orders each: the games 0.985 and 0.983, `upvalue_rw` 0.926 and 0.916, and no loop
that was measured is slower in both series by more than 0.5% [C]. No phone ran it. .NET and Mono compile the same code as before.

This is less than the 15 of 105 instructions of a field read that the study expected, for two reasons:

- il2cpp compiles each generated file alone, so a method of another file is a call unless it has the attribute. Then il2cpp
  writes a copy into each file with `inline` in front, which is a hint: clang still calls the copy when it is large [C].
  `ValueStack.PushCopy` was tried and left, because clang calls the copy at all 8 places. **A count has to include these copies**
  (`NAME_inline`): a first count left them out and showed 0.91 where 0.99 was right.
- The largest of the calls, `FieldCache.TryGet`, had become cheap by itself in the same night: it makes its calls last and saves no
  registers ([field reads](2026-12-25-field-reads.md)).

## Tried and not kept

- **`FieldCache.TryGet` inlined as well.** Before the change above it was worth 2 to 4%. After it: the same number of
  instructions, and `field_get` takes 1.038 of the time in both series [C].
- **256 cases in the switch**, so that it needs no range check. The C# compiler removes cases that lead to the default. With a
  target of their own il2cpp keeps them, and clang merges them again with `-Os`: 1.000 on ARM64, 0.987 on x64 with `-O3` [C].
- **The countdown out of the head.** Without any count the games take 0.965 (x64, all code) and 0.942 (ARM64, the loop and its
  methods), measured on 174946f9 with `TryGet` inlined [C]. That is the most it can give: a count at jumps, calls and returns takes part of it back. The countdown is also how
  a debugger stops at a statement, how a coroutine yields after N instructions, and how a debugger that attaches is noticed, so
  each needs another way. And the numbers of a limit change: `InterruptHandler` would get a count of blocks instead of instructions.
  This is a decision for before the first release; see the ROADMAP.

## Commands

```sh
python3 src/DevTools/Research/VmLoops/arm64_games.py CROSS_ROOT BEFORE/app AFTER/app
```

The x64 programs were counted with callgrind (`count` in `src/DevTools/Research/VmLoops/Program.cs`), 1 as the scale.
