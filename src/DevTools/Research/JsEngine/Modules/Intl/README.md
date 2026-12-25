# Intl

Numbers, prices, dates, plurals and lists in the player's language, by [ECMA-402](https://tc39.es/ecma402/), as a [module](../README.md). In work: this page is the design.

```cs
var engine = new Engine(new EngineOptions { Libraries = { JsIntl.Library } });                  // English
var turkish = new Engine(new EngineOptions { Libraries = { JsIntl.For("tr-TR", tr, de) } });    // the player's language, and the texts of tr.txt and de.txt
turkish.Run("(1234567.89).toLocaleString()"); // 1.234.567,89
```

**Without the module** `toLocaleString`, `localeCompare` and `toLocaleUpperCase` stay as they are and there is no `Intl`. **With it** they are replaced on the prototypes by functions of the module, so the core has no question to ask.

## The data

**It comes from Unicode's CLDR, version 48.2.0**, as the npm packages `cldr-core`, `cldr-numbers-full`, `cldr-dates-full`, `cldr-misc-full`, `cldr-units-full`, `cldr-localenames-full` and `cldr-bcp47`. `Data/fetch.sh` downloads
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

Bytes of the files, and with deflate, with all regions of a language in them. "Names" is the second file:

|  | en | tr | de | fr | es | pt | ru | ar | hi | ja | ko | zh |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| text | 58,890 | 19,749 | 25,803 | 38,775 | 51,691 | 43,338 | 51,365 | 40,300 | 34,655 | 24,168 | 20,888 | 47,979 |
| with deflate | 12,887 | 6,320 | 7,517 | 10,197 | 11,291 | 10,927 | 11,147 | 8,855 | 7,685 | 6,942 | 6,890 | 12,291 |
| names | 63,090 | 43,678 | 47,317 | 59,459 | 60,660 | 70,496 | 74,836 | 65,271 | 76,780 | 66,585 | 56,352 | 116,926 |
| with deflate | 18,544 | 16,259 | 16,659 | 18,897 | 18,662 | 21,704 | 21,593 | 19,131 | 19,623 | 20,905 | 20,087 | 43,245 |

What each part takes of a file, by a measurement with plain lines before the files had their form, for Turkish: number format and `1.2K` 1,148, signs of currencies 1,388, dates 2,048, relative time 984, lists 197, names of the currencies in
use 2,612, the 45 units in three widths 2,360. Russian needs 9,897 for the units and 6,794 for the currencies, because it has four forms of each.

- **Plural rules** are 10 to 300 bytes and stand in the file of their language.
- **`tr-names.txt`** is only for `Intl.DisplayNames` and for the long names of time zones, which few games show. Without it these give the code, as the standard wants for a name that is not known.
- **Regions** stay in the file of their language, also `pt-PT`, `es-419` and `zh-Hant`: they are lines that differ from their parent, and so cheap that a second file is not worth the question which one to add. English has all its 125 regions.
- **What belongs to no language**, in the module: digits of currencies, the first day of the week, 12 or 24 hours by region, digits of 78 number systems, about 3 KB.
- **`tags.txt`**, 13 KB: old names of languages and regions (`iw` is `he`) and which script a language is written in (`zh-TW` is `zh-Hant-TW`), for `Intl.Locale` and tags that players type. Without the file only the languages that the game gave
  are known so. All of CLDR's 7,788 likely scripts are 48 KB; the 879 for languages that CLDR has data for are 6.
- **`zones.txt`**: the time zones of IANA with their changes, by a pinned release. Without it there are UTC, fixed offsets and the zone that the host sets. The module `Temporal` needs the same file: one reader for both is a question to the lead.

A file of another version of the format, or a damaged one, is an `ArgumentException` when the engine is made.

## The code

One object `IntlLibrary` holds the state, as `TemporalLibrary` does. In the order in which it is built:

1. **The ground:** tags (`LanguageTag.cs`), the files (`LanguageData.cs`), which language fits (`BestAvailableLocale`, and the lookup matcher for `best fit` too), options, digits. `Digits.cs` holds a number as decimal digits, exact for doubles,
   big integers and texts of any length, and rounds in the nine modes with increments; the digits come from the parser's `Numerals.cs`.
2. **`PluralRules`**: the rules are read from CLDR's own text, `n % 10 = 3..4 and n % 100 != 13..14`, once for each language.
3. **`NumberFormat`** whole: currencies, units, compact, scientific, signs, ranges, parts. Then `toLocaleString` of `Number`, `BigInt` and arrays.
4. **`ListFormat`** and **`RelativeTimeFormat`**, small once the first three are there.
5. **`DateTimeFormat`**: the choice of a pattern for the parts that a script asks for is ICU's `DateTimePatternGenerator`, which the standard leaves open and which has to be followed closely to give Node's texts. The calendars `gregory` and
   `iso8601` first; `buddhist`, `japanese` and `roc` differ in the year only. The others (Islamic, Hebrew, Chinese ..) wait for a decision, together with `Temporal`.
6. **`Locale`, `getCanonicalLocales`, `supportedValuesOf`**, then **`DisplayNames`** and **`DurationFormat`**.
7. **`Collator`** and **`Segmenter`**, once the lead has decided about the tables below.

**Memory and time.** A format object holds its parsed patterns, so `format` reads no file. What `format` gives is one text; the digits and parts are in buffers of the library object. Memory and long loops are charged as everywhere.

## What Collator and Segmenter would cost

| Table, with deflate | bytes |
|---|---:|
| **Collator**: order of Latin, Greek, Cyrillic, digits and signs (5,533 entries of CLDR's root) | 11,466 |
| the same with Arabic, Hebrew, Devanagari, kana, Hangul, Thai, Armenian and Georgian | 21,391 |
| all of the BMP without Chinese characters | 34,970 |
| what a language changes: tr, de, es, ru, ar, hi, sv | 23 to 382 each |
| kanji in Japanese order | 14,282 |
| Chinese by pinyin: 6,763 common characters, an estimate; all are far more | about 10,000 |
| **Segmenter**: letters as people count them (`👨‍👩‍👧` is one) | 3,085 |
| words, without a dictionary, so not inside Chinese, Japanese and Thai | 4,453 more |
| sentences | 8,071 more |

**My proposal:** Collator with the first two rows as a file `sort.txt` that a game adds when it sorts names, and the languages' changes in their own files. Segmenter with letters and words. Both only after everything above.
Node splits Chinese, Japanese and Thai with dictionaries of ICU, several hundred KB each: not here.

## How it is judged

- **Node 24.22.1** (ICU 78.3, CLDR 48.0) for each language that ships: thousands of numbers, currencies, units, dates, ranges and plurals, line by line. `Tests/` will have the program that writes them, and a list of every line that differs, with
  the reason.
- **test262**, `test/intl402` without `Temporal`, with an expected list that only gets shorter.
- Planted faults in `../../Tests/faults/faults.txt`.
- `none-Minimal` and `none-Experimental` of `../size.sh` before and after: the same to the byte.
