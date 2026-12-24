# Common operations against Lua 5.2.4, and values written in place

Date: 2026-12-23. Branch: `perf/hot-paths`, based on `393e2a7`. Harness:
[src/DevTools/Research/VmLoops](../../src/DevTools/Research/VmLoops/README.md), 82 small loops.

Every statement below was measured here unless it says otherwise.

## Result

Two changes are on the branch. Neither changes a result, an error text, an allocation, the dump format or a
public API.

1. **Values written in place** (`perf(vm)`). A result that is a number or a boolean is written into its stack
   slot field by field. It used to be built as a 24-byte struct, copied one to three times on Mono, and stored
   with a GC write barrier.
2. **Table reads and writes in place** (`perf(table)`). `t.x = v` over a value, `t[i] = v` and `t[i]` have a
   short path at the start of their instruction.

Over all 82 rows Mono runs 8% fewer instructions and needs 9% less time; .NET 8 runs 7% fewer
instructions and needs 6% less time. The rows that gain most are `t[i]`, `t[i] = v`, `t.x = v` and globals: 0.71 to 0.79 of the old time on Mono.
No row runs more instructions on either runtime, and none is slower by more than 1% on Mono. On .NET 8 three
rows were 2% slower in one run (`pairs20`, `coro_create`, `tconcat100`), which is less than two runs of one build differ by.

The DLL grows from 476,672 to 478,208 bytes.

After the merge with `next` at `cd94aaa` the rows still need 10% less time on Mono (4 rounds, none slower by more
than 2%), and the DLL grows from 478,720 to 480,256 bytes. 15,000 random programs of
[Lua52/programs](../../src/DevTools/Research/Lua52/README.md) print the same as on `next`.

## Ranking

Time per operation divided by the time of Lua 5.2.4, before and after. The rows are ordered by the ratio on
Mono before the change. "Use" is a judgement of how often game scripts do it: A in every frame, B often, C seldom.

| Operation | Use | Mono before | Mono after | .NET 8 before | .NET 8 after |
|---|---|---:|---:|---:|---:|
| `meta_call` | C | 13.6 | 12.5 | 9.7 | 8.8 |
| `assert_ok` | C | 13.1 | 12.3 | 8.9 | 8.6 |
| `and_or_not` | A | 12.2 | 11.2 | 7.2 | 6.7 |
| `tostring_flt` | C | 11.6 | 11.5 | 2.9 | 3.0 |
| `field_set` | A | 11.3 | 9.0 | 6.2 | 5.4 |
| `vararg_select` | C | 11.1 | 10.5 | 7.9 | 7.4 |
| `call_ret3` | B | 11.0 | 10.9 | 10.0 | 9.3 |
| `meta_index_fn` | C | 10.6 | 9.4 | 7.2 | 6.4 |
| `pcall_err` | C | 10.2 | 10.2 | 27.2 | 27.3 |
| `array_write` | A | 9.8 | 7.0 | 5.0 | 4.0 |
| `vararg_pass` | C | 9.5 | 8.5 | 6.1 | 5.7 |
| `str_len` | B | 9.0 | 8.0 | 4.6 | 4.3 |
| `call_2_ret1` | A | 8.9 | 7.5 | 5.9 | 4.8 |
| `tailcall` | B | 8.6 | 7.6 | 5.7 | 5.2 |
| `next_while20` | C | 8.5 | 8.1 | 7.4 | 6.5 |
| `concat_float` | C | 8.3 | 8.4 | 2.4 | 2.5 |
| `str_upper` | C | 8.2 | 8.0 | 4.7 | 4.5 |
| `closure_iter` | B | 8.2 | 6.9 | 5.5 | 5.0 |
| `add_mul_local` | A | 8.2 | 6.9 | 4.2 | 3.6 |
| `div_mod` | B | 8.1 | 7.1 | 3.9 | 3.5 |
| `math_random` | B | 8.1 | 7.6 | 4.0 | 3.9 |
| `numfor_len` | A | 7.9 | 5.8 | 4.5 | 3.9 |
| `field_add` | A | 7.9 | 6.2 | 4.1 | 3.6 |
| `dyn_key_get` | B | 7.7 | 6.2 | 4.0 | 3.7 |
| `array_read` | A | 7.4 | 5.2 | 3.7 | 3.1 |
| `global_rw` | A | 7.4 | 5.7 | 3.8 | 3.4 |
| `upvalue_rw` | B | 7.3 | 6.8 | 4.1 | 3.9 |
| `pairs20` | B | 7.3 | 7.3 | 5.7 | 5.3 |
| `call_0` | A | 7.2 | 6.6 | 4.5 | 4.3 |
| `method_add` | A | 7.2 | 6.0 | 5.3 | 4.3 |
| `fib18` | B | 7.1 | 6.2 | 4.3 | 3.7 |
| `str_eq` | B | 7.0 | 6.7 | 3.7 | 3.5 |
| `ipairs100` | B | 7.0 | 7.0 | 4.4 | 4.1 |
| `compare_if` | A | 6.7 | 6.3 | 3.6 | 3.2 |
| `grid2d_read` | B | 6.6 | 5.2 | 3.3 | 3.0 |
| `method_get` | A | 6.6 | 5.6 | 4.2 | 3.7 |
| `method_inherit` | B | 5.6 | 4.9 | 4.3 | 3.6 |
| `concat2` | B | 5.6 | 5.3 | 2.2 | 2.0 |
| `nested_field` | A | 5.4 | 4.4 | 3.4 | 2.9 |
| `tremove` | B | 5.2 | 4.8 | 3.7 | 3.7 |
| `empty_for` | A | 5.1 | 4.3 | 2.9 | 2.6 |
| `field_get` | A | 5.1 | 4.2 | 2.8 | 2.7 |
| `while_loop` | A | 5.0 | 4.8 | 2.4 | 2.3 |
| `math_builtin` | A | 4.5 | 4.0 | 2.6 | 2.3 |
| `array_append` | B | 4.4 | 3.9 | 2.9 | 2.8 |
| `object_new` | B | 4.4 | 4.1 | 3.1 | 2.8 |
| `type_check` | B | 4.2 | 3.9 | 2.5 | 2.3 |

Close to Lua or faster on both runtimes: `concat_num`, `str_format_s`, `tostring_int`, `tconcat_num`. On .NET 8 most rows with
`string.format` and both with `table.concat` take less time than in Lua. The rows not listed are in between.

## Which operations were worked on, and why

The worst ratios are calls, `t[i]`, `t.x = v`, arithmetic on locals and `if`. They have one cause in common.
On Mono, one assignment of a `LuaValue` costs up to 30 instructions: Mono copies the struct through one or
two temporaries, and a copy that ends in an array marks a card for the collector even when the object in it
is null.

`meta_call`, `assert_ok`, `pcall_err` and `call_ret3` rank high too. They spend their time in frames,
exceptions and result lists, and gained 0 to 8%.

## Before and after

Times are the best of 12 rounds, then the ratio of the best and of the median. The medians carry the load of
the other jobs. .NET 8 ran without tiered compilation here.

| Operation | Mono ns | Mono time | Mono instructions | .NET 8 ns | .NET 8 time | .NET 8 instructions |
|---|---:|---:|---:|---:|---:|---:|
| `empty_for` | 15.3 to 13.0 | 0.85, 0.97 | 0.92 | 8.8 to 7.0 | 0.80, 0.73 | 0.98 |
| `add_mul_local` | 52.3 to 44.2 | 0.85, 0.89 | 0.86 | 24.9 to 23.1 | 0.93, 0.59 | 0.88 |
| `compare_if` | 76.5 to 71.7 | 0.94, 1.04 | 0.95 | 42.2 to 37.5 | 0.89, 1.00 | 0.92 |
| `while_loop` | 31.8 to 30.6 | 0.96, 1.02 | 0.95 | 15.5 to 15.4 | 0.99, 0.98 | 0.96 |
| `call_2_ret1` | 156.8 to 131.3 | 0.84, 0.84 | 0.85 | 114.5 to 92.2 | 0.81, 0.80 | 0.89 |
| `fib18` | 1,141,470 to 984,435 | 0.86, 0.90 | 0.88 | 751,872 to 688,147 | 0.92, 1.43 | 0.93 |
| `field_get` | 122.3 to 102.1 | 0.83, 0.92 | 0.87 | 71.4 to 65.1 | 0.91, 1.04 | 0.94 |
| `field_set` | 125.4 to 99.6 | 0.79, 0.84 | 0.82 | 75.2 to 64.1 | 0.85, 0.77 | 0.79 |
| `field_add` | 101.2 to 80.0 | 0.79, 0.84 | 0.84 | 56.8 to 51.4 | 0.90, 0.67 | 0.83 |
| `global_rw` | 96.3 to 75.0 | 0.78, 0.77 | 0.82 | 54.5 to 47.0 | 0.86, 0.90 | 0.82 |
| `array_read` | 109.3 to 77.2 | 0.71, 0.76 | 0.78 | 52.7 to 45.6 | 0.87, 1.15 | 0.79 |
| `array_write` | 119.2 to 85.0 | 0.71, 0.72 | 0.81 | 61.0 to 49.1 | 0.80, 0.83 | 0.81 |
| `array_append` | 14,555 to 12,760 | 0.88, 0.88 | 0.93 | 10,515 to 10,210 | 0.97, 1.17 | 0.94 |
| `numfor_len` | 7,808 to 5,756 | 0.74, 0.73 | 0.76 | 4,380 to 3,833 | 0.88, 0.61 | 0.78 |
| `method_get` | 181.5 to 154.7 | 0.85, 0.87 | 0.88 | 121.0 to 109.7 | 0.91, 0.95 | 0.93 |
| `method_add` | 254.5 to 211.4 | 0.83, 0.98 | 0.86 | 175.3 to 147.4 | 0.84, 0.73 | 0.88 |
| `dyn_key_get` | 156.5 to 126.5 | 0.81, 0.81 | 0.85 | 85.0 to 74.1 | 0.87, 0.81 | 0.86 |
| `new_xyz` | 265.6 to 254.9 | 0.96, 1.09 | 0.96 | 295.3 to 275.2 | 0.93, 0.88 | 0.94 |
| `pairs20` | 3,606 to 3,595 | 1.00, 1.00 | 0.99 | 2,558 to 2,618 | 1.02, 0.93 | 0.98 |
| `pcall_err` | 3,962 to 3,975 | 1.00, 0.88 | 1.00 | 9,645 to 9,632 | 1.00, 1.00 | 1.00 |
| `str_eq` | 79.5 to 75.4 | 0.95, 0.95 | 0.96 | 43.1 to 40.4 | 0.94, 0.99 | 0.95 |

The first change alone gives 0.939 in instructions on Mono and 0.954 on .NET 8; both give 0.919 and 0.932.

## Measuring

- Intel Xeon 2.10 GHz, 4 cores shared with other jobs, Linux x64. .NET 8.0 and Mono 6.8. Times are the thread's CPU
  time. Old and new builds alternate, 12 rounds; the tables give the ratio of the minimum and of the median.
- Instructions come from callgrind and do not depend on load. .NET runs under it without tiered
  compilation, so without PGO.
- Bytes per operation are the same in every row on .NET 8 (`GC.GetAllocatedBytesForCurrentThread`).
- The unit suite passes on NativeAOT; nobody measured speed there.
- **Not run: Unity's Mono, IL2CPP, ARM.** The changes save struct copies, which C++ compilers remove
  in part, so expect less on IL2CPP.

Two things that counts alone would have got wrong:

- Inlining `InstructionFusion.ArithmeticLength` saved instructions in every loop with arithmetic, and made
  `while i < n do i = i + 1 end` 12% slower on Mono (31.6 to 35.7 ns, three runs). It stays a call.
- A field read that assigned the struct from the table's slot to the stack slot made `t.x` 5 to 13% slower
  on .NET 8, with fewer instructions. The likely cause is that .NET copies a struct holding a reference with
  string instructions when both sides are on the heap (not checked in the machine code). Copying the three fields one by one took it to 0.96 of the old time. The same
  change in the other places gave nothing.

## Tried and dropped

- **The loop without a try block.** Mono keeps every variable of a method that is live in a try block in memory.
  With the instruction loop in a method of its own, called from the one that handles errors, Mono needs 5%
  fewer instructions and 9% less time over all rows, and an empty loop takes 0.6 of its time. .NET 8 needs 2% more
  instructions, and every error a script raises costs 0.8 µs more (9.3 to 10.1 µs for `error('x')` in a `pcall`),
  because .NET pays for each frame between throw and catch. That is more than the 2% this work allowed.
  `AggressiveInlining` does not make .NET inline the method. It is worth another look if only Unity counts.
  Kept a day later, once errors needed no exception: [2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md).
- **A type field of 8 bytes in `LuaValue`**, so that a copy right after a write does not wait for
  store forwarding. 2 to 5% slower on Mono.
- **Fused comparisons that read their operands by reference.** No difference on Mono.
- **Error text built without `string.Format`.** No difference in `pcall_err`: 97% of a raised error on .NET is the
  runtime's own exception code.
