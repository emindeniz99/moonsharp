# Constant folding and method caches over several classes

Date: 2026-12-22. Branch: `perf/constants-and-method-caches`, based on `master` 65b5f71.

| Question | Decision | Evidence |
|---|---|---|
| Fold arithmetic on number literals? | Yes: unary minus and `+ - * /` | Operands such as `-3` and `(60 * 60 * 24)` 0.53 to 0.72 of the time; `x = 60 * 60` into a local is 6 ns slower |
| Fold `^`, `%`, `..`, `not`, `and`, `or`? | No | Results can differ between runtimes, or the case hardly occurs |
| Give a call site 2 to 4 cache entries? | No | After the change below, sites over 2 to 4 classes cost 10 to 18% more than over one, and a second entry moved them by -8% to +5% |
| Continue a lookup where the cached path stops fitting? | Yes | 0.83 to 0.89 of the time at such sites, no new state, no larger DLL |

## Method

`ab A B <rounds> sites` in `src/DevTools/Benchmarks` (`SiteWorkloads.cs`), netstandard2.0 Release
builds on .NET 8.0.32, Linux x64, a 4-core shared VM. `taskset` gave the process two cores, and a lock
kept other benchmarks out. Other builds ran at the same time, so absolute times differ between
sessions.

String hashes are seeded per process, so the layout of a hash table and the time of a row change
between processes. The ratios below are medians over 5 processes, with the lowest and highest process
in brackets. A/A runs alternated with the A/B runs.

What the harness cannot tell apart: the folding change left the field rows at 1.04 to 1.06, although
the VM code and the bytecode of those rows are the same in both builds. A difference of about 6% is
therefore no evidence here. Bytes are exact: every row allocates 0 bytes per iteration in every build.

## A. Constant folding

### What is folded

The parser makes a `LiteralExpression` of unary minus and `+ - * /` on number literals. A literal in
parentheses is a literal too, without the `Scalar` instruction. An operand such as `-3` then fuses like
`3` does (`InstructionFusion`).

IEEE 754 defines the result of these operations to the last bit, so it does not matter which runtime
compiles. `Folding_MatchesTheVirtualMachine` compares 7,140 results with what the VM computes for the
same operands, signs of zeros and nans included, from source and through `string.dump`. It passes on
.NET 8 and on Mono.

Not folded:

- `^` comes from the math library of the runtime (`Math.Pow`).
- `%` is `a - floor(a / b) * b`. A C++ compiler may merge the multiplication and the subtraction into
  one operation that rounds once, and IL2CPP goes through one. Whether Unity's does was not checked.
- A result that is a nan. Its sign depends on the processor, and `string.format("%f", 0/0)` shows it.
- Strings. `"10" + 1` converts at run time. Folding `"a" .. "b"` would change error messages, which name a
  string constant but not the result of an operation, and a chain of n literals would build n strings
  when it compiles.
- Anything that raises an error keeps doing so at run time, with its position.
- `not`, `and`, `or` and comparisons of constants: see the count.

### How often it occurs

A token count over 285 distinct Lua files (78,799 lines, KOReader plugins) and 131 files (32,644
lines, the scripts and tests of xlua-ng):

| | Plugins | xlua-ng |
|---|---:|---:|
| Negated number literals | 364 | 255 |
| `+ - * /` between two number tokens, at most | 201 | 60 |
| `^` or `%` between two number tokens, at most | 2 | 40 |
| `%` with a negative literal | 0 | 0 |
| `not` of a constant | 0 | 0 |

"At most", because `x * 2 + 1` counts as well and does not fold. `cond and 1 or 2` looks like `1 or 2`
to a token count but is `(cond and 1) or 2`, so the count says nothing about `and` and `or`.

### Time

11 rounds in each of 5 processes. A is the branch with change B below, B adds the folding.

| Loop body | A ns | B ns | B/A | A/A |
|---|---:|---:|---:|---:|
| `s = s + i * -3` | 46 | 29 | 0.629 (0.592 to 0.678) | 1.000 (0.990 to 1.019) |
| `s = s + i % -3` | 42 | 29 | 0.682 (0.659 to 0.694) | 1.015 (0.992 to 1.106) |
| `s = s + i * (60 * 60 * 24)` | 52 | 27 | 0.528 (0.518 to 0.528) | 0.995 (0.976 to 1.000) |
| `if i ~= -1 then s = s + i end` | 52 | 38 | 0.719 (0.686 to 0.730) | 1.003 (0.985 to 1.025) |
| `x = 60 * 60` | 19 | 25 | 1.315 (1.302 to 1.333) | 0.995 (0.976 to 1.000) |
| `s = s + i * x` (nothing to fold) | 27 | 27 | 0.998 (0.938 to 1.005) | 0.985 (0.978 to 1.001) |

`x = 60 * 60` gets slower because the product was fused with the store into the local
(`Literal`, `MulF`) and a literal is not (`Literal`, `StoreLcl`, `Pop`). `x = -3` has one instruction
less than before. Fusing a literal with its store would fix the first and speed up every
`local x = 0`, but it needs a new opcode and so a new dump format. It was not tried.

`CompileChunks` (compile time) reads 0.963 against 1.027 for A/A, the same 231.0 KB. The other general
workloads have no literal arithmetic; those that run in a loop read 0.91 to 1.02 (A/A 0.96 to 1.05).
`NewScript` and `CreateCoroutine` vary too much to say anything (A/A 0.96 to 1.23). The DLL grows from
472,064 to 472,576 bytes.

## B. One site over several classes

### The problem, measured

One `o:get()` or `o.v` in a loop over 16 objects of 1 to 4 classes in turn, the worst case for a cache
with one entry. "Alike" classes got their methods in the same order. In "layouts" the method sits in
another entry of each class. "Override" means that every second class has its own method and the
others inherit it. First session, `master` against itself, 31 rounds:

| Site | 1 class | 2 | 3 | 4 |
|---|---:|---:|---:|---:|
| Method, alike | 218 ns | 225 | 223 | 210 |
| Method, layouts | | 277 | 294 | 281 |
| Method, override | 211 ns | 304 | 271 | 302 |
| Field, layouts | 95.5 ns | 121 | 126 | 192 |

Alike classes already hit: the cache is keyed by the entry index, not by the class. The other sites
took 27 to 44% longer than with one class, and the field site over 4 layouts more in this process.

### What a miss did

1. `FieldCache.TryGet` followed the cached path and failed at its end.
2. `ExecIndex` called `TryGet` a second time, with the same result.
3. `FieldCache.Lookup` started again from the object with hash lookups, and hashed the text `"__index"`
   for every metatable.

Now `TryGet` hands the table it reached to `Lookup`, which goes on from there. A key found in a table
on the way (an override) is the answer, and no longer a miss.

### Time

A is `master`, 13 rounds in each of 5 processes:

| Site | B/A | A/A |
|---|---:|---:|
| Method, 1 class | 0.967 (0.956 to 0.989) | 0.989 (0.883 to 1.042) |
| Method, 2 / 3 / 4 alike | 1.015 / 1.022 / 1.009 | 0.979 / 0.966 / 0.986 |
| Method, 2 layouts | 0.843 (0.809 to 0.869) | 0.989 (0.918 to 1.023) |
| Method, 3 layouts | 0.827 (0.815 to 0.844) | 1.005 (0.960 to 1.079) |
| Method, 4 layouts | 0.848 (0.802 to 0.854) | 1.015 (0.987 to 1.270) |
| Inherited, 1 class | 1.016 (0.982 to 1.063) | 0.984 (0.939 to 1.049) |
| Override, 2 classes | 0.825 (0.823 to 0.883) | 0.995 (0.983 to 1.002) |
| Override, 3 classes | 0.886 (0.834 to 0.927) | 0.991 (0.958 to 1.005) |
| Override, 4 classes | 0.838 (0.799 to 0.894) | 0.982 (0.967 to 1.004) |
| Field, 1 layout | 1.003 (0.958 to 1.045) | 0.986 (0.919 to 1.006) |
| Field, 2 / 3 / 4 layouts | 0.891 / 0.894 / 0.895 | 0.992 / 0.983 / 0.982 |

`ab` (15 rounds) and `ab tables` (9 rounds), one process each: the loops read 0.94 to 1.04 and 1.00 to
1.04 (A/A 0.93 to 1.06 and 0.94 to 1.12), with the same bytes in every row. The DLL stays at 472,064
bytes.

### Why no polymorphic cache

After that change a site over several classes costs, in ns (A/A runs of the folding session, medians
of 5 processes):

| Site | 1 class | 2 | 3 | 4 |
|---|---:|---:|---:|---:|
| Method, layouts | 198 | 223 | 226 | 222 |
| Method, override | 202 | 228 | 229 | 231 |
| Field, layouts | 93 | 102 | 110 | 109 |

More entries could win back at most this difference, 9 to 29 ns, and only in part: every path starts
with a hash lookup in the object, to see that it has no such field of its own, and that lookup is
there with any number of entries. Alike classes, which hit in full, already cost 206 to 212 ns.

A prototype kept the previous entry index as a second guess (31 rounds against the change above, one
process): field over 2 layouts 0.921, over 3 0.975, over 4 1.054; methods over 2 layouts 0.971, over 3
1.032, over 4 1.029; overrides 1.018 to 1.025; one class 0.966 to 1.000. A gain in one case, about 8 ns,
and more work per miss in the others. It was dropped. A cache with whole paths per entry was not built,
because of the bound above.

An entry holds shapes and indexes, not references, so a larger cache would not have kept tables alive
either.

### Correctness

Each check in `TryGet` was removed in turn (value on the way, dead entry, table shape, missing
metatable, metatable shape, key of the `__index` entry, `__index` not a table, value of the holder),
and at least one `FieldCacheTests` case failed each time.
`FieldCache_OneSiteOverObjectsThatFindTheKeyAtEveryDepth` compares one site with an uncached lookup
over every pair of 11 differently built objects, before and after six changes to the tables on the way.

One visible difference: the first read of an instruction through 100 or more `__index` tables now
raises "loop in gettable", as the second read and Lua 5.2 do ([MIGRATING.md](../MIGRATING.md)).

## Not measured

Mono and IL2CPP times. The unit suite passed on Mono, which shows results, not speed.
