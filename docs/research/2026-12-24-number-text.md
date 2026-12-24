# Numbers as text

Date: 2026-12-24. Branch: `perf/number-text`, compared with its base `78c509a4`. Two things: a number of a Lua 5.2 script is
written as Lua 5.2 writes it, and every way from a number to a text is shorter and leaves no garbage but the string. Every
statement was measured here, on 64-bit .NET 8 and Mono 6.8 on Linux x64 (4 cores of a Xeon at 2.1 GHz, a virtual machine),
and as NativeAOT code of .NET 10 where it says so, unless it is marked [U]. The harness is
[`src/DevTools/Research/NumberText`](../../src/DevTools/Research/NumberText/README.md).

## The decision: %.14g in a Lua 5.2 script

Since 2026-12-22 a Lua 5.2 script wrote the fewest digits that read back as the same double, so `100 * 1.1` was
`110.00000000000001`. MoonSharp 2.0.0 wrote `110` on Mono, as Lua 5.2 does, and a game that was really moved to this fork
showed the long digits on screen. Now [C]:

| Value | Lua 5.2.4 | The fork before | Now |
|---|---|---|---|
| `100 * 1.1` | `110` | `110.00000000000001` | `110` |
| `1 / 3` | `0.33333333333333` | `0.3333333333333333` | `0.33333333333333` |
| `0.1 + 0.2` | `0.3` | `0.30000000000000004` | `0.3` |
| `2^53` | `9.007199254741e+15` | `9007199254740992` | `9007199254740992` |
| `1e15` | `1e+15` | `1000000000000000` | `1000000000000000` |
| `2^53 + 2` | `9.007199254741e+15` | `9007199254740994` | `9.007199254741e+15` |
| `2^63` | `9.2233720368548e+18` | `9223372036854775808` | `9.2233720368548e+18` |

A whole number keeps its digits up to 2^53: that is the one difference from Lua 5.2 that stays, and it is in
[lua-differences.md](../lua-differences.md). JSON (`json.serialize`, the hosts), `DynValue.ToString()`, the debuggers and error
texts keep the shortest digits that read back; `string.format` was C's already. A Lua 5.5 script writes what Lua 5.5.1 writes,
`%.15g` or else `%.17g`. The places: `NumberFormatting.ToLua52String`, called by `LuaValue.CastToString`,
`DynValue.CastToStringPlain` and `ToPrintStringPlain`, `tonumber` with a base, and the conversion of a number to a C# `string`
parameter.

## What each way did

Base `78c509a4`, by reading and by profile (`count.sh`, callgrind) [C]:

| Way | What ran |
|---|---|
| A float in a Lua 5.2 script | `d.ToString("E14")` to `"E16"` until `double.TryParse` gave the number back, then `Substring`, `TrimEnd` and joins for the layout. The first commit of the branch, `171c40ee`, wrote `%.14g` with the code of `string.format` instead: exact digits, two builders |
| A float in a Lua 5.5 script | A fast way for at most six decimals below 1e9; else `ToString("E14")`, `TryParse`, and `ToString("E16")`, cut and joined: 416 bytes for `tostring(i / 3)`, 24,587 instructions on Mono |
| A whole number, an integer | `long.ToString(CultureInfo.InvariantCulture)`: a new string for every `'score ' .. n` |
| `'x ' .. n` | The text of the number as a string, then a second string for the result |
| `tostring(n)` | An array for the arguments of `__tostring` before it was known that there is none: 32 bytes a call |
| `string.format('%.2f', x)` | Exact digits by 128-bit arithmetic (`LuaFormatter.RoundedDigits`), then a `StringBuilder` for the body, a copy into an array, a second builder for the field |

The runtime's formatter and parser were also wrong on Mono, see below.

## What it does now

One core, `NumberFormatting.Digits(ad, count, out exponent)`: the `count` significant digits (1 to 17) of a double as an integer,
rounded half to even from the exact value. It is `LuaFormatter.Rounded(ad, k)`, round(ad / 10^k), which `string.format` had: 128-bit
arithmetic where the quotient fits, `BigInteger` outside (a double above 2^64 or below about 1e-20 at the digit asked for). The
decimal exponent is estimated from the binary one, `(e2 * 1233) >> 12`, and settled by the count of digits that come out; a result
of exactly 1000... is tried one exponent lower, because the estimate one too high would have rounded 9.999999999999998e-206 to
1e-205 one digit early (found by the comparison with .NET, now a kind of the generator and a row of the test).

- **Lua 5.2:** 14 digits, laid out as `%g`. A whole number up to 2^53 by hand.
- **Lua 5.5:** the fast way as before; else 15 digits, and 17 if the 15 do not read back.
- **Shortest (C#, JSON):** 15, 16 or 17 digits, the first count that reads back (from 1 for a number below 2.2e-308).
- **Reads back** (`ReadsBack`): a text of at most 2^53 times a power of ten up to 10^22 is two exact doubles, and the one
  multiplication or division rounds as a reader must (Clinger's fast path); any other text is compared in whole numbers with the
  middle between the double and its neighbours, half as far below a power of two.
- **The characters** go into a buffer of 24 that a thread takes with `Interlocked.Exchange` and puts back; `new string(buffer, 0, n)`
  is the only allocation. No thread-static field, which costs a lookup in every call as IL2CPP code.
- **Integers and whole numbers from 0 to 1023** are strings that are kept: a score, a level, an index.
- **`..`** of a string of at most 200 characters and a number writes both into a buffer of the script and makes one string; with a
  kept small number it is the join of two strings.
- **`tostring`** asks for `__tostring` before it prepares the call.
- **`%f`** goes from the digits to the field without the builder between.

No runtime formats or parses a number for a Lua text any more. Safe C# only; nothing is new in the public API.

## Mono wrote other digits

Found by the proof below on the base [C]. Mono 6.8 rounds a tie at the seventeenth digit away from zero in `ToString("E16")` and
misreads numbers below 2.2e-308 in `double.TryParse`. Of 200,000 numbers of the generator (seed 1):

| Text | Lines other than the reference | Example |
|---|---:|---|
| Lua 5.5 script on Mono, against Lua 5.5.1 | 1,808 | `-1207630610.6445313` for `-1207630610.6445312`; `-5.0000000171117013e-315` for `-5.0000000171117e-315` |
| Shortest (C#, JSON) on Mono, against .NET 8 | 4,554 | `5.000000000000002e+103` for `5.0000000000000016e+103`; `4.99999999e-315` for `4.999999987e-315` |
| Lua 5.2 script (after the decision), Lua 5.5 on .NET 8 | 0 | |

So the same script printed other digits in a Unity game than on its server, and JSON of the same number differed. Whether IL2CPP
has the same two faults was not run [U]; its class library is Mono's. `Number_DigitsNeedNoFormatterOfTheRuntime` has ten such
numbers with their texts from Lua 5.2.4, Lua 5.5.1 and Python's `repr`.

## Proof

`numtext gen` makes doubles of eight kinds, an eighth each: random bits; ordinary sizes; few decimals; binary and decimal halves
and their neighbours; powers of ten times a digit and numbers of the form 9.99...9xx and 1.00...0xx, each up to three doubles
away; whole numbers around 2^53, 1e15, 1e16 and up to 2^64; small results of arithmetic (`n * 0.1`, `n / 3`, `n * 1.1`); numbers
below 2.2e-308 and around 1e-4 and 1e-5. `fmt.lua` writes each as `tostring(x)`, `x .. ""`, `"<" .. x`, `%s`, `%.14g`, `%.2f`,
`%.0f`, `%g`, `%.3f`, `%6.1f`, `%.17g`, `%e`, and in Lua 5.5 the integer's texts. The same file runs in `lua5.2` 5.2.4 (with the
fork's rule for whole numbers up to 2^53), in Lua 5.5.1 and in MoonSharp on .NET 8 and Mono 6.8; the shortest text is compared
with .NET 8's own on the base. `prove.sh` compares the outputs [C]:

| Numbers | Seeds | Texts of a number | Lua 5.2 script against 5.2.4 | Lua 5.5 script against 5.5.1 | Shortest against .NET 8 on the base |
|---|---|---:|---|---|---|
| 5 times 4,000,000, 20 million | 11 to 15 | 12 and 15 | the same on .NET 8 and Mono | the same on .NET 8 and Mono | the same on .NET 8 and Mono |
| 2 times 400,000 | 2, 3 | 12 and 15 | the same | the same | the same |

A control: the build before the fix of the exponent estimate fails the comparison in both Lua versions at 400,000 numbers.

## Instructions

x86-64 instructions for one conversion (`count.sh`: callgrind, 10,000 conversions, the empty loop taken off, .NET without tiered
compilation, a young generation that holds the run so no collection is counted). Two runs of one build differ by less than
1% [C]. Before is `171c40ee`, the first commit of the branch, because the base writes another text in a Lua 5.2 script; in a
Lua 5.5 script it is the base. After is `c0be2061`:

Lua 5.2 script:

| One conversion | Mono 6.8 | .NET 8 | NativeAOT, .NET 10 |
|---|---:|---:|---:|
| `'score ' .. i` | 2,391 → 1,517 | 1,015 → 924 | 734 → 666 |
| `'score ' .. n, seven digits` | 2,618 → 1,881 | 1,171 → 1,295 | 849 → 880 |
| `'x ' .. (i * 0.25)` | 4,965 → 2,581 | 3,933 → 2,088 | 2,294 → 1,327 |
| `'x ' .. (i * 0.1)` | 5,172 → 2,387 | 4,156 → 1,839 | 2,486 → 1,275 |
| `'x ' .. (i / 3)` | 4,162 → 2,180 | 3,100 → 1,575 | 1,844 → 1,117 |
| `tostring(i)` | 3,458 → 2,390 | 2,608 → 2,349 | 1,775 → 1,615 |
| `tostring(i * 0.25)` | 6,121 → 4,076 | 5,593 → 3,692 | 3,367 → 2,413 |
| `tostring(i * 0.1)` | 6,352 → 3,983 | 5,827 → 3,474 | 3,566 → 2,385 |
| `tostring(i / 3)` | 5,271 → 3,671 | 4,759 → 3,180 | 2,902 → 2,189 |
| `format('%.2f', i * 0.1)` | 5,425 → 4,436 | 5,593 → 4,878 | 2,842 → 2,560 |
| `format('%.2f', i / 3)` | 5,488 → 4,506 | 5,696 → 4,985 | 2,898 → 2,608 |
| `format('%d', i)` | 3,771 → 3,771 | 3,614 → 3,615 | 2,149 → 2,148 |
| `format('%5.1f%%', i / 7)` | 5,641 → 4,659 | 5,779 → 5,039 | 2,994 → 2,698 |
| `format('%s: %d', 'hp', i)` | 5,077 → 5,077 | 4,411 → 4,412 | 2,733 → 2,734 |
| `format('%.14g', i / 3)` | 7,331 → 7,361 | 7,124 → 7,166 | 4,013 → 4,033 |
| `print(i)` | 4,504 → 3,618 | 2,975 → 2,870 | 2,277 → 2,200 |
| `print(i * 0.1)` | 7,528 → 5,343 | 6,341 → 4,143 | 4,143 → 3,044 |

Lua 5.5 script:

| One conversion | Mono 6.8 | .NET 8 | NativeAOT, .NET 10 |
|---|---:|---:|---:|
| `'score ' .. i` | 2,372 → 1,498 | 991 → 906 | 703 → 642 |
| `'score ' .. n, seven digits` | 2,599 → 1,824 | 1,146 → 1,234 | 814 → 827 |
| `'x ' .. (i * 0.25)` | 6,247 → 2,024 | 4,666 → 1,463 | 2,847 → 1,061 |
| `'x ' .. (i * 0.1)` | 17,753 → 2,401 | 7,574 → 1,808 | 5,541 → 1,299 |
| `'x ' .. (i / 3)` | 26,658 → 2,680 | 8,654 → 2,058 | 6,914 → 1,470 |
| `tostring(i)` | 2,921 → 2,039 | 2,131 → 2,029 | 1,470 → 1,390 |
| `tostring(i * 0.25)` | 3,332 → 3,299 | 2,773 → 2,748 | 1,941 → 1,958 |
| `tostring(i * 0.1)` | 14,639 → 3,670 | 5,446 → 3,095 | 4,431 → 2,196 |
| `tostring(i / 3)` | 24,587 → 3,956 | 7,594 → 3,365 | 6,445 → 2,371 |
| `format('%.2f', i * 0.1)` | 5,773 → 4,784 | 6,006 → 5,289 | 3,095 → 2,811 |
| `format('%.2f', i / 3)` | 5,754 → 4,771 | 6,032 → 5,320 | 3,095 → 2,805 |
| `format('%d', i)` | 3,889 → 3,888 | 3,780 → 3,781 | 2,261 → 2,261 |
| `format('%5.1f%%', i / 7)` | 5,900 → 4,918 | 6,109 → 5,370 | 3,178 → 2,882 |
| `format('%s: %d', 'hp', i)` | 4,990 → 4,990 | 4,665 → 4,665 | 2,856 → 2,856 |
| `format('%.14g', i / 3)` | 7,620 → 7,650 | 7,491 → 7,534 | 4,218 → 4,240 |
| `print(i)` | 4,395 → 3,512 | 2,862 → 2,759 | 2,105 → 2,025 |
| `print(i * 0.1)` | 16,687 → 5,717 | 6,607 → 4,256 | 5,447 → 3,213 |

Bytes for one conversion on .NET 8 (`numtext time`), before and after as above; the string that is the result is in them, and
after it is all of them but for `print` [C]:

| One conversion | Lua 5.2 script | Lua 5.5 script |
|---|---:|---:|
| `'score ' .. i` | 62 → 40 | 62 → 40 |
| `'score ' .. n, seven digits` | 88 → 48 | 88 → 48 |
| `'x ' .. (i * 0.25)` | 64 → 38 | 165 → 40 |
| `'x ' .. (i * 0.1)` | 67 → 38 | 347 → 48 |
| `'x ' .. (i / 3)` | 86 → 48 | 510 → 56 |
| `tostring(i)` | 54 → 0 | 22 → 0 |
| `tostring(i * 0.25)` | 88 → 56 | 98 → 34 |
| `tostring(i * 0.1)` | 97 → 65 | 270 → 43 |
| `tostring(i / 3)` | 97 → 64 | 416 → 53 |
| `format('%.2f', i * 0.1)` | 32 → 32 | 32 → 32 |
| `format('%.2f', i / 3)` | 38 → 38 | 38 → 38 |
| `format('%d', i)` | 32 → 32 | 32 → 32 |
| `format('%5.1f%%', i / 7)` | 40 → 40 | 40 → 40 |
| `format('%s: %d', 'hp', i)` | 40 → 40 | 40 → 40 |
| `format('%.14g', i / 3)` | 48 → 48 | 48 → 48 |
| `print(i)` | 158 → 136 | 158 → 136 |
| `print(i * 0.1)` | 273 → 273 | 562 → 335 |

Times were not usable on this machine: two runs of one build differed by a factor of two (`numtext time`, 400 ms a row), so the
table above is instructions. On .NET the join of a whole number of seven digits takes 124 more instructions than
`long.ToString` and `string.Concat`, which are hand-written in the runtime, and makes 40 bytes less.

## Left

- `string.format` builds its result in a `StringBuilder`: `ToString` of the builder and its `Append` calls are 30% of
  `format('%d', i)` on Mono. Writing the fields into one character buffer would shorten every conversion of it.
- `tostring(x)` is a call: of 3,671 instructions on Mono about 2,400 are the call of a C# function, not the digits.
- `print(i * 0.1)` leaves 273 bytes: the arguments and the joined line.
- IL2CPP and a phone were not run. The comparison with other engines
  ([Rivals](../../src/DevTools/Research/Rivals/README.md), `tostring_flt` and `concat_float`) has the numbers of the base.
