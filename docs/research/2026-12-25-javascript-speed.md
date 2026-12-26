# What made the JavaScript engine faster as IL2CPP code

Date: 2026-12-25. Branch `research/javascript-speed`, "before" is the core at 0ae50fe95 of 11:43 UTC, "now" is 3449fbbb.
Marks as in the [README](README.md). An AI agent measured and wrote this.

How [C]: Unity 6000.0.85f1's own linker, il2cpp and libil2cpp with clang 18, incremental collector, Linux x64 (Xeon, 2.3 GHz, a shared machine), four link orders of each
program in turn, the best of the rounds; QuickJS-ng v0.19.0 with `clang -O2`. The same program again differs by 1%, in a bad minute 3%. The script holds 8 MB, as a game does:
with a heap of some KB the engine with less garbage in it collects more often and looks slower. Not run: the Unity editor, a phone, macOS, Windows.

## The nine games, ns for one step

| | before | now | QuickJS-ng | now / before | QuickJS-ng / now |
|---|---:|---:|---:|---:|---:|
| `game_entities` | 3869 | 3287 | 4562 | 0.85 | 1.39 |
| `game_vectors` | 319 | 291 | 390 | 0.91 | 1.34 |
| `game_particles` | 2856 | 2584 | 3718 | 0.90 | 1.44 |
| `game_path` | 52008 | 49440 | 79616 | 0.95 | 1.61 |
| `game_events` | 327 | 320 | 886 | 0.98 | 2.77 |
| `game_inventory` | 3891 | 3498 | 4763 | 0.90 | 1.36 |
| `game_results` | 137 | 93.2 | 284 | 0.68 | 3.05 |
| `game_behaviour` | 248 | 224 | 230 | 0.90 | 1.03 |
| `game_parse` | 1951 | 1500 | 1565 | 0.77 | 1.04 |
| **mean** | | | | **0.87** | **1.55** |

## Loops of `Tests/more.js`, ns for one round

| | before | now | QuickJS-ng | now / before | QuickJS-ng / now |
|---|---:|---:|---:|---:|---:|
| `int_loop` | 8.5 | 8.5 | 17.1 | 1.00 | 2.01 |
| `int_hash` | 26.5 | 23.4 | 33.7 | 0.88 | 1.44 |
| `float_math` | 15.8 | 15.5 | 24.8 | 0.98 | 1.60 |
| `calls_fib` | 214747 | 158199 | 166546 | 0.74 | 1.05 |
| `array_sum` | 11611 | 11363 | 26119 | 0.98 | 2.30 |
| `array_sort` | 226350 | 218175 | 325436 | 0.96 | 1.49 |
| `shapes_1` | 38.9 | 31.5 | 68.6 | 0.81 | 2.18 |
| `shapes_4` | 74.3 | 41.0 | 69.0 | 0.55 | 1.68 |
| `missing_name` | 14.9 | 13.9 | 26.0 | 0.93 | 1.87 |
| `text_build` | 64.3 | 57.8 | 48.3 | 0.90 | 0.84 |
| `text_keys` | 123 | 111 | 105 | 0.90 | 0.95 |
| `text_chars` | 1087 | 1091 | 1686 | 1.00 | 1.55 |
| `objects` | 47.2 | 47.0 | 94.3 | 1.00 | 2.01 |
| `closures` | 94.3 | 89.2 | 141 | 0.95 | 1.58 |
| `two_results` | 46.7 | 45.8 | 160 | 0.98 | 3.49 |
| `text_codes` | 2154 | 1255 | 2090 | 0.58 | 1.67 |
| `text_cut` | 239 | 116 | 122 | 0.49 | 1.05 |
| `text_split` | 611 | 429 | 481 | 0.70 | 1.12 |
| `text_append` | 160 | 68.3 | 59.8 | 0.43 | 0.88 |
| `text_same` | 41.4 | 41.6 | 51.1 | 1.00 | 1.23 |
| `text_map` | 152 | 121 | 104 | 0.80 | 0.86 |
| `text_label` | 146 | 109 | 140 | 0.75 | 1.28 |
| `small_calls` | 84.6 | 74.0 | 82.4 | 0.87 | 1.11 |
| `regexp_scan` | 1687 | 1398 | 4342 | 0.83 | 3.11 |
| `regexp_test` | 107 | 89.7 | 339 | 0.84 | 3.78 |
| `text_replace` | 378 | 223 | 214 | 0.59 | 0.96 |
| `number_text` | 427 | 281 | 436 | 0.66 | 1.55 |
| `json_read` | 55730 | 31267 | 43460 | 0.56 | 1.39 |
| `json_write` | 51020 | 37718 | 68696 | 0.74 | 1.82 |
| `classes_update` | 3304 | 1594 | 1861 | 0.48 | 1.17 |
| `classes_new` | 761 | 514 | 715 | 0.68 | 1.39 |
| `list_functions` | 3330 | 2057 | 2068 | 0.62 | 1.01 |
| `objects_copy` | 1815 | 823 | 1099 | 0.45 | 1.34 |
| `pairs` | 3380 | 890 | 3110 | 0.26 | 3.49 |
| `generators` | 2165 | 2075 | 1915 | 0.96 | 0.92 |
| `math_calls` | 307 | 96.3 | 198 | 0.31 | 2.06 |
| **mean** | | | | **0.72** | **1.50** |

A text of 200 KB is parsed and compiled in 13.9 ms, 21.9 before (QuickJS-ng 10.4); the first time in a process in about 19 ms, 24 before. A process with the engine, `games.js` and the first
step of it takes 6 ms, 7.2 before, QuickJS-ng 0.8: half of it is IL2CPP, which looks up each type, method and text at its first use.

## What the time went into

In the order of what it gave. All [C], each its own commit with its numbers.

1. **Write barriers.** Each store of a reference that differs is a call, a shift, a mask and an atomic "or": 15 instructions and, by the difference of runs, about 5 ns [U]. `game_entities` made 325 in a step and makes
   132 now. What saved them: `list[i].pos.x` stores nothing in the middle; registers of calls stand apart from those of numbers and take turns, so a loop finds what it had
   there in its last round; library functions write only the arguments that a callback can see.
2. **What surrounds a call.** Functions with their own number of arguments go a short way (fib 0.91); `Math.floor` and nineteen others, `push` and `charCodeAt` are no calls.
3. **One table of remembered shapes** behind the one of each place, for classes with heirs (half the time).
4. **No iterator** where an array or a map is only taken apart: `for (const [k, v] of map)` takes a quarter.
5. **No text in the middle**: numbers, JSON, `split`, `replace` read and write spans.

## Loading: a function at its first call

"Before" is the core at 1b9a47c9, "now" the commit after 994cdcfe. A new engine for each file; the first one of a process, in ms: to the first line of the file, and from there to the end of its
top [C]. The libraries want a browser and some stop early, at the same place in all three.

| | before | now | QuickJS-ng |
|---|---:|---:|---:|
| games, 20 KB | 5.92 + 0.40 | 2.98 + 1.02 | 1.50 + 0.00 |
| games, 200 KB | 23.55 + 0.72 | 7.80 + 4.42 | 11.47 + 0.30 |
| games, 640 KB | 66.97 + 3.12 | 19.12 + 12.12 | 35.60 + 0.93 |
| vue 3.5, 160 KB, minified | 27.45 + 1.68 | 11.43 + 10.12 | 14.70 + 0.43 |
| handlebars, 180 KB | 14.38 + 2.10 | 8.62 + 4.90 | 7.72 + 0.40 |
| moment, 175 KB | 11.93 + 0.67 | 9.18 + 1.62 | 5.88 + 0.30 |
| mootools, 200 KB | 14.05 + 2.90 | 7.42 + 3.20 | 6.75 + 0.50 |
| angular 1, 720 KB | 19.73 + 2.60 | 9.70 + 2.70 | 12.30 + 0.40 |
| jQuery, 370 KB | 16.70 + 1.50 | 7.28 + 1.48 | 9.65 + 0.30 |
| JSXTransformer, 545 KB | 20.98 + 0.93 | 11.45 + 1.18 | 13.32 + 1.45 |

The sum is 0.61 of what it was and 1.27 of QuickJS-ng's; for the same file again in the process 0.58 and 0.92, to the first line 0.47 and 0.94 [C]. What a process waits for before anything runs, IL2CPP's look at its own
types, is in the first number of each and does not get smaller.

- **A text is read once, but a function inside leaves only a note** (`Parser.Late.cs`, `Compiler.Late.cs`): where it stands, which names it takes from outside and what it does with them. So every early error
  comes at the load, and the functions around it can be compiled. At its first call its own text is read again, and those inside it are skipped by their notes.
- **The call pays nothing for it.** Such a function says that it needs 268 million registers, so it is found where a call looks for room on the stack anyway.
- **The nodes of a function that was only checked become those of the next one.** That was a quarter of a load. Pools by type with a count each: at the end of the function the counts go back.
- **What stays compiled at the load:** functions under 100 characters, those that are called where they stand and those in the arguments of such a call, all that is around a direct `eval`, and an engine's first
  12,000 characters. A game that small calls all it has at once, and it was 0.6 ms slower in a new process with late functions.
- A type like `Expression[][][]` costs IL2CPP 13.6 million instructions, 3 ms, at its first use: it makes the tables of all the interfaces that such an array has. An array of a struct with the array in it does not.
- **What only shows with others** came out when this was joined with the rest. Whoever looks at a function's code has to know that there is none yet: `new Promise` gave no `reject` to such a function, and a package lost its protection
  against scripts that change the library. A wrong regular expression in a late function was an error at its first call; now the load reads each pattern, for 4% of the instructions of handlebars. So test262 has to run with all
  functions late too: `ParserOptions.ShortestLate = ShortestLateText = 0`.
- To compare names with the characters of an array and to make the hash while the end is looked for took 30% off what the lexer needs [C].

After it `arguments` and `f.apply(x, arguments)` lost their object, `f.call` its call of C#, and a generator runs above the loop that uses it: 2 to 5 times, 2.5 times, 1.2 times and 1.1 to 1.2 times as fast.

## What IL2CPP does not say, and what holds for the Lua engine too

- `out` and `ref` for a reference: a barrier at each store, also into a local variable. Give it back as the result, null for an error. A struct with a reference that goes
  from hand to hand is one barrier for each hand.
- `MemoryExtensions.SequenceEqual<char>` and `Span<char>.ToString()` ask for the type of `char`, a search under a lock: 600 instructions. A loop, or `new string(span)`.
- The indexer of a `string` is a call, that of a `ReadOnlySpan<char>` is not.
- `Array.Copy` of a few values is five calls and marks all of them for the collector. A loop is faster up to about 24.
- The first use of each `List<X>` costs 0.2 million instructions, for each X.
- **The loop of the interpreter is one function, and clang gives its registers out once.** A case that it seldom runs can take a register from all others: a jump target
  that was read as `ushort` instead of `short` made five of the nine games 5% slower, the chain of reads as a case of its own `array_sum` 10%, and 7% faster as a method. So look at the
  smallest loop (`int_loop`) and at `calls_fib` after each change there, in four link orders.

## ARM64

By instructions for one step, since qemu says nothing about time: runs with n and with 2n steps, their difference by n. qemu 8.2.2 (`-d in_asm,exec,nochain`), callgrind for x64. QuickJS-ng
is built with the same clang.

| | ours, x64 | ours, ARM64 | QuickJS-ng / ours, x64 | the same, ARM64 |
|---|---:|---:|---:|---:|
| `game_entities` | 87,598 | 77,798 | 1.17 | 1.16 |
| `game_vectors` | 5,276 | 4,376 | 1.33 | 1.49 |
| `game_particles` | 62,055 | 49,148 | 1.10 | 1.21 |
| `game_path` | 929,257 | 819,601 | 1.67 | 1.69 |
| `game_events` | 6,778 | 6,629 | 2.55 | 2.40 |
| `game_inventory` | 64,950 | 62,555 | 1.41 | 1.32 |
| `game_results` | 2,216 | 2,284 | 2.62 | 2.29 |
| `game_behaviour` | 4,911 | 4,392 | 0.88 | 0.87 |
| `game_parse` | 25,611 | 22,991 | 1.11 | 1.13 |
| mean | | | 1.44 | 1.43 |

- The lead over QuickJS-ng is the same on both [C]. The loop itself takes 0.90 of the instructions of x64 [C]: an address with an index and three operands in one instruction.
- The write barrier takes 1.5 times as many as on x64 [C], and its atomic "or" is a call of `__aarch64_ldset8_relax`, which asks first whether the processor has the instruction. What that costs
  on a phone is not measured [U]; every barrier less counts at least as much there.
- The checks of ranges and of null are the same compares and jumps, about 11 of the 50 instructions of an addition with its dispatch, on both [C].
- There is one indirect jump for all instructions, as on x64: C# has no other way. Small cores guess such a jump badly [U], so an instruction that does the work of three is worth more there.
- Copying a value of 16 bytes is two loads and two stores, not a pair, since the reference is compared first [C].

## Not done

`game_behaviour` is won by time and lost by instructions: 5 of its 17 barriers are the function in the frame. It could stay in the register beside `this`, where twenty readers would have to look for
it; that gives about 1%. Behind QuickJS-ng are still texts that grow (`text_build`, `text_append`), `Map` with texts as keys, short generators (477 ns for one of three values, 280 there), calls of a bound function, `delete` and the start of a process.
