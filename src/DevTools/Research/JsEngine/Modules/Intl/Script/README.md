# Intl in C# and in TypeScript

There are two kinds. The one in C# is five to ten times as fast and in the app; it stays the usual one. The one in TypeScript is for a game that wants the smallest first download and fetches the rest later: one text, in the game or from the
network, also for an app that is already in the store. Both read the same language files and pass the same tests.

## How a game uses it

**1. Make the text**, with the languages that the game has. Node 24 does it and nothing has to be installed:

```sh
node Script/build.mjs Languages/tr.txt Languages/de.txt > Intl.js                    # English is always in it
node Script/build.mjs Languages/tr.txt Languages/{tr-names,zone-names}.txt zones.txt > Intl.js   # with names and time zones: ../README.md says what each file is for
npx esbuild Intl.js --minify --charset=utf8 --outfile=Intl.min.js                    # smaller by a quarter
```

In Unity the folder is `Modules/Intl/Script~` of the package. Give the file in `Assets` the name `Intl.txt`, so that it is a `TextAsset`: Unity takes a `.js` as a script of the game.

**2. Give it to the engine** with the module [Package](../../Package/README.md), after the other libraries. The tick *Intl* is not needed:

```cs
Libraries = { JsLibrary.BigIntegers, JsPackage.Global("Intl", () => intl.text) }     // a TextAsset
list.Add("Intl", new JsScripts("1", files), kind: "global");                         // or as a part that comes later, signed: ../../Package/parts.md
```

**3. Say who plays**, before the first use, and touch it once while the game loads:

```cs
engine.Run("intlPlayer = { locale: 'tr-TR', timeZone: 'Europe/Istanbul' }; Intl");   // without it: en-US, and the offset of EngineOptions.TimeZoneMinutes
```

The text runs at the first touch of `Intl`, and only then `toLocaleString` of numbers and dates and `toLocaleUpperCase` know languages. A game with `Temporal` adds that before; one that comes later has its own `toLocaleString`.
It needs the regular expressions, which a Unity game can leave out.

## The texts

| Here | the same in C# |
|---|---|
| `languages.ts`: the data files; `tags.ts`: language tags; `numbers.ts`: digits, rounding, plural rules and number patterns | `LanguageData.cs`, `LanguageTag.cs`, `Digits.cs`, `PluralRule.cs`, `NumberFormatter.cs` |
| `zones.ts`: `zones.txt` and the names of zones | [Zones](../../Zones/README.md) and `DateZone.cs` |
| `temporal.ts`: what is in a value of `Temporal`, by its public functions, so any `Temporal` will do | `TemporalDates.cs` |
| `shared.ts`: options, and what a class of `Intl` has | `IntlLibrary.cs` |
| `collator.ts`: the order of letters | `LetterOrder.cs`, `LetterForms.cs`, `Collator.cs` |
| `segmenter.ts`: letters and words | `Segmenter.cs` |
| `number-format.ts`, `plural-rules.ts`, `locale.ts`, `date-time-format.ts`, `relative-time-format.ts`, `list-format.ts`, `display-names.ts`, `duration-format.ts`, `texts.ts`: the classes | the files with these names |

Each text is a function that gets one object with what the texts before it gave, [types/own.d.ts](types/own.d.ts). `build.mjs` has their order, takes the types away and puts the data beside them. Nothing of it is made for our engine: in Node 24
the text replaces Node's own `Intl` and gives the same lines.

**A script cannot break it** by replacing `Array.prototype.map` or `Math.max`, before or after it loads, since `Package` gives it the functions as they were (`../Tests/Files.cs`). What the engine itself calls stays open, as `exec` of a pattern.

## Measured

IL2CPP programs (Unity 6000.0.85f1): times on x64 with `-O3`, the best of 60 rounds; a phone takes longer, not measured. Sizes for ARM64 with `-Os`.

| | C# | TypeScript |
|---|---:|---:|
| lines of source | 6,700 | 3,600 |
| in the app, download, High / Minimal | 170 / 193 KB | the module `Package`, 12 / 64 KB, which other libraries use too |
| the text with English, with gzip | | 52 KB, 45 after esbuild. Of it the code is 28 and the data of English and of all regions 17 |
| each language more | 6 to 12 KB | the same |
| lines that are as in Node, of 144,000 | all but 83 | the same ones |
| first use in an engine | 0.3 ms | 16 ms, 24 the first time in the program: nearly all is reading the text |
| `n.format(1234567.89)` | 0.48 µs | 4.1 µs |
| `money.format(1234.5)` in euros | 0.49 µs | 4.2 µs |
| `new Intl.NumberFormat('tr')` | 11 µs | 36 µs |
| `plural.select(11)` in Arabic | 0.63 µs | 4.2 µs |
| `relative.format(3, 'day')` | 0.79 µs | 9.3 µs |
| `date.format(1e12)` | 0.34 µs | 4.8 µs |
| the same with `dateStyle: 'full', timeStyle: 'short'` in German | 3.1 µs | 9.2 µs |
| `formatToParts` of it | 5.4 µs | 7.5 µs |
| `formatRange` of it | 6.4 µs | 70 µs |
| `new Intl.DateTimeFormat('tr')` | 32 µs | 40 µs |
| `date.toLocaleDateString('tr', { month: 'long', day: 'numeric' })` | 34 µs | 49 µs |

So a score board that writes 50 numbers in a frame needs 0.2 ms of this machine with the text, and 0.03 with C#. For comparison, `Intl.NumberFormat` of FormatJS alone with two languages is 229 KB with gzip and takes 20 µs for a number.

**test262** was not run for either: this work has no access to `tc39/test262`.
