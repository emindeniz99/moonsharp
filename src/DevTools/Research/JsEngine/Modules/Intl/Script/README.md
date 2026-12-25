# Intl in C# and in TypeScript

There are two kinds. The one in C# is faster and in the app; it stays the usual one. The one in TypeScript is for a game that wants the smallest first download and fetches the rest later: a text in the game or from the network. Both read the
same language files and pass the same tests.

| Here in TypeScript | the same in C# |
|---|---|
| `date-time-format.ts` | [DateTimeFormat.cs](../DateTimeFormat.cs), `DatePatterns.cs`, `DateTimeFormatter.cs`, `TemporalDates.cs` |
| `relative-time-format.ts`, `list-format.ts`, `display-names.ts`, `duration-format.ts` | `RelativeTimeFormat.cs` and so on |
| `texts.ts`: Turkish upper and lower case, `toLocaleString` of arrays and big integers | `Texts.cs` |
| `shared.ts`: what these have in common, and comes first | in `IntlLibrary.cs` |
| still in C# alone: tags with `Intl.Locale`, the data files, `NumberFormat`, `PluralRules`, offsets and names of time zones | |

A text is a function that gets an object with a few functions of the module, [types/own.d.ts](types/own.d.ts), and gives classes for `Intl`. All else that it needs is public: `Intl.NumberFormat`, `Intl.PluralRules`, `Intl.Locale`. So it works over
C# below and over TypeScript below.

Try it: `intl-tests run FILE.js --script Script/*.ts` puts the texts in the place of the C# classes, by `../Script.cs`. They run when a script reads `Intl` the first time.

**All of them together** are 1,720 lines and 13.5 KB with gzip (33.7 KB before it, without names and spaces). Their C# is some 90 KB of machine code. They give the lines of Node as the C# does, 143,000 of them.

## Measured: a small class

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

`date-time-format.ts` is the largest class of the rare half, with `toLocaleString` of dates. It needs three more hidden functions, `keys(locale, start)`, for the lines that begin with a text, `zone(name, time, ..)`, for the offsets and names of time zones, `temporal(value)`, for what is in a value of `Temporal`, and `Intl.Locale` and `Intl.NumberFormat`,
which are public. All 25,100 lines of dates and ranges are as in Node, those of the other calendars too but for the 12 that differ in C# as well, and so are the flags, the order of the options and the errors (`../Tests/shapes.js`). The same IL2CPP program:

| `DateTimeFormat` | C# | TypeScript |
|---|---:|---:|
| lines of source | 2,000 with zones and `Temporal` | 1,079 |
| machine code, ARM64 `-Os`, High, by the names of the functions | 56 KB | 0 |
| download with zip | some 31 KB, by the ratio of the whole module | 8.8 KB, 20.5 before gzip |
| `new Intl.DateTimeFormat('tr').format(1e12)`, without the `new` | 0.37 µs | 3.3 µs |
| the same with `dateStyle: 'full', timeStyle: 'short'` in German | 2.0 µs | 6.3 µs |
| `formatToParts` of it | 4.3 µs | 5.0 µs |
| `formatRange` of it | 5.5 µs | 44 µs |
| `date.toLocaleDateString('tr')` | 0.30 µs | 7.0 µs |
| `date.toLocaleDateString('tr', { month: 'long', day: 'numeric' })` | 26 µs | 66 µs |
| `new Intl.DateTimeFormat('tr')` | 24 µs | 56 µs |
| first use in an engine, of this class and `RelativeTimeFormat` | 0.25 ms | 6.8 ms |

## What is next

1. **Tags, files, numbers and plurals in TypeScript**, 91 KB of machine code and 3,250 lines of C#, by the classes above some 20 KB with gzip. Then no C# is needed and the module can come over the network to an app that is already in the store. In C# this
   half is 5 times as fast, and `toLocaleString` runs in score boards, so a game that can should take that.
2. **Each class at its own first touch.** All at once are 7 ms on this machine, most of it for dates.
3. **The originals of the library:** a script that replaces `Array.prototype.map` breaks these texts. The module [Package](../../Package/README.md) has the cure, and the texts should go through it.
