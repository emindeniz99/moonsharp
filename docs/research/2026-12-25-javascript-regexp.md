# Regular expressions for a JavaScript engine in C#

Date: 2026-12-25. Branch `research/javascript-regexp`, from batch/2026-12-25-g at 5f87aeb6. Marks as in the [README](README.md).

The owner decided on a JavaScript engine in C# for Unity: IL2CPP on phones, best in speed and size. Its regular expressions need only
a string and an index, so they can exist before the rest. Is there an engine in C# to take, or do we write one?

**Recommendation: our own engine.** [C] It exists, in
[src/DevTools/Research/JavaScriptRegExp](../../src/DevTools/Research/JavaScriptRegExp/README.md), 2,900 lines without the tables, and beside
the three others in C# it is the only one that is right in all our cases, and the smallest and the fastest. If it did not exist, Jint's would be the one to take.

| | .NET's `Regex` | Jint 4.18.2 | Okojo 0.2.0-preview.1 | ours |
|---|---:|---:|---:|---:|
| 249 patterns of the standard without `u` and `v`: right | 179 | 247 | 243 | 249 |
| 319 with `u` | 175 | 317 | 314 | 319 |
| 350 with `v` | 177 | 347 | 334 | 350 |
| 11,718 random patterns: right | ends the process | 11,692 | 11,580 | 11,718 |
| time on .NET 10, geometric mean of 17 patterns | 3.9 | 6.5 | 4.4 | 1 |
| time as IL2CPP code, x64 | 10.8 | 7.3 | needs a port | 1 |
| added to an IL2CPP program, ARM64, `-Os`, High, compressed | 111,035 | 153,836 | needs a port | 90,962 |
| the same without `\p{...}` | | not measured | | 62,163 |
| added to a NativeAOT program, x64, for size, compressed | 496,842 | 168,306 | 697,443 | 87,510 |
| garbage for each match | a `Match` and its parts | an array | none | none |
| 28 hostile patterns, 16 very large ones, a thread with 256 KB | stop, by time; [another](#what-nets-regex-gets-wrong) takes 12.6 GB | stop, by time | two overflow the stack, one stops after 18.6 s | stop, by steps |
| work for .NET Standard 2.1 | none, it is there | none, but it is internal | some 20 members and types to replace | none |
| licence | MIT | BSD-2 | MIT | ours |

Read as follows. The engines of Jint and Okojo were called without the JavaScript around them, from their NuGet packages; Okojo's commit f4173296 was not looked at.
An index in the middle of a pair of surrogates was left out for them, because the standard and the browsers differ there. The numbers of .NET are without
its option `ECMAScript`, except the 179. On .NET 10 the lines are one run in which .NET's `Regex` had 3.9; in the table under Speed, another run, it has 3.1.

**Jint** had .NET's `Regex` once and has a loop over bytes of its own now. All that it matched, it matched as V8 does. What it misses are early errors:
two groups of one name in one alternative, `[^[\q{ab}--\q{ab}]]`, `\p{l}`; Jint's parser of JavaScript finds some of them before. Its source has 25,000 lines [S].

**Okojo** is right in all random patterns but one without the flag `v`. With `v` an empty string in `\q{...}` ends in an `IndexOutOfRangeException`, and `\q{...}` or `\p{RGI_Emoji}`
in a lookbehind in an `InvalidOperationException`. `ı` equals `i` with `iu`. It has options for steps, depth and time; the defaults did not save a stack of 256 KB from 240 levels of lookbehind or 100,000 of `[`.
Its second way, `EnableLinearEngine`, on or off, gave the same answers. Its source has 46,000 lines with tables [S].

## What .NET's Regex gets wrong

Its option `ECMAScript` and no option were both tried, and the better one is in the table. Named groups have other numbers in .NET,
which is a part of the 50 wrong answers without the option. [C]

- **Captures in loops** stay in .NET and are reset in JavaScript: `(?:(a)|b)*` on `ab` has no group 1 there.
- **Empty rounds of a loop** end differently: `(a*)*` on `b`, `(|a){2,}`. `\1` before its group matches nothing in .NET and the empty text in JavaScript.
- **The flag `i`**: .NET 10 has `σ` and `ς` as different letters and `ß` equal to `ẞ`; JavaScript has two rules, by the flag `u`.
- **`\d \w \s \b`, `$` and `.`**: with no option `$` matches before a last newline and `\w` has all letters; `.` stops only at `\n`.
- **With the option `ECMAScript`** there is no lookbehind, no `\p{...}`, no flag `s`.
- **Refused**: `[]`, `[^]`, `\c`, `\u{41}`, many escapes of Annex B, names such as `$`. **Accepted**: `(?<a>x)(?<a>y)`, `^*`, `(?i)a` and what else only .NET has.
- **Nothing of `u` and `v`**: a pair of surrogates is two characters, and there are no set operations, strings and properties of strings.
- **It can end the process.** `(?:(?<x>)(?<z>){1,}?|)a{2,3}((?:)\2)`, found by the random patterns, allocates 12.6 GB on the text `aab`, with a time limit of one second set.

A translation of the pattern repairs some of these. It cannot repair the loops, the letters or the last one, and it is a parser for all patterns as well.
As IL2CPP code .NET's interpreter is also slow: 312,558 ns for the 248 words of a text of 1.2 KB, against 46,466 on .NET 10.

## The engine

A parser for all of ECMAScript 2025 with Annex B, a compiler to an array of numbers, and a loop that backtracks on a stack of its
own. It is written from the standard, not from libregexp. What makes it fast, by what each gave on .NET 10:

- **It knows what can come next.** `[^"]*"` cannot match by giving a character back, so the loop keeps no way back. The same decides
  alternatives by their first character. With it the first version was 2.0 times as fast as .NET 10's interpreter.
- **A run of a class is one instruction**, also as one of several alternatives in a loop: `"(?:[^"\\]|\\.)*"` from 15.3 to 5.3 µs.
- **Where to begin**: at the first character, or two, or a set; after `[\w.]+@` failed, not again within the same word: from 25.8 to 6.4 µs.
- **The flag `i` costs nothing while it matches**: the compiler puts all equal letters into the set. Only `\1` with `i` looks them up.

**Nothing is allocated** by a match (44,000 searches, 0 bytes), and a program does not change, so contexts can share it.

**Hostile patterns** end. `Steps` is a budget for ways tried and characters read; ten million take 0.1 to 0.5 s on .NET 10. The
stack is limited by `MaxEntries`, and the depth of a pattern by 250 levels, so 28 hostile patterns and 16 very large ones ran on a
thread with 256 KB. The engine around it must also limit the length of a pattern: 100,000 characters take up to 0.1 s to compile,
10,000 loops of different sets 0.6 s, and each `\p{RGI_Emoji}` 37 ms.

**The Unicode part** (`\p{...}`) is 55 KB of data and two files to leave out. Compressed it is 29 KB of the 91.

## Checks

The judge is V8 in Chromium 159. [C]

| Cases | Answers | Different |
|---|---:|---:|
| Written from the standard: 918 patterns with their texts | 3,235 | 0 |
| Random patterns, four seeds | 1,891,277 | 0 |
| Random loops and alternatives, six files | 793,384 | 0 |
| Every property and every pair of the flag `i`, all code points | 13,220 lines | 0 |
| On Mono 6.8: the first, and one seed of the second | 476,591 | 0 |

1,458 of the random answers were not finished within the steps, and more than 4,000 patterns have no answer of V8, because
one beside them did not end within 4 or 20 seconds. While the engine was written the checks found three faults: a wrong name after `\p` with the flag `v` was no
error, `$` after a loop forgot that a text can end there (the random patterns), and 1,000 levels were too many for a small stack.

**Not done: test262 and QuickJS-ng.** The session that wrote this was not allowed to attach their repositories, so the 918 patterns are
ours, and V8's interpreter stands in for QuickJS-ng below. The random patterns that all four engines ran are a part of the two files. test262 should run before anybody relies on this. One place is known where
we do as V8 does and the letter of the standard differs: with `u` and `y` and an index in the middle of a pair, V8 begins at the pair.
The letters allowed in the name of a group come from .NET's tables, not from ours.

## Speed

ns for one pass over a text of 0.7 to 1.3 KB, all matches. Intel Xeon at 2.10 GHz, best of several rounds, IL2CPP the best of four orders
of the linker (Unity 6000.0.85f1, `-O3`). The machine was not quiet: the same program took up to 1.8 times as long in another round, so a
line can be off by a third and only the means say much. V8 makes an array for each match, and so does its number.

| | ours, IL2CPP | .NET's `Regex`, IL2CPP | ours, .NET 10 | `Regex`, .NET 10 | V8's interpreter | V8 compiled |
|---|---:|---:|---:|---:|---:|---:|
| `\w+` | 12,687 | 312,558 | 7,758 | 46,466 | 26,711 | 9,499 |
| `return` | 951 | 7,766 | 634 | 1,357 | 737 | 738 |
| `dragon`, not there | 602 | 1,332 | 528 | 195 | 509 | 432 |
| a date, three groups | 4,145 | 51,749 | 4,959 | 2,537 | 7,105 | 1,312 |
| an e-mail address | 10,806 | 289,307 | 11,817 | 2,749 | 37,590 | 9,889 |
| `sword of (\w+)`, `i` | 3,957 | 29,619 | 4,711 | 11,885 | 3,368 | 1,516 |
| six keywords | 8,725 | 110,105 | 10,790 | 35,076 | 8,513 | 2,908 |
| `(?<=\$)\d+` | 4,609 | 48,584 | 4,740 | 13,474 | 26,555 | 5,512 |
| strings of JSON | 8,318 | 110,430 | 5,197 | 44,728 | 16,302 | 6,527 |
| a lexer | 21,699 | 394,097 | 14,226 | 121,798 | 38,679 | 25,344 |
| CSV | 7,378 | 115,725 | 5,103 | 37,209 | 10,983 | 9,089 |
| `\{(\w+)\}` | 1,766 | 41,785 | 1,234 | 10,654 | 4,085 | 3,432 |
| `<b>.*?</b>` | 2,393 | 21,670 | 1,299 | 9,241 | 2,955 | 1,848 |
| trim | 9,187 | 72,516 | 7,529 | 29,610 | 6,297 | 2,644 |
| a number | 122 | 1,498 | 81 | 503 | 156 | 95 |
| `\p{Lu}\p{L}+`, `u` | 6,820 | 78,591 | 4,022 | 24,227 | 24,364 | 27,426 |
| `(?:a\|ab\|b)*c`, no match | 68,510 | 198,802 | 48,766 | 184,575 | 50,106 | 14,651 |
| **geometric mean, ours = 1** | **1** | **10.8** | **1** | **3.1** | **1.9** (1.5 against IL2CPP) | |

.NET 10 is faster where it searches with vector instructions: the date, the address and the word that is not there. Unity's library has none of them.

Lua patterns of this library through a script, seven of the cases, .NET 10: 2.7 times our time, from 0.7 (the date) to 6.6. That holds the
call for each match, so it says that the engine is no slower than what we have, not more.

To compile a pattern takes 4.4 µs and 8.6 KB on .NET 10 and 18 µs as IL2CPP code; .NET's takes 3.5 µs, and 12 as IL2CPP code. An engine should
keep the program of a literal, as all do.

## Size

[size.sh](../../src/DevTools/Research/UnityLocal/size.sh), ARM64, `-Os`, a program with one pattern less the empty one. "Compressed" is the
stripped file and the metadata. [C] It is Linux and no APK. A game that has `Regex` already, by its own code or a package, does not pay for it again.

| Added | High: machine code | High: compressed | Minimal: machine code | Minimal: compressed |
|---|---:|---:|---:|---:|
| .NET's `Regex` | 191,228 | 111,035 | 199,424 | 113,926 |
| our engine without `\p` | 106,552 | 62,163 | 101,396 | 61,384 |
| our engine | 117,012 | 90,962 | 109,004 | 94,810 |

## What is left

- test262, as soon as somebody may read it, and QuickJS-ng beside it.
- A real phone: these are x64 for time and Linux for size.
- `lastIndex`, `exec`, `replace`, `split`, `matchAll` and the result object belong to the JavaScript engine, which can fill one array for all groups.
- The dispatch of the loop was not tuned for IL2CPP: counts of machine instructions, as [VmLoops](../../src/DevTools/Research/VmLoops/README.md) makes them, are the next step for speed.
