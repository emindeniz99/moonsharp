# Cheaper loads, constructors and library results

Date: 2026-12-24. Branch: `perf/load-and-results`, compared with `next` at `10ec04e`. Harness:
[src/DevTools/Research/VmLoops](../../src/DevTools/Research/VmLoops/README.md). It continues
[2026-12-24-vm-instructions.md](2026-12-24-vm-instructions.md).

Every statement below was measured here unless it says otherwise. The machine was busy, so the numbers are
instructions counted by callgrind. Only the load on Mono was timed.

## What changed

One commit each:

| Change | What it saves |
|---|---|
| `load` on Mono probes the stack once | Mono has no cheap question for the stack that is left. The compiler called a method 2,048 frames deep at every fourth level of nested syntax, 35% of the instructions of a load |
| Constructor fields | `{ x = v, y = 1 }` pushed a key and a value for each field and hashed the key each time. A field whose value is a local or a constant is one instruction, and the instruction keeps the hash |
| Several results of a library function | The function writes them to the value stack above its arguments. The instruction after the call takes them from there, as it takes `return a, b` of a Lua function |

The DLL grows from 499,712 to 502,784 bytes, before the merge described under "Checked".

## Load

`load` of a 5 KB source on Mono 6.8: 14.16 to 9.22 million instructions, 3.16 to 1.12 ms. A level of syntax takes at most
0.73 KB of stack (32 forms of nesting). The next probe comes 16 levels above the lowest level since the last one, so at
most 12 KB of the 32 KB that a probe leaves are used without a check. .NET is unchanged.

## Instructions per operation

| Operation | Mono | Ratio | .NET 8 | Ratio |
|---|---:|---:|---:|---:|
| `call_2_ret1` | 1,858 to 1,858 | 1.00 | 3,312 to 3,312 | 1.00 |
| `vararg_select` | 10,194 to 7,290 | 0.72 | 9,886 to 7,672 | 0.78 |
| `unpack3` | 4,041 to 2,994 | 0.74 | 4,413 to 3,154 | 0.71 |
| `new_xyz` | 4,179 to 4,034 | 0.97 | 3,857 to 2,594 | 0.67 |
| `next_while20` | 90,236 to 82,918 | 0.92 | 92,005 to 81,471 | 0.89 |
| `object_new` | 5,954 to 5,837 | 0.98 | 5,965 to 5,550 | 0.93 |
| `pcall_ok` | 2,922 to 2,932 | 1.00 | 3,120 to 3,134 | 1.00 |
| `str_find_plain` | 4,118 to 3,934 | 0.96 | 4,008 to 3,735 | 0.93 |
| `str_find_pat` | 8,325 to 8,219 | 0.99 | 8,960 to 8,777 | 0.98 |
| `str_match` | 7,864 to 7,509 | 0.95 | 7,975 to 7,555 | 0.95 |
| `str_gmatch` | 27,310 to 26,810 | 0.98 | 31,318 to 31,429 | 1.00 |
| `str_gsub` | 8,949 to 8,837 | 0.99 | 8,672 to 8,428 | 0.97 |
| `game_entities` | 246,448 to 244,136 | 0.99 | 269,061 to 267,622 | 0.99 |
| `game_vectors` | 21,144 to 19,640 | 0.93 | 21,862 to 20,134 | 0.92 |
| `game_particles` | 181,701 to 181,502 | 1.00 | 190,531 to 190,535 | 1.00 |
| `game_path` | 3,503,553 to 3,414,256 | 0.97 | 3,903,119 to 3,805,189 | 0.97 |
| `game_events` | 17,796 to 17,824 | 1.00 | 18,423 to 18,443 | 1.00 |
| `game_inventory` | 192,308 to 180,390 | 0.94 | 204,386 to 196,030 | 0.96 |
| `game_results` | 5,942 to 5,968 | 1.00 | 6,372 to 6,397 | 1.00 |
| `game_behaviour` | 14,905 to 14,904 | 1.00 | 15,831 to 15,823 | 1.00 |
| `game_parse` | 54,296 to 53,304 | 0.98 | 54,076 to 52,907 | 0.98 |

`count.sh` at scale 0.1, after all three commits. Counts of loops that allocate jump when a garbage collection falls
into one build only. `new_xyz` on Mono is such a row: at scale 0.4 it goes from 4,384 to 3,193 (0.73), counted one step
before the end of the branch, with the same constructor code.

## Allocations

Bytes per call on 64-bit .NET 8, checked by `AllocationBudgetTests`:

| Call | Before | After | What is left |
|---|---:|---:|---|
| `local a, b = find(s, '=', 1, true)` | 160 | 0 | |
| `if find(s, 'v%a+') then` | 160 | 0 | |
| `local k, v = match(s, '(%a+)=(%a+)')` | 224 | 64 | two strings |
| `local r, c = gsub('a b c', ' ', '_')` | 192 | 32 | one string |
| `local k, v = next(t)` | 200 | 40 | the argument |
| `local a, b, c = unpack(t)` | 128 | 0 | |
| `local a, b = select(2, ...)` | 280 | 0 | |
| `local a, b = math.modf(x)` | 200 | 40 | the argument |

## Why nothing else changes

- A function reserves the slots only when the VM called it (`RunsLibraryFunction`). `pcall(string.find, ...)`, a host
  that calls the function and a coroutine that ends in it get a list as before.
- It computes every value before it reserves the slots, so an error leaves nothing behind.
- More than 250 values take the old way. So does every instruction that is not known to take results.
- With a debugger attached the results go to the next instruction as one list, so stepping is the same.
- 15 more functions run in all the places of the test for several results: 3,290 programs. Lua 5.2.4 and the build
  before find no mismatch either.
- Constructors are compared with the same assignments, with keys that change, come twice or have a nil value.

## Tried and dropped

- **One instruction for `t.p.x`'s second read**, of a table on the stack: 3% more instructions.
- **Two helper methods shared by `return a, b` and the library results**: 3% more for Lua functions with three
  results on Mono, 2% more for `game_results`. One method with one more parameter brought `game_results` back to 1.004.

## Not done

- A string argument of `reverse` still takes a `DynValue` of 40 bytes, as do the number of `string.char` and the
  arguments of `next` and `math.modf` (`CallbackArguments.AsType`).
- Upvalue operands of arithmetic (`count = count + 1` in a closure): 5.6% of the instructions of `game_events`, none
  in the other game programs.
- `repeat ... until` with locals hardly appears in the game programs, so nobody looked at it.
- Several results that go to globals, fields or upvalues are still one list.

## With the memory limit

`Script.MemoryLimit` counted a list of results when the VM took it. Results on the value stack are counted in two
places: the function counts the strings it made before it writes them, the VM counts the slots. With the slots alone a
script kept 40 MB of `gsub` results under a limit of 4 MB. Counting the strings on the stack was wrong as well: a
measurement goes over the stack and counts them again, and `table.unpack` and `select` make no strings.

## A fault that this made frequent

An instruction that takes 64 results or more can ask the interrupt handler of the host. A handler that calls Lua can move
the value stack, and the instruction then wrote to the old one: a result was lost. `return a, b` had the fault already, with
`pcall` beside it. `quick.sh` found it, because it moves the stack on purpose.

## Varargs

`...` never was a list object: it is a value that says where the caller put the arguments. What cost the time:

- **`select(i, ...)`** pushed all of `...`, copied the results out of that, and checked and moved them once more. A loop over
  50 values did this 50 times. Now the call sees that its last argument is `...` of the running function, and the result is a
  part of `...`, where it is. The cost does not grow with the number of values, unlike in Lua 5.2.
- **The start of a function with `...`** was three instructions with a search for the name of `...` in each call. It is one
  now, as for other functions.
- **`return ...`** made an array, a tuple and a `DynValue` per number (160 bytes for two). The values go to the place that takes them, as
  those of `return a, b` do.
- **`{...}`** stored each value as `t[i] = v` does. It copies them into the new array now.
- **`local a, b = ...`** looked up what `...` is for each variable.

Instructions per operation, before and after:

| Operation | Mono | Ratio | .NET 8 | Ratio |
|---|---:|---:|---:|---:|
| `call_ret3` | 1,923 to 1,927 | 1.00 | 2,075 to 2,081 | 1.00 |
| `vararg_select` | 7,326 to 4,629 | 0.63 | 7,720 to 4,876 | 0.63 |
| `vararg_table` | 5,441 to 3,815 | 0.70 | 8,979 to 4,122 | 0.46 |
| `vararg_pass` | 3,422 to 3,247 | 0.95 | 3,826 to 3,617 | 0.95 |
| `vararg_unused` | 1,970 to 1,848 | 0.94 | 2,111 to 1,978 | 0.94 |
| `vararg_count` | 3,639 to 3,031 | 0.83 | 3,900 to 3,148 | 0.81 |
| `vararg_locals` | 3,103 to 2,399 | 0.77 | 3,380 to 2,618 | 0.77 |
| `vararg_return` | 3,747 to 2,338 | 0.62 | 4,201 to 2,521 | 0.60 |
| `vararg_method` | 4,270 to 4,041 | 0.95 | 4,720 to 4,441 | 0.94 |
| `vararg_loop5` | 26,786 to 12,361 | 0.46 | 27,951 to 13,229 | 0.47 |
| `vararg_loop50` | 694,524 to 107,814 | 0.16 | 717,342 to 117,449 | 0.16 |
| `vararg_recurse` | 14,566 to 13,444 | 0.92 | 16,356 to 15,043 | 0.92 |

All 99 loops together need 0.952 on both. Plain calls need 5 to 12 instructions more (up to 1.010), for the test whether a function has
`...`. `floor_pow` on .NET 8 is at 1.011. Two rows on Mono jump with a garbage collection and are equal at another scale.

Times against Lua 5.2.4 on the same machine, before `local a, b = ...` was done: a loop over 50 values 14.8 to 2.3 times on Mono and
11.3 to 1.5 on .NET 8, over 5 values 8.0 to 3.4 and 5.2 to 2.4, `return ...` 7.6 to 3.9 and 6.3 to 3.1. A plain call with
three results takes 3.6 and 2.7 times. One run on a shared machine; the 28 to 98 times that another measurement had for such loops
did not show here.

The predictions were too good for `f(...)` (0.75, measured 0.95), an unused `...` (0.75, 0.94) and `select('#', ...)` (0.6, 0.83): the
start of the function was a smaller part than thought. For the loops they were too low (0.5 and 0.25, measured 0.46 and 0.16).

A test runs `select(k, ...)` and `...` in 36 kinds of places, 5,125 checks, against a `select` over a table. Lua 5.2.4 agrees.

## Arguments of string functions

`upper`, `lower`, `len`, `rep`, `byte` and `unicode` read their arguments as the pattern functions do, without a `DynValue` of
40 bytes for each. `byte` and `unicode` also write several results to the value stack. Instructions on Mono and .NET 8: `s:upper()` 0.94 and
0.93, `s:rep(10)` about 0.9 and 0.85, `s:byte(1, 4)` about 0.76 and 0.72 (predicted 0.4). On Mono collections move the last two: the commit
says 0.82 for `rep`, and scales 0.15 and 0.3 gave 0.89 and 0.92. The error texts are the same: 82,691 lines of calls with
odd arguments, 37,707 of them errors, match the build before. `reverse` is left out, because another branch rewrites it.

## `pcall` of a C# function

`pcall(string.find, ...)` made no tail call request, as this note said before: only functions that ask for a call themselves do. The library's
`pcall` called the function, with a `DynValue` for each argument, two arrays, a context and a tuple, and an error was a C# exception.

The VM does it now, in the same frame of `pcall`: the arguments are read where they are, the results go to the instruction after the
call with the status in front, and `pcall(error, 'x')` throws nothing. An error that a library function throws itself, such as
"bad argument", still costs a C# exception.

| Operation | Mono | Ratio | .NET 8 | Ratio | Time, Mono | Time, .NET 8 |
|---|---:|---:|---:|---:|---:|---:|
| `pcall(floor, i)` | 5,314 to 2,959 | 0.56 | 6,509 to 4,026 | 0.62 | 505 to 249 ns | 339 to 142 ns |
| `pcall(find, s, '=', 1, true)` | 10,692 to 4,401 | 0.41 | 11,071 to 5,270 | 0.48 | 941 to 731 ns | 625 to 187 ns |
| `pcall(error, 'x')` | 37,361 to 7,201 | 0.19 | 203,106 to 8,682 | 0.04 | 4.9 to 1.1 µs | 10.2 to 0.6 µs |

Predicted: 0.6, 0.6 and 0.2 of the time. No other loop needs more than 1.004. The times are one run on a shared machine.

216,629 lines of `pcall` and `xpcall` of the library's functions, with 17 kinds of arguments, 9 places for the results, 5 message
handlers and coroutines, match the build before.

## Checked

On the last state, with the batch of 2026-12-24 (`6339e3b`) merged, Linux x64: unit suite 1,966 (.NET 8), 1,799 on Mono 6.8 (its 60 others
skip themselves there) and 1,961 as a NativeAOT program; embedded suite 1,893; the corpus in its three modes, 298 each;
32,000 runs of random programs against the step before, from source and bytecode; three seeds of `quick.sh` against
Lua 5.2.4. No failure and no difference. Each step before it passed the same checks with other seeds.

The library results took 0.984 (Mono) and 0.986 (.NET 8) of the instructions of the batch over 91 loops, none above 1.012.
The DLL has 557,056 bytes, 551,936 in the batch.

**Not run: Unity's Mono, IL2CPP, ARM.** Nothing after the first commit was timed.
