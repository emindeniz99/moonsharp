# Fewer and shorter instructions in the VM

Date: 2026-12-24. Branch: `perf/vm-instructions`, compared with `next` at `41fe776`. Harness:
[src/DevTools/Research/VmLoops](../../src/DevTools/Research/VmLoops/README.md), 91 small loops. Nine of them are new:
the `game_*` programs, 10 to 40 lines each (entities with methods, vectors, particles, path finding, events,
inventory, functions with several results, a behaviour tree, a text parser).

Every statement below was measured here unless it says otherwise.

## Result

Over the 91 loops a script needs 0.71 of the time on Mono and 0.70 on .NET 8. The nine game programs need
0.61 on both. No loop was slower by more than 2% in its best and its middle round at once.

Results, error texts and error positions are the same. What a host can see is in
[MIGRATING.md](../MIGRATING.md): lower instruction counts, dump format 0x156, the C# stack trace of a script error, the
order of parameters in a debugger.

The DLL grows from 485,888 to 495,104 bytes.

## What changed

One commit each, in this order:

| Change | What it saves |
|---|---|
| The loop runs outside the `try` block | Mono keeps variables of a method with a `try` block in memory. The instruction pointer is in a register now |
| Script errors without a C# exception | An exception costs .NET 8 about 10 µs. `error`, `assert` and failed instructions go to the `pcall` that catches them. Only an error that leaves the loop is thrown |
| One countdown | The debugger, the interrupt handler and `AutoYieldCounter` share one counter. An address for errors is written only by instructions that can fail |
| Fused opcodes beside the original ones | A dump holds the original instructions only, and fusing runs again when it is loaded. Later fusions need no new format |
| Arguments in place | Parameters are the first locals, so a call copies no argument. `Meta`, `BeginFn` and `Args` are one step |
| Conditions, stores and table accesses | `if x then`, `not`, `and`, `or`, `a = b`, `t.x`, `t[k]`, `t.x = v`, `t[k] = v` and `o:m` are one instruction with the loads of their operands |
| `pairs` and `ipairs` | One instruction steps the loop, without a call. `return x` is one instruction |
| Several results | `return a, b` puts the values where the instruction after the call wants them, without an array and a tuple. `pcall` and `xpcall` too |
| Constructor sizes | A table gets its size from the number of fields that the constructor lists |

## Times

Time per operation, the best round, and its ratio. Mono 6.8, 4 rounds. .NET 8, 6 rounds.

| Operation | Mono ns | Mono | .NET 8 ns | .NET 8 | IL2CPP ns | IL2CPP |
|---|---:|---:|---:|---:|---:|---:|
| `empty_for` | 18.2 to 8.7 | 0.47 | 10.0 to 5.0 | 0.50 | 7.2 to 5.5 | 0.77 |
| `add_mul_local` | 57.2 to 30.4 | 0.53 | 36.2 to 20.3 | 0.56 | 31.4 to 20.0 | 0.64 |
| `compare_if` | 97.8 to 30.2 | 0.31 | 53.9 to 17.6 | 0.33 | 50.7 to 35.0 | 0.69 |
| `and_or_not` | 97.7 to 37.5 | 0.38 | 61.6 to 30.3 | 0.49 | 66.3 to 26.8 | 0.40 |
| `call_0` | 91.5 to 66.2 | 0.72 | 68.5 to 41.3 | 0.60 | 52.6 to 43.9 | 0.84 |
| `call_2_ret1` | 170.4 to 93.2 | 0.55 | 126.6 to 68.8 | 0.54 | 103.5 to 62.4 | 0.60 |
| `call_ret3` | 324.2 to 118.9 | 0.37 | 272.2 to 85.8 | 0.32 | 368.3 to 73.5 | 0.20 |
| `fib18` | 1,292,389 to 717,935 | 0.56 | 911,043 to 534,564 | 0.59 | 810,363 to 521,769 | 0.64 |
| `vararg_pass` | 315.8 to 234.0 | 0.74 | 242.3 to 173.3 | 0.71 | 191.5 to 154.7 | 0.81 |
| `field_get` | 136.9 to 83.5 | 0.61 | 93.1 to 50.6 | 0.54 | 77.0 to 54.5 | 0.71 |
| `field_set` | 128.4 to 49.3 | 0.38 | 82.8 to 28.4 | 0.34 | 67.5 to 33.7 | 0.50 |
| `field_add` | 107.9 to 54.8 | 0.51 | 70.5 to 31.4 | 0.45 | 56.2 to 36.0 | 0.64 |
| `global_rw` | 101.1 to 67.7 | 0.67 | 63.7 to 38.9 | 0.61 | 58.6 to 45.4 | 0.77 |
| `upvalue_rw` | 62.9 to 38.9 | 0.62 | 38.8 to 26.3 | 0.68 | 34.9 to 25.4 | 0.73 |
| `dyn_key_get` | 180.6 to 125.8 | 0.70 | 107.3 to 93.8 | 0.87 | 128.7 to 105.1 | 0.82 |
| `array_read` | 103.7 to 62.0 | 0.60 | 68.0 to 49.1 | 0.72 | 62.2 to 42.9 | 0.69 |
| `array_write` | 115.8 to 68.5 | 0.59 | 73.6 to 53.9 | 0.73 | 66.7 to 47.3 | 0.71 |
| `method_get` | 205.5 to 121.7 | 0.59 | 151.4 to 87.0 | 0.57 | 121.9 to 85.0 | 0.70 |
| `method_inherit` | 213.6 to 126.7 | 0.59 | 155.3 to 92.1 | 0.59 | 128.2 to 90.1 | 0.70 |
| `new_xyz` | 329.4 to 279.8 | 0.85 | 343.5 to 333.0 | 0.97 | 347.5 to 343.1 | 0.99 |
| `object_new` | 557.5 to 472.9 | 0.85 | 555.6 to 489.1 | 0.88 | 593.5 to 547.7 | 0.92 |
| `ipairs100` | 17,896 to 3,931 | 0.22 | 11,888 to 2,870 | 0.24 | 11,831 to 2,864 | 0.24 |
| `pairs20` | 4,837 to 1,926 | 0.40 | 3,288 to 1,367 | 0.42 | 3,331 to 1,191 | 0.36 |
| `closure_iter` | 24,928 to 19,211 | 0.77 | 19,516 to 15,533 | 0.80 | 17,700 to 14,589 | 0.82 |
| `meta_call` | 287.3 to 225.7 | 0.79 | 246.7 to 202.7 | 0.82 | 253.6 to 212.0 | 0.84 |
| `pcall_ok` | 301.2 to 192.9 | 0.64 | 255.3 to 133.3 | 0.52 | 323.4 to 143.8 | 0.44 |
| `pcall_err` | 5,527 to 2,203 | 0.40 | 14,092 to 2,729 | 0.19 | 9,487 to 2,613 | 0.28 |
| `coro_switch` | 477.6 to 434.5 | 0.91 | 291.6 to 236.3 | 0.81 | 335.6 to 320.2 | 0.95 |
| `concat2` | 169.5 to 143.6 | 0.85 | 76.9 to 62.3 | 0.81 | 78.4 to 73.9 | 0.94 |
| `str_sub` | 238.2 to 204.1 | 0.86 | 135.5 to 97.8 | 0.72 | 145.9 to 131.5 | 0.90 |
| `str_gsub` | 820.0 to 772.8 | 0.94 | 424.8 to 373.3 | 0.88 | 696.7 to 681.3 | 0.98 |
| `str_format_s` | 742.6 to 729.1 | 0.98 | 270.8 to 244.6 | 0.90 | 468.8 to 468.6 | 1.00 |
| `type_check` | 155.8 to 117.4 | 0.75 | 101.2 to 68.1 | 0.67 | 115.6 to 97.0 | 0.84 |
| `tsort_cmp100` | 232,098 to 165,544 | 0.71 | 153,220 to 129,425 | 0.84 | 165,245 to 136,346 | 0.83 |
| `game_entities` | 26,235 to 17,679 | 0.67 | 20,636 to 13,716 | 0.67 | 15,957 to 11,540 | 0.72 |
| `game_vectors` | 2,210 to 1,716 | 0.78 | 1,541 to 1,149 | 0.74 | 1,887 to 1,613 | 0.85 |
| `game_particles` | 24,510 to 11,561 | 0.47 | 20,026 to 9,745 | 0.49 | 15,774 to 7,773 | 0.49 |
| `game_path` | 675,988 to 281,203 | 0.42 | 441,707 to 225,295 | 0.51 | 454,119 to 213,178 | 0.47 |
| `game_events` | 2,192 to 1,479 | 0.67 | 1,547 to 949.3 | 0.61 | 1,403 to 983.5 | 0.70 |
| `game_inventory` | 24,661 to 17,919 | 0.73 | 12,868 to 8,832 | 0.69 | 21,186 to 16,965 | 0.80 |
| `game_results` | 952.0 to 437.6 | 0.46 | 678.5 to 284.3 | 0.42 | 812.7 to 308.9 | 0.38 |
| `game_behaviour` | 1,984 to 1,171 | 0.59 | 1,352 to 767.8 | 0.57 | 1,282 to 813.4 | 0.63 |
| `game_parse` | 6,055 to 5,521 | 0.91 | 3,526 to 3,136 | 0.89 | 5,194 to 4,924 | 0.95 |

## IL2CPP

Measured afterwards, `next` at `10ec04e` against `bb3eb9b`, the merge before it, with Unity 6000.0.85f1's il2cpp and
libil2cpp in a Release build for Linux x64, without the engine
([2026-12-23-il2cpp-without-unity.md](2026-12-23-il2cpp-without-unity.md)). The columns above are the best of 48 runs of
each build, in alternating processes on a machine without other jobs. Two halves of the runs of one build differ by 0.1%
on average.

**The gain holds, a little smaller: 0.78 of the time over the 91 loops, 0.64 over the nine game programs.** A caught
error costs 2.6 µs instead of 9.5, a call with three results 74 ns instead of 368.

- **The loop without a `try` block and the big `switch` do no harm.** The loop is 8,044 bytes of machine code after 14,147
  with one jump table for all instructions. The instruction pointer, the code array and the current instruction are in
  registers.
- **Three loops were slower** in the best and the middle round: `str_upper` 4%, `str_format_d` 5% and `tinsert_front` 5%.
  Callgrind counts fewer instructions for the last two. It counts 6% more for `str_upper` in one run and 0.7% fewer in a
  shorter one: such counts depend on the garbage collections that fall into them. The cause is probably the order of the
  functions in the program: it alone moves single loops by more than that
  ([UnityLocal](../../src/DevTools/Research/UnityLocal/README.md#comparing-two-builds)). For the same reason the rows of
  the table at 0.90 and above (`new_xyz`, `object_new`, `coro_switch`, `concat2`, `str_sub`, `str_gsub`, `str_format_s`,
  `game_parse`) do not prove a gain on IL2CPP.
- **More stack.** 200 nested calls through C# take up to 637 KB of stack instead of 605, because the loop is two C++
  functions now:

| A Lua function that calls itself through | Before | After |
|---|---:|---:|
| a C# delegate with a delegate parameter | 605 KB | 637 KB |
| `string.gsub` | 518 KB | 549 KB |
| `table.sort` | 518 KB | 545 KB |
| a method of a registered class | 422 KB | 454 KB |
| `coroutine.wrap` | 342 KB | 366 KB |
| `ScriptExecutionContext.Call` | 294 KB | 322 KB |
| `pcall(string.gsub, ...)`, two levels each | 298 KB | 302 KB |

`pcall(f)` and metamethods written in Lua do not nest in C#. The program without recursion needs 87 to 111 KB of that, and
the search is exact to 4 KB. A thread of 1 MB is enough, one of 512 KB is not.

**The next batch**, `batch/2026-12-24-c` at `6c16c00` against `batch/2026-12-24-b` at `6339e3b`, best of 40 runs: 0.96
over the 91 loops and 0.98 over the nine game programs. Both means are within what the order of the functions alone can
do. Clear gains are single loops: `unpack3` 0.50, `vararg_select` 0.57, `str_find_plain` 0.59, `next_while20` 0.62,
`str_match` 0.75, `str_find_pat` 0.81, `str_gsub` 0.86 and `new_arr3` 0.88. The loops that were slower, by up to 8%
(`vararg_pass`, `while_loop`, `call_ret3`), are within it.

## Allocations

Bytes on 64-bit .NET 8, checked by `AllocationBudgetTests`:

| Code | Before | After |
|---|---:|---:|
| `local a, b = f(i)`, two numbers above 4095 | 160 | 0 |
| `local ok, v = pcall(f, i)` | 120 | 0 |
| `{ a = 1, ..., f = 6 }`, six named fields | 920 | 632 |
| `{ 1, 2, 3, 4, 5, 6 }` | 440 | 320 |
| `{ ... }` with six values | 440 | 320 |

## The benchmark workloads

`src/DevTools/Benchmarks`, both builds in one process on .NET 8, median of the ratios per round:

| Workload | Median | Ratio | Middle half of the ratios |
|---|---:|---:|---:|
| `NewScript_Default` | 65.82 µs to 78.94 µs | 1.030 | 0.931 to 1.253 |
| `NewScript_SoftSandbox` | 39.92 µs to 51.09 µs | 1.297 | 1.270 to 1.333 |
| `CreateCoroutine` | 344 ns to 324 ns | 0.904 | 0.875 to 0.960 |
| `CompileChunks` | 155.46 µs to 157.15 µs | 1.024 | 0.889 to 1.040 |
| `CallEligibility` | 758 ns to 383 ns | 0.765 | 0.726 to 0.953 |
| `Fib20` | 2.44 ms to 1.62 ms | 0.624 | 0.606 to 0.661 |
| `SumLoop100K` | 3.39 ms to 2.53 ms | 0.744 | 0.736 to 0.757 |
| `TableInsertLookup1K` | 307.68 µs to 298.60 µs | 0.965 | 0.930 to 0.976 |
| `Concat1K` | 268.37 µs to 224.69 µs | 0.840 | 0.818 to 1.112 |
| `StringFormat1K` | 297.15 µs to 229.42 µs | 0.775 | 0.766 to 0.780 |
| `StringFormatMix1K` | 697.97 µs to 642.32 µs | 0.927 | 0.894 to 0.944 |
| `StringPattern` | 3.90 µs to 3.80 µs | 0.975 | 0.966 to 0.979 |
| `Gsub` | 6.01 µs to 5.73 µs | 0.954 | 0.951 to 0.961 |
| `Gmatch` | 7.32 µs to 6.63 µs | 0.871 | 0.833 to 0.923 |
| `GsubCapture` | 752 ns to 750 ns | 0.988 | 0.968 to 1.003 |
| `CallsVarArgs` | 702 ns to 610 ns | 0.854 | 0.827 to 0.896 |
| `Random` | 147 ns to 123 ns | 0.852 | 0.822 to 0.875 |
| `RandomRange` | 204 ns to 170 ns | 0.838 | 0.796 to 0.851 |
| `neg_const_operand` | 38.3 ns to 22.4 ns | 0.609 | 0.589 to 0.631 |
| `mod_neg_const` | 34.9 ns to 22.3 ns | 0.636 | 0.634 to 0.643 |
| `const_product` | 34.4 ns to 22.9 ns | 0.663 | 0.647 to 0.672 |
| `neg_const_compare` | 44.2 ns to 17.4 ns | 0.393 | 0.337 to 0.411 |
| `assign_const_product` | 25.2 ns to 9.9 ns | 0.391 | 0.388 to 0.393 |
| `no_constants` | 34.1 ns to 23.6 ns | 0.699 | 0.685 to 0.705 |
| `method_1c_alike` | 220 ns to 136 ns | 0.612 | 0.592 to 0.621 |
| `method_2c_alike` | 256 ns to 146 ns | 0.567 | 0.533 to 0.590 |
| `method_3c_alike` | 235 ns to 152 ns | 0.622 | 0.616 to 0.653 |
| `method_4c_alike` | 227 ns to 143 ns | 0.631 | 0.621 to 0.643 |
| `method_2c_layouts` | 240 ns to 144 ns | 0.596 | 0.566 to 0.602 |
| `method_3c_layouts` | 244 ns to 146 ns | 0.597 | 0.588 to 0.604 |
| `method_4c_layouts` | 238 ns to 155 ns | 0.636 | 0.635 to 0.640 |
| `inherit_1c` | 221 ns to 138 ns | 0.617 | 0.613 to 0.630 |
| `inherit_2c_override` | 254 ns to 154 ns | 0.605 | 0.599 to 0.611 |
| `inherit_3c_override` | 242 ns to 160 ns | 0.619 | 0.614 to 0.623 |
| `inherit_4c_override` | 250 ns to 158 ns | 0.632 | 0.612 to 0.635 |
| `field_1_layouts` | 101 ns to 69.5 ns | 0.685 | 0.671 to 0.691 |
| `field_2_layouts` | 108 ns to 79.6 ns | 0.738 | 0.731 to 0.742 |
| `field_3_layouts` | 117 ns to 79.5 ns | 0.678 | 0.674 to 0.678 |
| `field_4_layouts` | 115 ns to 86.7 ns | 0.767 | 0.752 to 0.767 |
| `table_array_insert` | 101 ns to 74.3 ns | 0.681 | 0.670 to 0.838 |
| `table_array_read` | 87.2 ns to 46.4 ns | 0.534 | 0.480 to 0.620 |
| `table_hash_set_get` | 237 ns to 126 ns | 0.539 | 0.528 to 0.741 |
| `gc_small_tables` | 422 ns to 378 ns | 0.897 | 0.836 to 0.925 |
| `table_sort_52` | 60.90 µs to 52.42 µs | 0.831 | 0.793 to 0.910 |
| `table_concat` | 829 ns to 634 ns | 0.824 | 0.785 to 0.963 |
| `table_insert_len_10k` | 1.65 ms to 1.50 ms | 0.901 | 0.889 to 0.914 |
| `table_remove_readd_10k` | 1.03 µs to 884 ns | 0.853 | 0.849 to 0.867 |
| `hash_delete_reinsert` | 446 ns to 317 ns | 0.720 | 0.692 to 0.749 |
| `queue_int_keys` | 276 ns to 146 ns | 0.538 | 0.533 to 0.545 |
| `pairs_mixed_128` | 157 ns to 50.0 ns | 0.321 | 0.307 to 0.344 |
| `pairs_hash_128` | 168 ns to 58.8 ns | 0.342 | 0.337 to 0.355 |
| `record_build_read` | 503 ns to 295 ns | 0.584 | 0.566 to 0.592 |
| `fields_many_objects` | 337 ns to 193 ns | 0.588 | 0.550 to 0.607 |

`NewScript_*` and `CreateCoroutine` differ by 0.8 to 1.3 between two runs of one build, so their rows say nothing.

A `load` of `local t = {} for i = 1, 10 do t[i] = i * 2 end return t`, timed in the same harness, takes 7.0 µs instead
of 6.6 on .NET 8 and 15.6 instead of 16.1 on Mono. The array the VM runs
from is filled during the load now, not at the first call.

## Proof that nothing else changed

- 16,000 random programs of [Lua52/programs](../../src/DevTools/Research/Lua52/README.md) print the same as on
  `next`, error positions included, from source and from bytecode. 38,000 more did at earlier steps of the branch.
- Four new tests run each fused form next to code that is never fused: 28,310 table accesses, 800 `pairs` and `ipairs`
  loops, 21 functions with several results in 83 places, 3,900 checks of constructors. Lua 5.2.4 agrees on the first three.
  The fourth depends on the order of `pairs`, so it runs on the build before instead.
- The unit suite, the embedded suite and the corpus in its three modes pass on .NET 8. The unit suite passes on Mono 6.8 and
  as a NativeAOT program.
- The time limit still holds: a string key, a comparison of two long strings and 64 or more results count their length
  in the new instructions too.

## Lessons

- **The loop without a `try` block** was dropped in [2026-12-23-values-in-place.md](2026-12-23-values-in-place.md),
  because each caught error then cost .NET 0.8 µs more. Errors without an exception removed that reason.
- **A fallback is cheap when the fused instruction changes nothing first.** Every fused opcode tests its operands and
  goes to the original instruction when they are not what it handles. Errors, metamethods and names in messages then
  come from the code that was there.
- **Mono inlines only small methods without branches.** A label that every instruction jumps back to costs a
  safepoint test. Eight instructions per dispatch went away with a second `switch` instead of a jump back to the first.
- **Counts of allocating loops jump** when a garbage collection falls into one build's run and not into the other's.
  Such a row needs a second run at another scale.
- .NET times have two speeds here, about 1.8 times apart, also on a quiet machine. Many short rounds find the fast
  one in both builds. Few long rounds do not.
- **The pass that fuses runs in every `load`.** Its first version made it run 10 to 12% more instructions on .NET 8. It now reads an
  array instead of a `List` and looks at each kind of instruction only for what can start with it. `load` then runs
  1 to 4% fewer instructions than before. It must not look ahead without a limit either: a list of 60,000 variables took
  20 seconds until only its first store looked at the others.

## Tried and dropped

- **Copying a value field by field** to avoid the write barrier: 0.5% more instructions on Mono.
- **Fused arithmetic in a method of its own**, to keep the loop small: more instructions than inside the loop on Mono.
- **One method for `t.x` and `t[k]`**: 10 to 13% more instructions than two methods.

## Not done

- Functions of the library with several results (`string.find`, `next(t)` outside a loop, `table.unpack`) still
  build a tuple. So do several results that go to globals, fields or upvalues. The library functions stopped a few
  hours later: [2026-12-24-load-and-results.md](2026-12-24-load-and-results.md).
- String arguments of library functions still take a `DynValue` of 40 bytes each.
- Upvalue operands of arithmetic (`count = count + 1` in a closure) are not fused. The loads and stores run as
  before.
- A `Script` with a debugger attached runs every instruction unfused, as before.

## Measuring

Intel Xeon 2.10 GHz, 4 cores shared with other jobs, Linux x64. Old and new builds alternate, and other jobs waited
during these runs. Instructions come from callgrind.

**Not run: Unity's Mono, ARM.**
