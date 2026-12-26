# Intl

Numbers, prices, dates, plurals and lists in the player's language, by [ECMA-402](https://tc39.es/ecma402/), as a [module](../README.md): `NumberFormat`,
`PluralRules`, `DateTimeFormat`, `RelativeTimeFormat`, `ListFormat`, `DisplayNames`, `DurationFormat`, `Collator`, `Segmenter`, `Locale`, `getCanonicalLocales` and `supportedValuesOf`, the `toLocaleString` of numbers, big integers, dates and
arrays, and `localeCompare`.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsIntl.Library } });                  // English
var turkish = new Engine(new EngineOptions { Libraries = { JsIntl.For("tr-TR", tr, de) } });    // the player's language, and the texts of tr.txt and de.txt
turkish.Run("(1234567.89).toLocaleString()"); // 1.234.567,89
JsIntl.For("tr-TR", JsZones.Read(zones), "Europe/Istanbul", tr)   // and time zones with names; the second one is the player's, for dates that name none
```

**Without the module** `toLocaleString`, `localeCompare` and `toLocaleUpperCase` stay as they are and there is no `Intl`. **With it** they are replaced on the prototypes by functions of the module, so the core has no question to ask.
`localeCompare` alone needs a file, `sort.txt`, and stays as it is without it.

**With `Temporal`**, if the game adds that module before this one, `format` takes its values, and their `toLocaleString` writes the player's language: `Temporal.PlainDate.from("2026-07-04").toLocaleString("tr", { dateStyle: "long" })` is `4 Temmuz 2026`.

**To sort names,** a game adds `sort.txt`: `names.sort(new Intl.Collator("tr").compare)`, or with `{ numeric: true }` for "Level 2" before "Level 10".

**To write a text letter by letter,** as in a dialog, a game adds `segments.txt`: `for (const { segment } of new Intl.Segmenter().segment(text))` gives `👨‍👩‍👧`, `🇹🇷` and `é` whole, and with `{ granularity: "word" }` words. **Left out until a user asks:** the Islamic, Hebrew,
Chinese and other calendars, and the order of Chinese and Japanese characters.

There are two kinds: this one in C#, and one in TypeScript, a text for games that want the smallest first download or add `Intl` to an app that is in the store already. It has all that this one has and takes 1.4 to 16 times as long.
[Script/README.md](Script/README.md) says how a game uses it and has the measurements.

## The data

**It comes from Unicode's CLDR, version 48.2.0**, as the npm packages `cldr-core`, `cldr-numbers-full`, `cldr-dates-full`, `cldr-misc-full`, `cldr-units-full`, `cldr-localenames-full`, `cldr-bcp47` and the three of the calendars. `Data/fetch.sh` downloads
them into a cache and compares their SHA-512; they are never committed. 48.2 and not 49.1, the newest, because Node 24.22 has ICU 78.3 with
the data of CLDR 48.2 (it says 48.0): so each line that differs from Node is a fault here, and not perhaps another version. When Node goes on, the version is one line and the comparison is made again.

**The licence** is the Unicode License v3 (`Unicode-3.0`). It allows to "use, copy, modify, merge, publish, distribute, and/or sell copies of the Data Files", "provided that either (a) this copyright and permission notice
appear with all copies of the Data Files or Software, or (b) this copyright and permission notice appear in associated Documentation". So the whole notice goes into `THIRD-PARTY-NOTICES.md` of the package, and each data file begins
with its copyright line. The names of Unicode must not be used to advertise. A game has to show the notice where it shows its other ones.

**Not .NET's `CultureInfo`.** Tried with .NET 10, twelve languages, against Node:

| | |
|---|---|
| With ICU 74 of the machine | separators, months and signs mostly as Node, but `￥1,234` for 1,234.5 yen (Node `￥1,235`), `1.234,50 €` in Spanish (Node `1234,50 €`), Latin digits for `ar-EG`, and another ICU on another machine |
| With invariant globalization, as many servers and all our test programs | `1,234,567.89` and `¤1,234.50` for every language |
| In every case not there | plurals, units, `1.2K`, `in 3 days`, lists, ranges, `d. MMM` and other parts of a date, currencies by code, `formatToParts` |

Unity's il2cpp asks no phone: it has a table of 339 cultures compiled in (`CultureInfoTablesNet_4_0.h` of 6000.0.85f1). So there it is the same on each phone, but another text than on a server or in a browser with the same script, and
nothing of the last row. That .NET for Android uses the phone's own ICU is from its documentation and not measured.

**One text file for each language**, `Languages/tr.txt`, which a game takes as a `TextAsset` or downloads later. Sorted lines `key=value`, equal forms left out, regions such as `de-CH` as their differences at the end of the file. The
module looks a line up with a binary search and keeps no table of them. A text and not bytes, because a change of the data can be read in a diff and Unity compresses assets anyway. English is the same file as a constant in the module.

Bytes of the files, and with deflate, with all regions of a language in them. "Names" and "calendars" are files of their own:

|  | en | tr | de | fr | es | pt | ru | ar | hi | ja | ko | zh |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| text | 58,782 | 19,883 | 26,051 | 39,031 | 52,681 | 43,474 | 51,427 | 41,093 | 34,847 | 25,171 | 21,014 | 48,623 |
| with deflate | 12,832 | 6,473 | 7,671 | 10,303 | 11,494 | 11,014 | 11,243 | 9,206 | 7,830 | 7,750 | 6,980 | 12,689 |
| names | 64,776 | 44,716 | 48,221 | 60,335 | 60,934 | 71,791 | 75,741 | 65,999 | 77,304 | 68,600 | 56,940 | 122,605 |
| with deflate | 19,290 | 16,679 | 17,077 | 19,272 | 18,799 | 22,302 | 21,942 | 19,397 | 19,783 | 21,725 | 20,408 | 45,982 |
| calendars | 28,369 | 3,388 | 3,261 | 6,963 | 9,625 | 5,605 | 3,657 | 3,418 | 4,074 | 4,722 | 5,213 | 12,484 |
| with deflate | 3,417 | 958 | 946 | 1,568 | 1,701 | 1,257 | 1,021 | 1,008 | 1,128 | 1,079 | 1,254 | 2,505 |

What each part takes of a file, by a measurement with plain lines before the files had their form, for Turkish: number format and `1.2K` 1,148, signs of currencies 1,388, dates 2,048, relative time 984, lists 197, names of the currencies in
use 2,612, the 45 units in three widths 2,360. Russian needs 9,897 for the units and 6,794 for the currencies, because it has four forms of each.

- **Plural rules** are 10 to 300 bytes and stand in the file of their language.
- **`tr-names.txt`** is only for `Intl.DisplayNames` and for the long names of time zones, which few games show. Without it these give the code, as the standard wants for a name that is not known.
- **`ja-calendars.txt`** is only for the calendars `buddhist`, `japanese` and `roc`: 令和8年12月25日. A game for Thailand, Japan or Taiwan adds it. In a language without its file the calendar is `gregory`, as the standard wants for one that is not
  known. `iso8601` needs no file.
- **Regions** stay in the file of their language, also `pt-PT`, `es-419` and `zh-Hant`: they are lines that differ from their parent, and so cheap that a second file is not worth the question which one to add. English has all its 125 regions: 5.2 KB
  with deflate, of which Canada, Australia, India and what is common outside of America take 2.8. The 95 small ones are 768 bytes together, so none is left out.
- **What belongs to no language**, in the module: digits of currencies, the first day of the week, 12 or 24 hours by region, digits of 78 number systems, about 3 KB.
- **`tags.txt`**, 13 KB: old names of languages and regions (`iw` is `he`) and which script a language is written in (`zh-TW` is `zh-Hant-TW`), for `Intl.Locale` and tags that players type. Without the file only the languages that the game gave
  are known so. All of CLDR's 7,788 likely scripts are 48 KB; the 879 for languages that CLDR has data for are 6.
- **`sort.txt`**, 17 KB: the order of letters, for `Collator` and `localeCompare`. It is the root table of CLDR with the letters of Latin, Greek, Cyrillic, Georgian, Armenian, Hebrew, Arabic, Devanagari, Thai, Hangul and kana, marks, signs and digits, and
  the normal form of these letters, because `string.Normalize` does nothing on a .NET without its data about cultures. What a language changes, `&C<ç<<<Ç`, is a line of its own file, 14 to 800 bytes. Without `sort.txt` a `Collator` is an error that
  names the file.
- **`segments.txt`**, 7 KB: the classes of characters of Unicode 17 for `Segmenter`, in the same way.
- **`zones.txt`**: the time zones of IANA with their changes, by [Zones](../Zones/README.md), the reader that `Temporal` has too. Without it there are UTC and offsets such as `+03:00`, and a script that names a zone gets an error that says what to add.
- **`zone-names.txt`**, 9 KB: which zone is called "Eastern Time" since when, and in which country it is. With it and `en-names.txt` the option `timeZoneName` gives "EST" or "Eastern Standard Time", and without it `GMT-5`, which is what most zones have
  as their short name in any case. Before 2000 a zone keeps the name that it had then.

**The form of `sort.txt`:** a line for each script, whose words are the letters in their order: `aA|3ａ|4ⓐ` is a, its capital, and forms of it by their weight in CLDR's table; `①-⑳` are letters whose codes follow each other, `\0301` a mark by its code and
`{l·}` two characters that are one. Then the marks by their weight, characters that do not count, letters with their parts, the classes of the marks, and characters that are several letters, `æ=4a~0e`. The rules of a language are
those of CLDR without spaces. Three signs are ours: `[kana]`, both alphabets are one; `[same ff01-ffef]`, these are as the usual form; `カキ|ー`, the mark behind each of these letters.

**The form of `segments.txt`:** `EE=300-36f 483-489` is a class of characters and their codes. The first sign is the class for letters and the second the one for words, `-` for none; `segments.mjs` has their names. Four are ours: `K` and `I`, letters of India
and the sign that joins them, `W`, a character that is a word alone, as those of Chinese, and `T`, scripts without spaces, as Thai.

A file of another version of the format, a damaged one, or names and calendars without the file of their language, is an `ArgumentException` when the engine is made.

## The code

One object, `IntlLibrary`, holds the state, as `TemporalLibrary` does, and each class of the language is a file of it.

- **The ground:** tags (`LanguageTag.cs`), the files (`LanguageData.cs`), which language fits (`BestAvailableLocale`, and the lookup matcher for `best fit` too) and options (`IntlLibrary.cs`). `Digits.cs` holds a number as decimal digits,
  exact for doubles, big integers and texts of any length, and rounds in the nine modes with increments; the digits of a double come from the parser's `Numerals.cs`. `Output.cs` is a text with what each part of it is.
- **`PluralRule.cs`** reads the rules from CLDR's own text, `n % 10 = 3..4 and n % 100 != 13..14`, each time.
- **`NumberFormatter.cs`** has all of `NumberFormat`: currencies, units, compact, scientific, signs, ranges, parts.
- **`LetterOrder.cs`** has the order of one language: a weight for each letter in one number, in pages by its code, and what is longer than a character beside it. `LetterForms.cs` reads `sort.txt` and takes letters apart, and `Collator.cs` compares.
- **`Segmenter.cs`** divides texts: `TextBreaks` finds the end of a letter or a word, and nothing is kept but the place.
- **`DateZone.cs`** names a time zone as ICU does. The database says only when the offset changes, so summer is a time for which the clocks were put forward and are put back within a year, or as the zone has it after which the group is named.
- **`DatePatterns.cs`** finds the pattern for the parts of a date that a script asks for. The standard leaves it open; this is ICU's `DateTimePatternGenerator` and `DateIntervalFormat`, step by step, because only that gives the texts of Node and the browsers.

**Memory and time.** A format object holds its parsed patterns, so `format` reads no file. What `format` gives is one text; the digits and parts are in buffers of the library object. The objects tell the
memory limit what they hold, 0.2 to 1.3 KB each, and long loops count for the time limit. A tag has at most 32 variants, so that nobody can make one that takes seconds.

## Where it is not as Node

Node 24.22.1 and both kinds of this module give the same 149,000 lines, but for 35: 12 of the 8,100 about other calendars, single patterns of en-GB, es-MX, zh, fr and ar-EG where ICU takes another line of CLDR (`Tests/calendars.txt`), and 18 of the 7,500 about zones, for single times in
Paraguay, Cuba, Kamchatka, Samara and one place in Antarctica (`Tests/zone-names.txt`). What is another on purpose, and so not in the tests:

| | Node (ICU 78.3, V8) | here |
|---|---|---|
| `new Intl.PluralRules("fr").select(1e21)` | `one`: it cuts the number, and writes "1 000 .. 000 jour" | `many`, and "jours" |
| the name of a currency that has a pattern of its own, `₺` in Turkish | `₺5,00 Türk lirası` | `5,00 Türk lirası` |
| `percent-per-year`, short | forgets the year | `5%/y` |
| the sign of a compact percent in `formatToParts` | `unit` | `percentSign` |
| a duration with a number after a unit in words | `1 hr, 5 min:5` | `1 hr, 5 min, 5` |
| 9007199254740990 seconds and 999,999,999 nanoseconds | rounds to the next second | exact |
| `resolvedOptions()` of a date | sees a "d" in the words of a pattern | only its fields |
| `en-u-hc-h23` with `hourCycle: "h11"` and a `timeStyle` | `00:00 AM`: the width from the tag, the letter from the option | `0:00 AM` |
| values of `Temporal` with Chinese or Korean `dateStyle` and the like, Node 26: 53 of 1,331 lines | `2027/1/15`: it makes the pattern again from the parts of its pattern | `2027年1月15日`, as for a `Date` |
| `resolvedOptions().timeZone` for `Asia/Kolkata` | `Asia/Calcutta` | `Asia/Kolkata`, as the standard has it since `Temporal` |
| the calendars `buddhist`, `japanese` and `roc` before 15 October 1582 | the Julian calendar | the Gregorian one, as `gregory` has it in both |
| `japanese` before Meiji, 23 October 1868 | the 231 eras since 645 | the Gregorian eras |
| the name of an era with `iso8601` | nothing | that of `gregory` |
| the space before AM in ranges of these calendars | sometimes a narrow one (U+202F) | a usual one, as everywhere |
| `PluralRules` with `notation`, `Locale` with `variants` | not known yet | there, by the newest text of the standard |
| the order of Chinese characters, in Chinese by pinyin, in Japanese by JIS, in Korean by their sound | with tables of several hundred KB | by their codes |
| letters of scripts that `sort.txt` does not have, such as Tamil | before the Chinese characters | behind all others, by their codes |
| characters for several letters: `㎏`, `㍿`, `ﷺ` | as their letters | behind all others |
| `９٣` and `9٣` with `numeric`, when both texts begin with the same 9 | sometimes not one number | 93 |
| words of French of Canada with `’`, `ð` or `ꝺ` and a mark after them | the mark counts less | the mark counts more |
| `usage: "search"` | rules of its own for Arabic, Thai and Hangul | the order to sort, and in German that of the phone book |
| words of Chinese, Japanese and Thai | by dictionaries of several hundred KB | each Chinese character and hiragana is one, and Thai, Lao, Khmer and Burmese only end at a space or a sign |
| `isWordLike` of a word that ends with a mark on `_` or Hangul, or with a picture behind a joiner | false | true |
| `Segmenter` with `granularity: "sentence"` | there | an error that says so |
| `supportedValuesOf("collation")` | 12 names | `phonebk` and `trad`, for the languages that the game has |

## What is left out

By their size: the order of Chinese characters (14 KB with deflate for the kanji of Japanese, about 10 for 6,763 common characters by pinyin), sentences for `Segmenter` (8 KB) and its dictionaries (several hundred KB in Node), and the calendars that no
user has asked for.

## What it costs a game

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes, against the same game without it, with all that is there now and English in it. Each other language is a file of the table above, and `sort.txt` and `segments.txt` are 17 and 7 KB more for a game that uses them. Of the machine code `Collator` and `Segmenter` are about 40,000.

| | machine code | download |
|---|---:|---:|
| High | 262,904 | 194,148 |
| Minimal | 268,160 | 219,923 |

## Tests

```sh
Tests/check.sh                  # 1 minute, with Node 24.22.1: 149,000 lines, hostile calls, files and the limits, for both kinds
Tests/check.sh dates numbers    # some of them
TEMPORAL_NODE=node26 Tests/check.sh temporal    # needs a Node with Temporal: 26.15.1 has the same ICU
Tests/faults.py                 # 90 planted faults, 30 of them in the TypeScript, all noticed: 5 minutes
PROGRAM=". ../Zones $(echo ../Temporal/*.cs ../Package/*.cs)" ../../Tests/il2cpp.sh DATA OUT   # the tests as an IL2CPP program, OUT/app run FILE.js, with Languages beside OUT/build/app
Data/fetch.sh; node Data/make.mjs ~/.cache/cldr/48.2.0/x    # the data files anew
```

- **Node 24.22.1** says what is right, in every language that ships: ICU 78.3 with the data of CLDR 48.2. `dates-random.js` alone found three faults in 8,000 random choices that the 9,700 chosen ones had not, and `calendars.js`, random too, four more in ranges.
- **As an IL2CPP program** the same files give the same lines.
- **test262**, `test/intl402`, was not run yet: this work has no access to `tc39/test262`.
