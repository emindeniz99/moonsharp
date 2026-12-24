# Characters read one call at a time

Date: 2026-12-24. Branch: `perf/string-scan`, six commits on `91a52b57` (the branch `perf/lua55-loops` with
`feat/lua-5.5` at `f6711ee6` merged in). Harness: [src/DevTools/Research/VmLoops](../../src/DevTools/Research/VmLoops/README.md),
110 loops, with `chars.py`, which is new. Machine: Linux x64, Intel Xeon at 2.1 GHz, .NET 8.0.32 and Mono 6.8.0.105.

Marks: [C] measured or read here, [S] reported by another session, [U] not confirmed.

## The question

IL2CPP code calls a method for each character that C# reads from a string, `String_get_Chars`, with a null check and a
range check. A JIT reads memory instead, so no count of .NET or Mono shows the call. In a profile of `game_parse` as
Unity 6000.0's C++ that method had 2.9 million instructions of its own, more than the instruction loop of the virtual
machine with 2.3 million; then came `LuaPatterns_Match` with 0.8 million, `SingleMatch` with 0.7 million, and malloc
and the mutex of the allocator for strings [S]. Which loops over characters matter, and what is the cheapest safe form
for them?

## How the calls were counted

Mono compiles the indexer as a call when intrinsics and inlining are off, and callgrind counts calls by caller [C]:

```sh
f=$(MONO_ENV_OPTIONS="-O=-intrins,-inline" LUA_VERSION=5.5 src/DevTools/Research/VmLoops/count.sh new mono game_parse | awk '{print $3}')
python3 src/DevTools/Research/VmLoops/chars.py $f $(dirname $f)/map 12
```

The instruction counts below are from the usual runs of `count.sh`, with inlining, in Lua 5.5 mode. Two runs of one
build agree to 0.1% on Mono; on .NET 8 some loops jump by 1% between two values (`method_get` gave 2,163 and 2,185 for
both builds) [C].

## Where the calls were

Calls of the indexer per operation at `91a52b57` [C], the loops with more than three:

| Loop | Calls | Made by |
|---|---|---|
| `load_5kb` (a load of 5 KB of source) | 21,206 | `NameTable.Get` 4,860, `Lexer.CursorChar` 4,200, `SkipWhiteSpace` 3,600, `ReadNameToken` 3,570 |
| `game_parse` | 240 | `SingleMatch` 77, `Match` 54, `MatchBracketClass` 30, `LuaInteger.TryParse` 26, `TryParseLuaNumber` 17, `Table.HashString` 11 |
| `str_find_pat`, `str_gmatch` | 95 | the matcher |
| `str_gsub`, `str_match` | 58, 48 | the matcher |
| `pairs20`, `next_while20` | 52 | `Table.HashString`: the key of every step |
| `math_random` | 44 | `Table.HashString`: the key of the generator in the registry |
| `str_format_05d` and the other formats | 16 to 35 | `LuaFormatter.FormatInto`, `CheckSpec55` |
| `tonumber_float`, `tonumber_word`, `tonumber_str` | 32, 14, 13 | the two numeral parsers |
| `meta_index_fn`, `meta_call`, `meta_add`, `meta_lt` | 10, 6, 5, 4 | `Table.HashString`: the name of the metamethod |

Three findings came out of the list that have nothing to do with IL2CPP [C]:

- The matcher read each character of the *pattern* two to four times for every character of the subject; the subject
  itself was one read of four.
- A string of .NET keeps no hash. Wherever the interpreter asks a table for a string that is not a constant of the
  chunk, the table goes over all its characters: for the key that `next` was just given, for `"__add"`, and for a key of
  44 characters at every `math.random`. On Mono and IL2CPP the table has its own hash (the runtime's is the same in
  every process); on .NET the runtime's is faster, which is why the same changes gain less there.
- Text and tables that do not use a class table: none. `%a`, `%d`, `%s` already are one look into a byte array
  (`LuaPatterns.m_Classes`); the looks were at the pattern, not at the class.

## What was changed

One commit each, each with a test.

| Commit | Change |
|---|---|
| `105493cd` | The match state of a thread keeps the pattern in a `char[]` and remembers which string it holds, so a loop with one pattern and the steps of `gmatch` copy nothing. Without that memory Mono lost 2 to 4%: `string.CopyTo` costs about 230 instructions there. |
| `7790b2b1` | The numeral parsers behind `tonumber`, arithmetic on strings and literals keep the character at the cursor in a local variable. |
| `40290c2a` | The processor remembers the position after the last key that `Table.Next` gave. When the entry there holds the very string object that comes back, that is its place, without a hash and a search. A field in the table would have made every table 8 bytes larger; `Table.Next` and `NextInOrder` take the position by reference instead. |
| `2d0cb3a0` | The sixteen metamethod names that the virtual machine looks up with a bit have their hashes in an array. |
| `03f17bed` | `math.random` finds its generator with a hash that is worked out once. |
| `e3539ace` | The 256 strings of one character below 256 are made once and given out again by `sub`, `char` and captures: a step of a loop over the characters of a text allocates nothing. |

Calls of the indexer and instructions per operation, base and branch [C]:

| Loop | Calls | | Mono | | .NET 8 | |
|---|---|---|---|---|---|---|
| `game_parse` | 240 | 54 | 53,368 | 52,601 | 53,894 | 53,229 |
| `str_find_pat` | 95 | 15 | 8,688 | 8,686 | 9,272 | 8,910 |
| `str_gmatch` | 95 | 21 | 26,884 | 26,868 | 31,816 | 31,426 |
| `str_gsub` | 58 | 12 | 9,158 | 9,155 | 8,882 | 8,696 |
| `str_match` | 48 | 11 | 7,858 | 7,856 | 7,937 | 7,773 |
| `pairs20` | 52 | 1 | 26,988 | 21,863 | 25,832 | 22,333 |
| `next_while20` | 52 | 1 | 88,305 | 84,399 | 88,236 | 86,355 |
| `math_random` | 44 | 0 | 4,802 | 3,395 | 3,827 | 3,526 |
| `tonumber_float` | 32 | 11 | 5,329 | 5,266 | 4,329 | 4,206 |
| `tonumber_word` | 14 | 2 | 2,793 | 2,724 | 2,906 | 2,826 |
| `tonumber_str` | 13 | 3 | 2,853 | 2,826 | 2,814 | 2,827 |
| `meta_index_fn` | 10 | 3 | 3,768 | 3,479 | 3,860 | 3,767 |
| `meta_call` | 6 | 0 | 3,107 | 2,825 | 3,263 | 3,170 |
| `meta_add` | 5 | 0 | 8,897 | 8,635 | 8,894 | 8,811 |
| `meta_lt` | 4 | 0 | 3,447 | 3,216 | 3,863 | 3,780 |
| `str_chars` (new: `gmatch` of `.`) | 46 | 22 | 55,904 | 49,033 | 66,947 | 65,466 |
| `str_sub1` (new: `sub(3, 3)`) | 0 | 1 | 2,720 | 2,103 | 2,334 | 2,220 |
| `str_byte_char` | 1 | 1 | 4,940 | 3,993 | 4,639 | 4,255 |

Over all 110 loops the geometric mean of branch over base is 0.994 on .NET 8 and 0.986 on Mono in Lua 5.5 mode, 0.995
and 0.988 in Lua 5.2 mode. No loop is above its noise: the rows that a full run shows above 1% (`method_get` on .NET,
`game_vectors` and `tremove` on Mono) give the same count for both builds when they run alone [C].

What these calls cost on a phone is not measured here. If a call of the indexer is about 12 instructions in IL2CPP
code, which is what 2.9 million gives if that profile ran the loop 1,000 times at 240 calls [U], `game_parse` loses three quarters of them.

## Times as IL2CPP code

91a52b57 against e3539ace (all six commits), Unity 6000.0.85f1, Linux x64, incremental collector on, Lua 5.5. `VmLoops`, both programs and the first
once more in turns on one core; the least of three rounds in each of four link orders, then the geometric mean of the four [C].

| Loop | Before, ns | After against before | Before again |
|---|---:|---:|---:|
| `math_random` | 361 | 0.62 | 1.00 |
| `str_find_pat` | 813 | 0.72 | 1.00 |
| `str_byte_char` | 412 | 0.73 | 1.01 |
| `str_gsub` | 819 | 0.81 | 0.99 |
| `str_match` | 775 | 0.86 | 1.00 |
| `pairs20` | 1,759 | 0.87 | 0.98 |
| `tonumber_str` | 265 | 0.89 | 1.00 |
| `str_gmatch` | 3,484 | 0.91 | 0.98 |
| `next_while20` | 8,882 | 0.92 | 0.99 |
| `game_parse` | 6,403 | 0.93 | 1.03 |
| `meta_index_fn`, `meta_call`, `meta_lt` | 290 to 308 | 0.94 to 0.96 | 1.00 |
| 30 small loops, geometric mean | | 0.935 | 1.002 |
| nine games, geometric mean | | 0.988 | 1.010 |

No loop lost more than its own repetition did, but for `str_rep` and `str_sub` (1.03 and 1.02 against 1.01 and 0.99), which this work did not touch.

## What is left, and the forms that were weighed

| Reads left | Per operation | A cheaper form |
|---|---|---|
| The subject of a pattern | one for each character the matcher looks at | A `char[]` copy for each call costs more than it saves below about 20 characters (230 instructions for `CopyTo` on Mono against 12 a call [U]) and is O(n) for a `find` that looks at three characters of a long string. Not done. |
| The table's own hash of a string that is not a constant | one for each character | None in safe code. Lua keeps the hash in the string; a .NET string has no room for one. |
| The lexer: a load, and `json.parse`, which uses it | 4 for each character of source (212 for a JSON text of 68 characters, in a loop that was not kept) | `SkipWhiteSpace` could hand over the character it stopped at, and a token of one character could step without reading: about a third fewer. A `char[]` of the source: none, for 2 bytes more per character while the load runs. Both are about 1 to 3% of a load at 12 instructions a call [U]. Not done. |
| `string.format` | 16 to 35 for a format of 5 to 9 characters | The format in an array as the pattern is. About 2% of a call [U]. Not done. |
| A constant key on the long way (`a.foo` on a table with a metatable that has no such key) | the length of the key | `Table.RawGetValue(ref LuaValue)` hashes the key again although the instruction holds its hash. One lookup per operation in `meta_index_fn`, three in `game_events`. It is in the code that the register engine rewrites; left for that branch. |

`fixed (char* p = s)` would remove every call that is left. It is unsafe code, which the design rules exclude for the
interpreter (the package's assembly definitions say `"allowUnsafeCode": false`, `tools/upm/local-package-dev.sh:54`),
and a bug in such a loop would read memory instead of raising an exception. After this branch it would buy what the
table above lists: 54 calls in `game_parse`, the lexer and the formats. `ReadOnlySpan<char>` needs the System.Memory
package for `netstandard2.0` and `net45`, and its indexer is a method for il2cpp as the string's is [U]. Neither is
proposed.

## Checks

- .NET 8 unit suite 2,362 of 2,362 in Lua 5.5 mode and with `MOONSHARP_TEST_LUA=5.2`; .NET 10 2,362 of 2,362; the
  embedded runner 2,283 of 2,284 (3 skipped); the corpus 454 of 454 from source, under `tr_TR` and from bytecode;
  HostCheck passed; Mono (`net45`) 2,172 of 2,249 with 0 failed and 114 skipped; NativeAOT 2,352 of 2,352 (12 skipped).
- Against `lua5.2` with `Lua52/programs/library.py`: 150,000 calls (patterns, strings, `tonumber`, format, nested) after
  the first commit, 100,000 (`tonumber`, literals, nested, patterns) after the second, 100,000 (table, base, nested)
  after the third and 100,000 (string, pattern, nested) after the last: 0 differ.
- `Lua52/programs/tables`, random stores, removals and loops from Lua and C#: 40,000 rounds on the third commit, 0
  findings.
- Not run: a Unity player, the unit suite as IL2CPP code, `barriers.sh` (it needs Unity's editor files), ARM, a device, Java, the browser.

## On the side

- `pcall(assert, nil, "a\0b")` gives the whole message here and `"a"` in Lua 5.2.4, whose `assert` passes the message
  through a C format (`library.py`, seed 21 of the kinds table, base, nested, case 32034) [C]. It is not in the list of
  documented differences.
- `Interrupt_CountsTheLengthOfAStringKey` had a loop with `pairs` over keys of a megabyte and counted on their hashes.
  That loop hashes nothing now. The case calls `next` in its body, which moves the remembered place, so the hashes and
  their count are back.
- The test of the second commit expected Lua 5.2's `%.14g` from `tostring` in Lua 5.2 mode; the correction (the test
  formats with `%.14g` itself) is in the third commit.
