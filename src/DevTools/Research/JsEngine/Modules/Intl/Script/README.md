# Intl in C#, in TypeScript, or both

The owner wants both: a C# module, which is faster and in the app, and one in JavaScript, which is a text in the game or comes over the network. This page says what each costs, by one class written both ways, and how
little has to be written twice.

`relative-time-format.ts` is `Intl.RelativeTimeFormat` again, the same as [../RelativeTimeFormat.cs](../RelativeTimeFormat.cs). **It needs only what is public**, `Intl.NumberFormat`, `Intl.PluralRules` and `Intl.getCanonicalLocales`, **and
one function**, `find(locale, key)`, which gives a line of the data files. So the same text works over the C# parts and over parts in TypeScript. The language files are the same.

Try it: `intl-tests run FILE.js --script Script/relative-time-format.ts` puts the class of the text in the place of the C# one, by `../Script.cs`. That bridge is part of the trial.

## Measured

| `RelativeTimeFormat` | C# | TypeScript |
|---|---:|---:|
| lines of source | 122 | 97 |
| machine code, ARM64 `-Os`, High and Minimal | 5,368 | 0 |
| download, High / Minimal, with zip | 2,990 / 3,067 | 1,058, the text without names and spaces: 2,074 before gzip |
| `f.format(3, 'day')` | 0.81 µs | 2.5 µs |
| `format(-1, 'day')`, "yesterday" in Arabic | 0.77 µs | 4.6 µs |
| `formatToParts(-1234.5, 'hour')` | 1.8 µs | 5.5 µs |
| `new Intl.RelativeTimeFormat('tr')` | 8.0 µs | 15 µs |
| first use in an engine | 0.09 ms | 0.40 ms |
| memory of the loaded code, on .NET | 0.7 KB | 23 KB |
| lines that are as in Node, 2,520 in 21 languages | all | all |

Times are those of an IL2CPP program (Unity 6000.0.85f1, x64, `-O3`), the best of 60 rounds; a phone takes longer, not measured. `format` of a number inside is C# in both columns.

**A plain number in script:** a trial of 25 lines that rounds and groups as `(1234567.89).toLocaleString("tr")` takes 2.4 µs, and the C# formatter 0.5. FormatJS took 67 µs in the lead's measurement.

**test262** was not run for either: this work has no access to `tc39/test262`.

## `DateTimeFormat`

`date-time-format.ts` is the largest class of the rare half, with `toLocaleString` of dates. It needs two more hidden functions, `keys(locale, start)`, for the lines that begin with a text, and `zone(name, time, ..)`, for the offsets and names of time zones, and `Intl.Locale` and `Intl.NumberFormat`,
which are public. All 25,100 lines of dates and ranges are as in Node, those of the other calendars too but for the 12 that differ in C# as well, and so are the flags, the order of the options and the errors (`../Tests/shapes.js`). The same IL2CPP program:

| `DateTimeFormat` | C# | TypeScript |
|---|---:|---:|
| lines of source | 1,700 | 990 |
| machine code, ARM64 `-Os`, High, by the names of the functions | 56 KB | 0 |
| download with zip | some 31 KB, by the ratio of the whole module | 8.0 KB, 18.8 before gzip |
| `new Intl.DateTimeFormat('tr').format(1e12)`, without the `new` | 0.37 µs | 3.3 µs |
| the same with `dateStyle: 'full', timeStyle: 'short'` in German | 2.0 µs | 6.3 µs |
| `formatToParts` of it | 4.3 µs | 5.0 µs |
| `formatRange` of it | 5.5 µs | 44 µs |
| `date.toLocaleDateString('tr')` | 0.30 µs | 7.0 µs |
| `date.toLocaleDateString('tr', { month: 'long', day: 'numeric' })` | 26 µs | 66 µs |
| `new Intl.DateTimeFormat('tr')` | 24 µs | 56 µs |
| first use in an engine, of this class and `RelativeTimeFormat` | 0.25 ms | 6.8 ms |

## What that means for all of Intl

The module has 195 KB of machine code, by the names of the functions in the program at High:

| | machine code | lines of C# | as TypeScript, worked out from the class above |
|---|---:|---:|---|
| **often**: tags, files, options, digits, `NumberFormat`, `PluralRules` | 91 KB | 3,250 | some 55 KB of text, 20 to 28 with gzip |
| **rare**: `DateTimeFormat` 56 KB, `Locale` 15, `DurationFormat` 10, `DisplayNames` 7, `toLocaleString` of arrays and the case of Turkish 6, `ListFormat` 6, `RelativeTimeFormat` 5 | 105 KB | 3,130 | some 53 KB of text, 20 to 27 with gzip |

So the rare half costs a download some 58 KB in C# and some 25 as a text. All of it loaded at once would take 6 to 8 ms on this machine and half a megabyte of memory, so each class should load at its own first touch.

## What I would do

1. **Write the rare half in TypeScript**, one class after the other, in this shape: over the public functions and `find`. The JavaScript module needs it in any case, and nothing of it has to know what is below.
2. **Write the often half again in TypeScript**, some 2,000 lines, since options and classes are shorter there. This is the only part that exists twice for a reason: in C# it is 5 times as fast, and `toLocaleString` runs in score boards.
3. **Leave the C# of the rare half where it is.** It is written, gives the lines of Node and is 3 times as fast. What it costs is that a change of the standard is made in two places, and the same test files judge both, so a place that was forgotten
   shows. If the lead wants one source more than speed, the C# files of the rare half can go once step 1 is there: then the C# module is 105 KB smaller and brings the text instead. That can be decided with the numbers of `DateTimeFormat`, the
   largest and the most used one of them, which I would therefore write first.
4. **One set of tests:** `Tests/check.sh` runs all of them twice, all in C# and with the texts in place of the C# classes.

**Open:** a script that replaces `Array.prototype.map` breaks this trial. The module [Package](../../Package/README.md) has the cure, the originals of the library, and the texts of Intl should go through it.
