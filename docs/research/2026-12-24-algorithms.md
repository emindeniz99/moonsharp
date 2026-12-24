# Algorithms and data structures: what costs more than it should

Date: 2026-12-24. Branch: `perf/algorithms`, based on `batch/2026-12-24` b6a9fc7. Tool:
[src/DevTools/Research/Algorithms](../../src/DevTools/Research/Algorithms/README.md) (doubling tests) and
[VmLoops](../../src/DevTools/Research/VmLoops/README.md) `count.sh` (instructions under callgrind).

Marks: [S] ran, [C] read in the code, [U] an estimate or an assumption.

Machine: a shared cloud VM, 4 cores, Linux x64; .NET 8.0.32 (SDK 10.0.402), Mono 6.8.0.105, Lua 5.2.4. Not run:
Unity, IL2CPP, ARM64, macOS, Windows. Times are thread CPU time, the best of three, and move by 20% between
runs on this machine; an exponent moves by 0.2. Changes of a few percent are therefore given in instructions
(callgrind, .NET with tiered compilation off), where two runs of one build differ by under 0.5% for nearly
every loop and by 1% for a few (`pairs20`, `method_get`), and `math_random` by 9%.

The question: where does one operation cost more, as a function of its input, than in PUC Lua 5.2; which of
those a script can use against a host that sets an instruction limit or a time limit; and where a better
known structure would win. Each case ran at n, 2n, 4n and 8n; "exponent" is the slope of log time over log n.
"Gap" is the longest time without a call of the interrupt handler, which is what a time limit waits for.

## Since this note (batch `2026-12-24-e`)

The numbers below are those of `perf/algorithms`. Other branches of the same batch closed some rows after it:

- **(9) `load` without the handler:** fixed by `fix/load-limits` (5a24e95, "hold the limits while a chunk is
  compiled").
- **`...`, `{ ... }` and `select(i, ...)`** in the table of constant factors: `perf/load-and-results`
  ([2026-12-24-load-and-results.md](2026-12-24-load-and-results.md), "Varargs": a loop over `select` of 50
  values takes 0.16 of its instructions), and the load on Mono 0.65 of them.
- **Keys stored from n down to 1 or shuffled:** decided, they stay in the hash part (memory before read speed).
- **The two tests on the NativeAOT skip list** run there now (a descriptor keeps the fields), and the interop
  test that failed there is fixed.
- **(8) `..` chains** wait for the port of the instructions to structs.
- **The time of `load` against Lua** (8.5 and 19 times) is the subject of `perf/parser`.

## Findings, worst first

Before: b6a9fc7. `x / y`: .NET 8 / Mono 6.8.

| # | Operation | Lua 5.2 | Before | After | Commit |
|---|---|---|---|---|---|
| 1 | A store next to a hole: `t[1] = nil; t[1] = 0` on an array of n | O(1) | O(n): 49 / 95 ms for 40,000 keys, one instruction | O(1): 0.25 ms; the scan runs when `#t` is asked for and counts as work | 0740b34 |
| 2 | Holes made from the end, with a new key between: `t[i] = nil; t["x" .. i] = true`; `Table.Remove(i)` from C# | O(n) in all | O(n²): 3.1 / 4.5 s for 16,000 keys; `Remove` of every second key of 16,000: 1.3 / 3.7 s in one host call | O(n): 24 ms for 128,000 keys | ca1d70b |
| 3 | Number keys chosen for one bucket: p × 340573321, p × (2³² + 1), the same + 0.5 | ordinary keys | O(n²): 420 / 145 ms for 16,000 / 8,000 keys | O(n): 2.5 ms for 16,000 | a0b6083 |
| 4 | String keys with one hash on Mono (and where `String.GetHashCode` has no seed per process) | ordinary keys | O(n²) on Mono: 581 ms for 8,000 keys | O(n): 4.6 ms | e61135d |
| 5 | Integer keys in a row in a table that has another key first (`{ n = 0 }`, keys from 0), or that starts at 2 | array part | an entry in the hash part for each key; from 2 on, everything in the hash part | one entry for the row; array part from 2 on: fills 1.9 to 3 times faster | aafef25, 0132b5c |
| 6 | Plain `string.find` where the pattern nearly matches everywhere | O(n·m), stops nowhere | Mono: O(n·m) in one call, 312 ms for 32,000 × 16,000 characters; .NET: linear | the handler runs every 2²⁴ steps; long patterns 0.2 ms on Mono | c349677, 23441bc |
| 7 | `string.reverse` on Mono | 15 ns per character | 305 ns per character (boxing), 488 ms for 1.6 million in one call | 2 to 4 ns per character | 1e17d43 |
| 8 | `a .. b .. c .. …` with k operands in one expression | one instruction, O(total) | k − 1 instructions and k − 1 strings: O(k · total) | not changed here (below) | - |
| 9 | `load` of a long source | - | the passes after the lexer run without the handler: 12 / 19 ms of 30 / 63 ms for 16,000 statements | not changed (below) | - |
| 10 | A long string as a table key | hashed once, when the string is made | hashed at every lookup, linear in its length (`s_key_long_get_1000`: exponent 1.02, Lua 0.00); counted as work | not changed, on purpose (below) | - |
| 11 | Calls in tail position past 65,536 in a row | O(1) each | O(1) each, on a slower path | not changed: no complexity fault | - |

[S] for every number; the rows of `results/` in the tool's folder hold all cases before and after.

The same class as Lua 5.2, measured [S]: `s = s .. x` in a loop (exponent 2.0 in both), `select(i, ...)` over all
i (1.9 and 2.1), `next` over a table that is emptied meanwhile, patterns that backtrack (`p_gsub_star_tail` 2.2
in both; the handler runs), `table.insert(t, 1, v)` and `table.remove(t, 1)`, `table.sort` (the same algorithm,
with the same limit on a comparison that lies).

Not followed up [S]: on Mono the cases that build a large table from the host, read a dump or parse JSON with
many keys (`h_table_set_int`, `h_table_append`, `h_from_list`, `d_undump`, `j_parse_object_keys`) take 5 times
as long from 2n to 4n and 2.6 times from 4n to 8n, before and after alike (exponent 1.5 to 1.8), where .NET
is linear: a step, not a slope, which points at Mono's collector and the size of its nursery [U].
`f_pcall_nested` (20 to 160 levels) has 1.6 where Lua has 1.33, also unchanged.

Better than Lua 5.2 [S]: a chain of 8,000 `elseif` compiles in linear time (Lua: exponent 1.9), `string.dump` of a
function with 16,000 nested functions (Lua: 2.1), `("").rep(n)` is O(1).

Constant factors that are not complexity faults but large [S], with the reason seen in the code [C]:

| Operation | Against Lua 5.2 | Reason |
|---|---|---|
| A call that passes `...` on, 100 values | 17 times (.NET), 27 (Mono) | the values are copied into a new array for the callee and again for its varargs |
| `{ ... }` of 100 values | 10 / 19 times | the same copy, then one checked store per value |
| `select(i, ...)` for every i of n | 28 times at n = 8,000 (.NET), 98 (Mono); same exponent | `select` is a callback: all n arguments are copied for each call, as Lua copies them, but through an argument list object |
| `load` of 16,000 statements | 8.5 times (.NET), 19 (Mono) | a syntax tree of objects, then bytecode, then the fusion pass |
| 25 nested parentheses on Mono | about 90 times | recursion through seven methods per level in the expression parser |

## Hostile inputs: what gets past a limit

A host stops a script by counting instructions, or by a time limit that the interrupt handler enforces. The
handler runs every 10,000 instructions and every 10,000 units of library work ([C]
`Processor.LibraryWork`). So what matters is the longest stretch that is one instruction and no work.

| Input | Longest single stretch before [S] | Now |
|---|---|---|
| Store next to a hole (1) | 44 / 92 ms per store at 40,000 keys, linear in n | under 1 ms; `#t` counts its scan as work |
| Holes from the end (2) | 0.8 / 0.9 s at 16,000 keys | 1 ms |
| `Table.Remove` from the host (2) | the whole call: 1.3 / 3.7 s | 24 to 41 / 86 ms for 512,000 keys |
| Number keys in one bucket (3) | 82 / 51 ms | under 1 ms |
| String keys with one hash on Mono (4) | 199 ms at 8,000 keys | under 1 ms |
| Plain find, Mono (6) | 312 ms, quadratic | 18 ms |
| `string.reverse`, Mono (7) | 488 ms for 1.6 million characters | 28 ms for 6.4 to 12.8 million |
| `load` of a long source (9) | 40% of the load | the same |
| `string.rep`, `gsub`, `format`, `table.concat`, `sort` with a lying comparison, tables that grow and shrink in turn, deep and wide constants | linear in the output, counted as work; no case with an exponent above Lua's | - |

How the keys of 3 and 4 are made [S]:

- The bucket of a number was `(uint)hash * 2654435769 >> shift`, with the integer itself as the hash. The
  multiplier is odd, so it has an inverse modulo 2³² (340573321): p × 340573321 has the hash-times-multiplier
  p, and all small p share the top bits. For numbers that are no integers the hash was `double.GetHashCode`,
  which is the same for every p × (2³² + 1), with or without 0.5. Now the low half of the multiplier and the
  hash of a number that is no 32-bit integer take a secret chosen when the process starts
  (`Table.s_BucketMultiplier`, `s_NumberSeed`).
- Mono 6.8's `String.GetHashCode` is Marvin with a seed that is written in mscorlib: `Marvin.GenerateSeed`
  returns 12874512 ([S]: read from the IL with monodis, and a Marvin written from the description gives Mono's
  hashes of "a", "Aa" and "abcd"). With a known seed the 64 bits of state can be brought together again
  after two blocks of two characters: among 2¹⁷ first blocks two leave the upper half equal, and the second
  block is chosen to make the lower half equal. 14 such places give 2¹⁴ strings with one hash
  (`cases.lua`, `t_collide_string_mono`; the unit test holds 12). A script makes the characters with
  `string.char(n)` for n above 255 or `\u{…}`.
  **Refuted:** the first report of this finding said that Mono's hash is two sums with the multiplier 33
  over the characters at even and odd places. That function is in Mono's mscorlib
  (`GetLegacyNonRandomizedHashCode`) but `GetHashCode` does not call it; strings built against it did not
  collide (4.5 ms for 16,000 keys).
- The .NET Framework's hash has no seed [U: not run here]. IL2CPP uses Unity's class library [U: its
  `GetHashCode` was not read]. Both take the table's own hash now, since the test is the name of the core
  library.

## Data structures

Estimates were written down before the measurement; "refuted" where the measurement said otherwise.

| Structure | Idea | Estimate | Measured | |
|---|---|---|---|---|
| Table: length | Find the border when `#t` is asked for, keep a lower bound on stores | (1) becomes O(1); appends unchanged | (1) 49 ms → 0.25 ms; 91 loops: .NET 0.973, Mono 1.000 | kept |
| Table: the ordered prefix | A forgotten key leaves a hole in the prefix; only a key that comes back moves keys out | (2) linear; no cost elsewhere | 3.1 s → 24 ms for 8 times the keys; loops 1.000 | kept |
| Table: secret in the bucket function, xor of a seed | free | **refuted**: 1.2% more instructions on Mono in table loops | replaced by a secret half of the multiplier: Mono 1.002, .NET 1.000 | kept in that form |
| Table: a run of integer keys shares one order entry | fills with another key first 3 times faster, 44 bytes less per key | 1.9 to 3 times (from 0: 50 ms → 17 ms for 320,000 keys; after a field: 41 → 22 ms); entries 10,001 → 2; loops .NET 0.9998, Mono 1.000 | | kept |
| Table: grow the array part at "at least half" | a table from 2 on lives in the array part | sieve of 160,000 from 2: 42.9 → 22.5 ms (Lua: 17 ms); from 2: 17.6 → 8 ms | | kept |
| Strings: own seeded hash on Mono | 1 to 1.3 times the cost of Mono's hash, under 1% of a loop | **better than estimated**: `dyn_key_get` 0.979, `new_xyz` 0.976, geomean 0.998 | | kept |
| Plain find in pieces of 2²⁴ steps, for every pattern length | free on .NET | **refuted**: .NET goes over the pattern once per call, so pieces made patterns over 4,096 characters far slower | long patterns take an own loop over the two characters .NET's search looks at | kept in that form |
| Table: count integer keys by powers of two when the hash part grows, and move them to the array part (Lua's rehash) | keys stored from n down to 1, or shuffled, get the array part: reads about 2 times faster [U] | not built: under the order of insertion each moved key keeps its entry, so a key costs 16 + 44 bytes where it cost 44 | | open, the owner's decision |
| Table: a bit per hole for `#t` | `#t` in O(log n) after a hole | not built: the lower bound makes `#t` O(1) again after one scan, and the scan counts as work | | not needed [U] |
| Strings: hash kept with the string | (10) O(1) per lookup | not possible with `System.String`; a hash that looks at a sample of a long string makes collisions trivial | | rejected |
| Value stack, closures and upvalues, call frames | - | no case with an exponent above Lua's; the factor is in the copies of arguments (table above) | | nothing to change in the structures |

The order of `pairs` and `next` is the order of insertion ([table-order.md](table-order.md)) and did not change in
any of this: the random model test of the order (`OrderOfPairsUnderRandomStoresAndRemovals`) passes before and
after each commit, and the secrets reach nothing a script can see.

### The array part and Lua's rule

Lua 5.2 sizes the array part when the hash part is full: the largest n of which more than half is in use.
Here a key enters the array part when it is stored: at most twice the capacity, at most 4,096 past it, and
(now) at least half of the new size in use. What that gives, against Lua [S]:

| Table | Lua 5.2 | Here |
|---|---|---|
| filled from 1 | array | array, no entry |
| filled from 2 | array, after each rehash | array, one entry (was: hash part) |
| filled from 0 | array and one hash key | array, two entries (was: one entry per key) |
| `{ n = 0 }` or a named field first, then 1..n | array | array, two entries (was: one per key) |
| matrix as `t[y * w + x]` from 0, row after row | array | the same as from 0 |
| from n down to 1; shuffled | array, after each rehash | hash part, except what came after the array reached it (`t_fill_reverse`: 2.2 times Lua's time; `t_fill_shuffled`: 1.6) |
| every second index | hash part | hash part |
| a queue whose head moves away from 1 | hash part | hash part |
| a few keys far apart | hash part | hash part |

## Not changed, with the reason

- **(8) `..` chains.** The compiler gives `a .. b .. c` two instructions, each of which makes a string. One
  instruction that joins k values would do O(total) and leave one string. It changes instruction counts, so
  scripts under an instruction limit stop elsewhere, and another branch adds an instruction that joins n
  strings for string interpolation: it belongs on a branch of its own after that one, sharing the joining
  code, with Lua's order for `__concat` (from the right, two at a time) and the same error texts. Estimate
  [U]: 5 operands 1.5 times faster, 20 operands 3 times; `s_concat_chain_run` is the case.
- **(9) `load`.** The lexer counts a token as work, the compiler and the instruction fusion after it do not.
  The smallest fix is one unit of work per statement compiled and per 1,000 instructions fused. An interrupt
  in the compiler leaves instructions of half a chunk at the end of the script's code, which `RemoveFrom`
  (written for damaged dumps) can cut; that needs a test for every statement kind that holds state while it
  compiles (loops, `goto`, closures). Not done for that reason.
- **(10) long string keys.** Agreed with the lead: stays.
- **A single store can still do O(n) work** when the hash part is rebuilt, a run is closed or keys leave the
  prefix. Each is paid for by the n stores before it, as in Lua's rehash, so no loop is worse than linear
  [S: the exponents of all table cases in `results/`].

## Checks

| What | Result |
|---|---|
| Unit suite, .NET 8 | 1571/1571, 2 skipped (1560 before; 11 new tests) |
| Unit suite, Mono 6.8 (`ConsoleTestRunner`) | 1407/1464, 94 skipped, 0 failed |
| `EmbeddedTestRunner` | 1498/1499, 3 skipped, 0 failed |
| Conformance corpus, .NET 8: source, `tr-TR`, bytecode | 263/263 each |
| NativeAOT (`nativeaot.sh`) | 1563/1564, 9 skipped; the two tests that walk bucket chains by reflection are on its skip list. The one failure, `InteropModes_ThePrivateSetterOfABaseClassIsOutOfReachOnIl2Cpp` (`NotImplementedException` in `GetCustomAttributesData`), is in a test and code that this branch does not touch [U: the base was not built under NativeAOT here] |
| Not run | the Java hosting tests, the browser builds, Unity, IL2CPP |
| Each fix has a test that fails without it | yes: counters of steps, entries, chain lengths, allocated bytes and handler calls, no times. The Mono string test fails only on Mono before. Two model tests (order, length) pass before and after by design |
| 91 loops, instructions, before all commits against after | see the table below |
| DLL (`netstandard2.0` Release) | 534,528 → 537,088 bytes (+2,560: the run 2,048, the string hash 512) |
| `Table` object | 104 bytes, unchanged (two flag bits) |

Instructions per loop, each commit against the one before it [S]:

| Commit | .NET 8 geomean, max | Mono geomean, max |
|---|---|---|
| 0740b34 length on demand | 0.973, 1.008 | 1.000, 1.000 |
| ca1d70b holes in the prefix | 1.0002, 1.010 | 1.000, - |
| a0b6083 secret for number keys | 1.000, 1.017 (`new_xyz`) | 1.002, 1.005 |
| 1e17d43 … 0132b5c reverse, find, run, growth rule | 0.9998, 1.008 | 1.000, 1.009 (`pairs20`) |
| e61135d string hash | 1.0006, 1.013 (`pairs20`, 1.004 in a second run) | 0.998, 1.006 after a second run of the rows over 1% |

`new_xyz` at 1.017 on .NET with tiering off is the one row over 1% that a second run did not take back: the
static secret is read through a check that tiered code does not have [U]; on Mono, where it is compiled once,
the same loop is at 1.000 and then 0.976.

## Sources

- PUC Lua 5.2.4, `ltable.c` (`rehash`, `computesizes`, `luaH_getn`), `lvm.c` (`luaV_concat`), `lstrlib.c`
  (`lmemfind`): read for the comparison, no code copied.
- dotnet/runtime, `Marvin.cs` (MIT): the block function of the string hash.
- Mono 6.8.0.105, `mscorlib.dll` as installed by the distribution, read with `monodis`.
